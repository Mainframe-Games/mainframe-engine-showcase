using System.Numerics;
using MainframeEngine;
using MainframeEngine.Ecs;

namespace Forest;

/// <summary>The pieces that fly out of a cut: each is the very wood that is missing in the trunk, a body of its own that stays where it lands until there are too many.</summary>
internal sealed class Woodchips
{
    /// <summary>How many lie around at most; the oldest goes first.</summary>
    public const int Most = 120;

    private readonly Queue<Entity> _chips = new(Most + 4);

    public int Count => _chips.Count;

    /// <summary>Breaks the wood of a cut into a few pieces along its fibres.</summary>
    public static List<(ArrayMesh Mesh, Vector3 Middle, Vector3 Size)> Split(CutWood piece, AxeCut cut, Material bark, Material wood)
    {
        var chips = new List<(ArrayMesh, Vector3, Vector3)>(3);
        if (piece.Volume < 2e-6f)
            return chips;
        var from = piece.From;
        var part = new float[piece.Wood.Length];
        Span<float> borders = [-1f, -0.2f + 0.16f * (ValleyNoise.Value(cut.Seed, 0.5f, 3) - 0.5f), 0.17f + 0.16f * (ValleyNoise.Value(cut.Seed, 2.5f, 3) - 0.5f), 1f];
        for (var n = 0; n + 1 < borders.Length; n++)
        {
            var (low, high) = (borders[n] * cut.Width, borders[n + 1] * cut.Width);
            var (middle, volume) = (Vector3.Zero, 0f);
            for (var y = 0; y < piece.Size.Y; y++)
                for (var z = 0; z < piece.Size.Z; z++)
                    for (var x = 0; x < piece.Size.X; x++)
                    {
                        var i = (y * piece.Size.Z + z) * piece.Size.X + x;
                        var at = from.PointAt(x + piece.Low.X, y + piece.Low.Y, z + piece.Low.Z);
                        var along = Vector3.Dot(at - cut.Point, cut.Edge) + (ValleyNoise.Value(at.Y * 40f, (at.X + at.Z) * 60f, cut.Seed) - 0.5f) * 0.02f;
                        part[i] = MathF.Min(piece.Wood[i], MathF.Min(along - low, high - along));
                        if (part[i] <= 0f)
                            continue;
                        middle += at;
                        volume++;
                    }

            if (volume < 6f)
                continue;
            middle /= volume;
            var mesh = WoodMesher.Mesh(piece, middle, part);
            if (mesh.IsEmpty)
                continue;
            var whole = mesh.ToMesh(bark, wood);
            chips.Add((whole, middle, whole.Bounds.Max - whole.Bounds.Min));
        }

        return chips;
    }

    /// <summary>Lets the pieces of a blow fly.</summary>
    public void Throw(World world, CutTree tree, List<(ArrayMesh Mesh, Vector3 Middle, Vector3 Size)> chips, Vector3 back, ref ForestRandom random)
    {
        foreach (var (mesh, middle, size) in chips)
        {
            while (_chips.Count >= Most)
                Forget(world, _chips.Dequeue());
            var side = Vector3.Cross(Vector3.UnitY, back);
            var speed = back * random.Range(1.2f, 3.4f) + Vector3.UnitY * random.Range(0.8f, 2.6f) + side * random.Range(-1.6f, 1.6f);
            var chip = world.Spawn(new LocalTransform(tree.ToWorld(middle), tree.Turn), default(GlobalTransform), new MeshInstance(ResourceHandle.Of<Mesh>(mesh)) { GIMode = GIMode.Dynamic },
                new Body3D(MathF.Max(size.X * size.Y * size.Z * 300f, 0.02f)) { Layer = CutTree.MovingLayer, Friction = 0.8f, Bounce = 0.15f, AngularDamping = 1.2f },
                new Collider3D(new BoxShape3D { Size = Vector3.Max(size * 0.72f, new Vector3(0.012f)) }));
            world.Add(chip, new BodyVelocity3D(speed, new Vector3(random.Range(-14f, 14f), random.Range(-14f, 14f), random.Range(-14f, 14f))));
            _chips.Enqueue(chip);
        }
    }

    private static void Forget(World world, Entity chip)
    {
        if (!world.IsAlive(chip))
            return;
        if (world.Read<MeshInstance>(chip).Mesh.Value is { } mesh)
            ResourceHandle.Release(mesh);
        if (world.Read<Collider3D>(chip).Shape.Value is { } shape)
            ResourceHandle.Release(shape);
        world.Despawn(chip);
    }
}
