using System.Numerics;
using MainframeEngine;

namespace Forest;

/// <summary>
/// Turns voxels of wood into a mesh (naive surface nets: one vertex for each cell the surface goes through, where it goes through it). What is still the trunk's own surface gets
/// the bark, exactly where the tree's mesh had it and with its texture coordinates; the rest is fresh wood, whose shader (<c>Assets/Shaders/cut_wood.slang</c>) finds the rings and
/// fibres from the place in the trunk that each vertex carries.
/// </summary>
internal static class WoodMesher
{
    /// <summary>The bark and the cut wood; a surface without triangles is null.</summary>
    public readonly record struct Result(MeshSurface? Bark, MeshSurface? Wood)
    {
        public bool IsEmpty => Bark is null && Wood is null;

        /// <summary>As one mesh.</summary>
        public ArrayMesh ToMesh(Material bark, Material wood)
        {
            var mesh = new ArrayMesh();
            if (Bark is not null)
                Add(Bark, bark);
            if (Wood is not null)
                Add(Wood, wood);
            return mesh;

            void Add(MeshSurface surface, Material material)
            {
                surface.Material = material;
                mesh.AddSurface(surface);
            }
        }
    }

    /// <summary>The surface of a trunk between two layers; meshes of neighbouring layers meet without a gap.</summary>
    /// <param name="trunk">The wood.</param>
    /// <param name="from">The first layer.</param>
    /// <param name="to">The layer after the last.</param>
    public static Result Mesh(TrunkVoxels trunk, int from, int to) =>
        Mesh(trunk, trunk.Wood, (0, 0, 0), (trunk.Width, trunk.Height, trunk.Width), from, Math.Min(to, trunk.Height), Vector3.Zero, sways: true);

    /// <summary>A piece that was cut out.</summary>
    /// <param name="piece">The piece.</param>
    /// <param name="centre">What becomes the origin of the mesh.</param>
    /// <param name="wood">Its voxels, or a part of them, in the order of <see cref="CutWood.Wood"/>.</param>
    public static Result Mesh(CutWood piece, Vector3 centre, ReadOnlySpan<float> wood) =>
        Mesh(piece.From, wood, piece.Low, piece.Size, 0, piece.Size.Y, centre, sways: false);

    private static Result Mesh(TrunkVoxels trunk, ReadOnlySpan<float> wood, (int X, int Y, int Z) low, (int X, int Y, int Z) size, int from, int to, Vector3 centre, bool sways)
    {
        var cell = trunk.Cell;
        var origin = trunk.PointAt(low.X, low.Y, low.Z);
        var layer = size.X * size.Z;
        var firstCell = Math.Max(from - 1, 0);
        var cells = (Math.Min(to, size.Y - 1) - firstCell) * layer;
        if (cells <= 0)
            return default;
        var vertexOf = new int[cells];
        var vertices = new List<Vertex>(1024);
        Span<float> corner = stackalloc float[8];
        for (var y = firstCell; y < Math.Min(to, size.Y - 1); y++)
            for (var z = 0; z < size.Z - 1; z++)
                for (var x = 0; x < size.X - 1; x++)
                {
                    var i = y * layer + z * size.X + x;
                    corner[0] = wood[i];
                    corner[1] = wood[i + 1];
                    corner[2] = wood[i + size.X];
                    corner[3] = wood[i + size.X + 1];
                    corner[4] = wood[i + layer];
                    corner[5] = wood[i + layer + 1];
                    corner[6] = wood[i + layer + size.X];
                    corner[7] = wood[i + layer + size.X + 1];
                    var inside = 0;
                    foreach (var c in corner)
                        inside += c > 0f ? 1 : 0;
                    if (inside is 0 or 8)
                        continue;
                    vertices.Add(Vertex.Of(trunk, corner, origin + new Vector3(x, y, z) * cell));
                    vertexOf[i - firstCell * layer] = vertices.Count; // from 1
                }

        var (bark, cut) = (new Builder(trunk.Shape, centre, sways, isBark: true), new Builder(trunk.Shape, centre, sways, isBark: false));
        for (var y = from; y < to; y++)
            for (var z = 0; z < size.Z; z++)
                for (var x = 0; x < size.X; x++)
                {
                    var i = y * layer + z * size.X + x;
                    var solid = wood[i] > 0f;
                    var at = i - firstCell * layer;
                    if (x + 1 < size.X && y > 0 && z > 0 && y < size.Y - 1 && wood[i + 1] > 0f != solid)
                        Quad(at - layer - size.X, at - layer, at, at - size.X, solid);
                    if (y + 1 < size.Y && x > 0 && z > 0 && wood[i + layer] > 0f != solid)
                        Quad(at - 1 - size.X, at - size.X, at, at - 1, solid);
                    if (z + 1 < size.Z && x > 0 && y > 0 && y < size.Y - 1 && wood[i + size.X] > 0f != solid)
                        Quad(at - 1 - layer, at - 1, at, at - layer, solid);
                }

        return new Result(bark.Build(), cut.Build());

        void Quad(int a, int b, int c, int d, bool turned)
        {
            if (turned)
                (b, d) = (d, b);
            Triangle(vertexOf[a] - 1, vertexOf[b] - 1, vertexOf[c] - 1);
            Triangle(vertexOf[a] - 1, vertexOf[c] - 1, vertexOf[d] - 1);
        }

        void Triangle(int a, int b, int c)
        {
            if (a < 0 || b < 0 || c < 0)
                return;
            var isBark = vertices[a].IsBark && vertices[b].IsBark && vertices[c].IsBark;
            (isBark ? bark : cut).Add(vertices, a, b, c);
        }
    }

    private readonly record struct Vertex(Vector3 Position, Vector3 Normal, bool IsBark, BarkPoint Bark)
    {
        public static Vertex Of(TrunkVoxels trunk, ReadOnlySpan<float> corner, Vector3 origin)
        {
            var (sum, crossings) = (Vector3.Zero, 0);
            for (var a = 0; a < 8; a++)
                for (var axis = 1; axis < 8; axis <<= 1)
                {
                    var b = a | axis;
                    if (b == a || corner[a] > 0f == corner[b] > 0f)
                        continue;
                    var t = corner[a] / (corner[a] - corner[b]);
                    sum += Vector3.Lerp(CornerOf(a), CornerOf(b), t);
                    crossings++;
                }

            var place = sum / crossings;
            var up = new Vector3(
                corner[0] + corner[2] + corner[4] + corner[6] - corner[1] - corner[3] - corner[5] - corner[7],
                corner[0] + corner[1] + corner[2] + corner[3] - corner[4] - corner[5] - corner[6] - corner[7],
                corner[0] + corner[1] + corner[4] + corner[5] - corner[2] - corner[3] - corner[6] - corner[7]);
            var position = origin + place * trunk.Cell;
            var normal = up.LengthSquared() > 1e-12f ? Vector3.Normalize(up) : Vector3.UnitY;
            var shape = trunk.Shape;
            var depth = shape.DepthAt(shape.LayerAt(position.Y), new Vector2(position.X, position.Z));
            if (MathF.Abs(depth) > trunk.Cell * 0.45f)
                return new Vertex(position, normal, false, default);
            var bark = shape.OnBark(position);
            return new Vertex(bark.Position, normal, true, bark);
        }

        private static Vector3 CornerOf(int corner) => new(corner & 1, corner >> 2, (corner >> 1) & 1);
    }

    /// <summary>One of the two surfaces.</summary>
    private sealed class Builder(TrunkShape shape, Vector3 centre, bool sways, bool isBark)
    {
        private const float Rigid = MainframeEngine.Trees.TreeGenerator.RigidStiffness;

        private readonly Dictionary<(int Vertex, bool Wrapped), int> _known = [];
        private readonly List<Vector3> _positions = [], _normals = [];
        private readonly List<Vector2> _uvs = [];
        private readonly List<Vector4> _custom = [];
        private readonly List<int> _indices = [];

        public void Add(List<Vertex> vertices, int a, int b, int c)
        {
            var (ua, ub, uc) = (vertices[a].Bark.Uv.X, vertices[b].Bark.Uv.X, vertices[c].Bark.Uv.X);
            var seam = MathF.Max(ua, MathF.Max(ub, uc)) - shape.Wraps * 0.5f; // across the seam of the texture the low ones count on
            _indices.Add(IndexOf(vertices, a, isBark && ua < seam));
            _indices.Add(IndexOf(vertices, b, isBark && ub < seam));
            _indices.Add(IndexOf(vertices, c, isBark && uc < seam));
        }

        public MeshSurface? Build()
        {
            if (_indices.Count == 0)
                return null;
            var surface = new MeshSurface([.. _positions], [.. _normals], [.. _uvs], [.. _indices]) { Custom0 = [.. _custom] };
            if (isBark)
            {
                var still = new Vector4[_positions.Count];
                Array.Fill(still, new Vector4(0f, 0f, 0f, Rigid)); // as the trunk of the tree's own mesh
                (surface.Custom1, surface.Custom2) = (still, still);
            }

            return surface;
        }

        private int IndexOf(List<Vertex> vertices, int index, bool wrapped)
        {
            if (_known.TryGetValue((index, wrapped), out var known))
                return known;
            var vertex = vertices[index];
            _known.Add((index, wrapped), known = _positions.Count);
            _positions.Add(vertex.Position - centre);
            if (isBark)
            {
                _normals.Add(vertex.Bark.Normal);
                _uvs.Add(vertex.Bark.Uv + (wrapped ? new Vector2(shape.Wraps, 0f) : Vector2.Zero));
                _custom.Add(sways ? vertex.Bark.Wind : new Vector4(0f, 0f, 0f, vertex.Bark.Wind.W));
                return known;
            }

            // Where in the trunk it is: from its middle, 1 at the bark, and how thick the trunk is there.
            var layer = shape.LayerAt(vertex.Position.Y);
            var out_ = new Vector2(vertex.Position.X, vertex.Position.Z) - shape.CentreOf(layer);
            var away = out_.Length();
            var depth = MathF.Max(shape.DepthAt(layer, new Vector2(vertex.Position.X, vertex.Position.Z)), 0f);
            var ring = away > 1e-4f ? out_ / away * (away / (away + depth)) : Vector2.Zero;
            _normals.Add(vertex.Normal);
            _uvs.Add(new Vector2(ring.Length(), vertex.Position.Y));
            _custom.Add(new Vector4(ring.X, vertex.Position.Y, ring.Y, shape.RadiusOf(layer)));
            return known;
        }
    }
}
