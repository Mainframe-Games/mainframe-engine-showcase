using System.Numerics;
using MainframeEngine;
using MainframeEngine.Ecs;

namespace Forest;

/// <summary>
/// The cabin's plank door on its hinge: the entity stands on the hinge axis and turns about Y; its collision box is attached to it. The <c>interact</c> action
/// (E, gamepad X) opens or shuts it when the player stands within <see cref="Reach"/> and looks at it, and <see cref="InteractPrompt"/> shows what the action would do.
/// </summary>
[Component]
public struct CabinDoor()
{
    /// <summary>The hinge's turn when open, in degrees (its sign picks the way the door swings).</summary>
    public float OpenDegrees = 100f;

    /// <summary>How long a full swing takes.</summary>
    public float SwingSeconds = 0.7f;

    /// <summary>How near the player's eyes must be to the door's middle to use it, metres.</summary>
    public float Reach = 2.4f;

    /// <summary>The door's middle in the hinge's space (where the player must look).</summary>
    public Vector3 Middle = new(0.45f, 1f, 0f);

    /// <summary>The entity's rotation when the door is shut.</summary>
    public Quaternion Shut = Quaternion.Identity;

    /// <summary>True when the door is (or is swinging) open.</summary>
    public bool IsOpen;

    /// <summary>The swing, 0 (shut) to 1 (open).</summary>
    public float Openness;

    /// <summary>Whether a player whose eyes are at <paramref name="eye"/>, looking along <paramref name="forward"/>, can use the door.</summary>
    public readonly bool InReach(in GlobalTransform place, Vector3 eye, Vector3 forward)
    {
        var offset = place.ToTransform3D().TransformPoint(Middle) - eye;
        var distance = offset.Length();
        return distance < Reach && distance > 1e-3f && Vector3.Dot(offset / distance, forward) > 0.7f;
    }
}

/// <summary>Opens and shuts <see cref="CabinDoor"/>s.</summary>
public static partial class CabinDoorSystems
{
    [System]
    private static void Use(ref CabinDoor door, in GlobalTransform place, Res<SceneView> view, Res<InputState> input, Res<PlayerControl> control, ResMut<InteractPrompt> prompt)
    {
        var reach = control.Value.Enabled && view.Value.HasCamera && door.InReach(place, view.Value.Position, view.Value.Forward);
        if (reach && input.Value.IsActionJustPressed("interact"))
            door.IsOpen = !door.IsOpen;
        prompt.Value.Shown = reach;
        prompt.Value.Verb = door.IsOpen ? InteractPrompt.Close : InteractPrompt.Open;
    }

    [System]
    [After(typeof(CabinDoorSystems), nameof(Use))]
    private static void Swing(ref CabinDoor door, ref LocalTransform place, Res<ScheduleTime> time)
    {
        var target = door.IsOpen ? 1f : 0f;
        if (door.Openness == target)
            return;
        var step = time.Value.Delta / MathF.Max(door.SwingSeconds, 1e-3f);
        door.Openness = target > door.Openness ? MathF.Min(door.Openness + step, 1f) : MathF.Max(door.Openness - step, 0f);
        var angle = float.DegreesToRadians(door.OpenDegrees) * ValleyNoise.SmoothStep(0f, 1f, door.Openness);
        place.Rotation = door.Shut * Quaternion.CreateFromAxisAngle(Vector3.UnitY, angle);
    }
}
