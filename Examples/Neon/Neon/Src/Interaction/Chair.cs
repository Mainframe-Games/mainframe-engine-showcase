using System.Numerics;
using MainframeEngine;
using MainframeEngine.Ecs;

namespace Neon;

/// <summary>
/// A chair the player can sit in, at the computer or on the balcony: <c>interact</c> sits the player down facing the way the chair faces (its −Z), the camera easing to
/// <see cref="EyeHeight"/> over the seat, and <c>interact</c> or <c>pause</c> stands them back up where they were (only <c>pause</c> while the <see cref="KeyboardCaptured"/>).
/// </summary>
[Component]
public struct Chair() : IEntityReferences
{
    /// <summary>The seated eye height over the seat's floor, metres.</summary>
    public float EyeHeight = 1.18f;

    /// <summary>Where the view settles when seated, degrees (down at a desk's screens by default).</summary>
    public float LookPitch = -8f;

    /// <summary>Seconds to sit down or stand up.</summary>
    public float Seconds = 0.6f;

    /// <summary>While seated the keyboard types into the computer: only <c>pause</c> (Esc) stands up, as <c>interact</c> (E) is a letter then.</summary>
    public bool KeyboardCaptured;

    /// <summary>Asks to stand up this frame (as <c>pause</c> does).</summary>
    public bool StandRequested;

    /// <summary>Who sits in it, or is about to stand up from it.</summary>
    public Entity Sitter;

    /// <summary>Someone sits in it.</summary>
    public bool IsSeated { readonly get; internal set; }

    internal Vector3 StoodAt;
    internal float StoodYaw, StoodPitch, Blend;
    internal uint StoodMask;
    internal bool JustSat;

    public void VisitEntities(EntityVisitor visitor) => visitor.Visit(ref Sitter);
}

/// <summary>Sits the player down and stands them up.</summary>
public static partial class ChairSystems
{
    [System]
    [After(typeof(InteractorSystems), "Reach")]
    private static void Sit(EventReader<Used> used, LookupMut<Chair> chairs, LookupMut<Walker> walkers, Lookup<LocalTransform> places, LookupMut<Body3D> bodies)
    {
        foreach (ref readonly var use in used)
        {
            var player = use.By;
            if (!chairs.Has(use.Target) || !walkers.Has(player) || chairs[use.Target].IsSeated)
                continue;
            ref var chair = ref chairs[use.Target];
            ref var walker = ref walkers[player];
            ref var body = ref bodies[player];
            (chair.StoodAt, chair.StoodYaw, chair.StoodPitch, chair.StoodMask) = (places[player].Translation, walker.YawDegrees, walker.PitchDegrees, body.Mask);
            (chair.Sitter, chair.IsSeated, chair.JustSat) = (player, true, true);
            walker.Locked = true;
            body.Mask = 0; // nothing pushes the player out of the seat
        }
    }

    /// <summary>The feet move to the seat; the eye drops to the seated height; the view turns the way the chair faces. And back.</summary>
    [System]
    [After(typeof(ChairSystems), nameof(Sit))]
    private static void Move(Entity entity, ref Chair chair, LookupMut<Walker> walkers, LookupMut<LocalTransform> places, Lookup<GlobalTransform> seats, LookupMut<Body3D> bodies, Lookup<FirstPersonController> controllers,
        Res<InputState> input, Res<PlayerControl> control, Res<ScheduleTime> time)
    {
        if (!walkers.Has(chair.Sitter))
            return;
        if (chair.IsSeated && !chair.JustSat && (chair.StandRequested || (control.Value.Enabled &&
                ((!chair.KeyboardCaptured && input.Value.IsActionJustPressed("interact")) || input.Value.IsActionJustPressed("pause")))))
            chair.IsSeated = false;
        chair.JustSat = chair.StandRequested = false;
        var target = chair.IsSeated ? 1f : 0f;
        if (chair.Blend == target)
            return;
        chair.Blend = Ease.Toward(chair.Blend, target, time.Value.Delta / MathF.Max(chair.Seconds, 1e-3f));
        var e = Ease.Smooth(chair.Blend);
        ref var walker = ref walkers[chair.Sitter];
        var seat = seats[entity];
        var forward = Places.Forward(seat);
        var yaw = float.RadiansToDegrees(MathF.Atan2(-forward.X, -forward.Z));
        places[chair.Sitter].Translation = Vector3.Lerp(chair.StoodAt, new Vector3(seat.Translation.X, chair.StoodAt.Y, seat.Translation.Z), e);
        walker.EyeHeight = chair.Blend > 0f ? float.Lerp(controllers[chair.Sitter].StandingHeight - FirstPersonController.EyeBelowTop, chair.EyeHeight, e) : 0f;
        walker.SetLook(chair.StoodYaw + MathF.IEEERemainder(yaw - chair.StoodYaw, 360f) * e, float.Lerp(chair.StoodPitch, chair.LookPitch, e));
        if (chair.Blend > 0f)
            return;
        walker.Locked = false;
        bodies[chair.Sitter].Mask = chair.StoodMask;
        chair.Sitter = default;
    }
}
