using System.Numerics;
using MainframeEngine;
using MainframeEngine.Ecs;

namespace Neon;

/// <summary>
/// Motorised venetian blinds over a stretch of the window wall: a row of <see cref="Slat"/>s hanging from this entity (the top of the window). Closed, the slats hang flat and spread
/// down; open, they turn level and stack up under the head rail. They follow the <see cref="Appliance"/> of a wall panel (on = open).
/// </summary>
/// <param name="panel">The entity with the <see cref="Appliance"/>.</param>
[Component]
public struct Blinds(Entity panel) : IEntityReferences
{
    internal const float SlatPitch = 0.07f;
    internal const float StackPitch = 0.012f;

    /// <summary>The entity with the <see cref="Appliance"/>; without one they stay open.</summary>
    public Entity Panel = panel;

    /// <summary>Seconds for a full open or close.</summary>
    public float Seconds = 3.5f;

    /// <summary>The move, 0 (closed) to 1 (open).</summary>
    public float Openness = 1f;

    public void VisitEntities(EntityVisitor visitor) => visitor.Visit(ref Panel);
}

/// <summary>One slat of <see cref="Blinds"/>, attached to them.</summary>
/// <param name="index">Which from the top.</param>
[Component]
public struct Slat(int index)
{
    /// <summary>Which from the top.</summary>
    public int Index = index;

    internal float At = -1f;
}

/// <summary>Moves the <see cref="Blinds"/>.</summary>
public static partial class BlindsSystems
{
    /// <summary>Spawns blinds <paramref name="width"/> metres wide that hang <paramref name="drop"/> metres when closed.</summary>
    public static Entity Spawn(World world, Entity parent, Vector3 top, float width, float drop, Entity panel, Material material)
    {
        var look = ResourceHandle.Of(material);
        var blinds = world.Spawn(new LocalTransform(top), default(GlobalTransform), new Parent(parent), new Blinds(panel));
        world.Spawn(new LocalTransform(new Vector3(0f, -0.025f, 0f)), default(GlobalTransform), new Parent(blinds),
            new MeshInstance(ResourceHandle.Of<Mesh>(new BoxMesh { Size = new Vector3(width + 0.04f, 0.05f, 0.06f) }), look));
        var mesh = ResourceHandle.Of<Mesh>(new BoxMesh { Size = new Vector3(width, 0.004f, Blinds.SlatPitch * 1.08f) });
        for (var i = 0; i < Math.Max(2, (int)(drop / Blinds.SlatPitch)); i++)
            world.Spawn(new LocalTransform(), default(GlobalTransform), new Parent(blinds), new Slat(i), new MeshInstance(mesh, look) { GIMode = GIMode.Disabled }); // they move
        return blinds;
    }

    [System]
    [After(typeof(ApplianceSystems), "Use")]
    private static void Run(ref Blinds blinds, Lookup<Appliance> panels, Res<ScheduleTime> time)
    {
        var target = !panels.TryGet(blinds.Panel, out var panel) || panel.IsOn ? 1f : 0f;
        if (blinds.Openness != target)
            blinds.Openness = Ease.Toward(blinds.Openness, target, time.Value.Delta / MathF.Max(blinds.Seconds, 1e-3f));
    }

    [System]
    [After(typeof(BlindsSystems), nameof(Run))]
    private static void Place(ref Slat slat, in Parent blinds, ref LocalTransform place, Lookup<Blinds> all)
    {
        if (!all.TryGet(blinds.Value, out var of) || slat.At == of.Openness)
            return;
        slat.At = of.Openness;
        // Closed: hanging (turned 80° from level, nearly flat against the glass) and spread; open: level and stacked.
        var e = Ease.Smooth(of.Openness);
        place.Translation = new Vector3(0f, -0.06f - slat.Index * float.Lerp(Blinds.SlatPitch, Blinds.StackPitch, e), 0f);
        place.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitX, float.DegreesToRadians(80f * (1f - e)));
    }
}
