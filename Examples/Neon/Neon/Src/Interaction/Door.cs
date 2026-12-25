using System.Numerics;
using MainframeEngine;
using MainframeEngine.Ecs;

namespace Neon;

/// <summary>
/// A door that opens and shuts with <c>interact</c>: the model's door mesh, whose origin is on the hinge. It turns about its Y axis by <see cref="OpenDegrees"/>, or slides along its X
/// axis by <see cref="SlideDistance"/> (the balcony's glass door). Its collision box is attached to it. Set <see cref="IsOpen"/> to move it; a <see cref="DoorMoved"/> event tells
/// when it starts and when it is there.
/// </summary>
/// <param name="shut">Where the door is when it is shut.</param>
[Component]
public struct Door(LocalTransform shut)
{
    /// <summary>The turn when open, in degrees (its sign picks the way the door swings).</summary>
    public float OpenDegrees = 100f;

    /// <summary>How far it slides when open, metres along X (its sign picks the way). Not 0 makes it a sliding door.</summary>
    public float SlideDistance;

    /// <summary>How long a full open or shut takes.</summary>
    public float Seconds = 0.7f;

    /// <summary>Where the door is when it is shut.</summary>
    public LocalTransform Shut = shut;

    /// <summary>True when the door is (or is moving) open.</summary>
    public bool IsOpen;

    /// <summary>The move, 0 (shut) to 1 (open).</summary>
    public float Openness;

    internal bool WasOpen;

    /// <summary>A door that is shut at the origin.</summary>
    public Door()
        : this(new LocalTransform())
    {
    }

    /// <summary>Whether it slides.</summary>
    public readonly bool Slides => SlideDistance != 0f;
}

/// <summary>An event: a <see cref="Door"/> started to move, or is there.</summary>
/// <param name="Door">The door.</param>
/// <param name="Open">Whether it opens; it shuts otherwise.</param>
/// <param name="Settled">It has come to rest, open or shut in its frame.</param>
public readonly record struct DoorMoved(Entity Door, bool Open, bool Settled);

/// <summary>The apartment's front door. It never opens: the prompt always says "Locked", and <c>interact</c> only counts the try (and the lock buzzes).</summary>
[Component]
public struct FrontDoor
{
    /// <summary>How many times the player tried the door.</summary>
    public int Attempts;
}

/// <summary>Moves the doors.</summary>
public static partial class DoorSystems
{
    [System]
    [After(typeof(InteractorSystems), "Reach")]
    private static void Use(EventReader<Used> used, LookupMut<Door> doors, LookupMut<FrontDoor> fronts)
    {
        foreach (ref readonly var use in used)
        {
            if (doors.Has(use.Target))
                doors[use.Target].IsOpen = !doors[use.Target].IsOpen;
            else if (fronts.Has(use.Target))
                fronts[use.Target].Attempts++;
        }
    }

    [System]
    [After(typeof(DoorSystems), nameof(Use))]
    private static void Move(Entity entity, ref Door door, ref LocalTransform place, ref Interactable use, Res<ScheduleTime> time, EventWriter<DoorMoved> moved)
    {
        use.Verb = door.IsOpen ? Verbs.Close : Verbs.Open;
        if (door.IsOpen != door.WasOpen)
        {
            door.WasOpen = door.IsOpen;
            moved.Send(new DoorMoved(entity, door.IsOpen, false));
        }

        var target = door.IsOpen ? 1f : 0f;
        if (door.Openness == target)
            return;
        door.Openness = Ease.Toward(door.Openness, target, time.Value.Delta / MathF.Max(door.Seconds, 1e-3f));
        var eased = Ease.Smooth(door.Openness);
        if (door.Slides)
            place.Translation = door.Shut.Translation + Vector3.Transform(new Vector3(door.SlideDistance * eased, 0f, 0f), door.Shut.Rotation);
        else
            place.Rotation = door.Shut.Rotation * Quaternion.CreateFromAxisAngle(Vector3.UnitY, float.DegreesToRadians(door.OpenDegrees * eased));
        if (door.Openness == target)
            moved.Send(new DoorMoved(entity, door.IsOpen, true));
    }
}

/// <summary>How the apartment's things move.</summary>
internal static class Ease
{
    /// <summary>From 0 to 1, slow at both ends.</summary>
    public static float Smooth(float t) => t * t * (3f - 2f * t);

    /// <summary><paramref name="value"/> moved by at most <paramref name="step"/>.</summary>
    public static float Toward(float value, float target, float step) => target > value ? MathF.Min(value + step, target) : MathF.Max(value - step, target);
}
