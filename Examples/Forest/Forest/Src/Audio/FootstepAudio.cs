using System.Numerics;
using MainframeEngine;
using MainframeEngine.Ecs;

namespace Forest;

/// <summary>
/// Footstep sounds for a <see cref="FirstPersonController"/>: listens to its <see cref="FirstPersonController.Footstep"/>
/// signal and plays one of the surface's <see cref="ForestSoundBank.FootstepVariants"/> synthesised steps
/// (<see cref="ForestSynth.Footstep"/>; grass, leaves, moss, rock, dirt, gravel, mud, water, wood, sand, default) at the feet
/// on the <see cref="ForestAudio.FoleyBus"/>. Never the same variation twice in a row; each step varies in pitch (the
/// streams' <c>PitchRandomness</c> 0.08) and level (± <see cref="VolumeSpreadDb"/>); crouching is quieter and sprinting
/// louder. Two players alternate so a step's tail is not cut by the next. 0 B per step.
/// </summary>
[Component]
public struct FootstepAudio()
{
    public float VolumeDb = 0f;

    public float VolumeSpreadDb = 1.5f;

    public float CrouchVolumeDb = -6f;

    public float SprintVolumeDb = 2f;
}

/// <summary>On each <see cref="FootstepAudio"/> that <see cref="FootstepAudioSystems"/> has seen.</summary>
public struct FootstepAudioReady : ITag;

/// <summary>What FootstepAudio did.</summary>
public static partial class FootstepAudioSystems
{
    /// <summary>Runs once for each, in the first step after it is there.</summary>
    [System]
    [With(typeof(FootstepAudio))]
    [Without(typeof(FootstepAudioReady))]
    private static void OnReady(Entity entity, Commands commands)
    {
        commands.Add(entity, default(FootstepAudioReady));

        // 1.x, to be ported here (docs/upgrade/2.0/patterns.md#MF2002):
        // protected override void OnEnterTree()
        // {
        //     base.OnEnterTree();
        //     _subscribed = Player ?? Parent as FirstPersonController;
        //     if (_subscribed is not null)
        //         _subscribed.Footstep += OnFootstep;
        // }
        // protected override void OnReady()
        // {
        //     base.OnReady();
        //     ForestSoundBank.Shared.Footsteps("default"); // synthesise the sets now, not at the first step
        //     for (var i = 0; i < _players.Length; i++)
        //     {
        //         _players[i] = new AudioPlayer3D
        //         {
        //             Name = $"Step{i}",
        //             Bus = ForestAudio.FoleyBus,
        //             UnitSize = 2.5f, // the ears are ≈ 1.6 m above the feet: full level, centred
        //             PanningStrength = 0.3f,
        //         };
        //         AddChild(_players[i]);
        //     }
        // }
    }
}

// 1.x: what else FootstepAudio had. Port it, then delete this comment.
//
// private readonly AudioPlayer3D[] _players = new AudioPlayer3D[2];
//
// private FirstPersonController? _subscribed;
//
// private ForestRandom _rng = new(0x57E95UL);
//
// private AudioStream[]? _lastSet;
//
// private int _lastIndex = -1;
//
// private int _next;
//
// /// <summary>The controller whose steps play (default: the parent).</summary>
// public FirstPersonController? Player { get; set; }
//
// /// <summary>Steps played so far.</summary>
// public int Played { get; private set; }
//
// /// <summary>The stream of the last step.</summary>
// public AudioStream? LastStream { get; private set; }
//
// public IReadOnlyList<AudioPlayer3D> Players => _players;
//
// protected override void OnExitTree()
// {
//     if (_subscribed is not null)
//         _subscribed.Footstep -= OnFootstep;
//     _subscribed = null;
//     base.OnExitTree();
// }
//
// /// <summary>Plays a step on <paramref name="surface"/> (the signal handler; public for tests and other walkers).</summary>
// public void OnFootstep(string surface)
// {
//     var set = ForestSoundBank.Shared.Footsteps(surface);
//     var index = _rng.Range(0, set.Length);
//     if (ReferenceEquals(set, _lastSet) && index == _lastIndex)
//         index = (index + 1 + _rng.Range(0, set.Length - 1)) % set.Length;
//     _lastSet = set;
//     _lastIndex = index;
//
//     var player = _players[_next];
//     _next = (_next + 1) % _players.Length;
//     if (player is null)
//         return;
//     var gait = _subscribed is { IsCrouching: true } ? CrouchVolumeDb : _subscribed is { IsSprinting: true } ? SprintVolumeDb : 0f;
//     player.Stream = set[index];
//     player.VolumeDb = VolumeDb + gait + _rng.Range(-VolumeSpreadDb, VolumeSpreadDb);
//     player.Position = Vector3.Zero;
//     player.Play();
//     LastStream = set[index];
//     Played++;
// }
