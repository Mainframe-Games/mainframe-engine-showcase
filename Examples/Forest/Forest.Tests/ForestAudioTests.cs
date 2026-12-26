using System.Numerics;
using MainframeEngine;
using MainframeEngine.Ecs;

namespace Forest.Tests;

/// <summary>The audio nodes: wiring, the stream emitters, the bird schedule, footsteps, settings and 0 B per frame.</summary>
[Collection(AudioCollection.Name)]
public sealed class ForestAudioTests
{
    [Fact]
    public void EveryPartIsSpawnedOnItsBus()
    {
        using var h = new AudioHarness();
        var river = h.Controller.AddRiver();
        var player = h.Controller.AddPlayer(new Vector3(-8, 0, 0));
        ForestAudioSystems.Spawn(h.World, river, default, [new Vector3(0, 0, -20)]);
        h.Run(2);

        var wind = h.All<WindSound>();
        Assert.Equal(2, wind.Count);
        Assert.All(wind, it => Assert.Equal((true, AudioBusName.Of(ForestAudio.AmbienceBus)), (h.World.Read<AudioEmitter>(it).Playing, h.World.Read<AudioEmitter>(it).Bus)));
        var brook = h.All<BrookSound>();
        Assert.Equal(2, brook.Count);
        Assert.All(brook, it => Assert.Equal((true, AudioBusName.Of(ForestAudio.WaterBus)), (h.Sound(it).Playing, h.Sound(it).Bus)));
        Assert.All(brook, it => Assert.Equal(river, h.World.Read<BrookSound>(it).River));
        Assert.Single(h.All<AudioEmitter3D>(), it => ReferenceEquals(h.Sound(it).Stream.Value, ForestSoundBank.Shared.Falls) && h.Sound(it).Playing);
        Assert.Equal(6, h.Birds.Pool.Length);
        foreach (var it in h.Footsteps.Emitters)
        {
            Assert.Equal(player.Entity, h.World.Read<Parent>(it).Value);
            Assert.Equal(AudioBusName.Of(ForestAudio.FoleyBus), h.Sound(it).Bus);
        }
    }

    [Fact]
    public void TheBusLayoutHasTheForestBusesAtCalmLevels()
    {
        var layout = AudioHarness.LoadLayout();
        Assert.Null(layout.Validate());
        var names = layout.Buses.Select(b => b.Name).ToArray();
        Assert.Equal(["Master", "Ambience", "Water", "Foley", "Interior", "Music", "SFX", "UI"], names);
        foreach (var bus in new[] { "Ambience", "Water", "Foley", "Interior" })
        {
            var info = layout.Buses.Single(b => b.Name == bus);
            Assert.Equal("Master", info.Send);
            Assert.InRange(info.VolumeDb, -12f, -4f);
        }

        Assert.IsType<AudioEffectReverb>(Assert.Single(layout.Buses.Single(b => b.Name == "Foley").Effects));

        // The outdoor buses carry the room's low-pass, open until the player goes in; the room's own bus has none.
        foreach (var bus in new[] { "Ambience", "Water" })
            Assert.Equal(AudioEffectLowPass.OpenHz, Assert.IsType<AudioEffectLowPass>(Assert.Single(layout.Buses.Single(b => b.Name == bus).Effects)).CutoffHz);
        Assert.Empty(layout.Buses.Single(b => b.Name == "Interior").Effects);
    }

    /// <summary>A 12 × 6 × 12 m room at the origin, a camera 20 m outside it and the Forest's sounds.</summary>
    private static (ForestAudio Audio, Entity Room, Entity Camera) AddRoom(AudioHarness h, Entity door = default)
    {
        h.SetWind(0.35f);
        var room = h.World.Spawn(new LocalTransform(), default(GlobalTransform), new CabinInterior { HalfExtents = new Vector3(6f, 3f, 6f), Door = door });
        var camera = h.Controller.AddCamera(new Vector3(0f, 1f, 20f));
        ForestAudioSystems.Spawn(h.World, default, default, []);
        h.Run(2);
        return (h.World.Resource<ForestMix>().Indoors, room, camera);
    }

    [Fact]
    public void TheRoomMufflesTheOutdoorBusesEasedAndLeavesTheOthersAlone()
    {
        using var h = new AudioHarness();
        var (audio, roomEntity, camera) = AddRoom(h);
        ref var room = ref h.World.Get<CabinInterior>(roomEntity);
        ref var eye = ref h.World.Get<LocalTransform>(camera).Translation;
        var ambience = h.Server.GetBus(ForestAudio.AmbienceBus)!;
        var water = h.Server.GetBus(ForestAudio.WaterBus)!;
        var foley = h.Server.GetBus(ForestAudio.FoleyBus)!;
        var interior = h.Server.GetBus(ForestAudio.InteriorBus)!;
        var (ambienceDb, waterDb, foleyDb, interiorDb) = (ambience.VolumeDb, water.VolumeDb, foley.VolumeDb, interior.VolumeDb);
        Assert.Equal(AudioEffectLowPass.OpenHz, ambience.LowPassHz);

        // Eased in: never a jump, closing every frame, half way at half time, then at the room's values.
        eye = Vector3.UnitY;
        var cutoff = ambience.LowPassHz;
        var level = ambience.VolumeDb;
        for (var i = 0; i < room.BlendSeconds * 60f + 2; i++)
        {
            h.Frame();
            Assert.True(ambience.LowPassHz <= cutoff && ambience.VolumeDb <= level);
            Assert.True(level - ambience.VolumeDb < 1f, $"a {level - ambience.VolumeDb:0.00} dB step");
            Assert.True(ambience.LowPassHz > cutoff * 0.75f, $"{cutoff:0} Hz to {ambience.LowPassHz:0} Hz in a frame");
            (cutoff, level) = (ambience.LowPassHz, ambience.VolumeDb);
            if (i == (int)(room.BlendSeconds * 30f))
                Assert.InRange(ambience.VolumeDb, ambienceDb + audio.IndoorVolumeDb * 0.7f, ambienceDb + audio.IndoorVolumeDb * 0.3f);
        }

        Assert.Equal(1f, room.Enclosure);
        Assert.Equal(audio.IndoorCutoffHz, ambience.LowPassHz, 1);
        Assert.Equal(ambienceDb + audio.IndoorVolumeDb, ambience.VolumeDb, 3);
        Assert.Equal(audio.IndoorCutoffHz, water.LowPassHz, 1);
        Assert.Equal(waterDb + audio.IndoorVolumeDb, water.VolumeDb, 3);
        Assert.Equal(foleyDb, foley.VolumeDb);
        Assert.Equal(interiorDb, interior.VolumeDb);
        Assert.False(foley.HasLowPass || interior.HasLowPass);

        // Eased out, not stepped; then back exactly where it started.
        eye = new Vector3(0f, 1f, 20f);
        h.RunSeconds(room.BlendSeconds * 0.5f);
        Assert.InRange(ambience.VolumeDb, ambienceDb + audio.IndoorVolumeDb * 0.7f, ambienceDb + audio.IndoorVolumeDb * 0.3f);
        h.RunSeconds(room.BlendSeconds);
        Assert.Equal(ambienceDb, ambience.VolumeDb, 4);
        Assert.Equal(waterDb, water.VolumeDb, 4);
        Assert.Equal(AudioEffectLowPass.OpenHz, ambience.LowPassHz);
        Assert.Equal(AudioEffectLowPass.OpenHz, water.LowPassHz);
    }

    [Fact]
    public void AnOpenDoorLetsALittleMoreThrough()
    {
        using var h = new AudioHarness();
        var hinge = h.World.Spawn(new LocalTransform(), default(GlobalTransform), new CabinDoor());
        ref var door = ref h.World.Get<CabinDoor>(hinge);
        var (audio, roomEntity, camera) = AddRoom(h, hinge);
        ref var room = ref h.World.Get<CabinInterior>(roomEntity);
        ref var eye = ref h.World.Get<LocalTransform>(camera).Translation;
        var ambience = h.Server.GetBus(ForestAudio.AmbienceBus)!;
        var outsideDb = ambience.VolumeDb;
        eye = Vector3.UnitY;
        h.RunSeconds(room.BlendSeconds + 0.1f);
        var shutDb = ambience.VolumeDb;
        var shutHz = ambience.LowPassHz;

        // It follows the swing, so opening never jumps; still far from outdoors.
        door.IsOpen = !door.IsOpen;
        h.RunSeconds(door.SwingSeconds * 0.5f);
        Assert.InRange(ambience.VolumeDb, shutDb + 0.5f, shutDb + audio.IndoorVolumeDb * -room.OpenDoorLeak - 0.5f);
        h.RunSeconds(door.SwingSeconds);
        Assert.Equal(1f - room.OpenDoorLeak, room.Enclosure, 4);
        Assert.Equal(outsideDb + audio.IndoorVolumeDb * (1f - room.OpenDoorLeak), ambience.VolumeDb, 3);
        Assert.InRange(ambience.LowPassHz, shutHz * 1.5f, 3000f);

        // Shut again, the room seals; from outside the door does not matter.
        door.IsOpen = !door.IsOpen;
        h.RunSeconds(door.SwingSeconds + 0.1f);
        Assert.Equal(shutDb, ambience.VolumeDb, 3);
        door.IsOpen = !door.IsOpen;
        eye = new Vector3(0f, 1f, 20f);
        h.RunSeconds(room.BlendSeconds + door.SwingSeconds);
        Assert.Equal(outsideDb, ambience.VolumeDb, 4);
    }

    [Fact]
    public void ThePauseMenusVolumesStackWithTheRoom()
    {
        using var h = new AudioHarness();
        var (audio, roomEntity, camera) = AddRoom(h);
        ref var room = ref h.World.Get<CabinInterior>(roomEntity);
        ref var eye = ref h.World.Get<LocalTransform>(camera).Translation;
        var ambience = h.Server.GetBus(ForestAudio.AmbienceBus)!;
        var water = h.Server.GetBus(ForestAudio.WaterBus)!;
        var interior = h.Server.GetBus(ForestAudio.InteriorBus)!;
        var (ambienceDb, waterDb, interiorDb) = (ambience.VolumeDb, water.VolumeDb, interior.VolumeDb);
        eye = Vector3.UnitY;
        h.RunSeconds(room.BlendSeconds + 0.1f);

        // Changed indoors: the slider moves the bus and the room keeps its drop and its filter.
        h.World.Resource<ForestMix>().Apply(new ForestAudioSettings { AmbienceVolume = 0.5f, WaterVolume = 0f });
        Assert.Equal(ambienceDb - 6.02f + audio.IndoorVolumeDb, ambience.VolumeDb, 2);
        Assert.Equal(interiorDb - 6.02f, interior.VolumeDb, 2); // the hearth is ambience, without the room's drop
        Assert.True(water.Mute);
        Assert.Equal(audio.IndoorCutoffHz, ambience.LowPassHz, 1);
        h.Run(5);
        Assert.Equal(ambienceDb - 6.02f + audio.IndoorVolumeDb, ambience.VolumeDb, 2);

        // Outside again the setting stays and the room's drop has gone.
        eye = new Vector3(0f, 1f, 20f);
        h.RunSeconds(room.BlendSeconds + 0.1f);
        Assert.Equal(ambienceDb - 6.02f, ambience.VolumeDb, 2);
        Assert.True(water.Mute);
        Assert.Equal(AudioEffectLowPass.OpenHz, ambience.LowPassHz);

        h.World.Resource<ForestMix>().Apply(new ForestAudioSettings());
        Assert.Equal(ambienceDb, ambience.VolumeDb, 4);
        Assert.Equal(waterDb, water.VolumeDb, 4);
        Assert.False(water.Mute);
    }

    [Fact]
    public void WalkingThroughTheRealDoorMufflesTheValleyAndTheHearthStaysOnItsBus()
    {
        using var h = new AudioHarness();
        h.SetWind(0.35f);
        var names = CabinTests.SpawnCabin(h.Controller);
        var player = h.Controller.AddPlayer(new Vector3(1.4f, 0f, 5.5f)); // facing north (−Z), at the steps
        ForestAudioSystems.Spawn(h.World, default, names[ForestCabin.Fire], []);
        h.RunSeconds(0.3f);
        var crackle = Assert.Single(h.All<AudioEmitter3D>(), it => ReferenceEquals(h.Sound(it).Stream.Value, ForestSoundBank.Shared.Fire));
        Assert.Equal((true, AudioBusName.Of(ForestAudio.InteriorBus)), (h.Sound(crackle).Playing, h.Sound(crackle).Bus));
        var interior = Assert.Single(h.All<CabinInterior>());
        ref var room = ref h.World.Get<CabinInterior>(interior);
        ref var door = ref h.World.Get<CabinDoor>(names[ForestCabin.Door]);
        Assert.Equal(names[ForestCabin.Door], room.Door);
        Assert.Equal(0f, room.Enclosure);

        door.IsOpen = true;
        h.Controller.Hold("move_forward");
        h.RunSeconds(4f);
        h.Controller.Release("move_forward");
        h.RunSeconds(room.BlendSeconds);
        var audio = h.World.Resource<ForestMix>().Indoors;
        Assert.True(room.CameraInside, $"the camera stopped at {player.Eyes}");
        Assert.InRange(h.Server.GetBus(ForestAudio.AmbienceBus)!.LowPassHz, audio.IndoorCutoffHz, 3000f);

        door.IsOpen = false;
        h.RunSeconds(door.SwingSeconds + 0.1f);
        Assert.Equal(1f, room.Enclosure);
        Assert.Equal(audio.IndoorCutoffHz, h.Server.GetBus(ForestAudio.WaterBus)!.LowPassHz, 1);
    }

    [Fact]
    public void SettingsScaleTheBusesOverTheLayout()
    {
        using var h = new AudioHarness();
        var ambience = h.Server.GetBus("Ambience")!;
        var layoutDb = ambience.VolumeDb;
        h.World.Resource<ForestMix>().Apply(new ForestAudioSettings { AmbienceVolume = 0.5f, FoleyVolume = 0f });
        Assert.Equal(layoutDb - 6.02f, ambience.VolumeDb, 2);
        Assert.True(h.Server.GetBus("Foley")!.Mute);
        h.World.Resource<ForestMix>().Apply(new ForestAudioSettings());
        Assert.Equal(layoutDb, ambience.VolumeDb, 4);
        Assert.False(h.Server.GetBus("Foley")!.Mute);

        // Saved with the player's other settings.
        var path = Path.Combine(Path.GetTempPath(), $"forest-settings-{Guid.NewGuid():N}.json");
        try
        {
            new ForestSettings { Audio = { WaterVolume = 0.25f } }.Save(path);
            Assert.Equal(0.25f, ForestSettings.LoadOrDefault(path).Audio.WaterVolume);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void TheWindFollowsTheEnvironment()
    {
        using var h = new AudioHarness();
        var environment = h.SetWind(0f);
        var (roar, rustle) = WindSoundSystems.Spawn(h.World);
        h.Run(1);
        ref var roarWind = ref h.World.Get<WindSound>(roar);
        ref var roarSound = ref h.World.Get<AudioEmitter>(roar);
        ref var rustleSound = ref h.World.Get<AudioEmitter>(rustle);
        var (calmRoar, calmRustle) = (roarSound.VolumeDb, rustleSound.VolumeDb);

        environment.WindStrength = 1f;
        h.RunSeconds(20f);
        Assert.InRange(roarWind.Wind, 0.98f, 1f);
        Assert.Equal(calmRoar + roarWind.CalmDropDb, roarSound.VolumeDb, 1);
        Assert.Equal(calmRustle + h.World.Read<WindSound>(rustle).CalmDropDb, rustleSound.VolumeDb, 1);
        Assert.True(roarSound.PitchScale > 1f);

        // Eased, not stepped: one second after a drop it is still on its way.
        environment.WindStrength = 0f;
        h.RunSeconds(1f);
        Assert.InRange(roarWind.Wind, 0.4f, 0.8f);
    }

    /// <summary>A river's two brook sounds, by themselves: <see cref="BrookSound.Follow"/> is called by the test.</summary>
    private sealed class Brooks
    {
        private readonly AudioHarness _h;
        private readonly RiverWater _water;

        public Brooks(AudioHarness h, float drop = 1f, float length = 50f)
        {
            _h = h;
            var river = h.Controller.AddRiver(drop, length);
            (Near, Far) = BrookSoundSystems.Spawn(h.World, river, []);
            h.Run(1); // no camera: the system leaves them where they are
            _water = h.World.Resource<Rivers>().Of(river)!;
        }

        public Entity Near { get; }

        public Entity Far { get; }

        public RiverWater Water => _water;

        public Vector3 At(Entity brook) => _h.World.Read<LocalTransform>(brook).Translation;

        public void Follow(Vector3 listener, float delta)
        {
            foreach (var it in (Entity[])[Near, Far])
                _h.World.Get<BrookSound>(it).Follow(ref _h.World.Get<LocalTransform>(it), ref _h.Sound(it), _water, listener, delta);
        }
    }

    [Fact]
    public void TheBrookFollowsTheNearestPointOfTheRiver()
    {
        using var h = new AudioHarness();
        var brooks = new Brooks(h);

        // Standing 10 m east of the river at z = 5: the near sound is on the east bank (3 m out), at z ≈ 5.
        brooks.Follow(new Vector3(10, 1.6f, 5), 0f);
        var near = brooks.At(brooks.Near);
        Assert.Equal(3f, near.X, 2);
        Assert.Equal(5f, near.Z, 1);
        Assert.InRange(near.Y, -1f, 0f); // on the surface
        Assert.Equal(20f, h.World.Read<BrookSound>(brooks.Near).Offset, 1);
        // The far one is 12 m further along, towards the longer end.
        var farCentre = brooks.Water.Curve!.SampleBaked(32f) with { Y = brooks.Water.SurfaceHeightAtOffset(32f) };
        Assert.InRange(Vector3.Distance(farCentre, brooks.At(brooks.Far)), 2.95f, 3.05f);

        // Standing on the centreline: the sound is under the listener.
        for (var i = 0; i < 120; i++)
            brooks.Follow(new Vector3(0, 1.6f, -10), 1f / 60f);
        Assert.Equal(0f, brooks.At(brooks.Near).X, 3);
        Assert.Equal(-10f, brooks.At(brooks.Near).Z, 1);
    }

    [Fact]
    public void TheBrookGlidesAtMostThirtyMetresPerSecond()
    {
        using var h = new AudioHarness();
        var brooks = new Brooks(h, length: 200f);
        brooks.Follow(new Vector3(5, 0, 90), 0f);
        var start = brooks.At(brooks.Near);

        // The listener jumps 150 m downstream: the sound follows at 30 m/s, not at once.
        const float dt = 1f / 60f;
        brooks.Follow(new Vector3(5, 0, -60), dt);
        Assert.Equal(BrookSound.MaxSpeed * dt, Vector3.Distance(start, brooks.At(brooks.Near)), 3);
        for (var i = 0; i < 400; i++)
            brooks.Follow(new Vector3(5, 0, -60), dt);
        Assert.Equal(-60f, brooks.At(brooks.Near).Z, 1);
    }

    [Fact]
    public void FasterWaterIsLouder()
    {
        static float LevelFor(float drop)
        {
            using var h = new AudioHarness();
            var brooks = new Brooks(h, drop);
            brooks.Follow(new Vector3(5, 0, 0), 0f);
            var level = h.Sound(brooks.Near).VolumeDb;
            Assert.InRange(level, -6f, 6f); // about the level at 1 m/s
            return level;
        }

        Assert.True(LevelFor(6f) > LevelFor(0.2f) + 3f);
    }

    [Fact]
    public void BirdsSingFromTheCanopyOnAPoissonSchedule()
    {
        using var h = new AudioHarness();
        var listener = new Vector3(3, 1.6f, -2);
        h.Controller.AddCamera(listener);
        var birds = h.Birds;
        birds.Spawn(h.World);
        BirdSpecies? previous = null;
        var counts = new int[ForestSoundBank.AllSpecies.Length];
        var seen = 0;
        h.RunSeconds(240f, _ =>
        {
            if (birds.Triggered == seen)
                return;
            seen = birds.Triggered;
            var species = birds.LastSpecies!.Value;
            Assert.NotEqual(previous, species); // never the same species twice in a row
            previous = species;
            counts[(int)species]++;
            var offset = birds.LastPosition - listener;
            Assert.InRange(new Vector2(offset.X, offset.Z).Length(), birds.MinDistance - 0.01f, birds.MaxDistance + 0.01f);
            Assert.InRange(offset.Y, birds.MinHeight, birds.MaxHeight);
        });

        // ≈ 240 s / 4 s, give or take the Poisson spread; songs are short, so the pool of six is rarely full.
        Assert.InRange(birds.Triggered + birds.Skipped, 40, 85);
        Assert.True(birds.Skipped <= 2, $"{birds.Skipped} skipped");
        Assert.All(counts, c => Assert.True(c > 0, string.Join(", ", counts)));
        Assert.True(counts[(int)BirdSpecies.Jay] < counts[(int)BirdSpecies.Wren]); // rare outside the pines
    }

    [Fact]
    public void BirdScheduleIsDeterministic()
    {
        static string Run()
        {
            using var h = new AudioHarness();
            h.Controller.AddCamera(Vector3.Zero);
            var birds = h.Birds;
            birds.Seed = 99;
            birds.Spawn(h.World);
            var log = new System.Text.StringBuilder();
            for (var i = 0; i < 60 * 60; i++)
            {
                var before = birds.Triggered + birds.Skipped;
                h.Frame();
                if (birds.Triggered + birds.Skipped != before)
                    log.Append(i).Append(':').Append(birds.LastSpecies).Append(' ');
            }

            return log.ToString();
        }

        var a = Run();
        Assert.Equal(a, Run());
        Assert.True(a.Length > 40);
    }

    [Fact]
    public void DensePinesQuietenSongbirdsAndBringTheJay()
    {
        using var h = new AudioHarness();
        var birds = h.Birds;
        (birds.PineDensity, birds.VolumeSpreadDb) = (static _ => 1f, 0f);
        birds.Spawn(h.World);
        var jays = 0;
        for (var i = 0; i < 200; i++)
        {
            foreach (var p in birds.Pool)
                h.Sound(p).Playing = false;
            birds.Trigger(Vector3.Zero, h.World.LookupMut<AudioEmitter3D>(), h.World.LookupMut<LocalTransform>());
            var player = birds.Pool.ToArray().First(p => h.Sound(p).Playing);
            if (birds.LastSpecies == BirdSpecies.Jay)
            {
                jays++;
                Assert.Equal(birds.VolumeDb, h.Sound(player).VolumeDb, 3);
            }
            else
            {
                Assert.Equal(birds.VolumeDb - birds.PineQuietDb, h.Sound(player).VolumeDb, 3);
            }
        }

        // Weight 2 of 6 or 7 (it never follows itself): over a fifth of the birds.
        Assert.InRange(jays, 35, 80);
    }

    [Fact]
    public void FootstepsPlayTheSurfaceSetWithoutRepeats()
    {
        using var h = new AudioHarness();
        var player = h.Controller.AddPlayer();
        h.Footsteps.Spawn(h.World, player.Entity);
        h.Run(30); // it lands
        var steps = h.Footsteps;
        var bank = ForestSoundBank.Shared;
        AudioStream? last = null;
        foreach (var surface in ForestSoundBank.FootstepSurfaces.Append("leaf_litter").Append("unknown"))
        {
            for (var i = 0; i < 12; i++)
            {
                steps.Play(ref h.Sound(steps.Next()), surface);
                Assert.Contains(steps.LastStream!, bank.Footsteps(surface));
                Assert.NotSame(last, steps.LastStream);
                last = steps.LastStream;
                h.Frame();
            }
        }

        // The player's steps are heard: walk a few strides.
        var before = (steps.Played, player.Walker.Footsteps);
        h.Controller.Hold("move_forward");
        h.RunSeconds(3f);
        h.Controller.Release("move_forward");
        h.RunSeconds(0.5f);
        Assert.Equal(player.Walker.Footsteps - before.Footsteps, steps.Played - before.Played);
        Assert.True(steps.Played - before.Played >= 8);
    }

    [Fact]
    public void FramesAllocateNothing()
    {
        using var h = new AudioHarness();
        var river = h.Controller.AddRiver(length: 120f, top: -5f);
        h.SetWind(0.6f);
        var player = h.Controller.AddPlayer(new Vector3(-6, 0, 40));
        h.Birds.MeanInterval = 0.5f; // plenty of triggers in the window
        ForestAudioSystems.Spawn(h.World, river, default, [new Vector3(0, -0.5f, 0)]);
        var hinge = h.World.Spawn(new LocalTransform(), default(GlobalTransform), new CabinDoor());
        var room = h.World.Spawn(new LocalTransform(), default(GlobalTransform), new CabinInterior { BlendSeconds = 0.5f, Door = hinge });
        var ambience = h.Server.GetBus(ForestAudio.AmbienceBus)!;
        var (closest, widest) = (float.MaxValue, 0f);
        ForestSoundBank.Shared.Preload();

        void Walk(int tick)
        {
            h.Controller.Hold("move_forward");
            if (tick % 90 == 0)
                player.Walker.AddLook(25f, 0f);
            if (tick % 20 == 0)
                h.Footsteps.Play(ref h.Sound(h.Footsteps.Next()), ForestSoundBank.FootstepSurfaces[tick / 20 % ForestSoundBank.FootstepSurfaces.Length]);
            h.World.Get<CabinInterior>(room).HalfExtents = tick % 120 < 60 ? new Vector3(1000f) : Vector3.Zero; // through the door and out, again and again
            if (tick % 180 == 0)
                h.World.Get<CabinDoor>(hinge).IsOpen ^= true;
            (closest, widest) = (MathF.Min(closest, ambience.LowPassHz), MathF.Max(widest, ambience.LowPassHz));
        }

        Action<int> walk = Walk;
        h.Run(2);
        for (var i = 0; i < h.Birds.PoolSize; i++) // all at once: the engine makes a voice's record the first time that so many play
            h.Birds.Trigger(Vector3.Zero, h.World.LookupMut<AudioEmitter3D>(), h.World.LookupMut<LocalTransform>());
        h.Run(480, walk); // warm up: every voice, set and pooled emitter used once
        var triggered = h.Birds.Triggered;
        var played = h.Footsteps.Played;
        (closest, widest) = (float.MaxValue, 0f);
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        h.Run(600, walk);
        allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;

        Assert.True(h.Birds.Triggered - triggered > 5);
        Assert.True(h.Footsteps.Played - played > 30);
        Assert.True(closest < 1500f && widest >= AudioEffectLowPass.OpenHz, $"the room swept {closest:0}–{widest:0} Hz");
        Assert.Equal(0, allocated);
    }
}

[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class AudioCollection
{
    public const string Name = "Audio";
}
