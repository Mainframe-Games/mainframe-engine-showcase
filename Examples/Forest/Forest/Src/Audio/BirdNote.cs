namespace Forest;

/// <summary>What a <see cref="BirdNote"/> is made of.</summary>
public enum BirdTone
{
    /// <summary>A pure whistle.</summary>
    Sine,

    /// <summary>A sharper one.</summary>
    Triangle,

    /// <summary>A knock on wood: a tone with noise in it.</summary>
    Knock,
}

/// <summary>One note of a bird (<see cref="BirdSynth"/>): a tone that slides, jumps and trembles under a simple envelope.</summary>
public readonly record struct BirdNote()
{
    public float Volume { get; init; } = 1f;

    /// <summary>The pitch it starts at, Hz.</summary>
    public float Frequency { get; init; }

    /// <summary>Seconds of the envelope: up, held at <see cref="SustainVolume"/>, and out.</summary>
    public float Attack { get; init; }

    public float Sustain { get; init; }

    public float Release { get; init; }

    public float SustainVolume { get; init; } = 1f;

    public BirdTone Tone { get; init; }

    /// <summary>How fast the pitch goes up (or down), Hz a second.</summary>
    public float Slide { get; init; }

    /// <summary>Hz the pitch jumps by, once, after <see cref="PitchJumpTime"/> seconds.</summary>
    public float PitchJump { get; init; }

    public float PitchJumpTime { get; init; }

    /// <summary>Seconds after which the slide starts over from <see cref="Frequency"/> (a trill); 0: never.</summary>
    public float RepeatTime { get; init; }

    /// <summary>How deep the level dips between the repeats, 0 to 1.</summary>
    public float Tremolo { get; init; }

    /// <summary>How much the pitch is torn by noise, 0 to 1.</summary>
    public float Noise { get; init; }

    /// <summary>The note as mono samples.</summary>
    public float[] Render(int rate)
    {
        var length = Attack + Sustain + Release;
        var samples = new float[Math.Max(1, (int)(length * rate))];
        var random = new ForestRandom((ulong)BitConverter.SingleToUInt32Bits(Frequency));
        var phase = 0f;
        for (var i = 0; i < samples.Length; i++)
        {
            var t = i / (float)rate;
            var since = RepeatTime > 0f ? t % RepeatTime : t;
            var hz = Frequency + Slide * since + (PitchJumpTime > 0f && t >= PitchJumpTime ? PitchJump : 0f);
            phase = (phase + hz * (1f + Noise * random.Range(-1f, 1f)) / rate) % 1f;
            var wave = Tone switch
            {
                BirdTone.Triangle => 1f - 4f * MathF.Abs(phase - 0.5f),
                BirdTone.Knock => Math.Clamp(MathF.Tan(MathF.Tau * phase) * 0.5f, -1f, 1f),
                _ => MathF.Sin(MathF.Tau * phase),
            };
            var level = t < Attack ? t / Attack
                : t < Attack + Sustain ? SustainVolume
                : SustainVolume * (length - t) / MathF.Max(Release, 1e-4f);
            if (Tremolo > 0f && RepeatTime > 0f)
                level *= 1f - Tremolo * (0.5f - 0.5f * MathF.Cos(MathF.Tau * since / RepeatTime + MathF.PI));
            samples[i] = wave * level * Volume;
        }

        return samples;
    }
}
