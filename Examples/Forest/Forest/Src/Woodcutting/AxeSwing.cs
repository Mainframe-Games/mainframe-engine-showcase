using System.Numerics;
using MainframeEngine;
using MainframeEngine.Ecs;

namespace Forest;

/// <summary>
/// Two hands on the axe in one moment, as seen from the eye with the body upright (X right, −Z where the player looks, whatever the pitch): where the lower hand is, how the axe is
/// turned, how high on the haft the upper hand sits, and how far the shoulders are turned to the right (radians).
/// </summary>
internal readonly record struct Grasp(Vector3 Hand, Quaternion Turn, float Slide, float Twist)
{
    public static Grasp Of(Vector3 hand, Vector3 haft, Vector3 blade, float slide, float twist) => new(hand, AxePose.Of(default, haft, blade).Turn, slide, twist);

    /// <summary>The axe's own origin.</summary>
    public Vector3 Axe => Hand - Along(AxeSwing.LowerHand);

    /// <summary>A place on the haft.</summary>
    public Vector3 At(float height) => Hand + Along(height - AxeSwing.LowerHand);

    public Vector3 Edge => Axe + Vector3.Transform(AxeModel.Edge, Turn);

    public static Grasp Lerp(in Grasp a, in Grasp b, float t) => new(Vector3.Lerp(a.Hand, b.Hand, t), Quaternion.Slerp(a.Turn, b.Turn, t), float.Lerp(a.Slide, b.Slide, t), float.Lerp(a.Twist, b.Twist, t));

    /// <summary>From a to c in one curve that b pulls towards itself.</summary>
    public static Grasp Through(in Grasp a, in Grasp b, in Grasp c, float t) => Lerp(Lerp(a, b, t), Lerp(b, c, t), t);

    private Vector3 Along(float distance) => Vector3.Transform(new Vector3(0f, distance, 0f), Turn);
}

/// <summary>
/// How a right-handed feller swings at a standing tree (docs/design/forest.md#the-swing). The left hand never leaves the end of the haft. The right hand goes up to the head to lift the
/// axe over the right shoulder, and slides down to the left one on the way to the wood. Hips and shoulders lead, the hands follow, the head comes last and fastest, all in one plane
/// that ends in the cut, with the haft square to the blade's way. Then the haft is levered to free the blade.
/// </summary>
internal static class AxeSwing
{
    /// <summary>Seconds: over the shoulder, to the wood, in the wood, levering it out, and home when no other blow follows. A miss swings through instead.</summary>
    public const float Raise = 0.52f, Strike = 0.23f, Stuck = 0.12f, Free = 0.20f, Return = 0.45f, Through = 0.30f;

    /// <summary>Where the lower hand holds the haft; it ends 7 cm below.</summary>
    public const float LowerHand = -0.165f;

    private const float UpperCarry = 0.27f, UpperTop = 0.44f, UpperHit = -0.072f;
    private const float Length = 0.785f; // from the lower hand to the middle of the edge
    private const float Turned = 2.15f; // how far the axe turns on its way down

    /// <summary>The axe carried across the body, as the eye sees it.</summary>
    public static readonly Grasp Carry = Grasp.Of(new Vector3(-0.15f, -0.40f, -0.50f), new Vector3(0.80f, 0.42f, -0.42f), new Vector3(-0.30f, -0.45f, -0.84f), UpperCarry, 0f);

    private static readonly Grasp s_lift = Grasp.Of(new Vector3(0.02f, -0.52f, -0.44f), new Vector3(0.55f, 0.62f, -0.50f), new Vector3(-0.62f, -0.10f, -0.70f), UpperTop, 0.35f);

    /// <summary>The way of the blade into the wood at <paramref name="edge"/>: from the right, downwards or nearly level, the more across the view the farther the arms have to reach.</summary>
    public static (Vector3 Haft, Vector3 Way) Plane(Vector3 edge, bool down)
    {
        var ahead = Math.Clamp((-edge.Z - 0.50f) / Length, 0.72f, 0.96f);
        var aside = MathF.Sqrt(1f - ahead * ahead);
        var haft = new Vector3(aside, 0f, -ahead);
        var (fall, level) = MathF.SinCos(down ? 0.68f : 0.24f);
        var way = new Vector3(-ahead, 0f, -aside) * level - Vector3.UnitY * fall;

        // The hands are where arms hang, whatever the height of the cut.
        var drop = Math.Clamp(edge.Y, -0.74f, -0.42f);
        haft = Vector3.Normalize(haft + Vector3.UnitY * Math.Clamp((edge.Y - drop) / Length, -0.6f, 0.6f));
        return (haft, Vector3.Normalize(way - haft * Vector3.Dot(way, haft)));
    }

    /// <summary>The blade in the wood.</summary>
    public static Grasp Hit(Vector3 edge, bool down)
    {
        var (haft, way) = Plane(edge, down);
        return Grasp.Of(edge - haft * Length - way * -AxeModel.Edge.Z, haft, way, UpperHit, -0.38f);
    }

    /// <summary>Up over the right shoulder, from wherever the axe is.</summary>
    public static Grasp Raising(in Grasp from, in Grasp top, float t) => Grasp.Through(from, s_lift, top, Smooth(t));

    /// <summary>The start of the way down: the blade behind the shoulder, the left hand before the right side of the chest.</summary>
    public static Grasp Top(in Grasp hit) => Striking(hit, 0f);

    /// <summary>Down into <paramref name="hit"/>; <paramref name="t"/> above 1 swings through.</summary>
    public static Grasp Striking(in Grasp hit, float t)
    {
        var (haft, way) = (Vector3.Transform(Vector3.UnitY, hit.Turn), Vector3.Transform(-Vector3.UnitZ, hit.Turn));
        var lead = t < 1f ? MathF.Sin(t * MathF.PI * 0.5f) : 1f; // the body and the hands start at once ...
        var angle = t < 1f ? -Turned * (1f - MathF.Pow(t, 2.3f)) : 1.5f * (1f - MathF.Exp(-(t - 1f) * 3f)); // ... the head whips after them
        var (sin, cos) = MathF.SinCos(angle);
        var hand = Vector3.Lerp(new Vector3(0.12f, -0.36f, -0.33f), hit.Hand, lead) + new Vector3(0.15f, -0.10f, -0.20f) * MathF.Sin(MathF.PI * Math.Min(t, 1f));
        if (t > 1f)
            hand += new Vector3(-0.10f, -0.02f, 0.12f) * (1f - MathF.Exp(-(t - 1f) * 3f));
        return Grasp.Of(hand, haft * cos + way * sin, way * cos - haft * sin, float.Lerp(UpperTop, UpperHit, Smooth(Math.Clamp((t - 0.22f) / 0.68f, 0f, 1f))), float.Lerp(0.75f, hit.Twist, lead));
    }

    /// <summary>The haft is pushed up and pulled back, so that the blade comes out the way it went in.</summary>
    public static Grasp Freeing(in Grasp hit, float t)
    {
        var (haft, way) = (Vector3.Transform(Vector3.UnitY, hit.Turn), Vector3.Transform(-Vector3.UnitZ, hit.Turn));
        var pry = MathF.Sin(MathF.PI * Math.Min(t * 1.3f, 1f)) * 0.13f;
        var back = Smooth(Math.Clamp((t - 0.35f) / 0.65f, 0f, 1f));
        var (sin, cos) = MathF.SinCos(-0.30f * back);
        var up = Vector3.Cross(haft, way);
        if (up.Y < 0f)
            up = -up;
        var pried = Vector3.Normalize(haft * cos + way * sin - up * pry);
        return Grasp.Of(hit.Hand + up * pry * 0.5f - way * 0.06f * back, pried, way * cos - haft * sin, float.Lerp(UpperHit, 0.06f, back), float.Lerp(hit.Twist, -0.1f, back));
    }

    public static float Smooth(float t) => t * t * (3f - 2f * t);
}

/// <summary>Where shoulders, elbows and hands are for a <see cref="Grasp"/>.</summary>
internal static class Arms
{
    /// <summary>One arm: its glove, the sleeve from the wrist to the elbow, and the one from the elbow to the shoulder.</summary>
    public readonly record struct Arm(LocalTransform Glove, LocalTransform Forearm, LocalTransform UpperArm);

    /// <summary>Bends an arm to the haft. <paramref name="roll"/> remembers how the hand lies round the haft (in the axe's space), so that it never flips.</summary>
    public static Arm Reach(in Grasp grasp, bool left, ref Vector3 roll, float ease)
    {
        var side = left ? -1f : 1f;
        var (sin, cos) = MathF.SinCos(-grasp.Twist);
        var shoulder = new Vector3(side * 0.19f * cos, -0.33f, 0.10f - side * 0.19f * sin);
        var pole = Vector3.Normalize(new Vector3(side * (left ? 0.45f : 0.62f), -0.85f, 0.22f));
        var haft = Vector3.Transform(Vector3.UnitY, grasp.Turn);
        var hold = grasp.At(left ? AxeSwing.LowerHand : grasp.Slide);

        // The hand turns about the haft until the wrist looks at the elbow.
        var stretch = 1f;
        var elbow = Elbow(ref shoulder, hold, pole, ref stretch);
        var back = elbow - hold;
        back -= haft * Vector3.Dot(back, haft);
        var wanted = back.LengthSquared() > 1e-4f ? Vector3.Transform(Vector3.Normalize(back), Quaternion.Conjugate(grasp.Turn)) : roll;
        roll = roll == default ? wanted : Vector3.Lerp(roll, wanted, ease);
        roll = new Vector3(roll.X, 0f, roll.Z) is var flat && flat.LengthSquared() > 1e-5f ? Vector3.Normalize(flat) : wanted;
        back = Vector3.Transform(roll, grasp.Turn);
        var hand = new Basis(Vector3.Cross(haft, back), haft, back).GetRotation();
        var wrist = hold + Vector3.Transform(new Vector3(side * 0.010f, 0f, ArmModel.ToWrist), hand);
        elbow = Elbow(ref shoulder, wrist, pole, ref stretch);
        return new Arm(new LocalTransform(hold, hand), Bone(wrist, elbow, haft, stretch), Bone(elbow, shoulder, haft, stretch));
    }

    // The elbow between a shoulder and a wrist. For a cut that is far down the arm gets up to a quarter longer, which nobody sees from above; the rest the shoulder gives.
    private static Vector3 Elbow(ref Vector3 shoulder, Vector3 wrist, Vector3 pole, ref float stretch)
    {
        const float length = (ArmModel.Forearm + ArmModel.UpperArm) * 0.985f;
        var way = wrist - shoulder;
        var distance = way.Length();
        stretch = Math.Clamp(distance / length, 1f, 1.25f);
        var (longest, upper, fore) = (length * stretch, ArmModel.UpperArm * stretch, ArmModel.Forearm * stretch);
        if (distance > longest)
        {
            shoulder = wrist - way * (longest / distance);
            distance = longest;
        }

        distance = MathF.Max(distance, 0.08f);
        way = Vector3.Normalize(way);
        var along = (upper * upper - fore * fore + distance * distance) / (2f * distance);
        var aside = MathF.Sqrt(MathF.Max(upper * upper - along * along, 0f));
        return shoulder + way * along + Vector3.Normalize(pole - way * Vector3.Dot(pole, way)) * aside;
    }

    private static LocalTransform Bone(Vector3 from, Vector3 to, Vector3 up, float stretch)
    {
        var z = Vector3.Normalize(to - from);
        var x = Vector3.Cross(up, z);
        x = x.LengthSquared() > 1e-4f ? Vector3.Normalize(x) : Vector3.Normalize(Vector3.Cross(Vector3.UnitX, z));
        return new LocalTransform(from, new Basis(x, Vector3.Cross(z, x), z).GetRotation(), new Vector3(1f, 1f, stretch));
    }
}
