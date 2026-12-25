using System.Numerics;
using MainframeEngine;
using MainframeEngine.Audio;
using MainframeEngine.Ecs;

namespace Neon.Tests;

/// <summary>
/// Renders the soundscape through the engine's offline path (the manual null device, Neon's bus layout, the master
/// mix) into <c>Examples/Neon/artifacts/audio/*.wav</c> for listening (<c>just neon-audio</c>), plus every raw sound into
/// <c>artifacts/audio/sounds/</c>, and checks the levels numerically: nothing clips, everything is audible, the mix
/// stays calm, and inside is duller than out.
/// </summary>
[Collection(AudioCollection.Name)]
public sealed class NeonAudioRenderTests(ITestOutputHelper output)
{
    private static string OutputFolder
    {
        get
        {
            var folder = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "artifacts", "audio"));
            Directory.CreateDirectory(folder);
            return folder;
        }
    }

    private static float Db(float linear) => 20f * MathF.Log10(MathF.Max(linear, 1e-9f));

    /// <summary>Renders <paramref name="seconds"/> of a scene set up by <paramref name="setup"/>; returns the samples and (RMS, peak) in dBFS.</summary>
    private (float[] Samples, float Rms, float Peak) Render(string name, float seconds, Action<AudioHarness> setup,
        Action<AudioHarness, int>? perTick = null, bool floor = true)
    {
        using var h = new AudioHarness(floor);
        setup(h);
        h.Run(2); // let the loops start
        h.Capture = new List<float>((int)(seconds * AudioHarness.Rate * 2) + 4096);
        h.RunSeconds(seconds, tick => perTick?.Invoke(h, tick));
        var samples = h.Capture.ToArray();
        WavWriter.Write(Path.Combine(OutputFolder, name + ".wav"), samples, 2, AudioHarness.Rate, WavSampleFormat.Pcm16);

        Assert.True(Array.TrueForAll(samples, float.IsFinite), "non-finite samples");
        var rms = Db(SignalTools.Rms(samples));
        var peak = Db(SignalTools.Peak(samples));
        output.WriteLine($"{name,-26} RMS {rms,6:0.0} dBFS   peak {peak,6:0.0} dBFS   > 2 kHz {HighShare(samples, 2000f),5:0.00}");
        return (samples, rms, peak);
    }

    /// <summary>The share of the left channel's energy above <paramref name="hz"/> (4th-order high-pass).</summary>
    private static float HighShare(float[] stereo, float hz)
    {
        var a = Biquad.HighPass(hz, 0.707, AudioHarness.Rate);
        var b = Biquad.HighPass(hz, 0.707, AudioHarness.Rate);
        double passed = 0, total = 0;
        for (var i = 0; i < stereo.Length; i += 2)
        {
            var y = b.Process(a.Process(stereo[i]));
            passed += y * y;
            total += stereo[i] * stereo[i];
        }

        return total > 0 ? (float)(passed / total) : 0f;
    }

    private static Soundscape Quiet(AudioHarness h, NeonAudio? city = null)
    {
        var knobs = city ?? new NeonAudio();
        knobs.RainVolumeDb = knobs.CityVolumeDb = -80f;
        return h.AddAudio(cityEvents: city is not null, knobs);
    }

    [Fact]
    public void TheBedsAreCalmInsideAndOpenOnTheBalcony()
    {
        var inside = Render("beds-inside", 8f, h =>
        {
            h.AddListener(new Vector3(0, 1.6f, 0));
            h.AddAudio();
        });
        var balcony = Render("beds-balcony", 8f, h =>
        {
            h.AddListener(new Vector3(0, 1.6f, 7f));
            h.AddAudio();
        });
        var walker = default(Entity);
        Render("beds-walk-out", 10f, h =>
        {
            walker = h.AddListener(new Vector3(0, 1.6f, 1f));
            h.AddAudio();
        }, (h, tick) => h.World.Get<LocalTransform>(walker).Translation = new Vector3(0, 1.6f, 1f + 7f * tick / 600f));

        Assert.InRange(inside.Rms, -46f, -28f);
        Assert.InRange(balcony.Rms, -40f, -20f);
        Assert.True(balcony.Rms > inside.Rms + 2f, $"balcony {balcony.Rms:0.0} vs inside {inside.Rms:0.0}");
        Assert.True(HighShare(balcony.Samples, 2000f) > 3f * HighShare(inside.Samples, 2000f), "the glass takes the hiss away");
        Assert.True(balcony.Peak < -8f && inside.Peak < -14f, $"peaks {balcony.Peak:0.0} / {inside.Peak:0.0}");
    }

    public static TheoryData<string, NeonSound, float, string> Loops => new()
    {
        { "shower-2m", NeonSound.Shower, 2f, NeonAudio.BathroomBus },
        { "tap-1m", NeonSound.Tap, 1f, NeonAudio.BathroomBus },
        { "fridge-1m", NeonSound.FridgeHum, 1f, NeonAudio.FoleyBus },
        { "pc-fans-1m", NeonSound.PcFans, 1f, NeonAudio.FoleyBus },
        { "tv-static-3m", NeonSound.TvStatic, 3f, NeonAudio.TvBus },
        { "tv-jingle-3m", NeonSound.TvJingle, 3f, NeonAudio.TvBus },
        { "train-80m", NeonSound.TrainRumble, 80f, NeonAudio.AmbienceBus },
        { "airship-150m", NeonSound.AirshipDrone, 150f, NeonAudio.AmbienceBus },
    };

    [Theory]
    [MemberData(nameof(Loops))]
    public void EachLoopIsAudibleAndCalm(string name, NeonSound sound, float distance, string bus)
    {
        var (_, rms, peak) = Render(name, 6f, h =>
        {
            h.AddListener(new Vector3(0, 1.6f, 7f)); // on the balcony: outdoor emitters unmuffled
            Quiet(h);
            var anchor = h.World.Spawn(new LocalTransform(new Vector3(0, 1.6f, 7f - distance)), default(GlobalTransform));
            Soundscape.Spawn(h.World, sound, anchor, bus: bus);
        });
        Assert.InRange(rms, -52f, -18f);
        Assert.True(peak < -6f, $"{name}: peak {peak:0.0} dBFS");
    }

    [Fact]
    public void TheFoleyIsClearButNotLoud()
    {
        var sequence = new[]
        {
            NeonSound.DoorOpen, NeonSound.DoorClose, NeonSound.SliderOpen, NeonSound.SliderClose, NeonSound.SwitchClick,
            NeonSound.LockedBuzz, NeonSound.TvBlip, NeonSound.KeyClick, NeonSound.KeyClick, NeonSound.KeyClick, NeonSound.KeyClick,
        };
        var (_, _, peak) = Render("foley", 13f, h =>
        {
            h.AddListener(new Vector3(0, 1.6f, 0));
            Quiet(h);
        }, (h, tick) =>
        {
            var index = tick < 420 ? tick / 60 : 7 + (tick - 420) / 9; // a second each, then fast typing
            if ((tick < 420 && tick % 60 == 0) || (tick >= 420 && (tick - 420) % 9 == 0 && index < sequence.Length + 30))
                h.Play(sequence[Math.Min(index, sequence.Length - 1)], new Vector3(1.5f, 1.2f, -1.5f));
        });
        Assert.InRange(peak, -24f, -6f);
    }

    [Fact]
    public void TheCityIsFarAwayAndDullerFromInside()
    {
        // A horn, a siren or a chime every second or two, and flying cars.
        (float[] Samples, float Rms, float Peak) City(string name, float z) => Render(name, 20f, h =>
        {
            h.AddListener(new Vector3(0, 1.6f, z));
            Quiet(h, new NeonAudio { CityEventInterval = 2f, FlyByInterval = 8f });
        });

        var outside = City("city-events-balcony", 7f);
        var inside = City("city-events-inside", 0f);
        Assert.InRange(outside.Peak, -40f, -6f);
        Assert.True(HighShare(inside.Samples, 1500f) < HighShare(outside.Samples, 1500f) * 0.5f, "muffled indoors");
    }

    public static TheoryData<string> Surfaces => [.. NeonSynth.FootstepSurfaces];

    [Theory]
    [MemberData(nameof(Surfaces))]
    public void FootstepsAreClearButNotLoud(string surface)
    {
        var walker = default(Entity);
        var (_, _, peak) = Render($"footsteps-{surface}", 3f, h =>
        {
            walker = h.Controller.AddPlayer().Entity;
            Quiet(h);
        }, (h, tick) =>
        {
            if (tick % 27 == 0)
                h.Step(walker, surface);
        });
        Assert.InRange(peak, -28f, -8f);
    }

    [Theory]
    [InlineData(0, 0f)]
    [InlineData(0, 1f)]
    [InlineData(1, 0f)]
    [InlineData(1, 1f)]
    public void TheStereoPlaysAndMufflesThroughWalls(int song, float muffle)
    {
        var (samples, rms, peak) = Render($"music-{NeonMusic.Songs[song].Id}-muffle-{muffle:0}", 12f, h =>
        {
            h.AddListener(new Vector3(0, 1.6f, 0));
            Quiet(h);
            h.Stereo.Muffle = muffle;
            h.PlayTrack(h.AddStereo(new Vector3(0, 1f, -2f)), song);
        });
        Assert.InRange(rms, -40f, -14f);
        Assert.True(peak < -4f, $"peak {peak:0.0} dBFS");
        var high = HighShare(samples, 2000f);
        if (muffle >= 1f)
            Assert.True(high < 0.003f, $"muffled, but {high:0.0000} above 2 kHz");
        else
            Assert.True(high > 0.01f, $"open, but only {high:0.0000} above 2 kHz");
    }

    [Fact]
    public void TheWholeApartmentWalkingToTheBalconyStaysCalm()
    {
        TestPlayer? player = null;
        var leg = 0;
        var (steps, end) = (0, Vector3.Zero);
        var (_, rms, peak) = Render("mix-walk-to-balcony", 14f, h =>
        {
            var apartment = h.Controller.AddApartment();
            player = h.Controller.AddPlayer(new Vector3(0f, 0f, -2f), yawDegrees: 180f);
            h.AddAudio(cityEvents: true);
            h.PlayTrack(apartment.Stereo, 0);
            h.World.Get<Door>(apartment.Doors["Door_Balcony"]).IsOpen = true;
        }, (h, _) =>
        {
            // Past the stairs, to the slider and out (the apartment walk's route), at a stroll.
            ReadOnlySpan<Vector2> route = [new(0f, 4.45f), new(-0.95f, 4.6f), new(2.7f, 4.6f), new(2.7f, 7f)];
            var p = end = player!.Position;
            steps = player.Walker.Footsteps;
            while (leg < route.Length && Vector2.Distance(route[leg], new Vector2(p.X, p.Z)) < 0.35f)
                leg++;
            if (leg >= route.Length)
            {
                h.Controller.Release("move_forward");
                return;
            }

            var d = route[leg] - new Vector2(p.X, p.Z);
            player.Face(float.RadiansToDegrees(MathF.Atan2(-d.X, -d.Y)));
            h.Controller.Hold("move_forward", 0.6f);
        }, floor: false);
        Assert.True(steps >= 12, $"{steps} steps");
        Assert.True(end.Z > 6f, $"short of the balcony: {end}");
        Assert.InRange(rms, -38f, -16f);
        Assert.True(peak < -4f, $"peak {peak:0.0} dBFS");
    }

    /// <summary>Every sound on its own (not through the mix), for listening: <c>artifacts/audio/sounds/*.wav</c>.</summary>
    [Fact]
    public void EverySoundIsWrittenForListening()
    {
        var folder = Path.Combine(OutputFolder, "sounds");
        Directory.CreateDirectory(folder);
        var bank = NeonSoundBank.Shared;
        foreach (var sound in NeonSoundBank.All)
        {
            var variants = bank.Variants(sound);
            for (var v = 0; v < variants.Length; v++)
            {
                var stream = variants[v];
                var samples = stream.DecodedSamples.ToArray();
                var file = variants.Length > 1 ? $"{sound}-{v}.wav" : $"{sound}.wav";
                WavWriter.Write(Path.Combine(folder, file), samples, stream.Channels, stream.SampleRate, WavSampleFormat.Pcm16);
                Assert.True(SignalTools.Peak(samples) < 0.75f, $"{file}: peak {SignalTools.Peak(samples)}");
            }
        }

        foreach (var surface in NeonSynth.FootstepSurfaces)
        {
            var set = bank.Footsteps(surface);
            var joined = set.SelectMany(s => s.DecodedSamples.ToArray().Concat(new float[NeonSynth.Rate / 4])).ToArray();
            WavWriter.Write(Path.Combine(folder, $"Footsteps-{surface}.wav"), joined, 1, NeonSynth.Rate, WavSampleFormat.Pcm16);
        }

        for (var song = 0; song < NeonMusic.Songs.Count; song++)
        {
            var stems = NeonMusic.RenderStems(song, NeonSoundBank.DefaultSeed);
            var mix = NeonMusic.Mix(stems);
            WavWriter.Write(Path.Combine(folder, $"Music-{NeonMusic.Songs[song].Id}.wav"), [.. mix, .. mix], 2, NeonMusic.Rate, WavSampleFormat.Pcm16);
        }

        output.WriteLine($"wrote {Directory.GetFiles(folder, "*.wav").Length} files to {folder}");
    }
}
