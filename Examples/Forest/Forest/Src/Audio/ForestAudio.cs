using System.Numerics;
using MainframeEngine;
using MainframeEngine.Ecs;

namespace Forest;

/// <summary>
/// The Forest's soundscape, of CC0 recordings (<see cref="ForestSoundBank"/>): wind and leaves (<see cref="WindSound"/>), the brook and its fall (<see cref="BrookSound"/>), the pond and the lake (<see cref="ShoreSound"/>), birds
/// (<see cref="BirdSongs"/>), the player's steps (<see cref="FootstepSounds"/>) and the cabin's hearth. The scene file holds this and its knobs only:
/// <see cref="ForestAudioSystems"/> spawns the sounds once the <see cref="Valley"/> is there. Their buses are those of <c>Assets/Settings/AudioBusLayout.mfres</c>, and
/// <see cref="ForestMix"/> sets the player's volumes on top of its levels.
/// </summary>
[Component]
public struct ForestAudio()
{
    /// <summary>Wind, leaves and birds.</summary>
    public const string AmbienceBus = "Ambience";

    /// <summary>The brook, the falls, the pond and the lake.</summary>
    public const string WaterBus = "Water";

    /// <summary>Footsteps (a light reverb).</summary>
    public const string FoleyBus = "Foley";

    /// <summary>The cabin's room (the hearth): not muffled indoors; follows the ambience volume.</summary>
    public const string InteriorBus = "Interior";

    /// <summary>The outdoor buses' low-pass cutoff with the room shut (Hz).</summary>
    public float IndoorCutoffHz = 450f;

    /// <summary>The outdoor buses' drop with the room shut (dB).</summary>
    public float IndoorVolumeDb = -9f;
}

/// <summary>
/// The levels of the Forest's buses: the bus layout's, the player's volumes (<see cref="ForestAudioSettings"/>) and the cabin's walls. While the camera is in the room
/// (<see cref="CabinInterior.Enclosure"/>) the outdoor buses are low-passed and quieter; the foley and the room's own bus stay clear. A world resource.
/// </summary>
/// <param name="servers">Where the audio server is.</param>
public sealed class ForestMix(ServerRegistry servers)
{
    /// <summary>The buses <see cref="ForestAudioSettings"/> controls, with Master.</summary>
    public static readonly string[] Buses =
        [AudioBusLayout.MasterBus, ForestAudio.AmbienceBus, ForestAudio.WaterBus, ForestAudio.FoleyBus, ForestAudio.InteriorBus];

    private float[]? _layoutDb;
    private float _enclosure;

    /// <summary>How the room muffles the outdoors.</summary>
    public ForestAudio Indoors { get; set; } = new();

    /// <summary>The volumes last applied.</summary>
    public ForestAudioSettings Settings { get; private set; } = new();

    /// <summary>
    /// Sets the bus volumes: each bus's level from the bus layout plus the setting's gain (a linear 0–1 slider, as dB; 0 mutes), and on the outdoor buses the room's
    /// muffling, so a change of settings indoors keeps it. Does nothing without an audio server.
    /// </summary>
    public void Apply(ForestAudioSettings settings)
    {
        Settings = settings;
        if (servers.Get<AudioServer>() is not { } server)
            return;
        if (_layoutDb is null)
        {
            _layoutDb = new float[Buses.Length];
            for (var i = 0; i < Buses.Length; i++)
                _layoutDb[i] = server.GetBus(Buses[i])?.VolumeDb ?? 0f;
        }

        for (var i = 0; i < Buses.Length; i++)
        {
            if (server.GetBus(Buses[i]) is not { } bus)
                continue;
            var gain = settings.Volume(Buses[i]);
            bus.Mute = gain <= 0f;
            var outdoor = Buses[i] is ForestAudio.AmbienceBus or ForestAudio.WaterBus;
            bus.VolumeDb = _layoutDb[i] + (gain > 0f ? 20f * MathF.Log10(gain) : 0f) + (outdoor ? Indoors.IndoorVolumeDb * _enclosure : 0f);
            if (outdoor)
                bus.LowPassHz = AudioEffectLowPass.OpenHz * MathF.Pow(Indoors.IndoorCutoffHz / AudioEffectLowPass.OpenHz, _enclosure);
        }
    }

    /// <summary>Muffles the outdoors by <paramref name="enclosure"/>, 0 (outside) to 1 (in the room, the door shut).</summary>
    public void Enclose(float enclosure)
    {
        if (enclosure == _enclosure)
            return;
        _enclosure = enclosure;
        Apply(Settings);
    }
}

/// <summary>Spawns the sounds of <see cref="ForestAudio"/> and muffles them in the cabin.</summary>
public static partial class ForestAudioSystems
{
    /// <summary>Marks a <see cref="ForestAudio"/> whose sounds are there.</summary>
    private struct Started : ITag;

    [System]
    [After(typeof(ForestValleySystems), "Connect")]
    private static void Start(World world)
    {
        var valley = world.Resource<Valley>();
        if (!valley.IsThere)
            return;
        Entity audio = default;
        foreach (var chunk in world.Query<ForestAudio>())
            if (!chunk.Has<Started>())
                audio = chunk.Entities[0];
        if (audio.IsNull)
            return;
        world.Resource<ForestMix>().Indoors = world.Read<ForestAudio>(audio);
        world.Add(audio, default(Started));
        world.Resource<BirdSongs>().PineDensity = valley.PinesAt;
        if (valley.Ground is LandGround land)
        {
            Spawn(world, default, valley.Find(ForestCabin.Fire), []);
            LandWaterSoundSystems.Spawn(world, land);
            return;
        }

        Spawn(world, valley.Find("Stream"), valley.Find(ForestCabin.Fire), [ValleyGround.FallPosition]);
        ShoreSoundSystems.Spawn(world);
    }

    /// <summary>Spawns everything that sounds.</summary>
    /// <param name="world">The world.</param>
    /// <param name="river">The entity with the <see cref="River"/> to follow, or none.</param>
    /// <param name="hearth">The fire that crackles, or none.</param>
    /// <param name="falls">Where water falls.</param>
    public static void Spawn(World world, Entity river, Entity hearth, ReadOnlySpan<Vector3> falls)
    {
        WindSoundSystems.Spawn(world);
        BrookSoundSystems.Spawn(world, river, falls);
        world.Resource<BirdSongs>().Spawn(world);
        Entity player = default;
        foreach (var chunk in world.Query<FirstPersonController>())
            player = chunk.Entities[0];
        if (!player.IsNull)
            world.Resource<FootstepSounds>().Spawn(world, player);

        if (!world.IsAlive(hearth))
            return;
        // Close and quiet, muffled with distance: the walls do not occlude it from outside.
        world.Spawn(new LocalTransform(new Vector3(0f, 0.3f, 0f)), default(GlobalTransform), new Parent(hearth), new AudioEmitter3D(ResourceHandle.Of(ForestSoundBank.Shared.Fire))
        {
            Bus = AudioBusName.Of(ForestAudio.InteriorBus),
            Loop = true,
            UnitSize = 1.5f,
            MaxDistance = 25f,
            LowPassAtMaxDistance = 1500f,
        });
    }

    [System]
    [After(typeof(CabinInteriorSystems), "Dim")]
    private static void Muffle(in CabinInterior room, ResMut<ForestMix> mix) => mix.Value.Enclose(room.Enclosure);
}
