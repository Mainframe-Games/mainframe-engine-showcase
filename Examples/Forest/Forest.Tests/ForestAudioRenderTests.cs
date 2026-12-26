using System.Numerics;
using MainframeEngine;
using MainframeEngine.Audio;
using MainframeEngine.Ecs;

namespace Forest.Tests;

/// <summary>
/// Renders each part of the soundscape for a few seconds through the engine's offline path (the manual null device,
/// the Forest's bus layout, the master mix) into <c>Examples/Forest/artifacts/audio/*.wav</c> (for listening) and
/// checks the levels numerically: nothing clips, everything is audible, and the mix stays calm.
/// </summary>
[Collection(AudioCollection.Name)]
public sealed class ForestAudioRenderTests(ITestOutputHelper output)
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

    /// <summary>Renders <paramref name="seconds"/> of a scene set up by <paramref name="setup"/>; returns (RMS, peak) in dBFS.</summary>
    private (float Rms, float Peak) Render(string name, float seconds, Action<AudioHarness> setup, Action<AudioHarness, int>? perTick = null)
    {
        using var h = new AudioHarness();
        setup(h);
        h.Run(2); // let the loops start
        h.Capture = new List<float>((int)(seconds * AudioHarness.Rate * 2) + 4096);
        h.RunSeconds(seconds, tick => perTick?.Invoke(h, tick));
        var samples = h.Capture.ToArray();
        WavWriter.Write(Path.Combine(OutputFolder, name + ".wav"), samples, 2, AudioHarness.Rate, WavSampleFormat.Pcm16);

        Assert.True(Array.TrueForAll(samples, float.IsFinite), "non-finite samples");
        var rms = Db(SignalTools.Rms(samples));
        var peak = Db(SignalTools.Peak(samples));
        output.WriteLine($"{name,-22} RMS {rms,6:0.0} dBFS   peak {peak,6:0.0} dBFS");
        return (rms, peak);
    }

    [Theory]
    [InlineData(0f, -44f, -28f)]
    [InlineData(1f, -38f, -22f)]
    public void TheAmbientBedIsQuietButThere(float wind, float minRms, float maxRms)
    {
        var (rms, peak) = Render($"ambience-wind-{wind:0}", 8f, h =>
        {
            h.Controller.AddCamera(new Vector3(0, 1.6f, 0));
            h.SetWind(wind);
            WindSoundSystems.Spawn(h.World);
        });
        Assert.InRange(rms, minRms, maxRms);
        Assert.True(peak < -12f, $"peak {peak:0.0} dBFS");
    }

    [Fact]
    public void TheBrookBesideTheStreamSitsUnderTheBed()
    {
        var (rms, peak) = Render("brook-4m", 6f, h =>
        {
            h.Controller.AddCamera(new Vector3(7, 1.6f, 0)); // 4 m from the east bank
            BrookSoundSystems.Spawn(h.World, h.Controller.AddRiver(drop: 1.5f), []);
        });
        Assert.InRange(rms, -36f, -20f);
        Assert.True(peak < -8f, $"peak {peak:0.0} dBFS");

        // Walking away, it fades: 25 m out it is at least 10 dB quieter.
        var (far, _) = Render("brook-25m", 4f, h =>
        {
            h.Controller.AddCamera(new Vector3(28, 1.6f, 0));
            BrookSoundSystems.Spawn(h.World, h.Controller.AddRiver(drop: 1.5f), []);
        });
        Assert.True(far < rms - 10f, $"{far:0.0} vs {rms:0.0}");
    }

    [Fact]
    public void TheFallsAreTheLoudestWater()
    {
        var (rms, peak) = Render("falls-8m", 5f, h =>
        {
            h.Controller.AddCamera(new Vector3(8, 1.6f, 0));
            BrookSoundSystems.Spawn(h.World, default, [new Vector3(0, 0, 0)]);
        });
        Assert.InRange(rms, -30f, -14f);
        Assert.True(peak < -6f, $"peak {peak:0.0} dBFS");
    }

    [Fact]
    public void BirdsAreDistantAndSparse()
    {
        var (rms, peak) = Render("birds", 16f, h =>
        {
            h.Controller.AddCamera(new Vector3(0, 1.6f, 0));
            (h.Birds.MeanInterval, h.Birds.Seed) = (2f, 7);
            h.Birds.Spawn(h.World);
        });
        Assert.InRange(rms, -60f, -30f);
        Assert.InRange(peak, -36f, -10f);
    }

    public static TheoryData<string> Surfaces => [.. ForestSoundBank.FootstepSurfaces];

    [Theory]
    [MemberData(nameof(Surfaces))]
    public void FootstepsAreClearButNotLoud(string surface)
    {
        var played = 0;
        var (_, peak) = Render($"footsteps-{surface}", 3f, h =>
        {
            var player = h.Controller.AddPlayer(); // its camera is the listener, 1.63 m above the feet
            h.Footsteps.Spawn(h.World, player.Entity);
        }, (h, tick) =>
        {
            if (tick % 27 == 0) // ≈ 2.2 steps per second, a walk
                Step(h, surface);
            played = h.Footsteps.Played;
        });
        Assert.InRange(played, 7, 8); // and the landing step when the player drops onto the floor
        Assert.InRange(peak, -26f, -8f);
    }

    private static void Step(AudioHarness h, string surface) => h.Footsteps.Play(ref h.Sound(h.Footsteps.Next()), surface);

    /// <summary>The level of <paramref name="samples"/> and of their first difference (+6 dB/oct: mostly the top end), dBFS.</summary>
    private static (float Rms, float Bright) Measure(float[] samples)
    {
        var difference = new float[samples.Length];
        for (var i = 2; i < samples.Length; i++)
            difference[i] = samples[i] - samples[i - 2]; // interleaved stereo
        return (Db(SignalTools.Rms(samples)), Db(SignalTools.Rms(difference)));
    }

    /// <summary>
    /// The Forest's audio with the camera out in the valley or in a room, settled, then <paramref name="seconds"/> of the
    /// master mix; <paramref name="add"/> builds what plays.
    /// </summary>
    private (float Rms, float Bright) RenderRoom(string name, bool inside, float seconds, Action<AudioHarness> add, Action<AudioHarness, int>? perTick = null)
    {
        using var h = new AudioHarness();
        var room = new CabinInterior { HalfExtents = new Vector3(6f, 3f, 6f) };
        h.World.Spawn(new LocalTransform(), default(GlobalTransform), room);
        h.SetWind(0.6f);
        h.Controller.AddCamera(inside ? Vector3.UnitY : new Vector3(0f, 1f, 12f));
        add(h);
        h.RunSeconds(room.BlendSeconds + 0.2f);
        h.Capture = new List<float>((int)(seconds * AudioHarness.Rate * 2) + 4096);
        h.RunSeconds(seconds, tick => perTick?.Invoke(h, tick));
        var samples = h.Capture.ToArray();
        WavWriter.Write(Path.Combine(OutputFolder, name + ".wav"), samples, 2, AudioHarness.Rate, WavSampleFormat.Pcm16);
        var result = Measure(samples);
        output.WriteLine($"{name,-22} RMS {result.Rms,6:0.0} dBFS   bright {result.Bright,6:0.0} dBFS");
        return result;
    }

    [Fact]
    public void IndoorsTheValleyIsMuffledAndQuieter()
    {
        var outside = RenderRoom("room-outdoors", false, 6f, static h => ForestAudioSystems.Spawn(h.World, default, default, []));
        var inside = RenderRoom("room-indoors", true, 6f, static h => ForestAudioSystems.Spawn(h.World, default, default, []));
        Assert.True(inside.Rms < outside.Rms - 9f, $"{inside.Rms:0.0} vs {outside.Rms:0.0} dBFS");
        Assert.True(inside.Bright < outside.Bright - 24f, $"top end {inside.Bright:0.0} vs {outside.Bright:0.0} dBFS");
        Assert.True(inside.Rms > -70f, $"{inside.Rms:0.0} dBFS: the valley should still be there, faintly");
    }

    [Fact]
    public void IndoorsTheFireAndTheFootstepsStayClear()
    {
        var (fireOut, fireIn) = (RenderFire(false), RenderFire(true));
        Assert.Equal(fireOut.Rms, fireIn.Rms, 0.25f);
        Assert.Equal(fireOut.Bright, fireIn.Bright, 0.25f);

        var (stepsOut, stepsIn) = (RenderSteps(false), RenderSteps(true));
        Assert.Equal(stepsOut.Rms, stepsIn.Rms, 1f); // the streams' pitch randomness moves it a little
        Assert.Equal(stepsOut.Bright, stepsIn.Bright, 1f);
        return;

        (float Rms, float Bright) RenderFire(bool inside) => RenderRoom($"room-fire-{(inside ? "in" : "out")}", inside, 4f, static h =>
            h.World.Spawn(new LocalTransform(new Vector3(0f, 1f, 6f)), new AudioEmitter3D(ResourceHandle.Of(ForestSoundBank.Shared.Fire)) // as far from either camera
            {
                Bus = AudioBusName.Of(ForestAudio.InteriorBus),
                Loop = true,
                UnitSize = 100f, // full level wherever the listener stands
            }));

        (float Rms, float Bright) RenderSteps(bool inside) => RenderRoom($"room-steps-{(inside ? "in" : "out")}", inside, 3f,
            static h => h.Footsteps.Spawn(h.World, h.World.Spawn(new LocalTransform(new Vector3(0f, 1f, 6f)), default(GlobalTransform))),
            static (h, tick) =>
            {
                if (tick % 27 == 0)
                    Step(h, "wood");
            });
    }

    [Fact]
    public void TheWholeMixWalkingByTheStreamStaysCalm()
    {
        TestPlayer? player = null;
        var steps = 0;
        var (rms, peak) = Render("mix-walk", 12f, h =>
        {
            h.SetWind(0.5f);
            var river = h.Controller.AddRiver(drop: 2f);
            player = h.Controller.AddPlayer(new Vector3(-7, 0, 20));
            h.Birds.MeanInterval = 3f;
            ForestAudioSystems.Spawn(h.World, river, default, [new Vector3(0, -1.5f, -30)]);
        }, (h, _) =>
        {
            h.Controller.Hold("move_forward");
            steps = player!.Walker.Footsteps;
        });
        Assert.True(steps >= 30, $"{steps} steps");
        Assert.InRange(rms, -36f, -18f);
        Assert.True(peak < -6f, $"peak {peak:0.0} dBFS"); // headroom: nothing near clipping
    }
}
