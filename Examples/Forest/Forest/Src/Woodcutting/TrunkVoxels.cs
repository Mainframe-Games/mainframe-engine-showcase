using System.Numerics;

namespace Forest;

/// <summary>What an axe takes away with one blow: a wedge that is open where the blade came from.</summary>
/// <param name="Point">Where the edge met the wood, in the tree's space.</param>
/// <param name="Direction">The way it went in.</param>
/// <param name="Edge">Along the edge of the blade.</param>
/// <param name="Depth">How deep it goes at the middle of the edge, metres.</param>
/// <param name="Width">How wide the cut is.</param>
/// <param name="Height">How far the wedge gapes at the surface.</param>
/// <param name="Seed">For the splinters.</param>
internal readonly record struct AxeCut(Vector3 Point, Vector3 Direction, Vector3 Edge, float Depth, float Width, float Height, int Seed)
{
    /// <summary>How far outside the wedge a point is; negative inside. Wood splits along its fibres, so the rim is rougher along Y than across.</summary>
    public float DistanceTo(Vector3 at)
    {
        var offset = at - Point;
        var forward = Vector3.Dot(offset, Direction);
        var side = Vector3.Dot(offset, Edge);
        var across = MathF.Abs(Vector3.Dot(offset, Vector3.Cross(Direction, Edge)));
        var splinter = ValleyNoise.Value(side * 70f + offset.X * 25f, forward * 55f + offset.Y * 9f, Seed) - 0.5f;
        var bow = 1f - 4f * side * side / (Width * Width); // the blade is curved: it bites deepest in the middle
        var reach = Depth * bow + splinter * 0.018f;
        var slope = Height * 0.5f / Depth;
        return ((forward - reach) * slope + across + splinter * 0.012f) / MathF.Sqrt(1f + slope * slope);
    }

    /// <summary>How far from <see cref="Point"/> anything is cut.</summary>
    public float Reach => MathF.Max(Depth, Width * 0.5f) + Height + 0.03f;
}

/// <summary>How much wood is left in a layer, and how it is spread.</summary>
/// <param name="Area">m².</param>
/// <param name="Centre">Its centroid, X and Z in the tree's space.</param>
/// <param name="Xx">The second moment ∫x² about the centroid, m⁴.</param>
/// <param name="Zz">∫z².</param>
/// <param name="Xz">∫xz.</param>
internal readonly record struct WoodSection(float Area, Vector2 Centre, float Xx, float Zz, float Xz);

/// <summary>
/// The wood of the lowest metres of a trunk, as a grid of how deep each point is inside it (metres, negative in the air). An axe takes pieces out
/// (<see cref="Cut"/>); what no longer hangs on anything falls out with them.
/// </summary>
internal sealed class TrunkVoxels
{
    /// <summary>Where the grid begins and ends above the tree's root, metres. The trunk's own mesh goes on from there.</summary>
    public const float Bottom = 0.02f, Top = 2.42f;

    /// <summary>Cells of a layer along X and Z that a trunk is wide, before the size of a cell is held to <see cref="FinestCell"/> and <see cref="CoarsestCell"/>.</summary>
    private const float CellsAcross = 60f;

    public const float FinestCell = 0.01f, CoarsestCell = 0.03f;

    private readonly float[] _wood;
    private readonly float[] _whole;
    private readonly WoodSection[] _sections;
    private readonly float[] _wholeAreas;
    private byte[] _marks = [];
    private int[] _queue = [];

    private TrunkVoxels(TrunkShape shape, float cell, int width, int height, float[] whole, float[] wood, float[]? wholeAreas = null)
    {
        (Shape, Cell, Width, Height, _whole, _wood) = (shape, cell, width, height, whole, wood);
        Origin = new Vector3(-(width - 1) * 0.5f * cell, Bottom, -(width - 1) * 0.5f * cell);
        _sections = new WoodSection[height];
        MeasureSections(0, height - 1);
        _wholeAreas = wholeAreas ?? Array.ConvertAll(_sections, static section => section.Area);
    }

    /// <summary>The bark around it.</summary>
    public TrunkShape Shape { get; }

    /// <summary>The size of a voxel, metres.</summary>
    public float Cell { get; }

    /// <summary>Points along X and along Z.</summary>
    public int Width { get; }

    /// <summary>Points along Y.</summary>
    public int Height { get; }

    /// <summary>The first point, in the tree's space.</summary>
    public Vector3 Origin { get; }

    /// <summary>Depth inside the wood, by <see cref="Index"/>.</summary>
    public ReadOnlySpan<float> Wood => _wood;

    /// <summary>The same before the first blow.</summary>
    public ReadOnlySpan<float> Whole => _whole;

    /// <summary>What is left in each layer.</summary>
    public ReadOnlySpan<WoodSection> Sections => _sections;

    /// <summary>How much wood was in a layer before the first blow, m².</summary>
    public float WholeAreaOf(int layer) => _wholeAreas[layer];

    /// <summary>Makes the voxels of a tree.</summary>
    /// <param name="bark">The bark of its finest level.</param>
    /// <param name="scale">How large the tree is.</param>
    public static TrunkVoxels Of(MainframeEngine.MeshSurface bark, float scale)
    {
        var reach = new TrunkShape(bark, scale, Bottom, 0.1f, (int)((Top - Bottom) / 0.1f) + 1).Reach;
        var cell = Math.Clamp(2f * reach / CellsAcross, FinestCell, CoarsestCell);
        var height = (int)MathF.Round((Top - Bottom) / cell) + 1;
        var shape = new TrunkShape(bark, scale, Bottom, cell, height);
        var width = 2 * (int)MathF.Ceiling(shape.Reach / cell) + 5;
        var whole = new float[width * width * height];
        var origin = -(width - 1) * 0.5f * cell;
        Parallel.For(0, height, y =>
        {
            for (var z = 0; z < width; z++)
                for (var x = 0; x < width; x++)
                    whole[(y * width + z) * width + x] = shape.DepthAt(y, new Vector2(origin + x * cell, origin + z * cell));
        });
        return new TrunkVoxels(shape, cell, width, height, whole, [.. whole]);
    }

    public int Index(int x, int y, int z) => (y * Width + z) * Width + x;

    public Vector3 PointAt(int x, int y, int z) => Origin + new Vector3(x, y, z) * Cell;

    /// <summary>The height of a layer.</summary>
    public float HeightOf(int layer) => Bottom + layer * Cell;

    /// <summary>How deep inside the wood a point is, between the voxels; negative in the air and outside the grid.</summary>
    public float DepthAt(Vector3 at)
    {
        var p = (at - Origin) / Cell;
        if (p.X < 0f || p.Y < 0f || p.Z < 0f || p.X >= Width - 1 || p.Y >= Height - 1 || p.Z >= Width - 1)
            return -Cell;
        var (x, y, z) = ((int)p.X, (int)p.Y, (int)p.Z);
        var (fx, fy, fz) = (p.X - x, p.Y - y, p.Z - z);
        var i = Index(x, y, z);
        var layer = Width * Width;
        return float.Lerp(
            float.Lerp(float.Lerp(_wood[i], _wood[i + 1], fx), float.Lerp(_wood[i + Width], _wood[i + Width + 1], fx), fz),
            float.Lerp(float.Lerp(_wood[i + layer], _wood[i + layer + 1], fx), float.Lerp(_wood[i + layer + Width], _wood[i + layer + Width + 1], fx), fz), fy);
    }

    /// <summary>Where a ray meets the wood.</summary>
    public bool RayCast(Vector3 from, Vector3 direction, float length, out Vector3 hit)
    {
        var step = Cell * 0.5f;
        for (var along = 0f; along <= length; along += step)
        {
            hit = from + direction * along;
            if (DepthAt(hit) > 0f)
                return true;
        }

        hit = default;
        return false;
    }

    /// <summary>Takes the wedge of a blow out of the wood.</summary>
    /// <param name="cut">The blow.</param>
    /// <returns>What came out, and between which layers something changed.</returns>
    public CutWood Cut(in AxeCut cut)
    {
        var reach = new Vector3(cut.Reach);
        var (low, high) = Range(cut.Point - reach, cut.Point + reach);
        var piece = new CutWood(this, low, high);
        var taken = 0;
        for (var y = low.Y; y <= high.Y; y++)
            for (var z = low.Z; z <= high.Z; z++)
                for (var x = low.X; x <= high.X; x++)
                {
                    ref var wood = ref _wood[Index(x, y, z)];
                    if (wood <= -Cell * 2f)
                        continue;
                    var outside = cut.DistanceTo(PointAt(x, y, z));
                    var inPiece = MathF.Min(wood, -outside);
                    piece.Set(x, y, z, inPiece);
                    if (inPiece > 0f)
                        taken++;
                    wood = MathF.Min(wood, outside);
                }

        taken += DropLoose(low, high, piece);
        piece.Volume = taken * Cell * Cell * Cell;
        MeasureSections(low.Y, high.Y);
        return piece;
    }

    /// <summary>Whether wood still joins the lowest and the highest layer.</summary>
    public bool HoldsTogether()
    {
        Mark((0, 0, 0), (Width - 1, Height - 1, Width - 1), y => y == 0);
        var top = Index(0, Height - 1, 0);
        for (var i = top; i < _wood.Length; i++)
            if (_marks[i] != 0)
                return true;
        return false;
    }

    /// <summary>
    /// Breaks the wood in two at <paramref name="layer"/>. Beside the wood that still held, the break follows the gaps that the axe made; through it the fibres tear, long ones on
    /// the side that <paramref name="falls"/> points away from.
    /// </summary>
    /// <param name="layer">Where it is weakest.</param>
    /// <param name="falls">The way the tree goes, X and Z.</param>
    /// <param name="seed">For the splinters.</param>
    /// <returns>What stays standing, and what falls.</returns>
    public (TrunkVoxels Stump, TrunkVoxels Log) Split(int layer, Vector2 falls, int seed)
    {
        var (stump, log) = (new float[_wood.Length], new float[_wood.Length]);
        var hinge = HeightOf(layer);
        var middle = _sections[layer].Centre;
        for (var z = 0; z < Width; z++)
            for (var x = 0; x < Width; x++)
            {
                var at = new Vector2(Origin.X + x * Cell, Origin.Z + z * Cell);
                var tension = Math.Clamp(0.5f - Vector2.Dot(at - middle, falls) * 6f, 0f, 1f);
                var fibre = ValleyNoise.Value(at.X * 65f, at.Y * 65f, seed) * 0.7f + ValleyNoise.Value(at.X * 170f, at.Y * 170f, seed + 1) * 0.3f;
                var tear = hinge + (fibre - 0.45f) * float.Lerp(0.03f, 0.26f, tension);
                var at0 = GapAt(x, z, layer) ?? tear;
                for (var y = 0; y < Height; y++)
                {
                    var i = Index(x, y, z);
                    var above = HeightOf(y) - at0;
                    stump[i] = MathF.Min(_wood[i], -above);
                    log[i] = MathF.Min(_wood[i], above);
                }
            }

        var parts = (Stump: new TrunkVoxels(Shape, Cell, Width, Height, _whole, stump, _wholeAreas), Log: new TrunkVoxels(Shape, Cell, Width, Height, _whole, log, _wholeAreas));
        parts.Stump.KeepOnly(static (y, _) => y == 0);
        parts.Log.KeepOnly(static (y, height) => y == height - 1);
        return parts;
    }

    /// <summary>How far the tree can lean towards <paramref name="falls"/> before the two sides of the notch meet, radians.</summary>
    /// <param name="layer">Where it hinges.</param>
    /// <param name="hinge">The point it turns about, X and Z.</param>
    /// <param name="falls">The way it goes.</param>
    public float NotchAngle(int layer, Vector2 hinge, Vector2 falls)
    {
        var angle = MathF.PI / 2f;
        var side = new Vector2(-falls.Y, falls.X);
        for (var s = -2; s <= 2; s++)
            for (var out_ = Cell * 3f; ; out_ += Cell)
            {
                var at = hinge + falls * out_ + side * (s * Cell * 3f);
                var (x, z) = ((int)MathF.Round((at.X - Origin.X) / Cell), (int)MathF.Round((at.Y - Origin.Z) / Cell));
                if (x < 0 || z < 0 || x >= Width || z >= Width || _whole[Index(x, layer, z)] <= 0f)
                    break;
                var (up, down) = (layer, layer);
                while (up < Height && _wood[Index(x, up, z)] <= 0f)
                    up++;
                while (down >= 0 && _wood[Index(x, down, z)] <= 0f)
                    down--;
                angle = MathF.Min(angle, MathF.Atan2((up - down) * Cell, out_));
            }

        return angle;
    }

    // The middle of the gap nearest to a layer in the wood above and below a point, if the axe has made one there.
    private float? GapAt(int x, int z, int layer)
    {
        float? best = null;
        var nearest = int.MaxValue;
        for (var y = 0; y < Height; y++)
        {
            if (_whole[Index(x, y, z)] <= 0f || _wood[Index(x, y, z)] > 0f)
                continue;
            var first = y;
            while (y + 1 < Height && _wood[Index(x, y + 1, z)] <= 0f)
                y++;
            var away = layer < first ? first - layer : layer > y ? layer - y : 0;
            if (away < nearest)
                (nearest, best) = (away, HeightOf(first) + (y - first) * 0.5f * Cell);
        }

        return best;
    }

    private void KeepOnly(Func<int, int, bool> from)
    {
        Mark((0, 0, 0), (Width - 1, Height - 1, Width - 1), y => from(y, Height));
        for (var i = 0; i < _wood.Length; i++)
            if (_wood[i] > 0f && _marks[i] == 0)
                _wood[i] = -Cell * 0.5f;
    }

    // Pieces between the layers of a cut that touch neither the wood above nor that below come out with it.
    private int DropLoose((int X, int Y, int Z) low, (int X, int Y, int Z) high, CutWood piece)
    {
        var (bottom, top) = (Math.Max(low.Y - 1, 0), Math.Min(high.Y + 1, Height - 1));
        Mark((0, bottom, 0), (Width - 1, top, Width - 1), y => y == bottom || y == top);
        var dropped = 0;
        for (var y = bottom; y <= top; y++)
            for (var z = 0; z < Width; z++)
                for (var x = 0; x < Width; x++)
                {
                    var i = Index(x, y, z);
                    if (_wood[i] <= 0f || _marks[i] != 0)
                        continue;
                    piece.Set(x, y, z, _wood[i]);
                    _wood[i] = -Cell * 0.5f;
                    dropped++;
                }

        return dropped;
    }

    // Marks the wood within a box that joins the layers of it that are named.
    private void Mark((int X, int Y, int Z) low, (int X, int Y, int Z) high, Func<int, bool> from)
    {
        if (_marks.Length == 0)
            (_marks, _queue) = (new byte[_wood.Length], new int[_wood.Length]);
        Array.Clear(_marks, Index(0, low.Y, 0), (high.Y - low.Y + 1) * Width * Width);
        var (head, tail) = (0, 0);
        for (var y = low.Y; y <= high.Y; y++)
        {
            if (!from(y))
                continue;
            for (var i = Index(0, y, 0); i < Index(0, y, 0) + Width * Width; i++)
                if (_wood[i] > 0f)
                    (_marks[i], _queue[tail++]) = (1, i);
        }

        var layer = Width * Width;
        while (head < tail)
        {
            var i = _queue[head++];
            var (y, x) = (i / layer, i % Width);
            var z = i / Width % Width;
            if (x > low.X)
                Visit(i - 1);
            if (x < high.X)
                Visit(i + 1);
            if (z > low.Z)
                Visit(i - Width);
            if (z < high.Z)
                Visit(i + Width);
            if (y > low.Y)
                Visit(i - layer);
            if (y < high.Y)
                Visit(i + layer);
        }

        void Visit(int i)
        {
            if (_marks[i] == 0 && _wood[i] > 0f)
                (_marks[i], _queue[tail++]) = (1, i);
        }
    }

    private void MeasureSections(int from, int to)
    {
        for (var y = from; y <= to; y++)
        {
            double area = 0, sx = 0, sz = 0, xx = 0, zz = 0, xz = 0;
            for (var iz = 0; iz < Width; iz++)
                for (var ix = 0; ix < Width; ix++)
                {
                    var share = Math.Clamp(_wood[Index(ix, y, iz)] / Cell + 0.5f, 0f, 1f);
                    if (share <= 0f)
                        continue;
                    double x = Origin.X + ix * Cell, z = Origin.Z + iz * Cell;
                    area += share;
                    sx += share * x;
                    sz += share * z;
                    xx += share * x * x;
                    zz += share * z * z;
                    xz += share * x * z;
                }

            if (area <= 0)
            {
                _sections[y] = default;
                continue;
            }

            var (cx, cz) = (sx / area, sz / area);
            var one = Cell * Cell;
            _sections[y] = new WoodSection((float)(area * one), new Vector2((float)cx, (float)cz),
                (float)((xx - area * cx * cx) * one), (float)((zz - area * cz * cz) * one), (float)((xz - area * cx * cz) * one));
        }
    }

    private ((int X, int Y, int Z) Low, (int X, int Y, int Z) High) Range(Vector3 low, Vector3 high)
    {
        var (a, b) = ((low - Origin) / Cell, (high - Origin) / Cell);
        return ((Math.Clamp((int)a.X, 0, Width - 1), Math.Clamp((int)a.Y, 0, Height - 1), Math.Clamp((int)a.Z, 0, Width - 1)),
            (Math.Clamp((int)b.X + 1, 0, Width - 1), Math.Clamp((int)b.Y + 1, 0, Height - 1), Math.Clamp((int)b.Z + 1, 0, Width - 1)));
    }
}

/// <summary>The wood that a blow took out, on the grid it came from.</summary>
internal sealed class CutWood
{
    private readonly float[] _wood;

    public CutWood(TrunkVoxels from, (int X, int Y, int Z) low, (int X, int Y, int Z) high)
    {
        From = from;
        Low = (low.X - 1, low.Y - 1, low.Z - 1);
        Size = (high.X - low.X + 3, high.Y - low.Y + 3, high.Z - low.Z + 3);
        _wood = new float[Size.X * Size.Y * Size.Z];
        Array.Fill(_wood, -from.Cell);
    }

    public TrunkVoxels From { get; }

    /// <summary>The point of <see cref="From"/> that is the first here, and how many there are.</summary>
    public (int X, int Y, int Z) Low { get; }

    /// <inheritdoc cref="Low"/>
    public (int X, int Y, int Z) Size { get; }

    /// <summary>m³.</summary>
    public float Volume { get; set; }

    public ReadOnlySpan<float> Wood => _wood;

    /// <summary>Between which layers of the trunk something is gone.</summary>
    public (int From, int To) Layers => (Low.Y, Low.Y + Size.Y - 1);

    public void Set(int x, int y, int z, float wood)
    {
        (x, y, z) = (x - Low.X, y - Low.Y, z - Low.Z);
        if (x > 0 && y > 0 && z > 0 && x < Size.X - 1 && y < Size.Y - 1 && z < Size.Z - 1)
            _wood[(y * Size.Z + z) * Size.X + x] = wood;
    }
}
