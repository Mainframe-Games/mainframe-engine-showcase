using MainframeEngine;
using MainframeEngine.Ecs;

namespace Neon;

/// <summary>
/// Something the player can use with the <c>interact</c> action (E, gamepad X): a door, a switch, the shower, the taps, the TV, a chair. <see cref="Interactor"/> finds it
/// with a ray from the camera: the body it hits, or one of that entity's <see cref="Parent"/>s, has this. A press is a <see cref="Used"/> event.
/// </summary>
/// <param name="verb">What the action would do.</param>
[Component]
public struct Interactable(StringName verb)
{
    /// <summary>What the action would do, shown in the prompt ("Open", "Turn off", "Locked").</summary>
    public StringName Verb = verb;
}

/// <summary>An event: the player used <paramref name="Target"/>, which has an <see cref="Interactable"/>.</summary>
/// <param name="Target">What was used.</param>
/// <param name="By">The player.</param>
public readonly record struct Used(Entity Target, Entity By);

/// <summary>The collision layers the apartment uses.</summary>
public static class NeonLayers
{
    /// <summary>Layer 1: the shell, furniture, doors, the player (<see cref="CollisionLayers.Default"/>).</summary>
    public const uint World = CollisionLayers.Default;

    /// <summary>
    /// Layer 5: what <see cref="Interactor"/> looks for. Doors are on <see cref="World"/> too (they block the player); switches are only on this layer (with no mask), so the
    /// player walks through their small boxes.
    /// </summary>
    public const uint Interact = 1u << 4;
}

/// <summary>The verbs the prompt shows.</summary>
public static class Verbs
{
    public static readonly StringName Open = "Open";
    public static readonly StringName Close = "Close";
    public static readonly StringName Locked = "Locked";
    public static readonly StringName TurnOn = "Turn on";
    public static readonly StringName TurnOff = "Turn off";
    public static readonly StringName NextChannel = "Next channel";
    public static readonly StringName PlayMusic = "Play music";
    public static readonly StringName NextTrack = "Next track";
    public static readonly StringName StopMusic = "Stop music";
    public static readonly StringName OpenBlinds = "Open blinds";
    public static readonly StringName CloseBlinds = "Close blinds";
    public static readonly StringName Sit = "Sit";
}
