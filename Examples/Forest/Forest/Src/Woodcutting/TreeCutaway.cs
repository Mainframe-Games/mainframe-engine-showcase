using System.Numerics;
using MainframeEngine;
using MainframeEngine.Trees;

namespace Forest;

/// <summary>One level of detail of a tree without the part of its trunk that is voxels.</summary>
/// <param name="Bark">The rest of the trunk, and the branches.</param>
/// <param name="Leaves">Its leaves, or null.</param>
/// <param name="LeafMaterial">What they are drawn with.</param>
internal readonly record struct TreeCutawayLevel(ArrayMesh Bark, ArrayMesh? Leaves, Material? LeafMaterial);

/// <summary>
/// A tree of the forest made ready for the axe: its own meshes with the lowest metres of the trunk left out (<see cref="TrunkVoxels.Top"/>), the voxels that take their place, and
/// how it stands. Made on a worker when somebody first swings at the tree.
/// </summary>
internal sealed class TreeCutaway
{
    private const int BranchCount = 14;

    private TreeCutaway(TreePlacement place, TrunkVoxels wood, TreeBalance balance, TreeCutawayLevel[] levels, Material bark, (Vector3 From, Vector3 To)[] branches, Aabb crown) =>
        (Place, Wood, Balance, Levels, Bark, Branches, Crown) = (place, wood, balance, levels, bark, branches, crown);

    public TreePlacement Place { get; }

    public TrunkVoxels Wood { get; }

    public TreeBalance Balance { get; }

    public TreeCutawayLevel[] Levels { get; }

    public Material Bark { get; }

    /// <summary>The longest branches, in the tree's space in metres.</summary>
    public (Vector3 From, Vector3 To)[] Branches { get; }

    /// <summary>Around its leaves, in metres.</summary>
    public Aabb Crown { get; }

    /// <summary>Makes a tree ready.</summary>
    /// <param name="species">Its kind.</param>
    /// <param name="place">Where it stands in its forest.</param>
    /// <param name="valueJitter">The forest's own variation of brightness, which the tree keeps when it moves.</param>
    /// <param name="hueJitter">And of hue.</param>
    /// <param name="origin">Where the forest is: each tile of the large land has its own.</param>
    public static TreeCutaway Of(TreeSpecies species, TreePlacement place, float valueJitter, float hueJitter, Vector3 origin = default)
    {
        var tree = species.GetVariant(TreePlacements.VariantOf(place.Position, species.VariantCount)) ?? throw new ArgumentException("The tree has no mesh.", nameof(species));
        var finest = tree.Lods[0].Surfaces[0];
        var wood = TrunkVoxels.Of(finest, place.Scale);
        var tint = InstanceVariation.Tint(place.Position, valueJitter, hueJitter);
        var bark = Tinted(species.ResolveBarkMaterial(tree), tint) ?? new StandardMaterial3D();
        var cut = wood.HeightOf(wood.Height - 1) - wood.Cell * 1.5f;
        var levels = new TreeCutawayLevel[tree.Lods.Length];
        var crown = Aabb.Empty;
        var middle = Vector3.Zero;
        for (var i = 0; i < levels.Length; i++)
        {
            var surfaces = tree.Lods[i].Surfaces;
            var rest = new ArrayMesh();
            rest.AddSurface(AboveCut(surfaces[0], cut / place.Scale));
            ArrayMesh? leaves = null;
            if (surfaces.Count > 1 && surfaces[1].VertexCount > 0)
            {
                leaves = new ArrayMesh();
                leaves.AddSurface(WithoutMaterial(surfaces[1]));
                if (i == 0)
                {
                    foreach (var position in surfaces[1].Positions)
                        middle += position / surfaces[1].VertexCount;
                    crown = new Aabb(leaves.Bounds.Min * place.Scale, leaves.Bounds.Max * place.Scale);
                }
            }

            levels[i] = new TreeCutawayLevel(rest, leaves, Tinted(species.ResolveLeafMaterial(tree, i), tint));
        }

        var rings = wood.Shape.Rings;
        if (crown == Aabb.Empty)
            crown = new Aabb(rings[^1].Centre - Vector3.One, rings[^1].Centre + Vector3.One);
        return new TreeCutaway(place with { Position = origin + place.Position }, wood, new TreeBalance(rings, middle * place.Scale), levels, bark, BranchesOf(finest, place.Scale, wood.HeightOf(wood.Height - 1)), crown);
    }

    /// <summary>What a fallen or falling tree collides with: a hull of the trunk's end, capsules along the trunk and along its longest branches.</summary>
    /// <param name="hinge">Where it broke off.</param>
    /// <param name="centre">The place in the tree that is the shape's origin.</param>
    public CompoundShape3D LogShape(float hinge, Vector3 centre)
    {
        var shapes = new List<Shape3D>();
        var places = new List<Transform3D>();
        var shape = Wood.Shape;
        var top = Wood.HeightOf(Wood.Height - 1);
        var points = new List<Vector3>();
        foreach (var y in (ReadOnlySpan<float>)[hinge + 0.03f, top])
        {
            var layer = shape.LayerAt(y);
            var (middle, radius) = (shape.CentreOf(layer), shape.RadiusOf(layer));
            for (var i = 0; i < 10; i++)
            {
                var (sin, cos) = MathF.SinCos(i * MathF.Tau / 10f);
                points.Add(new Vector3(middle.X + cos * radius, y, middle.Y + sin * radius) - centre);
            }
        }

        shapes.Add(new ConvexPolygonShape3D { Points = [.. points] });
        places.Add(Transform3D.Identity);
        var from = new TrunkShape.Ring(new Vector3(shape.CentreOf(Wood.Height - 1).X, top, shape.CentreOf(Wood.Height - 1).Y), shape.RadiusOf(Wood.Height - 1));
        foreach (var ring in shape.Rings)
        {
            if (ring.Centre.Y < from.Centre.Y + 1.5f && ring != shape.Rings[^1])
                continue;
            AddCapsule(from.Centre, ring.Centre, MathF.Max((from.Radius + ring.Radius) * 0.5f, 0.03f));
            from = ring;
        }

        foreach (var (root, tip) in Branches)
            AddCapsule(root, Vector3.Lerp(root, tip, 0.6f), 0.06f);
        return new CompoundShape3D([.. shapes], [.. places]);

        void AddCapsule(Vector3 a, Vector3 b, float radius)
        {
            var length = Vector3.Distance(a, b);
            if (length < 0.05f)
                return;
            shapes.Add(new CapsuleShape3D { Radius = radius, Height = length + 2f * radius });
            places.Add(Transform3D.FromTrs((a + b) * 0.5f - centre, Turn(Vector3.UnitY, (b - a) / length), Vector3.One));
        }
    }

    /// <summary>The shortest turn from one direction to another.</summary>
    internal static Quaternion Turn(Vector3 from, Vector3 to)
    {
        var dot = Vector3.Dot(from, to);
        if (dot < -0.9999f)
            return Quaternion.CreateFromAxisAngle(MathF.Abs(from.X) < 0.9f ? Vector3.Normalize(Vector3.Cross(from, Vector3.UnitX)) : Vector3.UnitY, MathF.PI);
        return Quaternion.Normalize(new Quaternion(Vector3.Cross(from, to), 1f + dot));
    }

    // The branches that leave the trunk (Custom1 has where), longest first.
    private static (Vector3 From, Vector3 To)[] BranchesOf(MeshSurface bark, float scale, float above)
    {
        var tips = new Dictionary<Vector3, Vector3>();
        if (bark.Custom0.Length == 0 || bark.Custom1.Length == 0)
            return [];
        for (var i = 0; i < bark.VertexCount; i++)
        {
            if (MathF.Abs(bark.Custom0[i].Y - 0.25f) > 0.01f)
                continue;
            var pivot = new Vector3(bark.Custom1[i].X, bark.Custom1[i].Y, bark.Custom1[i].Z);
            if (!tips.TryGetValue(pivot, out var tip) || Vector3.DistanceSquared(bark.Positions[i], pivot) > Vector3.DistanceSquared(tip, pivot))
                tips[pivot] = bark.Positions[i];
        }

        return [.. tips.Where(branch => branch.Key.Y * scale > above).OrderByDescending(static branch => Vector3.DistanceSquared(branch.Key, branch.Value)).Take(BranchCount)
            .Select(branch => (branch.Key * scale, branch.Value * scale))];
    }

    private static Material? Tinted(Material? material, Vector3 tint)
    {
        if (material is null || tint == Vector3.One)
            return material;
        var copy = (Material)material.Duplicate();
        switch (copy)
        {
            case StandardMaterial3D standard:
                standard.AlbedoColor = Times(standard.AlbedoColor, tint);
                break;
            case FoliageMaterial3D foliage:
                foliage.AlbedoColor = Times(foliage.AlbedoColor, tint);
                break;
        }

        return copy;
    }

    private static System.Drawing.Color Times(System.Drawing.Color colour, Vector3 tint)
    {
        return System.Drawing.Color.FromArgb(colour.A, One(colour.R, tint.X), One(colour.G, tint.Y), One(colour.B, tint.Z));
        static int One(byte channel, float factor) => Math.Clamp((int)MathF.Round(channel * MathF.Pow(factor, 1f / 2.2f)), 0, 255); // the factor is of linear light
    }

    private static MeshSurface WithoutMaterial(MeshSurface of) => new(of.Positions, of.Normals, of.UVs, of.Indices)
    {
        Colors = of.Colors,
        Custom0 = of.Custom0,
        Custom1 = of.Custom1,
        Custom2 = of.Custom2,
    };

    // Everything but the trunk below a height; triangles that go through it are cut there.
    private static MeshSurface AboveCut(MeshSurface bark, float height)
    {
        var vertices = new VertexLists(bark);
        var indices = new List<int>(bark.Indices.Length);
        Span<int> corners = stackalloc int[4];
        for (var i = 0; i < bark.Indices.Length; i += 3)
        {
            var triangle = bark.Indices.AsSpan(i, 3);
            var trunk = bark.Custom0.Length == 0 || (bark.Custom0[triangle[0]].Y == 0f && bark.Custom0[triangle[1]].Y == 0f && bark.Custom0[triangle[2]].Y == 0f);
            if (!trunk || (Above(triangle[0]) && Above(triangle[1]) && Above(triangle[2])))
            {
                indices.AddRange(triangle);
                continue;
            }

            var count = 0;
            for (var c = 0; c < 3; c++)
            {
                var (a, b) = (triangle[c], triangle[(c + 1) % 3]);
                if (Above(a))
                    corners[count++] = a;
                if (Above(a) != Above(b))
                    corners[count++] = vertices.Between(a, b, (height - bark.Positions[a].Y) / (bark.Positions[b].Y - bark.Positions[a].Y));
            }

            for (var c = 2; c < count; c++)
                indices.AddRange([corners[0], corners[c - 1], corners[c]]);
        }

        return vertices.Build(indices);

        bool Above(int vertex) => bark.Positions[vertex].Y >= height;
    }

    private sealed class VertexLists(MeshSurface of)
    {
        private readonly List<Vector3> _positions = [.. of.Positions], _normals = [.. of.Normals];
        private readonly List<Vector2> _uvs = [.. of.UVs];
        private readonly List<Vector4> _custom0 = [.. of.Custom0], _custom1 = [.. of.Custom1], _custom2 = [.. of.Custom2];

        public int Between(int a, int b, float t)
        {
            _positions.Add(Vector3.Lerp(_positions[a], _positions[b], t));
            _normals.Add(Vector3.Normalize(Vector3.Lerp(_normals[a], _normals[b], t)));
            _uvs.Add(Vector2.Lerp(_uvs[a], _uvs[b], t));
            Mix(_custom0);
            Mix(_custom1);
            Mix(_custom2);
            return _positions.Count - 1;

            void Mix(List<Vector4> list)
            {
                if (list.Count > 0)
                    list.Add(Vector4.Lerp(list[a], list[b], t));
            }
        }

        public MeshSurface Build(List<int> indices) => new([.. _positions], [.. _normals], [.. _uvs], [.. indices])
        {
            Custom0 = [.. _custom0],
            Custom1 = [.. _custom1],
            Custom2 = [.. _custom2],
        };
    }
}
