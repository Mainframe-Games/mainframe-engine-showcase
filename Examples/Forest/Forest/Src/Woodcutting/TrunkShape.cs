using System.Numerics;
using MainframeEngine;

namespace Forest;

/// <summary>A point on the bark: where, which way it faces, and what the bark's mesh has there.</summary>
internal readonly record struct BarkPoint(Vector3 Position, Vector3 Normal, Vector2 Uv, Vector4 Wind);

/// <summary>
/// The bark of the lowest metres of a tree as cross-sections: one outline for every layer of voxels, traced along the edges of the tree's own mesh, so that what is made of the
/// voxels lies exactly on the trunk that was drawn before. In the tree's space, in metres.
/// </summary>
internal sealed class TrunkShape
{
    /// <summary>One ring of the trunk's mesh.</summary>
    /// <param name="Centre">Its middle.</param>
    /// <param name="Radius">How thick the trunk is there.</param>
    public readonly record struct Ring(Vector3 Centre, float Radius);

    private readonly BarkPoint[] _points; // Sides + 1 for each layer; the last is the first again, one turn of the texture on
    private readonly Vector2[] _centres;
    private readonly float[] _radii;

    /// <param name="bark">The bark of the tree's finest level (surface 0).</param>
    /// <param name="scale">The size of the tree.</param>
    /// <param name="bottom">The height of the first layer.</param>
    /// <param name="step">The height between two.</param>
    /// <param name="layers">How many.</param>
    public TrunkShape(MeshSurface bark, float scale, float bottom, float step, int layers)
    {
        (Bottom, Step, Layers) = (bottom, step, layers);
        var positions = bark.Positions;
        var uvs = bark.UVs;
        Sides = 1;
        while (Sides + 1 < uvs.Length && uvs[Sides + 1].X > uvs[Sides].X)
            Sides++;
        Wraps = uvs[Sides].X;
        Rings = RingsOf(bark, scale);

        var row = Sides + 1;
        _points = new BarkPoint[layers * row];
        _centres = new Vector2[layers];
        _radii = new float[layers];
        for (var side = 0; side < row; side++)
        {
            var ring = 0;
            for (var layer = 0; layer < layers; layer++)
            {
                var y = bottom + layer * step;
                while (ring + 2 < Rings.Length && positions[(ring + 1) * row + side].Y * scale < y)
                    ring++;
                var (a, b) = (ring * row + side, (ring + 1) * row + side);
                var rise = positions[b].Y - positions[a].Y;
                var t = rise > 1e-5f ? Math.Clamp((y / scale - positions[a].Y) / rise, 0f, 1f) : 0f;
                _points[layer * row + side] = new BarkPoint(
                    (Vector3.Lerp(positions[a], positions[b], t) * scale) with { Y = y },
                    Vector3.Normalize(Vector3.Lerp(bark.Normals[a], bark.Normals[b], t)),
                    Vector2.Lerp(uvs[a], uvs[b], t),
                    bark.Custom0.Length > 0 ? Vector4.Lerp(bark.Custom0[a], bark.Custom0[b], t) : default);
            }
        }

        for (var layer = 0; layer < layers; layer++)
        {
            var outline = _points.AsSpan(layer * row, Sides);
            var centre = Vector2.Zero;
            foreach (ref readonly var point in outline)
                centre += Flat(point.Position) / Sides;
            _centres[layer] = centre;
            foreach (ref readonly var point in outline)
                _radii[layer] += Vector2.Distance(Flat(point.Position), centre) / Sides;
        }

        foreach (ref readonly var point in _points.AsSpan())
            Reach = MathF.Max(Reach, MathF.Max(MathF.Abs(point.Position.X), MathF.Abs(point.Position.Z)));
    }

    public float Bottom { get; }

    public float Step { get; }

    public int Layers { get; }

    /// <summary>Corners of an outline.</summary>
    public int Sides { get; }

    /// <summary>How often the bark's texture goes round.</summary>
    public float Wraps { get; }

    /// <summary>The farthest the bark is from the tree's axis, along X or Z.</summary>
    public float Reach { get; }

    /// <summary>The trunk's rings from the ground to its end.</summary>
    public Ring[] Rings { get; }

    /// <summary>The middle of a layer.</summary>
    public Vector2 CentreOf(int layer) => _centres[Math.Clamp(layer, 0, Layers - 1)];

    /// <summary>The mean radius of a layer.</summary>
    public float RadiusOf(int layer) => _radii[Math.Clamp(layer, 0, Layers - 1)];

    /// <summary>The layer nearest to a height.</summary>
    public int LayerAt(float y) => Math.Clamp((int)MathF.Round((y - Bottom) / Step), 0, Layers - 1);

    /// <summary>How deep under the bark a point of a layer is; negative outside.</summary>
    public float DepthAt(int layer, Vector2 at)
    {
        var row = _points.AsSpan(layer * (Sides + 1), Sides + 1);
        var nearest = float.MaxValue;
        var inside = false;
        for (var i = 0; i < Sides; i++)
        {
            var (a, b) = (Flat(row[i].Position), Flat(row[i + 1].Position));
            nearest = MathF.Min(nearest, Vector2.DistanceSquared(at, Nearest(a, b, at, out _)));
            if (a.Y > at.Y != b.Y > at.Y && at.X < (b.X - a.X) * (at.Y - a.Y) / (b.Y - a.Y) + a.X)
                inside = !inside;
        }

        return inside ? MathF.Sqrt(nearest) : -MathF.Sqrt(nearest);
    }

    /// <summary>The bark nearest to a point beside it, at the same height.</summary>
    public BarkPoint OnBark(Vector3 near)
    {
        var height = Math.Clamp((near.Y - Bottom) / Step, 0f, Layers - 1);
        var layer = Math.Min((int)height, Layers - 2);
        var up = height - layer;
        var row = Sides + 1;
        var lower = _points.AsSpan(layer * row, row);
        var upper = _points.AsSpan((layer + 1) * row, row);
        var at = Flat(near);
        var (best, side, along) = (float.MaxValue, 0, 0f);
        for (var i = 0; i < Sides; i++)
        {
            var a = Flat(Vector3.Lerp(lower[i].Position, upper[i].Position, up));
            var b = Flat(Vector3.Lerp(lower[i + 1].Position, upper[i + 1].Position, up));
            var distance = Vector2.DistanceSquared(at, Nearest(a, b, at, out var t));
            if (distance < best)
                (best, side, along) = (distance, i, t);
        }

        return Mix(Mix(lower[side], lower[side + 1], along), Mix(upper[side], upper[side + 1], along), up);
    }

    private static BarkPoint Mix(in BarkPoint a, in BarkPoint b, float t) => new(
        Vector3.Lerp(a.Position, b.Position, t), Vector3.Normalize(Vector3.Lerp(a.Normal, b.Normal, t)), Vector2.Lerp(a.Uv, b.Uv, t), Vector4.Lerp(a.Wind, b.Wind, t));

    private static Vector2 Nearest(Vector2 a, Vector2 b, Vector2 at, out float t)
    {
        var way = b - a;
        t = Math.Clamp(Vector2.Dot(at - a, way) / MathF.Max(way.LengthSquared(), 1e-12f), 0f, 1f);
        return a + way * t;
    }

    private static Vector2 Flat(Vector3 v) => new(v.X, v.Z);

    /// <summary>The rings of the trunk: they are the first of the bark, each as many corners as the first one, as long as each stands above the one before.</summary>
    private static Ring[] RingsOf(MeshSurface bark, float scale)
    {
        var sides = 1;
        while (sides + 1 < bark.UVs.Length && bark.UVs[sides + 1].X > bark.UVs[sides].X)
            sides++;
        var rings = new List<Ring>();
        for (var first = 0; first + sides < bark.VertexCount; first += sides + 1)
        {
            if (bark.UVs[first].X != 0f || bark.UVs[first + sides].X != bark.UVs[sides].X)
                break;
            var centre = Vector3.Zero;
            for (var i = 0; i < sides; i++)
                centre += bark.Positions[first + i] / sides;
            var radius = 0f;
            for (var i = 0; i < sides; i++)
                radius += Vector3.Distance(bark.Positions[first + i], centre) / sides;
            if (rings.Count > 0 && (centre.Y * scale < rings[^1].Centre.Y + 1e-3f || !float.IsFinite(radius)))
                break;
            rings.Add(new Ring(centre * scale, radius * scale));
        }

        return rings.Count >= 2 ? [.. rings] : throw new ArgumentException("The bark has no trunk.", nameof(bark));
    }
}
