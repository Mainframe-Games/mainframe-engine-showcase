using System.Numerics;
using MainframeEngine;

namespace Forest;

/// <summary>
/// The path of a flight, along <see cref="ForestBenchmark.Spline"/> over the valley or <see cref="LandPlaces.Flight"/> over the land, by arc length (<see cref="Curve3D"/>, G13.8): the menu's fly-over
/// (a closed loop) and the benchmark's (open). The spline's points stand above the ground, but between them the curve can sag into rising ground (the first
/// leg, north from the trailhead) or skim the pond: there the path is lifted to <see cref="MinClearance"/>, eased over ±half a segment. Sampling it allocates nothing.
/// </summary>
public sealed class FlightRail
{
    /// <summary>The least height above the ground or the water (the meadow's grass and the pond's reeds reach about a metre).</summary>
    public const float MinClearance = 1.5f;

    private readonly Curve3D _curve;
    private readonly float _interval; // between the baked points (and lift samples), metres
    private readonly float _clearance;
    private readonly bool _closed;
    private readonly float[] _lift;

    /// <param name="groundHeight">The ground's height at world (x, z).</param>
    /// <param name="water">The water to stay above, too.</param>
    /// <param name="closed">Whether it ends where it starts.</param>
    /// <param name="spline">X and Z in the world, and Y above the ground or the water there; null for <see cref="ForestBenchmark.Spline"/>.</param>
    /// <param name="clearance">The least height above the ground or the water.</param>
    /// <param name="interval">Metres between the places where the height is looked at.</param>
    public FlightRail(Func<float, float, float> groundHeight, WaterQueries? water, bool closed, Vector3[]? spline = null, float clearance = MinClearance, float interval = 0.25f)
    {
        spline ??= ForestBenchmark.Spline;
        (_interval, _clearance) = (interval, clearance);
        _curve = new Curve3D { BakeInterval = interval };
        _closed = closed;
        var points = new Vector3[spline.Length];
        for (var i = 0; i < points.Length; i++)
        {
            var s = spline[i];
            points[i] = new Vector3(s.X, Floor(s.X, s.Z, groundHeight, water) + s.Y, s.Z);
        }

        Segments = closed ? points.Length : points.Length - 1;
        _curve.SetSmoothPoints(points, closed);
        Length = _curve.GetBakedLength();
        _lift = Lift(groundHeight, water);
    }

    /// <summary>Its length, metres.</summary>
    public float Length { get; }

    /// <summary>The number of stretches between the spline's points.</summary>
    public int Segments { get; }

    /// <summary>The place at <paramref name="distance"/> metres: wrapped on a closed rail, else held at the ends.</summary>
    public Vector3 PointAt(float distance)
    {
        var d = _curve.WrapOffset(distance);
        var p = _curve.SampleBaked(d, cubic: true);
        var u = d / Length * (_closed ? _lift.Length : _lift.Length - 1);
        var i = Math.Clamp((int)u, 0, _lift.Length - 1);
        p.Y += float.Lerp(_lift[i], _lift[At(i + 1)], u - i);
        return p;
    }

    private static float Floor(float x, float z, Func<float, float, float> groundHeight, WaterQueries? water)
    {
        var ground = groundHeight(x, z);
        var surface = water?.SurfaceHeightAt(new Vector3(x, ground, z)) ?? float.NaN;
        return float.IsFinite(surface) ? MathF.Max(ground, surface) : ground;
    }

    // The sample an index stands for past the ends.
    private int At(int i) => _closed ? (i % _lift.Length + _lift.Length) % _lift.Length : Math.Clamp(i, 0, _lift.Length - 1);

    // What each baked point needs, widened by a running maximum over ±half a segment and then averaged over as much: never less than a point needs, and it
    // eases in and out instead of following every bump.
    private float[] Lift(Func<float, float, float> groundHeight, WaterQueries? water)
    {
        var baked = _curve.GetBakedPoints();
        var samples = _closed ? baked.Length - 1 : baked.Length; // closed: the last baked point is the first
        int Index(int i) => _closed ? (i % samples + samples) % samples : Math.Clamp(i, 0, samples - 1);

        var need = new float[samples];
        for (var i = 0; i < samples; i++)
            need[i] = MathF.Max(0f, Floor(baked[i].X, baked[i].Z, groundHeight, water) + _clearance - baked[i].Y);
        var window = Math.Max(1, (int)(Length / Segments / 2f / _interval));
        var widened = new float[samples];
        for (var i = 0; i < samples; i++)
            for (var k = -window; k <= window; k++)
                widened[i] = MathF.Max(widened[i], need[Index(i + k)]);
        var lift = new float[samples];
        for (var i = 0; i < samples; i++)
        {
            for (var k = -window; k <= window; k++)
                lift[i] += widened[Index(i + k)];
            lift[i] /= 2 * window + 1;
        }

        return lift;
    }
}
