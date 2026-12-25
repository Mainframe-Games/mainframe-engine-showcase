using MainframeEngine;
using MainframeEngine.Ecs;

namespace Neon;

/// <summary>
/// A room's light switch: <c>interact</c> turns its <see cref="Lights"/> on or off (their <see cref="Node3D.Visible"/>)
/// and the fixtures' glow with them (each <see cref="StandardMaterial3D"/> in <see cref="Fixtures"/> goes back to the
/// emission energy it had when it was added, or to 0). The switch's small box is on <see cref="NeonLayers.Interact"/>
/// only, so it does not block the player.
/// </summary>
[Component]
public struct LightSwitch()
{
    /// <summary>Whether the room's lights are on.</summary>
    public bool IsOn = true;
}

/// <summary>What was the signal Switched: send it with an <see cref="EventWriter{T}"/>, read it with an <see cref="EventReader{T}"/>.</summary>
public readonly record struct LightSwitchSwitched(Entity Source, bool Value);

/// <summary>On each <see cref="LightSwitch"/> that <see cref="LightSwitchSystems"/> has seen.</summary>
public struct LightSwitchReady : ITag;

/// <summary>What LightSwitch did.</summary>
public static partial class LightSwitchSystems
{
    /// <summary>Runs once for each, in the first step after it is there.</summary>
    [System]
    [With(typeof(LightSwitch))]
    [Without(typeof(LightSwitchReady))]
    private static void OnReady(Entity entity, Commands commands)
    {
        commands.Add(entity, default(LightSwitchReady));

        // 1.x, to be ported here (docs/upgrade/2.0/patterns.md#MF2002):
        // protected override void OnReady() => SetOn(IsOn);
    }
}

// 1.x: what else LightSwitch had. Port it, then delete this comment.
//
// private readonly List<StandardMaterial3D> _fixtures = [];
//
// private readonly List<float> _energies = [];
//
// /// <summary>The lights the switch controls.</summary>
// public List<Light3D> Lights { get; } = [];
//
// /// <summary>The emissive fixture materials the switch dims with the lights.</summary>
// public IReadOnlyList<StandardMaterial3D> Fixtures => _fixtures;
//
// public string Verb => IsOn ? Verbs.TurnOff : Verbs.TurnOn;
//
// public bool CanInteract => true;
//
// public void Interact()
// {
//     SetOn(!IsOn);
//     Switched?.Invoke(IsOn);
// }
//
// /// <summary>Adds an emissive fixture material; its current energy is its "on" energy.</summary>
// public void AddFixture(StandardMaterial3D material)
// {
//     if (_fixtures.Contains(material))
//         return;
//     _fixtures.Add(material);
//     _energies.Add(material.EmissionEnergy);
//     if (!IsOn)
//         material.EmissionEnergy = 0f;
// }
//
// /// <summary>The switch's box (on the interact layer only), centred on the switch.</summary>
// public StaticBody3D AddBody(System.Numerics.Vector3 size)
// {
//     var body = new StaticBody3D { Name = "Body", CollisionLayer = NeonLayers.Interact, CollisionMask = 0 };
//     body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size } });
//     AddChild(body);
//     return body;
// }
//
// /// <summary>Turns the lights and fixtures on or off.</summary>
// public void SetOn(bool on)
// {
//     IsOn = on;
//     foreach (var light in Lights)
//         light.Visible = on;
//     for (var i = 0; i < _fixtures.Count; i++)
//         _fixtures[i].EmissionEnergy = on ? _energies[i] : 0f;
// }
