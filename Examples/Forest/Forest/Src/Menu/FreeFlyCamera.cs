using System.Numerics;
using MainframeEngine;
using MainframeEngine.Ecs;

namespace Forest;

/// <summary>
/// The Cameras page's free camera (ADR 0180): mouse or right-stick look, <c>move_*</c> to fly in the view's frame,
/// <c>jump</c> up, <c>crouch</c> down, <c>sprint</c> faster. No collision. A click recaptures the mouse.
/// </summary>
public struct FreeFlyCamera()
{
    /// <summary>It listens to the player.</summary>
    public bool Enabled = true;

    /// <summary>Metres per second.</summary>
    public float Speed = 6f;

    /// <summary>That many times faster with <c>sprint</c>.</summary>
    public float Sprint = 4f;

    /// <summary>Degrees per mouse count.</summary>
    public float MouseSensitivity = 0.1f;

    /// <summary>Degrees per second at full right-stick deflection.</summary>
    public float GamepadLookSpeed = 140f;

    public bool InvertY;

    /// <summary>The view in radians, as a <see cref="Walker"/>'s.</summary>
    public float Yaw, Pitch;

    /// <summary>Looks along <paramref name="forward"/> (no roll).</summary>
    public void LookAlong(Vector3 forward)
    {
        if (forward.LengthSquared() <= 1e-8f)
            return;
        forward = Vector3.Normalize(forward);
        Yaw = MathF.Atan2(-forward.X, -forward.Z);
        Pitch = MathF.Asin(Math.Clamp(forward.Y, -1f, 1f));
    }

    internal void Turn(float yawDegrees, float pitchDegrees)
    {
        Yaw = MathF.IEEERemainder(Yaw + float.DegreesToRadians(yawDegrees), MathF.Tau);
        Pitch = Math.Clamp(Pitch + float.DegreesToRadians(pitchDegrees), float.DegreesToRadians(-89f), float.DegreesToRadians(89f));
    }
}

/// <summary>Flies <see cref="FreeFlyCamera"/>s.</summary>
public static partial class FreeFlyCameraSystems
{
    [System]
    private static void Fly(ref FreeFlyCamera camera, ref LocalTransform place, Res<MouseLook> mouse, ResMut<InputState> input, Res<ScheduleTime> time)
    {
        if (!camera.Enabled)
            return;
        var delta = time.Value.Delta;
        var flip = camera.InvertY ? -1f : 1f;
        var keys = input.Value;
        if (keys.MouseMode == MouseMode.Captured)
            camera.Turn(-mouse.Value.Moved.X * camera.MouseSensitivity, -mouse.Value.Moved.Y * camera.MouseSensitivity * flip);
        else if (mouse.Value.Clicked)
            input.Value.MouseMode = MouseMode.Captured;
        var stick = FirstPersonController.LookCurve(keys.GetVector("look_left", "look_right", "look_up", "look_down"));
        if (stick != Vector2.Zero)
            camera.Turn(-stick.X * camera.GamepadLookSpeed * delta, -stick.Y * camera.GamepadLookSpeed * delta * flip);

        var move = keys.GetVector("move_left", "move_right", "move_forward", "move_back");
        var rise = keys.GetActionStrength("jump") - keys.GetActionStrength("crouch");
        place.Rotation = Quaternion.CreateFromYawPitchRoll(camera.Yaw, camera.Pitch, 0f);
        var forward = Vector3.Transform(-Vector3.UnitZ, place.Rotation);
        var right = Vector3.Transform(Vector3.UnitX, place.Rotation);
        var velocity = right * move.X - forward * move.Y + Vector3.UnitY * rise;
        if (velocity.LengthSquared() > 1f)
            velocity = Vector3.Normalize(velocity);
        place.Translation += velocity * (camera.Speed * (keys.IsActionPressed("sprint") ? camera.Sprint : 1f) * delta);
    }
}
