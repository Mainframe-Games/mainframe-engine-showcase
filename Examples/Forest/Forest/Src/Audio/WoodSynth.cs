namespace Forest;

/// <summary>What is heard when a tree is cut down (<see cref="ForestSynth.Woodcutting"/>).</summary>
public enum WoodSound
{
    /// <summary>An axe bites into green wood.</summary>
    Chop,

    /// <summary>The axe goes through the air.</summary>
    Swish,

    /// <summary>The axe hits something that it does not cut.</summary>
    Thud,

    /// <summary>The wood that is left gives a little.</summary>
    Creak,

    /// <summary>It breaks: fibres tear for seconds.</summary>
    Break,

    /// <summary>The crown goes through the air and through other crowns.</summary>
    Fall,

    /// <summary>The tree hits the ground.</summary>
    Crash,
}

public static partial class ForestSynth
{
    /// <summary>How many variations of a sound there are.</summary>
    public static int VariantsOf(WoodSound sound) => sound switch
    {
        WoodSound.Chop => 6,
        WoodSound.Swish or WoodSound.Creak or WoodSound.Thud => 3,
        _ => 2,
    };

    /// <summary>One sound of woodcutting, mono at <see cref="Rate"/>.</summary>
    public static float[] Woodcutting(WoodSound sound, ulong seed)
    {
        var r = new ForestRandom(seed);
        var (seconds, peak) = sound switch
        {
            WoodSound.Chop => (0.6f, 0.72f),
            WoodSound.Swish => (0.35f, 0.16f),
            WoodSound.Thud => (0.35f, 0.5f),
            WoodSound.Creak => (1.6f, 0.4f),
            WoodSound.Break => (3.2f, 0.85f),
            WoodSound.Fall => (4.2f, 0.45f),
            _ => (3.4f, 0.95f),
        };
        var b = new float[(int)(seconds * Rate)];
        var p = r.Range(0.9f, 1.12f);
        switch (sound)
        {
            case WoodSound.Chop:
                // The trunk is a heavy bar: a dull knock with a short woody ring, a sharp crack in front and splinters behind.
                Thump(b, 0, 92 * p, 0.055f, 0.95f);
                NoiseBurst(b, 0, 0.012f, 0.0004f, 0.003f, FilterKind.HighPass, 1800, 0.7f, 0.75f, ref r);
                NoiseBurst(b, 0, 0.09f, 0.001f, 0.022f, FilterKind.BandPass, 950 * p, 0.8f, 0.8f, ref r);
                Modes(b, 0, [178 * p, 345 * p, 560 * p, 905 * p, 1430 * p], [0.075f, 0.055f, 0.04f, 0.026f, 0.014f], 0.62f, ref r);
                Grains(b, (int)(0.008f * Rate), 0.12f, 26, 2600 * p, 1.2f, 0.32f, ref r);
                Grains(b, (int)(0.16f * Rate), 0.3f, 9, 3400 * p, 1.4f, 0.12f, ref r); // chips land
                break;
            case WoodSound.Swish:
                Sweep(b, 0, 0.32f, 380 * p, 1500 * p, 0.17f, 0.05f, 1f, ref r);
                break;
            case WoodSound.Thud:
                Thump(b, 0, 120 * p, 0.04f, 0.8f);
                NoiseBurst(b, 0, 0.02f, 0.0005f, 0.004f, FilterKind.HighPass, 1500, 0.7f, 0.5f, ref r);
                Modes(b, 0, [260 * p, 610 * p, 1240 * p], [0.05f, 0.03f, 0.018f], 0.4f, ref r);
                break;
            case WoodSound.Creak:
                Groan(b, 0, 1.4f, 34 * p, 62 * p, 0.5f, ref r);
                for (var at = 0.1f; at < 1.2f; at += r.Exponential(0.32f))
                    Snap(b, (int)(at * Rate), r.Range(0.15f, 0.5f), ref r);
                break;
            case WoodSound.Break:
                // It starts with single fibres and ends in a roar of them.
                Groan(b, 0, 2.6f, 30 * p, 85 * p, 0.45f, ref r);
                for (var at = 0f; at < 2.9f;)
                {
                    var rush = at / 2.9f;
                    Snap(b, (int)(at * Rate), r.Range(0.2f, 0.55f) + 0.45f * rush, ref r);
                    at += r.Exponential(float.Lerp(0.16f, 0.028f, rush));
                }

                Thump(b, (int)(0.02f * Rate), 70 * p, 0.09f, 0.9f);
                Snap(b, 0, 1.2f, ref r);
                break;
            case WoodSound.Fall:
                Sweep(b, 0, 4.1f, 260 * p, 1250 * p, 3.4f, 0.22f, 0.8f, ref r);
                Sweep(b, 0, 4.1f, 1800 * p, 4200 * p, 3.6f, 0.2f, 0.5f, ref r);
                for (var at = 1.2f; at < 4f; at += r.Exponential(0.2f))
                    Grains(b, (int)(at * Rate), 0.12f, 12, 3200 * p, 1f, 0.05f + 0.06f * at, ref r);
                break;
            default:
                // The trunk and then the crown: a deep blow, branches that break, leaves that settle.
                Thump(b, 0, 44 * p, 0.2f, 1.3f);
                Thump(b, (int)(0.11f * Rate), 58 * p, 0.14f, 0.7f);
                NoiseBurst(b, 0, 0.5f, 0.004f, 0.12f, FilterKind.LowPass, 320, 0.7f, 1.4f, ref r);
                NoiseBurst(b, 0, 1.6f, 0.03f, 0.38f, FilterKind.BandPass, 1700 * p, 0.5f, 0.55f, ref r);
                for (var at = 0.02f; at < 1.3f; at += r.Exponential(0.045f + at * 0.09f))
                    Snap(b, (int)(at * Rate), r.Range(0.2f, 0.7f) * MathF.Exp(-at * 1.3f), ref r);
                Grains(b, (int)(0.1f * Rate), 3f, 900, 3600 * p, 0.8f, 0.2f, ref r);
                break;
        }

        SignalTools.FadeEnds(b, Rate / 500);
        SignalTools.NormalizePeak(b, peak * r.Range(0.93f, 1f));
        return b;
    }

    /// <summary>One fibre, or a bundle of them, that snaps.</summary>
    private static void Snap(float[] b, int at, float gain, ref ForestRandom r)
    {
        if (at >= b.Length)
            return;
        var p = r.Range(0.7f, 1.6f);
        NoiseBurst(b, at, 0.02f, 0.0003f, r.Range(0.002f, 0.007f), FilterKind.BandPass, 1900 * p, 0.8f, gain, ref r);
        Modes(b, at, [420 * p, 980 * p, 2100 * p], [0.018f, 0.011f, 0.006f], gain * 0.6f, ref r);
    }

    /// <summary>Wood that slides on wood in tiny jerks, faster and faster: each jerk rings the trunk.</summary>
    private static void Groan(float[] b, int at, float duration, float fromHz, float toHz, float gain, ref ForestRandom r)
    {
        for (var t = 0f; t < duration;)
        {
            var u = t / duration;
            var level = MathF.Sin(MathF.PI * MathF.Min(u * 1.15f, 1f)) * gain * r.Range(0.5f, 1f);
            Modes(b, at + (int)(t * Rate), [310f * (1f + 0.15f * u), 730f, 1320f], [0.012f, 0.008f, 0.004f], level, ref r);
            t += r.Range(0.75f, 1.3f) / float.Lerp(fromHz, toHz, u * u);
        }
    }
}
