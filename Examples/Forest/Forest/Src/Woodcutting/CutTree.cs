using System.Numerics;
using MainframeEngine;
using MainframeEngine.Ecs;

namespace Forest;

/// <summary>What became of a tree that somebody chops.</summary>
public enum CutTreeState
{
    /// <summary>It stands on what is left of its trunk.</summary>
    Standing,

    /// <summary>It broke, and falls.</summary>
    Falling,

    /// <summary>It lies still.</summary>
    Down,
}

/// <summary>What a blow came to, worked out beside the game's frames.</summary>
/// <param name="Slabs">The slabs of the trunk that changed, with their new meshes.</param>
/// <param name="Chips">What flies away: meshes with their middle, in the tree's space.</param>
/// <param name="Footing">How the tree stands now.</param>
/// <param name="Felled">When it broke: the stump, the log and what they collide with.</param>
internal sealed record BlowResult(List<(int Slab, ArrayMesh? Mesh)> Slabs, List<(ArrayMesh Mesh, Vector3 Middle, Vector3 Size)> Chips, TreeFooting Footing, FelledParts? Felled);

/// <summary>The two parts of a tree that broke.</summary>
internal sealed record FelledParts(TrunkVoxels Stump, TrunkVoxels Log, ArrayMesh?[] StumpSlabs, ArrayMesh?[] LogSlabs, Shape3D? StumpShape, Shape3D LogShape, float Mass, Vector3 Centre, float NotchAngle);

/// <summary>A tree that was taken out of the forest because an axe hit it: its own entities, its voxels, and its way down.</summary>
internal sealed class CutTree
{
    /// <summary>Layers of voxels in one mesh: a blow makes two or three of these new.</summary>
    public const int SlabLayers = 14;

    /// <summary>On this layer is what moves and must not push the player: falling trees and chips.</summary>
    public const uint MovingLayer = 1 << 5;

    // How fast the sway takes a tree over its hinge, rad/s, and from which lean on its weight alone does the rest.
    private const float LeanSpeed = 0.09f, OwnWeight = 0.12f;

    /// <summary>Kilograms in a m³ of the log that the water carries: fresh wood, with branches that hold air between them.</summary>
    private const float Density = 650f;

    /// <summary>Places along the trunk that can splash.</summary>
    public const int SplashPlaces = 7;

    private readonly Entity[] _slabs;
    private readonly TreeCutaway _tree;
    private readonly Material _wood;
    private Entity _solid, _joint;
    private Vector3 _centre;
    private float _still, _release, _hinge;
    private int _wet; // a bit for each place that is under water

    /// <summary>Puts the tree where the forest had it.</summary>
    public CutTree(World world, TreeCutaway tree, ArrayMesh?[] slabs, Material wood)
    {
        (_tree, _wood, Wood) = (tree, wood, tree.Wood);
        Turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, tree.Place.Yaw);
        Root = world.Spawn(new LocalTransform(tree.Place.Position, Turn), default(GlobalTransform));
        ReadOnlySpan<float> ends = [40f, 90f, 0f];
        for (var i = 0; i < tree.Levels.Length; i++)
        {
            var range = new VisibilityRange(i == 0 ? 0f : ends[i - 1], i == tree.Levels.Length - 1 ? 0f : ends[i]);
            var level = tree.Levels[i];
            Part(level.Bark, tree.Bark);
            if (level.Leaves is { } leaves)
                Part(leaves, level.LeafMaterial);

            void Part(ArrayMesh mesh, Material? material)
            {
                var part = world.Spawn(new LocalTransform(Vector3.Zero, Quaternion.Identity, new Vector3(tree.Place.Scale)), default(GlobalTransform), new Parent(Root),
                    new MeshInstance(ResourceHandle.Of<Mesh>(mesh), material is null ? default : ResourceHandle.Of(material)) { GIMode = GIMode.Dynamic });
                world.Add(part, range);
            }
        }

        _slabs = Array.ConvertAll(slabs, mesh => Slab(world, Root, mesh));
        var radius = Wood.Shape.RadiusOf(Wood.Shape.LayerAt(1f));
        _solid = world.Spawn(new LocalTransform(tree.Place.Position + Vector3.Transform(new Vector3(Wood.Shape.CentreOf(0).X, 2f, Wood.Shape.CentreOf(0).Y), Turn)), new Body3D(BodyMode.Static),
            new Collider3D(new CylinderShape3D { Radius = radius, Height = 4f }));
    }

    public CutTreeState State { get; private set; }

    /// <summary>The tree, and after its fall the log.</summary>
    public Entity Root { get; }

    public Entity Stump { get; private set; }

    /// <summary>The wood that can be cut: the trunk while the tree stands.</summary>
    public TrunkVoxels Wood { get; }

    public Quaternion Turn { get; }

    public Vector3 Place => _tree.Place.Position;

    public TreeFooting Footing { get; set; }

    public Aabb Crown => _tree.Crown;

    public TreeCutaway Tree => _tree;

    /// <summary>Kilograms that fell.</summary>
    public float Mass { get; private set; }

    /// <summary>The way it falls, in the world.</summary>
    public Vector3 Falls { get; private set; }

    /// <summary>Seconds since it broke.</summary>
    public float Falling { get; private set; }

    /// <summary>How often its fall was heard to hit something.</summary>
    public int Crashes { get; set; }

    /// <summary>How often its fall into water was heard.</summary>
    public int Splashes { get; set; }

    /// <summary>The level way of the trunk, from the broken end to the tip.</summary>
    public Vector3 LiesAlong(World world)
    {
        var along = Vector3.Transform(Vector3.UnitY, world.Read<LocalTransform>(Root).Rotation) with { Y = 0f };
        return along.LengthSquared() > 1e-4f ? Vector3.Normalize(along) : Falls;
    }

    /// <summary>It lies or drifts in water.</summary>
    public bool IsAfloat(World world) => State != CutTreeState.Standing && world.Read<Floating3D>(Root).Submerged > 0.02f;

    /// <summary>Whether a place of the trunk went under water since the last call.</summary>
    /// <param name="world">The world.</param>
    /// <param name="place">0 at the broken end to <see cref="SplashPlaces"/> − 1 near the tip.</param>
    /// <param name="at">Where, on the surface.</param>
    /// <param name="speed">How fast it went down, m/s.</param>
    public bool Dips(World world, int place, out Vector3 at, out float speed)
    {
        var along = new Vector3(0f, float.Lerp(_hinge + 0.3f, Crown.Max.Y * 0.88f, place / (SplashPlaces - 1f)), 0f);
        at = OnLog(world, along);
        ref readonly var velocity = ref world.Read<BodyVelocity3D>(Root);
        speed = -(velocity.Linear + Vector3.Cross(velocity.Angular, at - world.Read<LocalTransform>(Root).Translation)).Y;
        var radius = world.Read<Floating3D>(Root).Radius;
        var isWet = world.Resource<WaterQueries>().TrySample(at, out var water) && water.ColumnDepth > 0.08f && at.Y - radius < water.SurfaceHeight;
        var was = (_wet & (1 << place)) != 0;
        _wet = isWet ? _wet | (1 << place) : _wet & ~(1 << place);
        at.Y = water.SurfaceHeight;
        return isWet && !was;
    }

    /// <summary>How far the trunk leans from where it stood, radians.</summary>
    public static float Lean(in LocalTransform log) => MathF.Acos(Math.Clamp(Vector3.Transform(Vector3.UnitY, log.Rotation).Y, -1f, 1f));

    /// <summary>A place or a direction in the tree's space.</summary>
    public Vector3 ToTree(Vector3 at) => Vector3.Transform(at - Place, Quaternion.Conjugate(Turn));

    public Vector3 ToWorld(Vector3 at) => Vector3.Transform(at, Turn) + Place;

    /// <summary>Where a place of the tree is now that it falls or lies.</summary>
    public Vector3 OnLog(World world, Vector3 at)
    {
        ref readonly var log = ref world.Read<LocalTransform>(Root);
        return Vector3.Transform(at - _centre, log.Rotation) + log.Translation;
    }

    /// <summary>Works out a blow: slow, for a worker. Nobody else may touch the voxels meanwhile.</summary>
    public static BlowResult Work(TreeCutaway tree, in AxeCut cut, TreeFooting before, Material wood)
    {
        var piece = tree.Wood.Cut(cut);
        var footing = tree.Balance.Weigh(tree.Wood, before);
        if (footing.Load < 1f && !tree.Wood.HoldsTogether())
            footing = footing with { Load = float.PositiveInfinity };
        var chips = Woodchips.Split(piece, cut, tree.Bark, wood);
        var slabs = new List<(int, ArrayMesh?)>();
        if (footing.Load < 1f)
        {
            var (from, to) = piece.Layers;
            for (var slab = Math.Max(from - 1, 0) / SlabLayers; slab <= Math.Min(to + 1, tree.Wood.Height - 1) / SlabLayers; slab++)
                slabs.Add((slab, MeshOf(tree.Wood, slab, tree.Bark, wood)));
            return new BlowResult(slabs, chips, footing, null);
        }

        var hinge = tree.Wood.HeightOf(footing.Layer);
        var (stump, log) = tree.Wood.Split(footing.Layer, footing.Falls, cut.Seed);
        var (mass, centre) = tree.Balance.From(hinge);
        return new BlowResult(slabs, chips, footing, new FelledParts(stump, log, MeshAll(stump, tree.Bark, wood), MeshAll(log, tree.Bark, wood), StumpShapeOf(tree.Wood, hinge - 0.1f), tree.LogShape(hinge, centre),
            mass, centre, tree.Wood.NotchAngle(footing.Layer, footing.Hinge, footing.Falls)));
    }

    /// <summary>The meshes of all slabs.</summary>
    public static ArrayMesh?[] MeshAll(TrunkVoxels trunk, Material bark, Material wood)
    {
        var meshes = new ArrayMesh?[(trunk.Height + SlabLayers - 1) / SlabLayers];
        Parallel.For(0, meshes.Length, slab => meshes[slab] = MeshOf(trunk, slab, bark, wood));
        return meshes;
    }

    /// <summary>Shows a slab's new mesh.</summary>
    public void Show(World world, int slab, ArrayMesh? mesh)
    {
        ref var look = ref world.Get<MeshInstance>(_slabs[slab]);
        if (look.Mesh.Value is { } old)
            ResourceHandle.Release(old);
        look.Mesh = mesh is null ? default : ResourceHandle.Of<Mesh>(mesh);
        look.Visible = mesh is not null;
    }

    /// <summary>The tree breaks off its stump: it hinges on the last wood until the notch closes.</summary>
    public void Fall(World world, FelledParts parts)
    {
        State = CutTreeState.Falling;
        Mass = parts.Mass;
        Falls = Vector3.Transform(new Vector3(Footing.Falls.X, 0f, Footing.Falls.Y), Turn);
        world.Hierarchy.Despawn(_solid);
        for (var i = 0; i < parts.LogSlabs.Length; i++)
            Show(world, i, parts.LogSlabs[i]);
        Stump = world.Spawn(new LocalTransform(Place, Turn), default(GlobalTransform), new Body3D(BodyMode.Static));
        if (parts.StumpShape is { } shape)
            world.Add(Stump, new Collider3D(shape));
        foreach (var mesh in parts.StumpSlabs)
            if (mesh is not null)
                Slab(world, Stump, mesh);

        // A body turns about its origin, so that goes to the middle of the weight, and everything on it stays where it is.
        _centre = parts.Centre;
        world.Get<LocalTransform>(Root).Translation = ToWorld(_centre);
        foreach (var part in world.Hierarchy.ChildrenOf(Root))
            world.Get<LocalTransform>(part).Translation -= _centre;
        var axis = Vector3.Cross(Vector3.UnitY, Falls);
        world.Add(Root, new Body3D(parts.Mass)
        {
            Layer = MovingLayer,
            LinearDamping = 0.03f,
            AngularDamping = 0.12f, // the crown drags through the air
            Friction = 0.6f,
            ReportsContacts = true,
            Continuous = true,
            CanSleep = false, // it starts so slowly that it would fall asleep on its feet
        });
        world.Add(Root, new Collider3D(parts.LogShape));
        world.Add(Root, new BodyVelocity3D(default, axis * 0.07f));
        _hinge = Wood.HeightOf(Footing.Layer);
        var length = Crown.Max.Y * 0.88f - _hinge;
        world.Add(Root, new Floating3D(new Vector3(0f, _hinge, 0f) - _centre, new Vector3(0f, _hinge + length, 0f) - _centre, MathF.Sqrt(parts.Mass / (Density * MathF.PI * length)))
        {
            Drag = 4f, // the crown
        });
        var hinge = ToWorld(new Vector3(Footing.Hinge.X, Wood.HeightOf(Footing.Layer), Footing.Hinge.Y));
        _joint = world.Spawn(new LocalTransform(hinge, TreeCutaway.Turn(Vector3.UnitZ, axis)), new BodyJoint3D(Root, Stump, JointKind3D.Hinge)
        {
            Axis = new JointAxis().WithMotor(-LeanSpeed, parts.Mass * 9.81f * 0.3f), // the sway that broke it takes it over the hinge
        });
        _release = Math.Clamp(parts.NotchAngle, 0.14f, 1.1f);
    }

    /// <summary>One frame of its way down.</summary>
    public void Update(World world, float delta)
    {
        if (State != CutTreeState.Falling)
            return;
        Falling += delta;
        if (!_joint.IsNull)
        {
            var lean = Lean(world.Read<LocalTransform>(Root));
            if (lean > OwnWeight)
                world.Get<BodyJoint3D>(_joint).Axis = new JointAxis();
            if (lean > _release || (lean > OwnWeight && _still > 0.4f))
            {
                world.Despawn(_joint); // the notch has closed, or the crown lies on something: the last fibres tear
                _joint = default;
                _still = 0f;
                world.Get<Body3D>(Root).CanSleep = true;
            }
        }

        ref readonly var velocity = ref world.Read<BodyVelocity3D>(Root);
        _still = velocity.Sleeping || (velocity.Linear.Length() < 0.05f && velocity.Angular.Length() < 0.02f) ? _still + delta : 0f;
        var afloat = IsAfloat(world);
        if (Falling < 3f || (!velocity.Sleeping && _still < 1.5f && !(afloat && Falling > 12f))) // what drifts is never still
            return;
        State = CutTreeState.Down;
        ref var body = ref world.Get<Body3D>(Root);
        body.Layer = CollisionLayers.Default; // now one can climb over it
        (body.LinearDamping, body.AngularDamping) = afloat ? (0.05f, 0.2f) : (0.6f, 0.8f); // the water does that itself
        body.CanSleep = true;
        if (!_joint.IsNull)
            world.Despawn(_joint);
        _joint = default;
    }

    private static ArrayMesh? MeshOf(TrunkVoxels trunk, int slab, Material bark, Material wood)
    {
        var mesh = WoodMesher.Mesh(trunk, slab * SlabLayers, Math.Min((slab + 1) * SlabLayers, trunk.Height));
        return mesh.IsEmpty ? null : mesh.ToMesh(bark, wood);
    }

    private static Entity Slab(World world, Entity on, ArrayMesh? mesh) => world.Spawn(new LocalTransform(), default(GlobalTransform), new Parent(on),
        new MeshInstance(mesh is null ? default : ResourceHandle.Of<Mesh>(mesh)) { Visible = mesh is not null, GIMode = GIMode.Dynamic });

    private static Shape3D? StumpShapeOf(TrunkVoxels wood, float top)
    {
        if (top < 0.15f)
            return null;
        var points = new Vector3[20];
        for (var i = 0; i < points.Length; i++)
        {
            var y = i < 10 ? TrunkVoxels.Bottom : top;
            var layer = wood.Shape.LayerAt(MathF.Max(y, 0.3f)); // not the flare of the roots
            var (sin, cos) = MathF.SinCos(i % 10 * MathF.Tau / 10f);
            points[i] = new Vector3(wood.Shape.CentreOf(layer).X + cos * wood.Shape.RadiusOf(layer), y, wood.Shape.CentreOf(layer).Y + sin * wood.Shape.RadiusOf(layer));
        }

        return new ConvexPolygonShape3D { Points = points };
    }
}
