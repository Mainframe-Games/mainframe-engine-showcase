using System.Numerics;
using MainframeEngine;
using MainframeEngine.Ecs;

namespace Neon;

/// <summary>
/// A chair the player can sit in, at the computer or on the balcony: <c>interact</c> sits the player down facing the way
/// the chair faces (the camera eases to <see cref="EyeHeight"/> over the seat, the controller stops moving the player) and
/// <c>interact</c> or <c>pause</c> stands them back up where they were (only <c>pause</c> while the <see cref="KeyboardCaptured"/>).
/// While seated <see cref="IsSeated"/> is true and <see cref="Seated"/> / <see cref="Stood"/> tell the terminal to take or
/// give back the keyboard. This node is the seat: its −Z is the way the chair faces.
/// </summary>
[Component]
public struct Chair()
{
    /// <summary>The seated eye height over the seat's floor, metres.</summary>
    public float EyeHeight = 1.18f;

    /// <summary>Where the view settles when seated, degrees (down at a desk's screens by default).</summary>
    public float LookPitch = -8f;

    /// <summary>Seconds to sit down or stand up.</summary>
    public float Seconds = 0.6f;
}

/// <summary>What was the signal Seated: send it with an <see cref="EventWriter{T}"/>, read it with an <see cref="EventReader{T}"/>.</summary>
public readonly record struct ChairSeated(Entity Source);

/// <summary>What was the signal Stood: send it with an <see cref="EventWriter{T}"/>, read it with an <see cref="EventReader{T}"/>.</summary>
public readonly record struct ChairStood(Entity Source);

/// <summary>What Chair did.</summary>
public static partial class ChairSystems
{
    [System]
    private static void OnProcess(ref Chair self, Res<ScheduleTime> time)
    {
        // 1.x, to be ported here (docs/upgrade/2.0/patterns.md#MF2003):
        // protected override void OnProcess(in GameTime gameTime)
        // {
        //     if (_player is not { } player || Tree is not { } tree)
        //         return;
        //     if (_sitting && !_pressedThisFrame &&
        //         (StandRequested || (!KeyboardCaptured && tree.Input.IsActionJustPressed("interact")) || tree.Input.IsActionJustPressed("pause")))
        //         StandUp();
        //     _pressedThisFrame = false;
        //     StandRequested = false;
        //
        //     var target = _sitting ? 1f : 0f;
        //     if (_blend == target)
        //         return;
        //     var step = gameTime.DeltaTime / MathF.Max(Seconds, 1e-3f);
        //     _blend = target > _blend ? MathF.Min(_blend + step, 1f) : MathF.Max(_blend - step, 0f);
        //     var e = DoorBase.SmoothStep(_blend);
        //
        //     // The feet move to the seat; the eye drops to the seated height; the view turns the way the chair faces.
        //     var seat = GlobalPosition;
        //     var seatYaw = SeatYawDegrees();
        //     player.Position = Vector3.Lerp(_standPosition, new Vector3(seat.X, _standPosition.Y, seat.Z), e);
        //     player.EyeHeightOverride = _blend > 0f ? float.Lerp(player.StandingHeight - FirstPersonController.EyeBelowTop, EyeHeight, e) : null;
        //     player.SetLook(LerpAngle(_standYaw, seatYaw, e), float.Lerp(_standPitch, LookPitch, e));
        //     if (_blend == 0f)
        //         player.MovementLocked = false;
        // }
    }
}

// 1.x: what else Chair had. Port it, then delete this comment.
//
// private FirstPersonController? _player;
//
// private Vector3 _standPosition;
//
// private float _standYaw;
//
// private float _standPitch;
//
// private float _blend;
//
// private bool _sitting;
//
// private bool _pressedThisFrame;
//
// public bool IsSeated => _sitting;
//
// public string Verb => Verbs.Sit;
//
// public bool CanInteract => !_sitting;
//
// /// <summary>Asks to stand up this frame (as <c>pause</c> does).</summary>
// public bool StandRequested { get; set; }
//
// /// <summary>
// /// While seated the keyboard types into the computer: only <c>pause</c> (Esc) stands up, as <c>interact</c> (E) is a
// /// letter then.
// /// </summary>
// public bool KeyboardCaptured { get; set; }
//
// public void Interact()
// {
//     if (_sitting || FindPlayer() is not { } player)
//         return;
//     _player = player;
//     _standPosition = player.Position;
//     _standYaw = player.YawDegrees;
//     _standPitch = player.PitchDegrees;
//     _sitting = true;
//     _pressedThisFrame = true;
//     player.MovementLocked = true;
//     Seated?.Invoke();
// }
//
// /// <summary>Stands the player up (as <c>interact</c> or <c>pause</c> do while seated).</summary>
// public void StandUp()
// {
//     if (!_sitting)
//         return;
//     _sitting = false;
//     Stood?.Invoke();
// }
//
// /// <summary>The interact box round the chair.</summary>
// public StaticBody3D AddBody(Vector3 size, Vector3 offset)
// {
//     var body = new StaticBody3D { Name = "Body", CollisionLayer = NeonLayers.Interact, CollisionMask = 0 };
//     body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size }, Position = offset });
//     AddChild(body);
//     return body;
// }
//
// private float SeatYawDegrees()
// {
//     var forward = -GlobalTransform.Basis.Z;
//     return float.RadiansToDegrees(MathF.Atan2(-forward.X, -forward.Z));
// }
//
// private static float LerpAngle(float a, float b, float t)
// {
//     var d = MathF.IEEERemainder(b - a, 360f);
//     return a + d * t;
// }
//
// private FirstPersonController? FindPlayer()
// {
//     if (Tree?.CurrentScene is not { } scene)
//         return null;
//     return scene.FindChildren<FirstPersonController>(owned: false).FirstOrDefault();
// }
