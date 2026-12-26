using System.Numerics;
using System.Text.RegularExpressions;
using MainframeEngine;

namespace Forest.Tests;

/// <summary>The recordings themselves: every one listed and read, seamless loops, calm levels, every surface and species.</summary>
public sealed class ForestSoundBankTests
{
    private static ForestSoundBank Bank => ForestSoundBank.Shared;

    private static float[] Samples(AudioStream stream)
    {
        Assert.Null(stream.LoadError);
        Assert.False(stream.IsStreamed);
        return stream.DecodedSamples.ToArray();
    }

    /// <summary>Every stream of the bank, by its file.</summary>
    private static IEnumerable<AudioStream> All() =>
    [
        Bank.WindRoar, Bank.LeafRustle, Bank.Brook, Bank.Falls, Bank.Lapping, Bank.Fire,
        .. ForestSoundBank.FootstepSurfaces.SelectMany(static it => Bank.Footsteps(it)),
        .. ForestSoundBank.AllSpecies.SelectMany(static it => Bank.Birds(it)),
        .. Enum.GetValues<WoodSound>().SelectMany(static it => Bank.Woodcutting(it)),
    ];

    [Fact]
    public void EveryRecordingIsUsedAndHasItsImportSettings()
    {
        var folder = AssetDatabase.Current.ToAbsolutePath(ForestSoundBank.Folder);
        var files = Directory.EnumerateFiles(folder, "*.ogg", SearchOption.AllDirectories)
            .Select(it => $"{ForestSoundBank.Folder}/{Path.GetRelativePath(folder, it).Replace('\\', '/')}").Order(StringComparer.Ordinal).ToArray();
        var used = All().Select(static it => it.File!).ToHashSet(StringComparer.Ordinal);
        Assert.Subset(files.ToHashSet(StringComparer.Ordinal), used);
        // The large world's sounds, until the bank has them: then this list goes.
        Assert.All(files.Where(it => !used.Contains(it)), static it => Assert.True(it.Contains("/fishing/") || it.EndsWith("/surf.ogg", StringComparison.Ordinal), $"never heard: {it}"));
        Assert.All(files, it => Assert.True(File.Exists(AssetDatabase.Current.ToAbsolutePath(it) + ".mfmeta"), it));
        Assert.All(All(), static it => Assert.True(it.Preload(), $"{it.File}: {it.LoadError}"));

        // Whatever is heard is listed with its source, and nothing else is.
        var notice = File.ReadAllText(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "NOTICE.md")));
        var listed = Regex.Matches(notice, "`((?:ambience|water|fire|birds|footsteps|wood|fishing)/[a-z-]+)`").Select(static it => it.Groups[1].Value).Distinct().Order(StringComparer.Ordinal);
        Assert.Equal(files.Select(static it => Regex.Replace(it[(ForestSoundBank.Folder.Length + 1)..^4], "-[0-9]+$", "")).Distinct().Order(StringComparer.Ordinal), listed);
        Assert.True(files.Sum(it => new FileInfo(AssetDatabase.Current.ToAbsolutePath(it)).Length) < 6_000_000, "the recordings are over 6 MB");
    }

    public static TheoryData<string> Loops => ["wind", "leaves", "brook", "falls", "lapping", "fire"];

    private static (AudioStream Stream, float Rms) Loop(string name) => name switch
    {
        "wind" => (Bank.WindRoar, 0.1f),
        "leaves" => (Bank.LeafRustle, 0.06f),
        "brook" => (Bank.Brook, 0.1f),
        "lapping" => (Bank.Lapping, 0.07f),
        "fire" => (Bank.Fire, 0.08f),
        _ => (Bank.Falls, 0.16f),
    };

    [Theory]
    [MemberData(nameof(Loops))]
    public void LoopsAreSeamless(string name)
    {
        // The jump from the last frame back to the first is no bigger than the signal's ordinary sample-to-sample steps.
        var stream = Loop(name).Stream;
        Assert.True(stream.Loop);
        var (samples, channels) = (Samples(stream), stream.Channels);
        Assert.Equal(name is "wind" or "leaves" ? 2 : 1, channels);
        for (var c = 0; c < channels; c++)
        {
            var largest = 0f;
            for (var i = channels + c; i < samples.Length; i += channels)
                largest = MathF.Max(largest, MathF.Abs(samples[i] - samples[i - channels]));
            var seam = MathF.Abs(samples[c] - samples[samples.Length - channels + c]);
            Assert.True(seam <= largest * 0.5f, $"{name} channel {c}: seam step {seam} vs largest {largest}");
        }
    }

    [Theory]
    [MemberData(nameof(Loops))]
    public void LoopsSitAtTheirLevelWithHeadroom(string name)
    {
        var (stream, expected) = Loop(name);
        var samples = Samples(stream);
        Assert.InRange(SignalTools.Rms(samples), expected * 0.8f, expected * 1.05f);
        Assert.True(SignalTools.Peak(samples) <= 0.9f, $"{name}: peak {SignalTools.Peak(samples)}");
    }

    [Fact]
    public void TheWindHasGustsAndTheRightChannelIsItsOwn()
    {
        foreach (var bed in (AudioStream[])[Bank.WindRoar, Bank.LeafRustle])
        {
            var samples = Samples(bed);
            var seconds = samples.Chunk(bed.SampleRate * 2).Select(static it => SignalTools.Rms(it)).ToArray();
            Assert.True(seconds.Max() > 2f * seconds.Min(), $"{bed.File}: {seconds.Min()} … {seconds.Max()}");

            // Decorrelated channels: a wide bed, not a mono one.
            double lr = 0, ll = 0, rr = 0;
            for (var i = 0; i < samples.Length; i += 2)
            {
                lr += samples[i] * samples[i + 1];
                ll += samples[i] * samples[i];
                rr += samples[i + 1] * samples[i + 1];
            }

            Assert.InRange(lr / Math.Sqrt(ll * rr), -0.3, 0.3);
        }
    }

    /// <summary>Zero crossings per second, a cheap measure of how bright a sound is.</summary>
    private static float Brightness(AudioStream stream)
    {
        var samples = Samples(stream);
        var crossings = 0;
        for (var i = 1; i < samples.Length; i++)
            if ((samples[i - 1] < 0) != (samples[i] < 0))
                crossings++;
        return crossings / (float)stream.Length;
    }

    [Fact]
    public void EveryOneShotStartsAtOnceAndEndsInSilence()
    {
        foreach (var stream in All().Where(static it => !it.Loop))
        {
            var samples = Samples(stream);
            Assert.Equal(1, stream.Channels);
            Assert.True(SignalTools.Peak(samples) is > 0.1f and <= 1f, $"{stream.File}: peak {SignalTools.Peak(samples)}");
            Assert.True(MathF.Abs(samples[0]) < 0.02f && MathF.Abs(samples[^1]) < 0.02f, $"{stream.File}: {samples[0]} … {samples[^1]}");
        }

        // What answers a foot or a blow must not come late.
        foreach (var stream in ForestSoundBank.FootstepSurfaces.SelectMany(static it => Bank.Footsteps(it)).Concat(Bank.Woodcutting(WoodSound.Chop)).Concat(Bank.Woodcutting(WoodSound.Thud)))
        {
            var samples = Samples(stream);
            var loud = SignalTools.Peak(samples) * 0.25f;
            var heard = Array.FindIndex(samples, it => MathF.Abs(it) > loud) / (float)stream.SampleRate;
            Assert.True(heard < 0.08f, $"{stream.File}: heard after {heard * 1000f:0} ms");
            Assert.InRange(stream.Length, 0.3, 0.7);
        }
    }

    [Fact]
    public void SurfacesSoundDifferent()
    {
        static float Of(string surface) => Bank.Footsteps(surface).Average(Brightness);
        Assert.True(Of("leaves") > 2f * Of("moss"));
        Assert.True(Of("gravel") > 1.5f * Of("wood"));
    }

    [Fact]
    public void TheBankMapsSurfacesAndKeepsVariationsApart()
    {
        foreach (var surface in ForestSoundBank.FootstepSurfaces)
        {
            var set = Bank.Footsteps(surface);
            Assert.Equal(ForestSoundBank.FootstepVariants, set.Length);
            Assert.All(set, s => Assert.Equal(ForestSoundBank.FootstepPitchRandomness, s.PitchRandomness));
            Assert.Equal(set.Length, set.Select(s => SignalTools.Rms(Samples(s))).Distinct().Count());
        }

        Assert.Same(Bank.Footsteps("leaves"), Bank.Footsteps("leaf_litter"));
        Assert.Same(Bank.Footsteps("dirt"), Bank.Footsteps("path"));
        Assert.Same(Bank.Footsteps("default"), Bank.Footsteps("lava"));
        Assert.Same(Bank.Footsteps("default"), Bank.Footsteps(null));
        Assert.All(ForestSoundBank.AllSpecies, static it => Assert.True(Bank.Birds(it).Length >= 2));
    }

    [Fact]
    public void WaterLapsAtTheNearestPointOfThePond()
    {
        var (centre, radii) = (ValleyLayout.PondCentre, ValleyLayout.PondRadii);
        foreach (var from in (Vector2[])[new(-60f, 5f), new(40f, 30f), new(3f, -25f), new(-10f, 6f), new(0.5f, 40f)])
        {
            var listener = new Vector3(centre.X + from.X, 2f, centre.Y + from.Y);
            var at = ShoreSound.OnPond(listener);
            var on = (new Vector2(at.X, at.Z) - centre) / radii;
            Assert.Equal(1f, on.Length(), 3);
            Assert.Equal(ValleyLayout.PondLevel, at.Y);
            var closest = Enumerable.Range(0, 3600).Min(i =>
            {
                var (sin, cos) = MathF.SinCos(i * MathF.Tau / 3600f);
                return Vector2.Distance(from, new Vector2(cos, sin) * radii);
            });
            Assert.InRange(Vector2.Distance(from, new Vector2(at.X, at.Z) - centre), closest - 0.05f, closest + 0.1f);
        }
    }

    [Fact]
    public void RandomIsStableAcrossMachines()
    {
        // SplitMix64's published first outputs for seed 0 pin the generator (the schedules depend on it).
        var r = new ForestRandom(0);
        Assert.Equal(0xE220A8397B1DCDAFUL, r.NextULong());
        Assert.Equal(0x6E789E6AA1B965F4UL, r.NextULong());
        var f = new ForestRandom(1);
        for (var i = 0; i < 1000; i++)
        {
            Assert.InRange(f.NextFloat(), 0f, 0.99999994f);
            Assert.InRange(f.Range(3, 7), 3, 6);
        }
    }
}
