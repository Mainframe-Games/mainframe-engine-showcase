using MainframeEngine;
using MainframeEngine.Ecs;

namespace Forest;

/// <summary>
/// One layer of the ambient bed: a stereo loop from nowhere (<see cref="AudioEmitter"/>) that follows the wind of the <see cref="SceneEnvironment"/>, the same that sways
/// the trees. The gusts are baked into the loops (24 s and 17 s, so the pair repeats only every 408 s); the wind's strength sets their level and pitch, eased over a
/// couple of seconds.
/// </summary>
public struct WindSound()
{
    /// <summary>The level at full wind strength (dB, on top of the Ambience bus).</summary>
    public float VolumeDb;

    /// <summary>How much quieter it is in calm air (wind strength 0): the bed never goes silent.</summary>
    public float CalmDropDb;

    /// <summary>The pitch in calm air and at full strength: stronger wind whistles higher.</summary>
    public float CalmPitch = 1f, FullPitch = 1f;

    /// <summary>Seconds it takes to follow a change of the wind (one-pole time constant).</summary>
    public float Response = 2f;

    /// <summary>The eased wind strength in use (0–1); below 0 before the first frame.</summary>
    public float Wind = -1f;

    /// <summary>Eases towards <paramref name="target"/> and sets the sound.</summary>
    public void Apply(ref AudioEmitter sound, float target, float deltaSeconds)
    {
        target = Math.Clamp(target, 0f, 1f);
        Wind = Wind < 0f || Response <= 0f ? target : Wind + (target - Wind) * (1f - MathF.Exp(-deltaSeconds / Response));
        sound.VolumeDb = VolumeDb - CalmDropDb * (1f - Wind);
        sound.PitchScale = float.Lerp(CalmPitch, FullPitch, Wind);
    }
}

/// <summary>Blows the <see cref="WindSound"/>s.</summary>
public static partial class WindSoundSystems
{
    /// <summary>The wind's strength when the world has no environment.</summary>
    public const float FallbackWindStrength = 0.5f;

    /// <summary>Spawns wind in the trees (<see cref="ForestSoundBank.WindRoar"/>) and leaves rustling in the gusts (<see cref="ForestSoundBank.LeafRustle"/>).</summary>
    public static (Entity Roar, Entity Rustle) Spawn(World world)
    {
        var bank = ForestSoundBank.Shared;
        var bus = AudioBusName.Of(ForestAudio.AmbienceBus);
        return (
            world.Spawn(new AudioEmitter(ResourceHandle.Of(bank.WindRoar)) { Bus = bus, Loop = true },
                new WindSound { VolumeDb = -2f, CalmDropDb = 6f, CalmPitch = 0.9f, FullPitch = 1.08f }, default(WithScene)),
            world.Spawn(new AudioEmitter(ResourceHandle.Of(bank.LeafRustle)) { Bus = bus, Loop = true, From = 6.5f }, // apart, so their first gusts do not line up
                new WindSound { VolumeDb = -5f, CalmDropDb = 12f }, default(WithScene)));
    }

    [System]
    private static void Blow(ref WindSound wind, ref AudioEmitter sound, Res<SceneEnvironment> environment, Res<ScheduleTime> time) =>
        wind.Apply(ref sound, environment.Value?.WindStrength ?? FallbackWindStrength, time.Value.Delta);
}
