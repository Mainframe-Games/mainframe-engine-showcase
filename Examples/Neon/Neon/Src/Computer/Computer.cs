using System.Numerics;
using MainframeEngine;
using MainframeEngine.Ecs;
using Key = Silk.NET.Input.Key;

namespace Neon;

/// <summary>
/// The computer room's rig, a world resource: the six monitors' pictures, the <see cref="Terminal"/> and the keyboard. One 2D view (the atlas: graphs, the terminal, the traffic map,
/// the hex dump, the status) feeds five monitors through their UV scale and offset; a 3D view with a little world of its own (a turning wireframe tower) feeds the sixth. While the
/// player sits at the desk the typed characters go to the terminal (Esc stands up; <c>interact</c> types an "e").
/// </summary>
public sealed class Computer
{
    // Which panel each monitor shows: the atlas cell (column, row), or -1 for the 3D view.
    private static readonly int[] MonitorCells = [0, 1, 2, 3, -1, 5];

    private readonly ScreenPanel[] _panels;
    private readonly TerminalPanel _terminalPanel;
    private readonly StatusPanel _status;
    private readonly Entity _tower;

    /// <summary>Has the monitors show the pictures.</summary>
    /// <param name="world">The world.</param>
    /// <param name="place">An entity to draw the pictures for.</param>
    /// <param name="monitors">The monitors' screen materials (the apartment's own copies), in model order.</param>
    /// <param name="seat">The chair at the desk.</param>
    /// <param name="host">What the terminal acts on.</param>
    public Computer(World world, Entity place, IReadOnlyList<StandardMaterial3D> monitors, Entity seat, ITerminalHost host)
    {
        Seat = seat;
        Terminal = new Terminal(host);
        Terminal.Boot();
        Terminal.ExitRequested += () => Leaving = true;

        Atlas = new OffscreenView(Screens.CellWidth * 3, Screens.CellHeight * 2) { ClearColor = new Color(5 / 255f, 8 / 255f, 15 / 255f) };
        Map = new MapPanel();
        _terminalPanel = new TerminalPanel { Terminal = Terminal };
        _status = new StatusPanel();
        _panels = [new GraphPanel(), _terminalPanel, Map, new HexPanel(), _status];
        (int Column, int Row)[] cells = [(0, 0), (1, 0), (2, 0), (0, 1), (2, 1)];
        for (var i = 0; i < _panels.Length; i++)
            Atlas.World.Spawn(new LocalTransform2D(new Vector2(cells[i].Column * Screens.CellWidth, cells[i].Row * Screens.CellHeight)), new Drawing(ResourceHandle.Of<CanvasDrawing>(_panels[i])));
        Atlas.World.Spawn(new LocalTransform2D(new Vector2(Atlas.Width, Atlas.Height) * 0.5f), new CameraView2D());
        world.Spawn(new Parent(place), new RendersTo(ResourceHandle.Of(Atlas)));

        Hologram = new OffscreenView(Screens.CellWidth, Screens.CellHeight) { ClearColor = new Color(4 / 255f, 6 / 255f, 14 / 255f) };
        Hologram.World.Spawn(new LocalTransform(new Vector3(0f, 1.6f, 4.2f), Quaternion.CreateFromAxisAngle(Vector3.UnitX, float.DegreesToRadians(-14f))), new CameraView { Fov = 45f });
        _tower = SpawnTower(Hologram.World);
        world.Spawn(new Parent(place), new RendersTo(ResourceHandle.Of(Hologram)));

        for (var i = 0; i < monitors.Count; i++)
        {
            var screen = monitors[i];
            var cell = i < MonitorCells.Length ? MonitorCells[i] : 0;
            screen.AlbedoColor = System.Drawing.Color.Black;
            screen.EmissionColor = System.Drawing.Color.White;
            screen.EmissionEnergy = 2.2f;
            screen.EmissionTexture = cell < 0 ? Hologram.Texture : Atlas.Texture;
            if (cell < 0)
                continue;
            screen.UvScale = new Vector2(1f / 3f, 1f / 2f);
            screen.UvOffset = new Vector2(cell % 3 / 3f, cell / 3 / 2f);
        }
    }

    /// <summary>The chair at the desk.</summary>
    public Entity Seat { get; }

    public Terminal Terminal { get; }

    /// <summary>The traffic map.</summary>
    public MapPanel Map { get; }

    /// <summary>The picture of five of the monitors, and that of the sixth.</summary>
    public OffscreenView Atlas { get; }

    public OffscreenView Hologram { get; }

    /// <summary>The keys typed so far (the audio clicks for each).</summary>
    public int KeysTyped { get; private set; }

    /// <summary>The <c>exit</c> command was typed: the player is to stand up.</summary>
    internal bool Leaving { get; set; }

    /// <summary>Hands the terminal a key. Returns whether it is one it takes.</summary>
    internal void Type(InputEvent key)
    {
        switch (key)
        {
            case InputEventText text:
                Terminal.Type(text.Character);
                break;
            case InputEventKey { Key: Key.Backspace }:
                Terminal.Backspace();
                break;
            default:
                Terminal.Enter();
                break;
        }

        KeysTyped++;
    }

    /// <summary>Moves the pictures on.</summary>
    internal void Advance(float delta, bool seated, bool music)
    {
        _terminalPanel.Active = seated;
        _status.Playing = music;
        foreach (var panel in _panels)
            panel.Advance(delta);
        ref var tower = ref Hologram.World.Get<LocalTransform>(_tower);
        tower.Rotation = Quaternion.Normalize(tower.Rotation * Quaternion.CreateFromAxisAngle(Vector3.UnitY, float.DegreesToRadians(20f * delta)));
    }

    /// <summary>A tower of glowing wireframe floors (thin emissive bars) turning on the spot.</summary>
    private static Entity SpawnTower(World world)
    {
        var tower = world.Spawn(new LocalTransform());
        var cyan = Glow(60, 230, 255);
        var pink = Glow(255, 70, 190);
        var bar = ResourceHandle.Of<Mesh>(new BoxMesh { Size = new Vector3(1f, 0.02f, 0.02f) });
        var post = ResourceHandle.Of<Mesh>(new BoxMesh { Size = new Vector3(0.02f, 1f, 0.02f) });

        for (var floor = 0; floor <= 12; floor++)
        {
            var y = floor * 0.22f;
            var half = floor > 8 ? 0.35f : 0.6f;
            var material = floor == 9 ? pink : cyan; // the apartment's floor
            foreach (var (x, z, yaw) in ((float, float, float)[])[(0f, half, 0f), (0f, -half, 0f), (half, 0f, 90f), (-half, 0f, 90f)])
                Add(bar, material, new Vector3(x, y, z), new Vector3(half * 2, 1, 1), yaw);
        }

        foreach (var (half, top) in ((float, float)[])[(0.6f, 1.98f), (0.35f, 2.64f)])
            foreach (var (sx, sz) in ((int, int)[])[(1, 1), (1, -1), (-1, 1), (-1, -1)])
                Add(post, cyan, new Vector3(sx * half, top / 2, sz * half), new Vector3(1, top, 1));
        Add(post, pink, new Vector3(0, 3.0f, 0), new Vector3(1, 0.7f, 1)); // the antenna
        return tower;

        void Add(ResourceHandle<Mesh> mesh, ResourceHandle<Material> material, Vector3 position, Vector3 scale, float yaw = 0f) =>
            world.Spawn(new LocalTransform(position, Quaternion.CreateFromAxisAngle(Vector3.UnitY, float.DegreesToRadians(yaw)), scale), new Parent(tower), new MeshInstance(mesh, material));

        static ResourceHandle<Material> Glow(int r, int g, int b) =>
            ResourceHandle.Of<Material>(new StandardMaterial3D { ShadingMode = ShadingMode.Unshaded, AlbedoColor = System.Drawing.Color.FromArgb(255, r, g, b) });
    }
}

/// <summary>
/// The desk's keyboard: while the player sits at the computer it takes the typed characters, Backspace and Enter before the game sees them, and keeps them for
/// <see cref="ComputerSystems"/>.
/// </summary>
public sealed class Keyboard : IInputServer
{
    private readonly Queue<InputEvent> _typed = new();

    /// <summary>Whether the keys are the terminal's.</summary>
    public bool Listening { get; set; }

    public bool HandleInput(InputEvent inputEvent)
    {
        if (!Listening || inputEvent is not (InputEventText or InputEventKey { Pressed: true, Key: Key.Backspace or Key.Enter or Key.KeypadEnter }))
            return false;
        _typed.Enqueue(inputEvent);
        return true;
    }

    /// <summary>The next key, if there is one.</summary>
    public bool TryTake([System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out InputEvent? key) => _typed.TryDequeue(out key);

    public void Dispose()
    {
    }
}

/// <summary>Runs the <see cref="Computer"/>.</summary>
public static partial class ComputerSystems
{
    [System]
    [Before(typeof(ChairSystems), "Move")]
    private static void Run(ResMut<Computer> computer, Res<NeonGame> game, LookupMut<Chair> chairs, Lookup<Appliance> appliances, Res<Apartment> apartment, Res<PlayerControl> control, Res<ScheduleTime> time)
    {
        if (computer.Value is not { } rig)
            return;
        var seated = chairs.Has(rig.Seat) && chairs[rig.Seat].IsSeated;
        var keyboard = game.Value.Keyboard;
        keyboard.Listening = seated && control.Value.Enabled;
        while (keyboard.TryTake(out var key))
            rig.Type(key);
        if (rig.Leaving && seated)
            chairs[rig.Seat].StandRequested = true;
        rig.Leaving = false;
        rig.Advance(time.Value.Delta, seated, appliances.TryGet(apartment.Value.Stereo, out var stereo) && stereo.IsOn);
    }
}
