using System.Numerics;

namespace Forest;

/// <summary>How a tree stands on the wood that is left.</summary>
/// <param name="Layer">The layer of its <see cref="TrunkVoxels"/> that is nearest to breaking.</param>
/// <param name="Load">The stress there as a share of what the wood holds; from 1 it breaks.</param>
/// <param name="Falls">The way it leans over that layer, X and Z in the tree's space.</param>
/// <param name="Hinge">What it turns about when it goes: the edge of that wood on the side it falls to, X and Z.</param>
internal readonly record struct TreeFooting(int Layer, float Load, Vector2 Falls, Vector2 Hinge);

/// <summary>
/// The weight of a tree above any height, and what that does to the wood under it. The wood that is left in a layer carries the tree like a column that is pressed off its middle:
/// the farther the centre of gravity is from the middle of the wood, the more it bends towards the side that was cut away. That is why a notch decides where a tree falls, and why
/// two notches leave a hinge that it falls across.
/// </summary>
internal sealed class TreeBalance
{
    /// <summary>Green wood, kg/m³.</summary>
    public const float Density = 700f;

    /// <summary>What branches and leaves weigh, as a share of the trunk.</summary>
    public const float CrownShare = 0.25f;

    /// <summary>What the wood holds, Pa. Real wood holds several times as much, but no axe cuts a hinge as clean as a saw does, and no tree stands still.</summary>
    public const float Strength = 3e6f;

    /// <summary>How much of a crooked trunk and a lopsided crown counts: a tree grows its wood against its own lean, and the axe is to have the say.</summary>
    private const float Lean = 0.4f;

    /// <summary>How far the wind moves the weight to and fro, as a share of its height over the cut.</summary>
    private const float Sway = 0.012f;

    private const float Gravity = 9.81f;

    private readonly TrunkShape.Ring[] _rings;
    private readonly float[] _above; // the trunk's mass over each ring
    private readonly Vector3[] _moments; // that mass times its centre
    private readonly Vector3 _crown;

    /// <param name="rings">The trunk from the ground up.</param>
    /// <param name="crown">The middle of the leaves.</param>
    public TreeBalance(TrunkShape.Ring[] rings, Vector3 crown)
    {
        _rings = rings;
        _above = new float[rings.Length];
        _moments = new Vector3[rings.Length];
        for (var i = rings.Length - 2; i >= 0; i--)
        {
            var (mass, centre) = Piece(rings[i], rings[i + 1]);
            _above[i] = _above[i + 1] + mass;
            _moments[i] = _moments[i + 1] + centre * mass;
        }

        CrownMass = _above[0] * CrownShare;
        _crown = crown;
    }

    public float CrownMass { get; }

    /// <summary>The tree from a height up: kilograms, and where their centre is.</summary>
    public (float Mass, Vector3 Centre) From(float height)
    {
        var i = 0;
        while (i + 2 < _rings.Length && _rings[i + 1].Centre.Y < height)
            i++;
        var (a, b) = (_rings[i], _rings[i + 1]);
        var t = Math.Clamp((height - a.Centre.Y) / MathF.Max(b.Centre.Y - a.Centre.Y, 1e-4f), 0f, 1f);
        var cut = new TrunkShape.Ring(Vector3.Lerp(a.Centre, b.Centre, t), float.Lerp(a.Radius, b.Radius, t));
        var (mass, centre) = Piece(cut, b);
        var whole = mass + _above[i + 1] + CrownMass;
        return (whole, (centre * mass + _moments[i + 1] + _crown * CrownMass) / whole);
    }

    /// <summary>Finds where the wood is nearest to breaking.</summary>
    /// <param name="wood">What is left of the trunk.</param>
    /// <param name="before">What this said before the last blow: when nothing is left to carry the tree, it goes on the way it leaned.</param>
    public TreeFooting Weigh(TrunkVoxels wood, TreeFooting before = default)
    {
        var worst = new TreeFooting(0, 0f, before.Falls == Vector2.Zero ? Vector2.UnitX : before.Falls, Vector2.Zero);
        for (var layer = 0; layer < wood.Height; layer++)
        {
            var section = wood.Sections[layer];
            if (section.Area >= wood.WholeAreaOf(layer) * 0.97f)
                continue; // nobody has cut here
            var (mass, centre) = From(wood.HeightOf(layer));
            var weight = mass * Gravity;
            if (section.Area < 1e-4f)
                return new TreeFooting(layer, float.PositiveInfinity, worst.Falls, wood.Shape.CentreOf(layer));
            var arm = Vector2.Lerp(wood.Shape.CentreOf(layer), new Vector2(centre.X, centre.Z), Lean) - section.Centre;
            var bend = Solve(section, arm * weight); // the stress grows by this much with each metre from the middle of the wood
            if (bend.LengthSquared() < 1e-6f)
                continue;
            var falls = Vector2.Normalize(bend);
            if (before.Load > 0.1f)
            {
                // The last blow may leave a splinter anywhere. That does not steer a tree that already leans.
                var steers = Math.Clamp((section.Area / wood.WholeAreaOf(layer) - 0.03f) / 0.12f, 0f, 1f);
                var both = Vector2.Lerp(before.Falls, falls, steers);
                falls = both.LengthSquared() > 1e-3f ? Vector2.Normalize(both) : before.Falls;
            }

            var (edge, hinge) = Edge(wood, layer, section.Centre, falls);
            var sway = Solve(section, falls * (weight * Sway * (centre.Y - wood.HeightOf(layer))));
            var load = (weight / section.Area + (bend.Length() + sway.Length()) * edge) / Strength;
            if (load > worst.Load)
                worst = new TreeFooting(layer, load, falls, hinge);
        }

        return worst;
    }

    // The curvature k for which the section's second moments give the bending moment.
    private static Vector2 Solve(in WoodSection section, Vector2 moment)
    {
        var least = section.Area * 1e-5f; // a hair-thin strip still has some width
        var (xx, zz, xz) = (section.Xx + least, section.Zz + least, section.Xz);
        var determinant = xx * zz - xz * xz;
        return determinant <= 0f ? moment / least : new Vector2(zz * moment.X - xz * moment.Y, xx * moment.Y - xz * moment.X) / determinant;
    }

    // How far the wood reaches from its middle along a direction, and a point on that edge.
    private static (float Reach, Vector2 Point) Edge(TrunkVoxels wood, int layer, Vector2 middle, Vector2 along)
    {
        var reach = 0f;
        for (var z = 0; z < wood.Width; z++)
            for (var x = 0; x < wood.Width; x++)
            {
                if (wood.Wood[wood.Index(x, layer, z)] <= 0f)
                    continue;
                var at = wood.PointAt(x, layer, z);
                reach = MathF.Max(reach, Vector2.Dot(new Vector2(at.X, at.Z) - middle, along));
            }

        return (reach, middle + along * reach);
    }

    private static (float Mass, Vector3 Centre) Piece(in TrunkShape.Ring a, in TrunkShape.Ring b)
    {
        var (ra, rb) = (a.Radius * a.Radius, b.Radius * b.Radius);
        var mass = MathF.PI * (ra + a.Radius * b.Radius + rb) / 3f * MathF.Max(b.Centre.Y - a.Centre.Y, 0f) * Density;
        return (mass, Vector3.Lerp(a.Centre, b.Centre, ra + rb > 0f ? 0.5f * (1f - (ra - rb) / (2f * (ra + rb))) : 0.5f));
    }
}
