using System.Numerics;
using MainframeEngine;
using MainframeEngine.Ecs;

namespace Neon;

/// <summary>
/// The player's hand: a child of the <see cref="FirstPersonController"/> that casts one ray per frame from the camera,
/// <see cref="Reach"/> metres along the view, against <see cref="NeonLayers.World"/> (walls hide what is behind them)
/// and <see cref="NeonLayers.Interact"/>. When the hit collider or one of its ancestors is an
/// <see cref="IInteractable"/>, that is <see cref="Current"/>: the prompt (<see cref="InteractPrompt"/>) shows its verb
/// and <c>interact</c> uses it. Nothing allocates per frame.
/// </summary>
[Component]
public struct Interactor()
{
    /// <summary>How far the player reaches from the eyes, metres.</summary>
    public float Reach = 2.2f;
}

/// <summary>On each <see cref="Interactor"/> that <see cref="InteractorSystems"/> has seen.</summary>
public struct InteractorReady : ITag;

/// <summary>What Interactor did.</summary>
public static partial class InteractorSystems
{
    /// <summary>Runs once for each, in the first step after it is there.</summary>
    [System]
    [With(typeof(Interactor))]
    [Without(typeof(InteractorReady))]
    [Before(typeof(InteractorSystems), nameof(OnProcess))]
    private static void OnReady(Entity entity, Commands commands)
    {
        commands.Add(entity, default(InteractorReady));

        // 1.x, to be ported here (docs/upgrade/2.0/patterns.md#MF2002):
        // protected override void OnReady()
        // {
        //     _player = Parent as FirstPersonController;
        //     if (Tree is { } tree && tree.Servers.Get<UiServer>() is not null) // headless runs and tests have no UI
        //         _prompt = InteractPrompt.Attach(this);
        // }
    }

    [System]
    private static void OnProcess(ref Interactor self, Res<ScheduleTime> time)
    {
        // 1.x, to be ported here (docs/upgrade/2.0/patterns.md#MF2003):
        // protected override void OnProcess(in GameTime gameTime)
        // {
        //     if (_player is not { Camera: { } camera } player || Tree is not { } tree)
        //         return;
        //     Current = player.ProcessMode == ProcessMode.Disabled || player.MovementLocked ? null : Find(player, camera);
        //     if (Current is { CanInteract: true } target && tree.Input.IsActionJustPressed("interact"))
        //     {
        //         target.Interact();
        //         Interactions++;
        //     }
        //
        //     _prompt?.Show(Current is not null, Current?.Verb ?? Verbs.Open);
        // }
    }
}

// 1.x: what else Interactor had. Port it, then delete this comment.
//
// private FirstPersonController? _player;
//
// private InteractPrompt? _prompt;
//
// /// <summary>The layers the ray tests.</summary>
// public uint Mask { get; set; } = NeonLayers.World | NeonLayers.Interact;
//
// /// <summary>What the player is looking at within reach (null when nothing usable is).</summary>
// public IInteractable? Current { get; private set; }
//
// /// <summary>The number of actions run (each <c>interact</c> press on something usable).</summary>
// public int Interactions { get; private set; }
//
// private IInteractable? Find(FirstPersonController player, Camera3D camera)
// {
//     if (player.GetWorld3D() is not { } world)
//         return null;
//     var eye = camera.GlobalPosition;
//     var forward = Vector3.Normalize(-camera.GlobalTransform.Basis.Z);
//     if (!world.DirectSpaceState.RayCast(eye, eye + forward * Reach, out var hit, Mask, player))
//         return null;
//     for (Node? n = hit.Collider; n is not null; n = n.Parent)
//         if (n is IInteractable interactable)
//             return interactable;
//     return null;
// }
