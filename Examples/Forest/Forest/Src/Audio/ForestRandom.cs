namespace Forest;

/// <summary>
/// A small deterministic random source (SplitMix64): the same seed gives the same steps and the same bird schedule on
/// every machine. A value type with no allocation, so the per-frame schedulers can own one.
/// </summary>
public struct ForestRandom(ulong seed)
{
    private ulong _state = seed;

    public ulong NextULong()
    {
        var z = _state += 0x9E3779B97F4A7C15UL;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }

    /// <summary>Uniform in [0, 1).</summary>
    public float NextFloat() => (NextULong() >> 40) * (1f / (1 << 24));

    /// <summary>Uniform in [-1, 1).</summary>
    public float NextSigned() => NextFloat() * 2f - 1f;

    /// <summary>Uniform in [<paramref name="min"/>, <paramref name="max"/>).</summary>
    public float Range(float min, float max) => min + (max - min) * NextFloat();

    /// <summary>Uniform in [<paramref name="min"/>, <paramref name="max"/>).</summary>
    public int Range(int min, int max) => max <= min ? min : min + (int)(NextULong() % (ulong)(max - min));

    /// <summary>Log-uniform in [<paramref name="min"/>, <paramref name="max"/>) (frequencies).</summary>
    public float LogRange(float min, float max) => min * MathF.Pow(max / min, NextFloat());

    /// <summary>An exponential interval with mean <paramref name="mean"/> (a Poisson process).</summary>
    public float Exponential(float mean) => -mean * MathF.Log(1f - NextFloat() * 0.999999f);
}
