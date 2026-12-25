using MainframeEngine;
using MainframeEngine.Ecs;

namespace Neon;

/// <summary>
/// Something that is on or off: a room's lights, the shower, the taps, the blinds, the TV, the stereo. <c>interact</c> toggles it, and everything that depends on it follows
/// <see cref="IsOn"/>, whoever set it. Its interact box is on <see cref="NeonLayers.Interact"/> only, so it never blocks the player.
/// </summary>
[Component]
public struct Appliance()
{
    /// <summary>Whether it is running.</summary>
    public bool IsOn;

    /// <summary>What <c>interact</c> does while it is on, and while it is off.</summary>
    public StringName WhenOn = Verbs.TurnOff, WhenOff = Verbs.TurnOn;
}

/// <summary>Particles and sounds that run while an <see cref="Appliance"/> is on.</summary>
/// <param name="appliance">The entity with the <see cref="Appliance"/>.</param>
[Component]
public struct RunsWith(Entity appliance) : IEntityReferences
{
    /// <summary>The entity with the <see cref="Appliance"/>.</summary>
    public Entity Appliance = appliance;

    public void VisitEntities(EntityVisitor visitor) => visitor.Visit(ref Appliance);
}

/// <summary>Toggles the <see cref="Appliance"/>s, and runs what runs with them.</summary>
public static partial class ApplianceSystems
{
    [System]
    [After(typeof(InteractorSystems), "Reach")]
    private static void Use(EventReader<Used> used, LookupMut<Appliance> appliances, Lookup<Tv> tvs, Lookup<Stereo> stereos)
    {
        foreach (ref readonly var use in used)
            if (appliances.Has(use.Target) && !tvs.Has(use.Target) && !stereos.Has(use.Target)) // those have more than on and off
                appliances[use.Target].IsOn = !appliances[use.Target].IsOn;
    }

    [System]
    [After(typeof(ApplianceSystems), nameof(Use))]
    [After(typeof(MediaSystems), "ShowTv")]
    [After(typeof(MediaSystems), "ShowStereo")]
    private static void Name(in Appliance appliance, ref Interactable use) => use.Verb = appliance.IsOn ? appliance.WhenOn : appliance.WhenOff;

    [System]
    [After(typeof(ApplianceSystems), nameof(Use))]
    private static void Pour(in RunsWith runs, ref ParticleEmitter3D particles, Lookup<Appliance> appliances) =>
        particles.Emitting = appliances.TryGet(runs.Appliance, out var appliance) && appliance.IsOn;

    [System]
    [After(typeof(ApplianceSystems), nameof(Use))]
    private static void Sound(in RunsWith runs, ref AudioEmitter3D sound, Lookup<Appliance> appliances) =>
        sound.Playing = appliances.TryGet(runs.Appliance, out var appliance) && appliance.IsOn;
}
