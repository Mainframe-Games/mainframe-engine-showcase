using System.Numerics;
using MainframeEngine;
using MainframeEngine.Ecs;

namespace Neon.Tests;

/// <summary>
/// A <see cref="ControllerHarness"/> tree with an <see cref="AudioServer"/> on the manual null device and Neon's bus
/// layout (as the Forest's harness): each <see cref="Frame"/> ticks the tree at 60 Hz and renders 1/60 s of the master mix
/// (48 kHz stereo) into <see cref="Capture"/>, the engine's own offline path. The stereo's stems go to a scratch folder.
/// </summary>
internal sealed class AudioHarness : IDisposable
{
    public const int Rate = 48000;
    public const int FramesPerTick = Rate / 60;

    /// <summary>The stems' folder for every test run (rendered once, reused by the others).</summary>
    public static readonly string MusicFolder = Path.Combine(Path.GetTempPath(), "neon-music-tests");

    private readonly float[] _block = new float[FramesPerTick * 2];

    public AudioHarness(bool floor = true)
    {
        Controller = new ControllerHarness(floor);
        Server = AudioServer.Create(new AudioOptions { Device = AudioDeviceMode.NullManual, BusLayoutPath = null }, Tree);
        Server.ApplyBusLayout(LoadLayout());
        Tree.Servers.Register(Server);
        (Stereo.StemFolder, Stereo.InMemory) = (MusicFolder, true);
    }

    public ControllerHarness Controller { get; }

    public SceneTree Tree => Controller.Tree;

    public World World => Controller.World;

    public AudioServer Server { get; }

    public FootstepSounds Footsteps => World.Resource<FootstepSounds>();

    public NeonStereo Stereo => World.Resource<NeonStereo>();

    public Soundscape Sounds => World.Resource<Soundscape>();

    /// <summary>Everything rendered so far, interleaved stereo (null: frames are rendered but not kept).</summary>
    public List<float>? Capture { get; set; }

    public static AudioBusLayout LoadLayout() =>
        ResourceLoader.Load<AudioBusLayout>(Path.Combine(AppContext.BaseDirectory, "Assets", "Settings", "AudioBusLayout.mfres"));

    public ref AudioEmitter3D Sound(Entity entity) => ref World.Get<AudioEmitter3D>(entity);

    public Vector3 PlaceOf(Entity entity) => World.Read<GlobalTransform>(entity).Translation;

    /// <summary>A camera that has the view at <paramref name="position"/>, looking along −Z: the audio listener.</summary>
    public Entity AddListener(Vector3 position)
    {
        var camera = Controller.AddCamera(position);
        Controller.Run(1);
        return camera;
    }

    /// <summary>
    /// A <see cref="NeonAudio"/> in the world, its sounds there after the frame that runs here: the city's schedule off
    /// unless asked for, the stereo in memory.
    /// </summary>
    public Soundscape AddAudio(bool cityEvents = false, NeonAudio? knobs = null)
    {
        var audio = knobs ?? new NeonAudio();
        audio.PreloadMusic = false;
        if (!cityEvents)
            audio.CityEventInterval = audio.FlyByInterval = 0f;
        World.Spawn(audio);
        Frame();
        return Sounds;
    }

    /// <summary>A stereo without an apartment: what <see cref="NeonStereo"/> follows.</summary>
    public Entity AddStereo(Vector3 place) => World.Spawn(new LocalTransform(place), default(GlobalTransform), new Appliance(), new Stereo());

    /// <summary>Plays a track on a stereo; −1 stops it.</summary>
    public void PlayTrack(Entity stereo, int track) => World.Get<Stereo>(stereo).Play(ref World.Get<Appliance>(stereo), track);

    public void Play(NeonSound sound, Vector3 at) => World.SendEvent(new PlaySound(sound, at));

    /// <summary>Has the player take a step on a surface.</summary>
    public void Step(Entity walker, StringName surface) => World.SendEvent(new Footstep(walker, surface));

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

[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class AudioCollection
{
    public const string Name = "Audio";
}
