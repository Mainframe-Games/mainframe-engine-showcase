using System.Numerics;
using MainframeEngine;
using MainframeEngine.Ecs;

namespace Neon.Tests;

/// <summary>The soundscape: wiring, the indoor/outdoor mix, the interactables' sounds, the stereo and 0 B per frame.</summary>
[Collection(AudioCollection.Name)]
public sealed class NeonAudioTests
{
    [Fact]
    public void TheBusLayoutHasNeonsBuses()
    {
        var layout = AudioHarness.LoadLayout();
        Assert.Null(layout.Validate());
        Assert.Equal(["Master", "Ambience", "Rain", "Foley", "Bathroom", "Music", "Tv", "SFX", "UI"], layout.Buses.Select(b => b.Name));
        foreach (var bus in NeonAudio.Buses.Skip(1))
        {
            var info = layout.Buses.Single(b => b.Name == bus);
            Assert.Equal("Master", info.Send);
            Assert.InRange(info.VolumeDb, -12f, -4f);
        }

        var bathroom = Assert.IsType<AudioEffectReverb>(Assert.Single(layout.Buses.Single(b => b.Name == "Bathroom").Effects));
        var foley = Assert.IsType<AudioEffectReverb>(Assert.Single(layout.Buses.Single(b => b.Name == "Foley").Effects));
        Assert.True(bathroom.Wet > 2f * foley.Wet, "the tiled bathroom rings more than the rooms");
        Assert.True(layout.Buses.Single(b => b.Name == "Foley").MaxVoices >= Soundscape.PoolSize + 6);

        var project = ProjectSettings.Load(Path.Combine(AppContext.BaseDirectory, "project.mfproj"));
        Assert.Equal("Assets/Settings/AudioBusLayout.mfres", project.Audio.BusLayout);
    }

    // The scene file's spawn.
    private static readonly Vector3 Spawn = new(5.1f, 0f, -4f);

    private static AudioEmitter3D LoopOf(AudioHarness h, Entity appliance)
    {
        foreach (var chunk in h.World.Query<AudioEmitter3D, RunsWith>())
            for (var i = 0; i < chunk.Count; i++)
                if (chunk.ReadColumn<RunsWith>()[i].Appliance == appliance)
                    return chunk.ReadColumn<AudioEmitter3D>()[i];
        throw new InvalidOperationException("no sound runs with it");
    }

    [Fact]
    public void TheSoundsAreTheBedsThePoolTheFootstepsAndTheStereo()
    {
        using var h = new AudioHarness();
        var player = h.Controller.AddPlayer();
        var sounds = h.AddAudio();
        h.Run(2);

        Assert.Equal(player.Entity, sounds.Walker);
        foreach (var (bed, bus) in new[] { (sounds.RainOutdoor, NeonAudio.RainBus), (sounds.RainIndoor, NeonAudio.RainBus), (sounds.CityOutdoor, NeonAudio.AmbienceBus), (sounds.CityIndoor, NeonAudio.AmbienceBus) })
        {
            var emitter = h.World.Read<AudioEmitter>(bed);
            Assert.True(emitter.Playing && emitter.Loop);
            Assert.Equal(AudioBusName.Of(bus), emitter.Bus);
        }

        Assert.Equal(Soundscape.PoolSize, sounds.Pool.Count);
        foreach (var step in h.Footsteps.Emitters)
            Assert.Equal(player.Entity, h.World.Read<Parent>(step).Value);
        Assert.All(h.Stereo.Songs, song => Assert.True(h.World.Has<MusicPlayer>(song)));
        Assert.True(h.Sound(sounds.FlyingCar).DopplerTracking);
    }

    [Fact]
    public void InsideTheRainAndCityAreMuffledAndTheBalconyIsOpen()
    {
        using var h = new AudioHarness();
        var listener = h.AddListener(new Vector3(0, 1.6f, 0));
        var sounds = h.AddAudio(); // no apartment: apartment space is world space
        h.Run(1);
        float Level(Entity bed) => h.World.Read<AudioEmitter>(bed).VolumeDb;
        Assert.Equal(0f, sounds.Openness);
        Assert.True(Level(sounds.RainIndoor) > Level(sounds.RainOutdoor) + 40f);
        Assert.True(Level(sounds.CityIndoor) > Level(sounds.CityOutdoor) + 40f);

        // Out onto the balcony: eased over a fraction of a second, then fully open.
        h.World.Get<LocalTransform>(listener).Translation = new Vector3(2, 1.6f, 6.8f);
        h.Run(6);
        Assert.InRange(sounds.Openness, 0.1f, 0.9f);
        h.RunSeconds(3f);
        Assert.Equal(1f, sounds.Openness, 2);
        Assert.True(Level(sounds.RainOutdoor) > Level(sounds.RainIndoor) + 30f);
        Assert.Equal(sounds.Knobs.RainVolumeDb, Level(sounds.RainOutdoor), 2);

        Assert.Equal(1f, sounds.OpennessAt(new Vector3(0, 1.6f, 7f), 0f));
        Assert.Equal(0f, sounds.OpennessAt(new Vector3(-6.5f, 4.6f, -5f), 0f)); // up in bedroom 2
        Assert.Equal(1f, sounds.OpennessAt(new Vector3(0, 1.6f, -9f), 0f)); // outside the box altogether
        Assert.InRange(sounds.OpennessAt(new Vector3(1f, 1.6f, 0f), 1f), 0.1f, sounds.Knobs.SliderLeak); // near the open balcony door
    }

    [Fact]
    public void CityEventsAndFlyBysAreDistantAndMuffledIndoors()
    {
        using var h = new AudioHarness();
        var ears = new Vector3(0, 1.6f, 0);
        h.AddListener(ears);
        var sounds = h.AddAudio(cityEvents: true);
        for (var i = 0; i < 6000 && sounds.FlyBys == 0; i++)
            h.Frame();
        Assert.Equal(1, sounds.FlyBys);
        var car = h.Sound(sounds.FlyingCar);
        Assert.True(car.Playing);
        var start = h.World.Read<LocalTransform>(sounds.FlyingCar).Translation;
        Assert.InRange(MathF.Abs(start.X), 120f, 136f);
        Assert.InRange(start.Z, 23f, 38f);
        h.Run(1);
        car = h.Sound(sounds.FlyingCar);
        Assert.InRange(Soundscape.EffectiveCutoff(car, Vector3.Distance(h.World.Read<LocalTransform>(sounds.FlyingCar).Translation, ears)), 790f, 810f); // inside: muffled
        h.Run(59);
        Assert.InRange(Vector3.Distance(start, h.World.Read<LocalTransform>(sounds.FlyingCar).Translation), 40f, 50f); // 45 m/s

        // Over a few minutes the schedule keeps the city going: about one event in nine seconds, a car in thirty.
        var (events, cars) = (sounds.CityEvents, sounds.FlyBys);
        h.RunSeconds(180f);
        Assert.InRange(sounds.CityEvents - events, 10, 40);
        Assert.InRange(sounds.FlyBys - cars, 2, 12);
    }

    [Fact]
    public void LoopsHaveTheirBusAndFalloffAndOutdoorOnesAreMuffled()
    {
        using var h = new AudioHarness();
        var ears = new Vector3(0, 1.6f, 0);
        h.AddListener(ears);
        h.AddAudio();
        var tap = h.World.Spawn(new LocalTransform(new Vector3(2, 1, -3)), default(GlobalTransform));
        var loop = Soundscape.Spawn(h.World, NeonSound.Tap, tap, bus: NeonAudio.BathroomBus, playing: false);
        Assert.Equal(tap, h.World.Read<Parent>(loop).Value);
        Assert.True(h.Sound(loop).Loop);
        Assert.False(h.Sound(loop).Playing);
        Assert.Equal(AudioBusName.Of(NeonAudio.BathroomBus), h.Sound(loop).Bus);
        Assert.Equal(NeonSoundBank.Emitter(NeonSound.Tap).MaxDistance, h.Sound(loop).MaxDistance);

        var track = h.World.Spawn(new LocalTransform(new Vector3(0, -40f, 80f)), default(GlobalTransform));
        var train = Soundscape.Spawn(h.World, NeonSound.TrainRumble, track);
        Assert.Equal(AudioBusName.Of(NeonAudio.AmbienceBus), h.Sound(train).Bus);
        h.Run(3);
        // Outdoors: its low-pass lands on ≈ 800 Hz at its distance while the listener is inside.
        var distance = Vector3.Distance(h.PlaceOf(train), ears);
        Assert.InRange(Soundscape.EffectiveCutoff(h.Sound(train), distance), 790f, 810f);
        Assert.True(h.Sound(train).MaxDistance > distance, "never beyond its max distance");
    }

    [Fact]
    public void ShortSoundsTakeTurnsAndNeverRepeat()
    {
        using var h = new AudioHarness();
        h.AddListener(new Vector3(0, 1.6f, 0));
        var sounds = h.AddAudio();
        h.Play(NeonSound.KeyClick, new Vector3(1, 1, 1));
        h.Run(1);
        var (played, emitter) = sounds.LastPlayed;
        Assert.Equal(NeonSound.KeyClick, played.Sound);
        Assert.Equal(AudioBusName.Of(NeonAudio.FoleyBus), h.Sound(emitter).Bus);
        Assert.Equal(new Vector3(1, 1, 1), h.World.Read<LocalTransform>(emitter).Translation);
        var last = h.Sound(emitter).Stream.Value;
        for (var i = 0; i < 20; i++)
        {
            h.Play(NeonSound.KeyClick, new Vector3(1, 1, 1));
            h.Run(1);
            var stream = h.Sound(sounds.LastPlayed.Emitter).Stream.Value;
            Assert.NotSame(last, stream);
            last = stream;
        }

        Assert.Equal(21, sounds.Played);
    }

    [Fact]
    public void TheApartmentsDoorsSwitchesAndMachinesSound()
    {
        using var h = new AudioHarness(floor: false);
        var apartment = h.Controller.AddApartment();
        h.Controller.AddPlayer(Spawn);
        var sounds = h.AddAudio();
        h.Run(2);

        Assert.True(h.Sound(sounds.Fridge).Playing);
        Assert.Equal(2, sounds.PcFans.Count);
        Assert.All(sounds.PcFans, f => Assert.True(h.Sound(f).Playing));
        Assert.InRange(h.PlaceOf(sounds.Fridge).Z, -6f, -3f); // the kitchen's back wall

        void Turn(string door, bool open)
        {
            h.World.Get<Door>(apartment.Doors[door]).IsOpen = open;
            h.Run(2);
        }

        Turn("Door_Bath", true);
        Assert.Equal(NeonSound.DoorOpen, sounds.LastPlayed.Sound.Sound);
        Assert.True(Vector3.Distance(h.PlaceOf(apartment.Doors["Door_Bath"]), sounds.LastPlayed.Sound.At) < 1.5f);
        h.RunSeconds(1f);
        Turn("Door_Bath", false);
        Assert.Equal(NeonSound.DoorOpen, sounds.LastPlayed.Sound.Sound); // not before it reaches the frame
        h.RunSeconds(1f);
        Assert.Equal(NeonSound.DoorClose, sounds.LastPlayed.Sound.Sound);

        Turn("Door_Balcony", true);
        Assert.Equal(NeonSound.SliderOpen, sounds.LastPlayed.Sound.Sound);
        h.RunSeconds(1.2f);
        Turn("Door_Balcony", false);
        Assert.Equal(NeonSound.SliderClose, sounds.LastPlayed.Sound.Sound);

        h.World.SendEvent(new Used(apartment.Doors["Door_Front"], sounds.Walker));
        h.Run(2);
        Assert.Equal(NeonSound.LockedBuzz, sounds.LastPlayed.Sound.Sound);

        h.World.Get<Appliance>(apartment.Switches["Living"]).IsOn = false;
        h.Run(2);
        Assert.Equal(NeonSound.SwitchClick, sounds.LastPlayed.Sound.Sound);
        h.World.Get<Appliance>(apartment.BlindsPanels["Living"]).IsOn = false;
        h.Run(2);
        Assert.Equal(NeonSound.SliderClose, sounds.LastPlayed.Sound.Sound);
    }

    [Fact]
    public void TheWaterTheTvTheStereoAndTheKeyboardSound()
    {
        using var h = new AudioHarness(floor: false);
        var apartment = h.Controller.AddApartment();
        h.Controller.AddPlayer(Spawn);
        var sounds = h.AddAudio();
        h.Run(2);

        void Switch(Entity appliance, bool on)
        {
            h.World.Get<Appliance>(appliance).IsOn = on;
            h.Run(2);
        }

        Assert.False(LoopOf(h, apartment.Shower).Playing);
        Assert.Equal(AudioBusName.Of(NeonAudio.BathroomBus), LoopOf(h, apartment.Shower).Bus);
        Switch(apartment.Shower, true);
        Assert.True(LoopOf(h, apartment.Shower).Playing);
        Switch(apartment.Shower, false);
        Assert.False(LoopOf(h, apartment.Shower).Playing);
        Assert.Equal(AudioBusName.Of(NeonAudio.BathroomBus), LoopOf(h, apartment.Taps["Bath"]).Bus);
        Assert.Equal(AudioBusName.Of(NeonAudio.FoleyBus), LoopOf(h, apartment.Taps["Kitchen"]).Bus);

        void Press(Entity thing)
        {
            h.World.SendEvent(new Used(thing, sounds.Walker));
            h.Run(2);
        }

        var tv = h.World.Read<TvSound>(apartment.Tv);
        Press(apartment.Tv); // on: the news
        Assert.Equal(NeonSound.TvBlip, sounds.LastPlayed.Sound.Sound);
        Assert.True(h.Sound(tv.News).Playing);
        Press(apartment.Tv); // the ads
        Assert.False(h.Sound(tv.News).Playing);
        Assert.True(h.Sound(tv.Jingle).Playing);
        Press(apartment.Tv);
        Press(apartment.Tv); // off
        Assert.False(h.Sound(tv.Jingle).Playing);

        Press(apartment.Stereo);
        Assert.Equal(0, h.Stereo.Current);
        Press(apartment.Stereo);
        Assert.Equal(1, h.Stereo.Current);
        Press(apartment.Stereo);
        Assert.Equal(-1, h.Stereo.Current);

        Press(apartment.Seat);
        h.Tree.PushInput(new InputEventText { Character = 'x' });
        h.Run(2);
        Assert.Equal(NeonSound.KeyClick, sounds.LastPlayed.Sound.Sound);
    }

    [Fact]
    public void RoomsSetTheFootstepsBusAndTheStereosMuffle()
    {
        using var h = new AudioHarness(floor: false);
        var apartment = h.Controller.AddApartment();
        var listener = h.AddListener(new Vector3(4, 1.6f, 0));
        var sounds = h.AddAudio();

        void Listen(string room, float x, float y, float z)
        {
            h.World.Get<LocalTransform>(listener).Translation = new Vector3(x, y, z);
            h.Run(3); // the view is last frame's
            Assert.Equal(room, sounds.Room);
        }

        Listen("Living", 4, 1.6f, 0);
        Assert.Equal(0f, h.Stereo.Muffle);
        Assert.True(Vector3.Distance(h.Stereo.Position, apartment.Sockets["Stereo"].Origin) < 1e-3f);

        Listen("Bath", -4.3f, 1.6f, -3.5f);
        Assert.Equal(0.9f, h.Stereo.Muffle); // the bathroom door is shut
        Assert.Equal(NeonAudio.BathroomBus, h.Footsteps.Bus);
        h.World.Get<Door>(apartment.Doors["Door_Bath"]).IsOpen = true;
        h.RunSeconds(0.5f);
        Assert.Equal(0.5f, h.Stereo.Muffle);

        Listen("Computer", -4.3f, 1.6f, 2f);
        Assert.Equal(NeonAudio.FoleyBus, h.Footsteps.Bus);
        Listen("Balcony", 0, 1.6f, 6.8f);
        Listen("Loft", -4.3f, 4.6f, 2f);
        Assert.Equal(0.25f, h.Stereo.Muffle);
    }

    [Fact]
    public void FootstepsInTheBathroomRing()
    {
        using var h = new AudioHarness(floor: false);
        h.Controller.AddApartment();
        var player = h.Controller.AddPlayer(new Vector3(-4.3f, 0f, -3.5f));
        var sounds = h.AddAudio();
        h.RunSeconds(0.3f);
        Assert.Equal("Bath", sounds.Room);
        h.Controller.Hold("move_forward", 0.6f);
        h.RunSeconds(1f);
        h.Controller.Release("move_forward");
        Assert.Equal("tile", player.Walker.LastSurface.Value);
        Assert.Contains(h.Footsteps.LastStream!, NeonSoundBank.Shared.Footsteps("tile"));
        Assert.Equal(AudioBusName.Of(NeonAudio.BathroomBus), h.Sound(h.Footsteps.Emitters[1]).Bus);
    }

    [Fact]
    public void FootstepsPlayTheSurfaceSetWithoutRepeats()
    {
        using var h = new AudioHarness();
        var player = h.Controller.AddPlayer();
        h.AddAudio();
        h.Run(30); // the player lands: a step of its own
        var bank = NeonSoundBank.Shared;
        AudioStream? last = null;
        foreach (var surface in NeonSynth.FootstepSurfaces.Append("grate").Append("unknown"))
        {
            for (var i = 0; i < 12; i++)
            {
                h.Step(player.Entity, surface);
                h.Run(1);
                Assert.Contains(h.Footsteps.LastStream!, bank.Footsteps(surface));
                Assert.NotSame(last, h.Footsteps.LastStream);
                last = h.Footsteps.LastStream;
            }
        }

        // The controller's events drive it.
        var before = (h.Footsteps.Played, player.Walker.Footsteps);
        h.Controller.Hold("move_forward");
        h.RunSeconds(3f);
        h.Controller.Release("move_forward");
        h.Run(2);
        Assert.InRange(h.Footsteps.Played - before.Played - (player.Walker.Footsteps - before.Footsteps), -1, 1);
        Assert.True(h.Footsteps.Played - before.Played >= 8);
    }

    [Fact]
    public void TheStereoPlaysNextAndStops()
    {
        using var h = new AudioHarness();
        var listener = h.AddListener(new Vector3(0, 1.6f, 0));
        h.AddAudio();
        var stereo = h.AddStereo(new Vector3(0, 1f, -2f));
        MusicPlayer Song(int i) => h.World.Read<MusicPlayer>(h.Stereo.Songs[i]);
        h.PlayTrack(stereo, 0);
        h.Run(30);
        Assert.Equal(0, h.Stereo.Current);
        Assert.True(Song(0).Playing);
        Assert.Equal(h.Stereo.VolumeDb, Song(0).VolumeDb, 2); // within the unit size
        h.PlayTrack(stereo, 1);
        h.Run(60);
        Assert.Equal(1, h.Stereo.Current);
        Assert.True(Song(1).Playing);
        Assert.False(Song(0).Playing);

        // Further away, quieter: 12 m is four unit sizes, −12 dB.
        h.World.Get<LocalTransform>(listener).Translation = new Vector3(0, 1f, 10f);
        h.Run(3);
        Assert.Equal(h.Stereo.VolumeDb - 12.04f, Song(1).VolumeDb, 1);

        h.PlayTrack(stereo, -1);
        h.Run(2);
        Assert.Equal(-1, h.Stereo.Current);
        Assert.False(Song(1).Playing);
    }

    [Fact]
    public void FramesAllocateNothing()
    {
        using var h = new AudioHarness(floor: false);
        var apartment = h.Controller.AddApartment();
        var player = h.Controller.AddPlayer(Spawn + new Vector3(-1, 0, 2));
        var sounds = h.AddAudio(cityEvents: true, new NeonAudio { CityEventInterval = 0.8f, FlyByInterval = 4f }); // plenty of events in the window
        NeonSoundBank.Shared.Preload();
        h.Run(2);
        h.PlayTrack(apartment.Stereo, 0);
        var doors = apartment.Doors.Values.Where(d => h.World.Has<Door>(d)).ToArray();
        var switches = apartment.Switches.Values.ToArray();
        StringName[] surfaces = [.. NeonSynth.FootstepSurfaces.Select(s => (StringName)s)];

        void Walk(int tick)
        {
            h.Controller.Hold("move_forward");
            if (tick % 90 == 0)
                player.Walker.AddLook(40f, 0f);
            if (tick % 20 == 0)
                h.Step(player.Entity, surfaces[tick / 20 % surfaces.Length]);
            if (tick % 45 == 0)
            {
                ref var door = ref h.World.Get<Door>(doors[tick / 45 % doors.Length]);
                door.IsOpen = !door.IsOpen;
            }

            if (tick % 70 == 0)
            {
                ref var lights = ref h.World.Get<Appliance>(switches[tick / 70 % switches.Length]);
                lights.IsOn = !lights.IsOn;
            }

            if (tick % 33 == 0)
                h.Play(NeonSound.KeyClick, player.Position);
        }

        Action<int> walk = Walk;
        h.Run(1200, walk); // warm up: every voice, set and pooled emitter used once
        var events = sounds.CityEvents;
        var played = h.Footsteps.Played;
        // The smallest of a few windows (a stray runtime allocation in one window is not the game's).
        var smallest = long.MaxValue;
        for (var w = 0; w < 4; w++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            h.Run(300, walk);
            smallest = Math.Min(smallest, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        Assert.True(sounds.CityEvents - events > 3);
        Assert.True(h.Footsteps.Played - played > 25);
        Assert.Equal(0, h.Stereo.Current);
        Assert.Equal(0, smallest);
    }
}
