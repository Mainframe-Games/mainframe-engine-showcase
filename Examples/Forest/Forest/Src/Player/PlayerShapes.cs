using System.Numerics;
using MainframeEngine;
using MainframeEngine.Ecs;

namespace Forest;

/// <summary>The capsules of the player's body: a world resource, since a shape keeps what the physics of its world made of it.</summary>
public sealed class PlayerShapes
{
    private readonly Dictionary<(float, float), CapsuleShape3D> _capsules = [];
    private readonly List<Entity> _overlaps = new(8);
    private readonly CapsuleShape3D _standProbe = new();

    /// <summary>One capsule for each size: crouching and standing up again makes nothing new.</summary>
    internal CapsuleShape3D Capsule(float radius, float height)
    {
        height = MathF.Max(height, radius * 2f);
        if (!_capsules.TryGetValue((radius, height), out var capsule))
            _capsules[(radius, height)] = capsule = new CapsuleShape3D { Radius = radius, Height = height };
        return capsule;
    }

    // A standing capsule a little above the floor and a little thinner than the body: anything there blocks.
    internal bool CanStand(in FirstPersonController controller, Vector3 feet, Entity self, PhysicsDirectSpaceState3D space, uint mask)
    {
        _standProbe.Radius = controller.Radius * 0.95f;
        _standProbe.Height = MathF.Max(controller.StandingHeight - 0.1f, _standProbe.Radius * 2f);
        var at = Transform3D.FromTrs(feet + new Vector3(0f, 0.05f + _standProbe.Height * 0.5f, 0f), Quaternion.Identity, Vector3.One);
        _overlaps.Clear();
        space.IntersectShape(_standProbe, at, _overlaps, mask);
        foreach (var other in _overlaps)
            if (other != self)
                return false;
        return true;
    }
}
