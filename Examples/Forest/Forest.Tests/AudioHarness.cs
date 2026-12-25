using System.Numerics;
using MainframeEngine;
using MainframeEngine.Ecs;

namespace Forest.Tests;

/// <summary>
/// A <see cref="ControllerHarness"/> tree with an <see cref="AudioServer"/> on the manual null device and the Forest's
/// bus layout: each <see cref="Frame"/> ticks the tree at 60 Hz and renders 1/60 s of the master mix (48 kHz stereo)
/// into <see cref="Capture"/>, the engine's own offline path.
/// </summary>
internal sealed class AudioHarness : IDisposable
{
    public const int Rate = 48000;
    public const int FramesPerTick = Rate / 60;

    private readonly float[] _block = new float[FramesPerTick * 2];

    public AudioHarness(bool floor = true)
    {
        Controller = new ControllerHarness(floor);
        Server = AudioServer.Create(new AudioOptions { Device = AudioDeviceMode.NullManual, BusLayoutPath = null }, Tree);
        Server.ApplyBusLayout(LoadLayout());
        Tree.Servers.Register(Server);
    }

    public ControllerHarness Controller { get; }

    public SceneTree Tree => Controller.Tree;

    public World World => Controller.World;

    public AudioServer Server { get; }

    public BirdSongs Birds => World.Resource<BirdSongs>();

    public FootstepSounds Footsteps => World.Resource<FootstepSounds>();

    /// <summary>Everything rendered so far, interleaved stereo (null: frames are rendered but not kept).</summary>
    public List<float>? Capture { get; set; }

    public static AudioBusLayout LoadLayout() =>
        ResourceLoader.Load<AudioBusLayout>(Path.Combine(AppContext.BaseDirectory, "Assets", "Settings", "AudioBusLayout.mfres"));

    public ref AudioEmitter3D Sound(Entity entity) => ref World.Get<AudioEmitter3D>(entity);

    /// <summary>The entities with a component, by where they were spawned.</summary>
    public List<Entity> All<T>() where T : unmanaged
    {
        var all = new List<Entity>();
        foreach (var chunk in World.Query<T>())
            all.AddRange(chunk.Entities);
        all.Sort(static (a, b) => a.Index.CompareTo(b.Index));
        return all;
    }

    /// <summary>Sets the wind, in an environment of its own.</summary>
    public SceneEnvironment SetWind(float strength)
    {
        var environment = new SceneEnvironment { WindStrength = strength };
        World.SetResource(environment);
        return environment;
    }

    /// <summary>Runs <paramref name="ticks"/> 60 Hz frames, rendering each.</summary>
    public void Run(int ticks, Action<int>? perTick = null)
    {
        for (var i = 0; i < ticks; i++)
        {
            perTick?.Invoke(i);
            Frame();
        }
    }

    public void RunSeconds(float seconds, Action<int>? perTick = null) => Run((int)MathF.Round(seconds * 60f), perTick);

    public void Frame()
    {
        Controller.Run(1);
        Server.RenderNullDevice(FramesPerTick, _block);
        Capture?.AddRange(_block);
    }

    public void Dispose() => Controller.Dispose();
}
