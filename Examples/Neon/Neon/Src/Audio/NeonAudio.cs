using System.Numerics;
using MainframeEngine;
using MainframeEngine.Ecs;

namespace Neon;

/// <summary>
/// Neon's soundscape, all synthesised (<see cref="NeonSoundBank"/>, <see cref="NeonMusic"/>). The scene file holds this and its knobs only: <see cref="NeonAudioSystems"/> spawns the
/// sounds once the <see cref="Apartment"/> is there, and the <see cref="Soundscape"/> knows how it sounds where the listener is:
/// <list type="bullet">
/// <item>the beds: the rain and the city, each an outdoor and an indoor (muffled) loop, crossfaded (equal power) by
/// <see cref="Soundscape.Openness"/>: 0 inside the apartment's box (x −7..7, y 0..6, z −5.5..5.5 in apartment space), 1 on the
/// balcony (z 5.5..8) and beyond, eased over <see cref="Response"/> seconds; inside, the open balcony door lets in up to
/// <see cref="SliderLeak"/> near it;</item>
/// <item>the city's events: distant horns, sirens and PA chimes (<see cref="CityEventInterval"/>), and flying cars
/// passing the balcony with Doppler (<see cref="FlyByInterval"/>); these, the train, the airships and the hover cars are <see cref="OutdoorSound"/>s, low-passed while the listener is
/// inside;</item>
/// <item>the player's steps (<see cref="FootstepSounds"/>; on the Bathroom bus in the bathroom), the fridge's hum and the computer room's fans, and the stereo
/// (<see cref="NeonStereo"/>, muffled by room and doors);</item>
/// <item>the things in use: the doors, the front door's buzz, the switches, the water, the TV, the blinds and the keyboard.</item>
/// </list>
/// Short sounds are <see cref="PlaySound"/> events. Nothing allocates per frame.
/// </summary>
[Component]
public struct NeonAudio()
{
    /// <summary>The city's drone and events, the train and airships.</summary>
    public const string AmbienceBus = "Ambience";

    /// <summary>The rain beds.</summary>
    public const string RainBus = "Rain";

    /// <summary>Footsteps, doors, switches, the machines (a light room reverb).</summary>
    public const string FoleyBus = "Foley";

    /// <summary>The bathroom's sounds (a tiled room's reverb): the shower, the bath tap, steps in there.</summary>
    public const string BathroomBus = "Bathroom";

    /// <summary>The stereo.</summary>
    public const string MusicBus = "Music";

    /// <summary>The TV.</summary>
    public const string TvBus = "Tv";

    /// <summary>Neon's buses (<c>Assets/Settings/AudioBusLayout.mfres</c>), Master first.</summary>
    public static readonly string[] Buses = [AudioBusLayout.MasterBus, AmbienceBus, RainBus, FoleyBus, BathroomBus, MusicBus, TvBus];

    /// <summary>The rain's level (dB, on top of the Rain bus; the indoor loop is quieter by its own level).</summary>
    public float RainVolumeDb;

    /// <summary>The city drone's level (dB, on top of the Ambience bus).</summary>
    public float CityVolumeDb;

    /// <summary>Seconds the indoor/outdoor mix takes to follow the listener (one-pole time constant).</summary>
    public float Response = 0.35f;

    /// <summary>How open it sounds inside next to the fully open balcony door (0–1).</summary>
    public float SliderLeak = 0.35f;

    /// <summary>Mean seconds between distant horns, sirens and PA chimes (0: none).</summary>
    public float CityEventInterval = 9f;

    /// <summary>Mean seconds between flying cars passing the balcony (0: none).</summary>
    public float FlyByInterval = 30f;

    /// <summary>Render the stereo's stems at the start (else at its first play).</summary>
    public bool PreloadMusic = true;

    /// <summary>The seed of the city's schedule.</summary>
    public int Seed = 0x4E656F;
}

/// <summary>Spawns the sounds of <see cref="NeonAudio"/> and mixes them for where the listener is.</summary>
public static partial class NeonAudioSystems
{
    /// <summary>Marks a <see cref="NeonAudio"/> whose sounds are there.</summary>
    private struct Started : ITag;

    [System]
    [After(typeof(ApartmentSystems), "Raise")]
    private static void Start(World world)
    {
        if (world.Resource<NeonGame>().Tree.Servers.Get<AudioServer>() is null)
            return;
        Entity audio = default;
        foreach (var chunk in world.Query<NeonAudio>())
            if (!chunk.Has<Started>())
                audio = chunk.Entities[0];
        if (audio.IsNull || HasApartment(world) && world.Resource<Apartment>() is null)
            return;
        world.Add(audio, default(Started));
        world.SetResource(new Soundscape(world, world.Read<NeonAudio>(audio), world.Resource<Apartment>()));
    }

    private static bool HasApartment(World world)
    {
        foreach (var chunk in world.Query<NeonApartment>())
            if (chunk.Count > 0)
                return true;
        return false;
    }

    [System]
    [After(typeof(NeonAudioSystems), nameof(Start))]
    private static void Listen(ResMut<Soundscape> sounds, Res<Apartment> apartment, Res<SceneView> view, Lookup<Door> doors, Res<ScheduleTime> time)
    {
        if (sounds.Value is not { } sound)
            return;
        sound.Listen(view.Value.HasCamera ? view.Value.Position : Vector3.Zero, BalconyDoor(apartment.Value, doors), time.Value.Delta);
    }

    private static float BalconyDoor(Apartment? apartment, Lookup<Door> doors) => apartment is null ? 0f : Openness(apartment, doors, "Door_Balcony");

    private static float Openness(Apartment apartment, Lookup<Door> doors, string name) =>
        apartment.Doors.TryGetValue(name, out var entity) && doors.TryGet(entity, out var door) ? Ease.Smooth(door.Openness) : 0f;

    [System]
    [After(typeof(NeonAudioSystems), nameof(Listen))]
    private static void Crossfade(in WeatherBed bed, ref AudioEmitter sound, Res<Soundscape> sounds)
    {
        if (sounds.Value is { } mix)
            sound.VolumeDb = (bed.Rain ? mix.Knobs.RainVolumeDb : mix.Knobs.CityVolumeDb) + mix.BedDb(bed.Outdoor);
    }

    [System]
    [Without(typeof(Parent))]
    [After(typeof(NeonAudioSystems), nameof(Listen))]
    private static void Muffle(ref OutdoorSound outdoor, ref AudioEmitter3D sound, in LocalTransform place, Res<Soundscape> sounds)
    {
        if (!outdoor.Off && sounds.Value is { } mix)
            Soundscape.Muffle(ref sound, Vector3.Distance(place.Translation, mix.Listener), mix.OutdoorCutoff);
    }

    /// <summary>The sounds of the vehicles: they may move again before the server hears them, so allow for a frame's travel.</summary>
    [System]
    [With(typeof(Parent))]
    [After(typeof(NeonAudioSystems), nameof(Listen))]
    private static void MuffleMoving(ref OutdoorSound outdoor, ref AudioEmitter3D sound, in GlobalTransform place, Res<Soundscape> sounds)
    {
        var movement = outdoor.Placed ? Vector3.Distance(place.Translation, outdoor.Last) : 0f;
        (outdoor.Last, outdoor.Placed) = (place.Translation, true);
        if (sounds.Value is { } mix)
            Soundscape.Muffle(ref sound, Vector3.Distance(place.Translation, mix.Listener), mix.OutdoorCutoff, movement);
    }

    /// <summary>The city's horns, sirens and chimes, and the flying car that passes the balcony.</summary>
    [System]
    [After(typeof(NeonAudioSystems), nameof(Listen))]
    [Before(typeof(NeonAudioSystems), nameof(Muffle))]
    private static void City(ResMut<Soundscape> sounds, LookupMut<AudioEmitter3D> emitters, LookupMut<LocalTransform> places, Res<ScheduleTime> time) =>
        sounds.Value?.AdvanceCity(emitters, places, time.Value.Delta);

    [System]
    [After(typeof(NeonAudioSystems), nameof(Listen))]
    [Before(typeof(NeonAudioSystems), nameof(Muffle))]
    private static void Pass(ref FlyBy car, in GlobalTransform place, ref AudioEmitter3D whoosh, Res<Soundscape> sounds)
    {
        if (sounds.Value is { } mix && place.Translation != Vector3.Zero && car.Pass(Vector3.Distance(mix.Listener, place.Translation)))
            whoosh.Play();
    }

    // ── The things in use ─────────────────────────────────────────────────────────────────────────

    [System]
    private static void Doors(EventReader<DoorMoved> moves, EventReader<Used> used, Lookup<Door> doors, Lookup<FrontDoor> fronts, Lookup<GlobalTransform> places, EventWriter<PlaySound> play)
    {
        foreach (ref readonly var move in moves)
        {
            if (!doors.TryGet(move.Door, out var door) || !places.TryGet(move.Door, out var place))
                continue;
            var at = place.Translation + new Vector3(0f, 1.1f, 0f);
            if (door.Slides)
            {
                if (!move.Settled)
                    play.Send(new PlaySound(move.Open ? NeonSound.SliderOpen : NeonSound.SliderClose, at));
            }
            else if (move.Open && !move.Settled)
            {
                play.Send(new PlaySound(NeonSound.DoorOpen, at));
            }
            else if (!move.Open && move.Settled)
            {
                play.Send(new PlaySound(NeonSound.DoorClose, at));
            }
        }

        foreach (ref readonly var use in used)
            if (fronts.Has(use.Target) && places.TryGet(use.Target, out var place))
                play.Send(new PlaySound(NeonSound.LockedBuzz, place.Translation + new Vector3(0f, 1.3f, 0f)));
    }

    [System]
    [After(typeof(ApplianceSystems), "Use")]
    private static void Switches(ref SwitchSound sound, in Appliance appliance, in GlobalTransform place, EventWriter<PlaySound> play)
    {
        if (sound.WasOn == appliance.IsOn)
            return;
        sound.WasOn = appliance.IsOn;
        play.Send(new PlaySound(appliance.IsOn ? sound.On : sound.Off, place.Translation, sound.VolumeDb));
    }

    [System]
    [After(typeof(MediaSystems), "Use")]
    private static void Television(ref TvSound sound, in Tv tv, in Appliance power, in GlobalTransform place, LookupMut<AudioEmitter3D> emitters, EventWriter<PlaySound> play)
    {
        var channel = power.IsOn ? tv.Channel : -1;
        if (channel == sound.Channel)
            return;
        sound.Channel = channel;
        play.Send(new PlaySound(NeonSound.TvBlip, place.Translation));
        ref var news = ref emitters[sound.News];
        ref var jingle = ref emitters[sound.Jingle];
        news.Playing = jingle.Playing = false;
        if (channel == 0)
            news.Play();
        else if (channel > 0)
            jingle.Play();
        jingle.PitchScale = channel == 2 ? 0.84f : 1f; // the music video: the jingle, slowed into a groove
    }

    [System]
    [After(typeof(ComputerSystems), "Run")]
    private static void Keys(Res<Computer> computer, Res<Apartment> apartment, ResMut<Soundscape> sounds, EventWriter<PlaySound> play)
    {
        if (computer.Value is not { } rig || sounds.Value is not { } mix || rig.KeysTyped == mix.KeysHeard)
            return;
        mix.KeysHeard = rig.KeysTyped;
        play.Send(new PlaySound(NeonSound.KeyClick, apartment.Value.Keyboard, -4f));
    }

    [System]
    [After(typeof(NeonAudioSystems), nameof(Doors))]
    [After(typeof(NeonAudioSystems), nameof(Switches))]
    [After(typeof(NeonAudioSystems), nameof(Television))]
    [After(typeof(NeonAudioSystems), nameof(Keys))]
    [Before(typeof(NeonAudioSystems), nameof(Muffle))]
    private static void Play(EventReader<PlaySound> plays, ResMut<Soundscape> sounds, LookupMut<AudioEmitter3D> emitters, LookupMut<LocalTransform> places, LookupMut<OutdoorSound> outdoor)
    {
        if (sounds.Value is not { } mix)
            return;
        foreach (ref readonly var play in plays)
            mix.Play(play, emitters, places, outdoor);
    }

    [System]
    [After(typeof(NeonAudioSystems), nameof(Listen))]
    private static void Rooms(Res<Soundscape> sounds, Res<Apartment> apartment, ResMut<FootstepSounds> steps, ResMut<NeonStereo> stereo, Lookup<Door> doors)
    {
        if (sounds.Value is not { } mix)
            return;
        steps.Value.Bus = mix.Room == "Bath" ? NeonAudio.BathroomBus : NeonAudio.FoleyBus;
        if (apartment.Value is not { } rooms)
            return; // without an apartment the stereo's muffle is the caller's
        // A lot behind a closed door, half with it open, a little up on the loft, all of it outside.
        stereo.Value.Muffle = mix.Room switch
        {
            "Living" or "Kitchen" or "Entry" => 0f,
            "Loft" => 0.25f,
            "Bath" => IsOpen("Door_Bath") ? 0.5f : 0.9f,
            "Computer" => IsOpen("Door_Computer") ? 0.5f : 0.9f,
            "Bed2" => IsOpen("Door_Bed2") ? 0.55f : 0.92f,
            "Balcony" => IsOpen("Door_Balcony") ? 0.4f : 0.85f,
            _ => 1f,
        };

        bool IsOpen(string door) => Openness(rooms, doors, door) > 0.2f;
    }
}
