using MainframeEngine;
using MainframeEngine.Ecs;

namespace Neon;

/// <summary>
/// A room's light switch: its <see cref="Appliance"/> turns the room's <see cref="RoomLight"/>s and the glow of its LED strips on and off. The switch's small box is on
/// <see cref="NeonLayers.Interact"/> only, so it does not block the player.
/// </summary>
[Component]
public struct LightSwitch
{
    /// <summary>The LED strips' material (this apartment's own), or none.</summary>
    public ResourceHandle<Material> Strips;

    /// <summary>How bright the strips are when the lights are on.</summary>
    public float StripEnergy;
}

/// <summary>A lamp that a <see cref="LightSwitch"/> turns on and off.</summary>
/// <param name="lightSwitch">The entity with the switch.</param>
/// <param name="energy">How bright it is when it is on.</param>
[Component]
public struct RoomLight(Entity lightSwitch, float energy) : IEntityReferences
{
    /// <summary>The entity with the switch; without one the light stays on.</summary>
    public Entity Switch = lightSwitch;

    /// <summary>How bright it is when it is on.</summary>
    public float Energy = energy;

    public void VisitEntities(EntityVisitor visitor) => visitor.Visit(ref Switch);
}

/// <summary>Turns the lights on and off.</summary>
public static partial class LightSwitchSystems
{
    [System]
    [After(typeof(ApplianceSystems), "Use")]
    private static void Lights(in RoomLight light, ref OmniLightSource source, Lookup<Appliance> switches) =>
        source.Energy = !switches.TryGet(light.Switch, out var on) || on.IsOn ? light.Energy : 0f;

    [System]
    [After(typeof(ApplianceSystems), "Use")]
    private static void Strips(in LightSwitch lightSwitch, in Appliance appliance)
    {
        var energy = appliance.IsOn ? lightSwitch.StripEnergy : 0f;
        if (lightSwitch.Strips.Value is StandardMaterial3D strips && strips.EmissionEnergy != energy)
            strips.EmissionEnergy = energy;
    }
}
