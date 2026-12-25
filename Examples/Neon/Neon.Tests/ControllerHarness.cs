using System.Numerics;
using MainframeEngine;
using MainframeEngine.Ecs;

namespace Neon.Tests;

/// <summary>
/// Neon's systems on a headless tree with 3D physics and the project's input map, ticked at a fixed 60 Hz: what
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
        NeonGame.AddTo(Tree, []);
        if (floor)
            AddBox(new Vector3(0, -0.5f, 0), new Vector3(200, 1, 200));
    }

    public SceneTree Tree { get; }

    public World World => Tree.World;

    public UiServer? Ui { get; }

    public InputState Input => Tree.Input;

    public ref PlayerControl Control => ref World.Resource<PlayerControl>();

    /// <summary>What the player looks at.</summary>
    public ref Interactor Hand => ref World.Resource<Interactor>();

    /// <summary>Why the last <see cref="WalkTo"/> gave up.</summary>
    public string Blocked { get; private set; } = "";

    /// <summary>A player as in the scene file: the body, the head and the camera on it, feet at <paramref name="feet"/>, turned <paramref name="yawDegrees"/> (0 looks along −Z). It is ready after the first frame, which runs here.</summary>
    public TestPlayer AddPlayer(Vector3 feet = default, float yawDegrees = 0f, float pitchDegrees = 0f)
    {
        var body = World.Spawn(new LocalTransform(feet + new Vector3(0, 0.02f, 0)), new FirstPersonController { CaptureMouse = false }, new Character3D { FloorSnapLength = 0.35f },
            new Collider3D(new CapsuleShape3D { Radius = 0.3f, Height = 1.75f }, new Vector3(0, 0.875f, 0)), new Body3D(BodyMode.Kinematic));
        World.Add(body, default(BodyVelocity3D));
        World.Add(body, default(GlobalTransform));
        var head = World.Spawn(new LocalTransform(new Vector3(0, 1.63f, 0)), default(GlobalTransform), new Parent(body));
        World.Spawn(new LocalTransform(), default(GlobalTransform), new Parent(head), new CameraView { Near = 0.05f, Far = 2000f, Priority = 1 });
        Run(1);
        var player = new TestPlayer(World, body);
        player.Walker.SetLook(yawDegrees, pitchDegrees);
        return player;
    }

    /// <summary>Neon's apartment at the origin, built (skips the test when its LFS buffer is a pointer).</summary>
    public Apartment AddApartment(bool showResident = false)
    {
        Art.Need(Apartment.BufferPath);
        World.Spawn(new LocalTransform(), default(GlobalTransform), new NeonApartment { ShowResident = showResident });
        Run(1);
        return World.Resource<Apartment>()!;
    }

    public Entity AddBox(Vector3 centre, Vector3 size) =>
        World.Spawn(new LocalTransform(centre), new Body3D(BodyMode.Static), new Collider3D(new BoxShape3D { Size = size }));

    /// <summary>A 3 m high wall along X at z = 0 with a 1 m wide, 2.2 m high opening at x ∈ [−0.5, 0.5].</summary>
    public void AddWallWithOpening()
    {
        AddBox(new Vector3(-3.5f, 1.5f, 0f), new Vector3(6f, 3f, 0.2f));
        AddBox(new Vector3(3.5f, 1.5f, 0f), new Vector3(6f, 3f, 0.2f));
        AddBox(new Vector3(0f, 2.6f, 0f), new Vector3(1f, 0.8f, 0.2f));
    }

    /// <summary>Something to use, as the apartment has them: a box on the interact layer only.</summary>
    public Entity AddUsable(Vector3 place, Vector3 size, StringName verb)
    {
        var entity = World.Spawn(new LocalTransform(place), default(GlobalTransform), new Body3D(BodyMode.Static) { Layer = NeonLayers.Interact, Mask = 0 }, new Collider3D(new BoxShape3D { Size = size }));
        World.Add(entity, new Interactable(verb));
        return entity;
    }

    /// <summary>A camera that has the view, looking along −Z: what the audio is heard from, too.</summary>
    public Entity AddCamera(Vector3 position) => World.Spawn(new LocalTransform(position), new CameraView { Priority = 20 });

    /// <summary>Runs <paramref name="frames"/> frames of 1/60 s (one physics step each).</summary>
    public void Run(int frames)
    {
        for (var i = 0; i < frames; i++)
            TestTime.Tick(Tree, ref _frame);
    }

    public void RunSeconds(float seconds) => Run((int)MathF.Round(seconds / Step));

    public void Hold(string action, float strength = 1f) => Input.ActionPress(action, strength);

    public void Release(string action) => Input.ActionRelease(action);

    /// <summary>Presses and releases <c>interact</c> (one frame each).</summary>
    public void PressInteract()
    {
        Hold("interact");
        Run(1);
        Release("interact");
        Run(1);
    }

    /// <summary>
    /// Walks the player towards <paramref name="target"/> (feet, XZ) for at most <paramref name="seconds"/>, steering
    /// every frame; true when it got within <paramref name="tolerance"/>.
    /// </summary>
    public bool WalkTo(TestPlayer player, Vector2 target, float seconds = 8f, float tolerance = 0.3f)
    {
        var frames = (int)(seconds / Step);
        try
        {
            for (var i = 0; i < frames; i++)
            {
                var d = target - player.Feet;
                if (d.Length() < tolerance)
                    return true;
                player.Face(float.RadiansToDegrees(MathF.Atan2(-d.X, -d.Y)));
                Hold("move_forward", d.Length() < 0.6f ? 0.5f : 1f);
                Run(1);
            }

            Blocked = $"velocity {player.Velocity}, on the floor: {player.IsOnFloor}";
            return (target - player.Feet).Length() < tolerance;
        }
        finally
        {
            Release("move_forward");
            Run(2);
        }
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

    /// <summary>Where it stands, from above (XZ).</summary>
    public Vector2 Feet => new(Position.X, Position.Z);

    public bool IsOnFloor => world.Read<Character3D>(entity).OnFloor;

    public Vector3 Eyes => world.Read<GlobalTransform>(Walker.Camera).Translation;

    /// <summary>How high the eyes are over the feet.</summary>
    public float HeadHeight => world.Read<LocalTransform>(Walker.Head).Translation.Y;

    /// <summary>Turns to <paramref name="yawDegrees"/> (0 looks along −Z, 90 along −X).</summary>
    public void Face(float yawDegrees) => Walker.AddLook(MathF.IEEERemainder(yawDegrees - Walker.YawDegrees, 360f), 0f);

    /// <summary>Looks at a point.</summary>
    public void LookAt(Vector3 target)
    {
        var d = target - Eyes;
        Walker.SetLook(float.RadiansToDegrees(MathF.Atan2(-d.X, -d.Z)), float.RadiansToDegrees(MathF.Atan2(d.Y, MathF.Sqrt(d.X * d.X + d.Z * d.Z))));
    }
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

/// <summary>The LFS art, which a checkout may not have.</summary>
internal static class Art
{
    /// <summary>Skips the test when a file is not there or is an LFS pointer.</summary>
    public static void Need(string file)
    {
        var path = Path.Combine(AppContext.BaseDirectory, file);
        if (!File.Exists(path) || File.ReadAllText(path).StartsWith("version https://git-lfs", StringComparison.Ordinal))
            Assert.Skip("Neon's LFS art is not checked out (git lfs pull).");
    }
}

/// <summary>RmlUi is process-global: the tests that start a <see cref="UiServer"/> run one at a time.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class MenuCollection
{
    public const string Name = "Menu";
}
