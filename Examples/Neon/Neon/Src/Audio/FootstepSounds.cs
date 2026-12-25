using System.Numerics;
using MainframeEngine;
using MainframeEngine.Ecs;

namespace Neon;

/// <summary>
/// The player's steps: for each <see cref="Footstep"/> one of the surface's <see cref="NeonSoundBank.FootstepVariants"/> synthesised steps
/// (<see cref="NeonSynth.Footstep"/>) at the feet, on <see cref="Bus"/>. Never the same variation twice in a row; each step varies in pitch and level, crouching
/// is quieter and sprinting louder. Two emitters take turns, so a step's tail is not cut by the next. A world resource; 0 B per step.
/// </summary>
public sealed class FootstepSounds
{
    private readonly Entity[] _emitters = new Entity[2];
    private NeonRandom _rng = new(0x57E95UL);
    private AudioStream[]? _lastSet;
    private int _lastIndex = -1;
    private int _next;

    /// <summary>The bus the next steps play on: the reverberant Bathroom bus in the bathroom (<see cref="NeonAudioSystems"/>).</summary>
    public string Bus { get; set; } = NeonAudio.FoleyBus;

    public float VolumeDb { get; set; }

    public float VolumeSpreadDb { get; set; } = 1.5f;

    public float CrouchVolumeDb { get; set; } = -6f;

    public float SprintVolumeDb { get; set; } = 2f;

    /// <summary>Steps played so far.</summary>
    public int Played { get; private set; }

    /// <summary>The stream of the last step.</summary>
    public AudioStream? LastStream { get; private set; }

    /// <summary>The emitters at the player's feet.</summary>
    public ReadOnlySpan<Entity> Emitters => _emitters;

    /// <summary>Puts the emitters at the feet of <paramref name="walker"/>.</summary>
    public void Spawn(World world, Entity walker)
    {
        NeonSoundBank.Shared.Footsteps("default"); // synthesise the sets now, not at the first step
        for (var i = 0; i < _emitters.Length; i++)
            _emitters[i] = world.Spawn(new LocalTransform(), default(GlobalTransform), new Parent(walker), new AudioEmitter3D
            {
                Bus = AudioBusName.Of(NeonAudio.FoleyBus),
                Playing = false,
                UnitSize = 2.5f, // the ears are ≈ 1.6 m above the feet: full level, centred
                PanningStrength = 0.3f,
            });
    }

    /// <summary>The next emitter for a step.</summary>
    public Entity Next()
    {
        _next = (_next + 1) % _emitters.Length;
        return _emitters[_next];
    }

    /// <summary>Plays a step on <paramref name="surface"/> through <paramref name="sound"/>.</summary>
    public void Play(ref AudioEmitter3D sound, string surface, bool crouching = false, bool sprinting = false)
    {
        var set = NeonSoundBank.Shared.Footsteps(surface);
        var index = _rng.Range(0, set.Length);
        if (ReferenceEquals(set, _lastSet) && index == _lastIndex)
            index = (index + 1 + _rng.Range(0, set.Length - 1)) % set.Length;
        _lastSet = set;
        _lastIndex = index;

        sound.Bus = AudioBusName.Of(Bus);
        sound.Stream = ResourceHandle.Of(set[index]);
        sound.VolumeDb = VolumeDb + (crouching ? CrouchVolumeDb : sprinting ? SprintVolumeDb : 0f) + _rng.Range(-VolumeSpreadDb, VolumeSpreadDb);
        sound.Play();
        LastStream = set[index];
        Played++;
    }
}

/// <summary>Plays the <see cref="FootstepSounds"/>.</summary>
public static partial class FootstepSoundsSystems
{
    [System]
    private static void Step(EventReader<Footstep> steps, ResMut<FootstepSounds> sounds, Lookup<Walker> walkers, LookupMut<AudioEmitter3D> emitters)
    {
        foreach (ref readonly var step in steps)
        {
            var emitter = sounds.Value.Next();
            if (!emitters.Has(emitter))
                continue; // no audio yet
            walkers.TryGet(step.Walker, out var walker);
            sounds.Value.Play(ref emitters[emitter], step.Surface.Value, walker.Crouching, walker.Sprinting);
        }
    }
}
