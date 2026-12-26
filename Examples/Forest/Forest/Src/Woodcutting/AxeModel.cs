using System.Numerics;
using MainframeEngine;

namespace Forest;

/// <summary>Where the axe is held: the hand on it, and its turn. In the axe's own space the haft goes up along +Y and the edge looks along −Z.</summary>
internal readonly record struct AxePose(Vector3 Grip, Quaternion Turn)
{
    /// <summary>The axe held at <paramref name="grip"/> with its haft along <paramref name="haft"/> and its edge towards <paramref name="blade"/>.</summary>
    public static AxePose Of(Vector3 grip, Vector3 haft, Vector3 blade)
    {
        var up = Vector3.Normalize(haft);
        var back = -Vector3.Normalize(blade - up * Vector3.Dot(blade, up));
        return new AxePose(grip, new Basis(Vector3.Cross(up, back), up, back).GetRotation());
    }

    /// <summary>The axe with the middle of its edge at a point.</summary>
    public static AxePose WithEdgeAt(Vector3 edge, Vector3 haft, Vector3 blade)
    {
        var pose = Of(default, haft, blade);
        return pose with { Grip = edge - Vector3.Transform(AxeModel.Edge, pose.Turn) };
    }

    public static AxePose Lerp(in AxePose a, in AxePose b, float t) => new(Vector3.Lerp(a.Grip, b.Grip, t), Quaternion.Slerp(a.Turn, b.Turn, t));
}

/// <summary>
/// A felling axe, made in code as everything of the Forest that is not a photograph is: a haft of ash that swells to a fawn's foot, and a forged head with a curved edge. The
/// shader (<c>Assets/Shaders/axe.slang</c>) finds grain, forge scale and the ground edge from the place in the axe that each vertex carries.
/// </summary>
internal static class AxeModel
{
    /// <summary>The middle of the edge.</summary>
    public static readonly Vector3 Edge = new(0f, 0.62f, -0.125f);

    private const float HeadHeight = 0.62f;

    public static ArrayMesh Create(Material material)
    {
        var mesh = new ArrayMesh();
        var parts = new Parts();
        Haft(parts);
        Head(parts);
        mesh.AddSurface(parts.Build(material));
        return mesh;
    }

    private static void Haft(Parts parts)
    {
        const int around = 20;
        const int smooth = 4;
        var rows = (s_haft.Length - 1) * smooth + 1;
        parts.Grid(rows, around + 1, 0f, (row, side) =>
        {
            // Between the stations the shape is a curve, not a kink.
            var at = Math.Min((float)row / smooth, s_haft.Length - 1.001f);
            var i = (int)at;
            var t = at - i;
            var (a, b, c, d) = (s_haft[Math.Max(i - 1, 0)], s_haft[i], s_haft[i + 1], s_haft[Math.Min(i + 2, s_haft.Length - 1)]);
            var p = i is 0 or >= 11 ? Vector4.Lerp(b, c, t) : Curve(a, b, c, d, t);
            var (sin, cos) = MathF.SinCos(side * MathF.Tau / around);
            return new Vector3(cos * p.Z, p.X, p.Y + sin * p.W);
        });
    }

    // From the fawn's foot to the wedge in the eye: height, how far back, half its width, half its depth.
    private static readonly Vector4[] s_haft =
    [
        new(-0.235f, 0.030f, 0.002f, 0.004f), new(-0.232f, 0.029f, 0.012f, 0.020f), new(-0.215f, 0.025f, 0.0150f, 0.0255f), new(-0.19f, 0.017f, 0.0145f, 0.0235f),
        new(-0.15f, 0.007f, 0.0135f, 0.0190f), new(-0.08f, -0.001f, 0.0130f, 0.0175f), new(0.02f, -0.004f, 0.0130f, 0.0172f), new(0.14f, -0.002f, 0.0132f, 0.0176f),
        new(0.28f, 0.003f, 0.0136f, 0.0186f), new(0.42f, 0.005f, 0.0138f, 0.0200f), new(0.53f, 0.003f, 0.0136f, 0.0215f), new(0.585f, 0.001f, 0.0125f, 0.0225f),
        new(0.655f, 0f, 0.0120f, 0.0225f), new(0.660f, 0f, 0.0110f, 0.0215f), new(0.660f, 0f, 0.0004f, 0.0004f),
    ];

    private static Vector4 Curve(Vector4 a, Vector4 b, Vector4 c, Vector4 d, float t) =>
        0.5f * (2f * b + (c - a) * t + (2f * a - 5f * b + 4f * c - d) * (t * t) + (3f * b - a - 3f * c + d) * (t * t * t));

    // The head from poll to edge: how far along −Z, half its thickness, and how far it reaches up and down from the haft's middle.
    private static readonly (float Z, float Thick, float Up, float Down)[] s_head =
    [
        (0.046f, 0.0150f, 0.030f, 0.030f), (0.043f, 0.0175f, 0.033f, 0.033f), (0.028f, 0.0190f, 0.031f, 0.031f), (0.012f, 0.0200f, 0.030f, 0.030f), (-0.006f, 0.0200f, 0.029f, 0.030f),
        (-0.024f, 0.0185f, 0.028f, 0.030f), (-0.042f, 0.0145f, 0.029f, 0.033f), (-0.060f, 0.0110f, 0.032f, 0.039f), (-0.080f, 0.0078f, 0.038f, 0.047f), (-0.098f, 0.0050f, 0.044f, 0.055f),
        (-0.110f, 0.0032f, 0.048f, 0.060f), (-0.125f, 0.0003f, 0.052f, 0.065f),
    ];

    private static void Head(Parts parts)
    {
        const int across = 12;
        for (var cheek = -1; cheek <= 1; cheek += 2)
        {
            var sign = cheek;
            parts.Grid(s_head.Length, across + 1, 1f, (row, step) => Face(row, step / (float)across * 2f - 1f, sign), turned: sign < 0);
            var end = cheek; // the top and the underside
            parts.Grid(s_head.Length, 5, 1f, (row, step) => Face(row, end, step / 2f - 1f), turned: end > 0);
        }

        parts.Grid(2, across + 1, 1f, (row, step) => Face(0, step / (float)across * 2f - 1f, row * 2f - 1f), turned: false); // the poll

        // v: −1 at the bottom, 1 at the top; side: −1 to 1 through the thickness.
        static Vector3 Face(int row, float v, float side)
        {
            var (z, thick, up, down) = s_head[row];
            var forward = Math.Clamp(-z / 0.125f, 0f, 1f);
            var bow = forward * forward * forward * 0.017f * v * v; // the edge is an arc
            var belly = 1f - 0.12f * v * v * (1f - forward);
            return new Vector3(side * thick * belly, HeadHeight + (v > 0f ? v * up : v * down), z + bow);
        }
    }

    /// <summary>Collects patches: smooth within one, a crease between two.</summary>
    private sealed class Parts
    {
        private readonly List<Vector3> _positions = [], _normals = [];
        private readonly List<Vector2> _uvs = [];
        private readonly List<Vector4> _custom = [];
        private readonly List<int> _indices = [];

        public void Grid(int rows, int columns, float kind, Func<int, int, Vector3> at, bool turned = false)
        {
            var first = _positions.Count;
            for (var row = 0; row < rows; row++)
                for (var column = 0; column < columns; column++)
                {
                    var p = at(row, column);
                    _positions.Add(p);
                    _uvs.Add(new Vector2(column / (columns - 1f), row / (rows - 1f)));
                    _custom.Add(new Vector4(p, kind));
                    _normals.Add(default);
                }

            for (var row = 0; row + 1 < rows; row++)
                for (var column = 0; column + 1 < columns; column++)
                {
                    var a = first + row * columns + column;
                    Triangle(a, a + columns, a + 1);
                    Triangle(a + 1, a + columns, a + columns + 1);
                }

            var joined = kind == 0f; // the haft closes on itself
            for (var row = 0; joined && row < rows; row++)
            {
                var (a, b) = (first + row * columns, first + row * columns + columns - 1);
                _normals[a] = _normals[b] = _normals[a] + _normals[b];
            }

            for (var i = first; i < _normals.Count; i++)
                _normals[i] = _normals[i].LengthSquared() > 0f ? Vector3.Normalize(_normals[i]) : Vector3.UnitY;

            void Triangle(int a, int b, int c)
            {
                if (turned)
                    (b, c) = (c, b);
                var face = Vector3.Cross(_positions[b] - _positions[a], _positions[c] - _positions[a]);
                _indices.AddRange([a, b, c]);
                (_normals[a], _normals[b], _normals[c]) = (_normals[a] + face, _normals[b] + face, _normals[c] + face);
            }
        }

        public MeshSurface Build(Material material) => new([.. _positions], [.. _normals], [.. _uvs], [.. _indices], material) { Custom0 = [.. _custom] };
    }
}
