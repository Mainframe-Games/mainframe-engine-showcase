namespace Forest.Tests;

/// <summary>Levels of samples.</summary>
internal static class SignalTools
{
    public static float Peak(ReadOnlySpan<float> samples)
    {
        var peak = 0f;
        foreach (var s in samples)
            peak = MathF.Max(peak, MathF.Abs(s));
        return peak;
    }

    public static float Rms(ReadOnlySpan<float> samples)
    {
        if (samples.IsEmpty)
            return 0f;
        double sum = 0;
        foreach (var s in samples)
            sum += (double)s * s;
        return (float)Math.Sqrt(sum / samples.Length);
    }
}
