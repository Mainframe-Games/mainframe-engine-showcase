using System.Numerics;
using MainframeEngine;
using MainframeEngine.Ecs;

namespace Forest.Tests;

/// <summary>
/// The Forest's systems on a headless tree with 3D physics and the project's input map, ticked at a fixed 60 Hz: what
/// <see cref="FirstPersonController"/> needs without a window or GPU.
/// </summary>
internal sealed class ControllerHarness : IDisposable
{
    public const float Step = 1f / 60f;

    private uint _frame;

    /// <param name="floor">A 200 m floor box.</param>
    /// <param name="uiViewport">Also a headless <see cref="UiServer"/> of this size (RmlUi is process-global: such tests run in <see cref="MenuCollection"/>).</param>
    public ControllerHarness(bool floor = true, Vector2? uiViewport = null)
    {
        var servers = new ServerRegistry();
        servers.Register(new PhysicsServer3D());
        if (uiViewport is { } viewport)
            servers.Register(Ui = new UiServer(options: new UiServerOptions { HotReload = false, HeadlessViewport = viewport, ContentScale = 1f }));
        Tree = new SceneTree(servers);
        Tree.Input.Map = ProjectSettings.Load(Path.Combine(AppContext.BaseDirectory, "project.mfproj")).Input;
        ForestGame.AddTo(Tree, []);
        if (floor)
            AddBox(new Vector3(0, -0.5f, 0), new Vector3(200, 1, 200));
    }

    public SceneTree Tree { get; }

    public World World => Tree.World;

    public UiServer? Ui { get; }

    public InputState Input => Tree.Input;

    public WaterQueries Water => World.Resource<WaterQueries>();

    public ref PlayerControl Control => ref World.Resource<PlayerControl>();

    /// <summary>A player as in the scene file: the body, the head and the camera on it. It is ready after the first frame, which runs here.</summary>
    public TestPlayer AddPlayer(Vector3 feet = default, float yawDegrees = 0f, bool captureMouse = false)
    {
        var body = World.Spawn(new LocalTransform(feet + new Vector3(0, 0.02f, 0)), new FirstPersonController { CaptureMouse = captureMouse }, new Character3D { FloorSnapLength = 0.35f },
            new Collider3D(new CapsuleShape3D { Radius = 0.3f, Height = 1.75f }, new Vector3(0, 0.875f, 0)), new Body3D(BodyMode.Kinematic));
        World.Add(body, default(BodyVelocity3D));
        World.Add(body, default(GlobalTransform));
        var head = World.Spawn(new LocalTransform(new Vector3(0, 1.63f, 0)), default(GlobalTransform), new Parent(body));
        World.Spawn(new LocalTransform(), default(GlobalTransform), new Parent(head), new CameraView { Near = 0.05f, Far = 1200f, Priority = 1 });
        Run(1);
        var player = new TestPlayer(World, body);
        player.Walker.AddLook(yawDegrees, 0);
        return player;
    }

    public Entity AddBox(Vector3 centre, Vector3 size, Quaternion? rotation = null, string? surface = null)
    {
        var box = World.Spawn(new LocalTransform(centre, rotation ?? Quaternion.Identity), new Body3D(BodyMode.Static), new Collider3D(new BoxShape3D { Size = size }));
        if (surface is not null)
            World.Add(box, new FootstepSurface(surface));
        return box;
    }

    /// <summary>A 4 m wide, 8 m long ramp rising at <paramref name="degrees"/> towards −Z, its foot at z = <paramref name="footZ"/>.</summary>
    public void AddRamp(float degrees, float footZ = -1f)
    {
        var angle = float.DegreesToRadians(degrees);
        const float length = 8f;
        var tilt = Quaternion.CreateFromAxisAngle(Vector3.UnitX, angle);
        var topCentre = new Vector3(0, MathF.Sin(angle) * length / 2, footZ - MathF.Cos(angle) * length / 2);
        AddBox(topCentre - Vector3.Transform(Vector3.UnitY, tilt) * 0.2f, new Vector3(4, 0.4f, length), tilt);
    }

    /// <summary>A camera that has the view, looking along −Z: what the audio is heard from, too.</summary>
    public Entity AddCamera(Vector3 position) => World.Spawn(new LocalTransform(position), new CameraView { Priority = 20 });

    /// <summary>A straight 6 m wide river along −Z at x = 0, from (0, <paramref name="top"/>, <paramref name="length"/> / 2), dropping <paramref name="drop"/> metres.</summary>
    public Entity AddRiver(float drop = 1f, float length = 50f, float top = 0f, float depth = 0.6f)
    {
        var curve = new Curve3D { BakeInterval = 0.25f };
        var start = new Vector3(0, top, length / 2);
        var end = new Vector3(0, top - drop, -length / 2);
        curve.AddPoint(start, @out: (end - start) / 3);
        curve.AddPoint(end, @in: (start - end) / 3);
        for (var i = 0; i < curve.PointCount; i++)
        {
            curve.SetPointWidth(i, 6f);
            curve.SetPointDepth(i, depth);
        }

        return World.Spawn(new LocalTransform(), new River(ResourceHandle.Of(curve)));
    }

    /// <summary>Runs <paramref name="frames"/> frames of 1/60 s (one physics step each).</summary>
    public void Run(int frames)
    {
        for (var i = 0; i < frames; i++)
            TestTime.Tick(Tree, ref _frame);
    }

    public void RunSeconds(float seconds) => Run((int)MathF.Round(seconds / Step));

    public void Hold(string action, float strength = 1f) => Input.ActionPress(action, strength);

    public void Release(string action) => Input.ActionRelease(action);

    /// <summary>Presses an action for one frame.</summary>
    public void Tap(string action)
    {
        Hold(action);
        Run(1);
        Release(action);
    }

    public void Dispose()
    {
        Tree.Shutdown();
        Tree.Servers.Dispose();
    }
}

/// <summary>What the tests ask a player.</summary>
internal sealed class TestPlayer(World world, Entity entity)
{
    public Entity Entity => entity;

    public ref FirstPersonController Controller => ref world.Get<FirstPersonController>(entity);

    public ref Walker Walker => ref world.Get<Walker>(entity);

    public ref Vector3 Position => ref world.Get<LocalTransform>(entity).Translation;

    public Vector3 Velocity => world.Read<BodyVelocity3D>(entity).Linear;

    public float HorizontalSpeed => new Vector2(Velocity.X, Velocity.Z).Length();

    public bool IsOnFloor => world.Read<Character3D>(entity).OnFloor;

    public Vector3 Eyes => world.Read<GlobalTransform>(Walker.Camera).Translation;
}

/// <summary>Ticks a <see cref="SceneTree"/> with a fixed 60 Hz <see cref="GameTime"/> (what the game loop would pass).</summary>
internal static class TestTime
{
    // GameTime's setters are internal to the engine; this mirror has its layout (sequential auto-property fields), so a
    // test loop can fill one in without reflection (and without allocating, for the allocation gate).
    private struct GameTimeLayout
    {
        public uint FrameCount;
        public float DeltaTime;
        public uint FramesPerSecond;
        public uint FramesTimeMs;
    }

    public static void Tick(SceneTree tree, ref uint frame)
    {
        var layout = new GameTimeLayout { FrameCount = ++frame, DeltaTime = ControllerHarness.Step, FramesPerSecond = 60, FramesTimeMs = 16 };
        tree.Tick(System.Runtime.CompilerServices.Unsafe.As<GameTimeLayout, GameTime>(ref layout));
    }
}

/// <summary>A flat pool: still water with its surface at <paramref name="surface"/> over an XZ rectangle.</summary>
internal sealed class Pool(Vector2 min, Vector2 max, float surface, float bed) : IWaterBody3D
{
    public Aabb WaterBounds => new(new Vector3(min.X, bed, min.Y), new Vector3(max.X, surface, max.Y));

    public bool TrySample(Vector3 position, out WaterSample sample)
    {
        sample = new WaterSample(surface, surface - bed, Vector3.Zero);
        return position.X >= min.X && position.X <= max.X && position.Z >= min.Y && position.Z <= max.Y;
    }
}
