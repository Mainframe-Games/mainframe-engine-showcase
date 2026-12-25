using System.Numerics;
using MainframeEngine;
using MainframeEngine.Ecs;

namespace Neon;

/// <summary>
/// Something with an on/off state the player toggles with <c>interact</c>: the shower, the taps, the TV, the stereo.
/// Subclasses react in <see cref="OnSwitched"/>; <see cref="Switched"/> tells others (the audio). The interact box is a
/// small collider on <see cref="NeonLayers.Interact"/> only, so it never blocks the player.
/// </summary>
[Component]
public struct Appliance
{
    /// <summary>Whether it is running.</summary>
    public bool IsOn;
}

/// <summary>What was the signal Switched: send it with an <see cref="EventWriter{T}"/>, read it with an <see cref="EventReader{T}"/>.</summary>
public readonly record struct ApplianceSwitched(Entity Source, bool Value);

/// <summary>On each <see cref="Appliance"/> that <see cref="ApplianceSystems"/> has seen.</summary>
public struct ApplianceReady : ITag;

/// <summary>What Appliance did.</summary>
public static partial class ApplianceSystems
{
    /// <summary>Runs once for each, in the first step after it is there.</summary>
    [System]
    [With(typeof(Appliance))]
    [Without(typeof(ApplianceReady))]
    private static void OnReady(Entity entity, Commands commands)
    {
        commands.Add(entity, default(ApplianceReady));

        // 1.x, to be ported here (docs/upgrade/2.0/patterns.md#MF2002):
        // protected override void OnReady() => OnSwitched(IsOn);
    }
}

// 1.x: what else Appliance had. Port it, then delete this comment.
//
// public virtual string Verb => IsOn ? Verbs.TurnOff : Verbs.TurnOn;
//
// public bool CanInteract => true;
//
// public virtual void Interact() => SetOn(!IsOn);
//
// /// <summary>Turns it on or off (nothing happens when already in that state).</summary>
// public void SetOn(bool on)
// {
//     if (IsOn == on)
//         return;
//     IsOn = on;
//     OnSwitched(on);
//     Switched?.Invoke(on);
// }
//
// /// <summary>The interact box (interact layer only), <paramref name="size"/> metres, centred at <paramref name="offset"/>.</summary>
// public StaticBody3D AddBody(Vector3 size, Vector3 offset = default)
// {
//     var body = new StaticBody3D { Name = "Body", CollisionLayer = NeonLayers.Interact, CollisionMask = 0 };
//     body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size }, Position = offset });
//     AddChild(body);
//     return body;
// }
//
// /// <summary>Applies the state (also once when ready, for the initial state).</summary>
// protected abstract void OnSwitched(bool on);
