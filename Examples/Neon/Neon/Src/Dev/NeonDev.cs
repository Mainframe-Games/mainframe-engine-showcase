using System.Globalization;
using System.Numerics;
using MainframeEngine;
using MainframeEngine.Ecs;

namespace Neon;

/// <summary>
/// Neon's command-line switches, after <c>++</c>, for looking around without playing:
/// <list type="bullet">
/// <item><c>--view x,y,z,yaw[,pitch]</c> puts the player's feet at (x, y, z) in the apartment, turned yaw degrees (0 looks along −Z, the front door; 180 the windows) and
/// pitched; <c>--no-capture</c>: the mouse is not captured;</item>
/// <item><c>--open-doors</c> opens every door that opens; <c>--lights-off &lt;Room&gt;</c> switches a room's lights off;
/// <c>--tv &lt;channel&gt;</c> turns the TV on at a channel; <c>--music</c>, <c>--shower</c> and <c>--blinds-closed</c> start
/// the stereo, run the shower and close every blind;</item>
/// <item><c>--menu [page|keys]</c> starts with the menu open; <c>--option key=value</c> sets a menu option (<see cref="NeonOptions"/>; switches 0/1, choices by index) for the
/// run; <c>--show-fps</c> shows the frame-rate readout;</item>
/// <item><c>--fullscreen</c>: opens in full screen at the desktop's resolution; <c>--resolution WxH</c>: resizes the window so the frame is W × H pixels;</item>
/// <item><c>--bake-probes &lt;file.mfres&gt;</c>: bakes the light probes again when they are not of this apartment, and saves them there. Never without it: a bake's hash differs
/// between machines, so a committed one would count as stale on most of them, and each start would bake for minutes.</item>
/// </list>
/// Runs with <c>--no-capture</c>, <c>--view</c> or <c>--menu</c> (screenshots, QA) keep the project's look and save nothing (<see cref="UsesPlayerSettings"/>). A world resource.
/// </summary>
/// <param name="tree">The tree.</param>
/// <param name="args">The game's own arguments.</param>
public sealed class NeonDev(SceneTree tree, IReadOnlyList<string> args)
{
    private const float TvDelay = 0.5f; // the game is on screen by then
    private const int MenuDelay = 20; // frames: once the camera has settled on --view

    private bool _opened, _connected;
    private float _seconds;
    private int _frames;
    private int _channel = -1;
    private string? _menuPage;

    /// <summary>Where <c>--bake-probes</c> saves them, or null.</summary>
    internal string? ProbesPath { get; } = Argument(args, "--bake-probes");

    /// <summary>
    /// Whether the player's saved settings apply: in normal play, not in screenshot or menu QA runs, which must render the
    /// project's own look on every machine.
    /// </summary>
    public static bool UsesPlayerSettings(IReadOnlyCollection<string> args) => !args.Contains("--no-capture") && !args.Contains("--view") && !args.Contains("--menu");

    /// <summary>One frame.</summary>
    internal void Update(float delta)
    {
        if (!_opened)
        {
            _opened = true;
            Open();
        }

        var world = tree.World;
        if (world.Resource<Apartment>() is not { } apartment)
            return;
        if (!_connected)
        {
            _connected = true;
            foreach (var chunk in world.Query<LightProbeBake>())
                foreach (ref var bake in chunk.Column<LightProbeBake>())
                    bake.WhenStale = ProbesPath is not null;
            Apply(world, apartment);
            AddMenu(world);
        }

        _seconds += delta;
        _frames++;
        if (_channel >= 0 && _seconds >= TvDelay)
        {
            (world.Get<Tv>(apartment.Tv).Channel, world.Get<Appliance>(apartment.Tv).IsOn) = (_channel, true);
            _channel = -1;
        }

        if (_menuPage is { } page && _frames >= MenuDelay && world.Resource<NeonMenu>() is { } menu)
        {
            _menuPage = null;
            menu.Open(page == "keys" ? NeonOptions.Controls : page);
            if (page == "keys")
                menu.OpenKeys();
        }
    }

    /// <summary>The window, on the first frame.</summary>
    private void Open()
    {
        if (tree.Window is not { } window)
            return;
        if (args.Contains("--fullscreen"))
        {
            window.Fullscreen = true;
        }
        else if (Argument(args, "--resolution")?.Split('x', 'X') is [var w, var h] && int.TryParse(w, CultureInfo.InvariantCulture, out var width) &&
                 int.TryParse(h, CultureInfo.InvariantCulture, out var height) && width > 0 && height > 0 && window.Size.X > 0f)
        {
            var scale = tree.Root.Size.X / window.Size.X; // pixels per point
            window.Size = new Vector2(width, height) / (scale > 0f ? scale : 1f);
        }
    }

    /// <summary>What is on, open and looked at.</summary>
    private void Apply(World world, Apartment apartment)
    {
        for (var i = 0; i < args.Count; i++)
        {
            switch (args[i])
            {
                case "--view" when i + 1 < args.Count && ParseView(args[++i]) is { } view:
                    foreach (var chunk in world.Query<FirstPersonController, Walker, LocalTransform>())
                    {
                        chunk.Column<LocalTransform>()[0].Translation = view.Feet;
                        chunk.Column<Walker>()[0].SetLook(view.Yaw, view.Pitch);
                    }

                    break;
                case "--open-doors":
                    foreach (var door in apartment.Doors.Values)
                        if (world.Has<Door>(door))
                            world.Get<Door>(door).IsOpen = true;
                    break;
                case "--tv" when i + 1 < args.Count && int.TryParse(args[++i], CultureInfo.InvariantCulture, out var channel):
                    if (!apartment.Tv.IsNull)
                        _channel = Math.Clamp(channel, 0, world.Get<Tv>(apartment.Tv).ChannelCount - 1);
                    break;
                case "--music":
                    if (!apartment.Stereo.IsNull)
                        world.Get<Stereo>(apartment.Stereo).Play(ref world.Get<Appliance>(apartment.Stereo), 0);
                    break;
                case "--shower":
                    if (!apartment.Shower.IsNull)
                        world.Get<Appliance>(apartment.Shower).IsOn = true;
                    break;
                case "--blinds-closed":
                    foreach (var panel in apartment.BlindsPanels.Values)
                        world.Get<Appliance>(panel).IsOn = false;
                    break;
                case "--lights-off" when i + 1 < args.Count:
                    if (apartment.Switches.TryGetValue(args[++i], out var lightSwitch))
                        world.Get<Appliance>(lightSwitch).IsOn = false;
                    break;
            }
        }
    }

    /// <summary>
    /// Adds the pause menu where there is a UI. In normal play the player's saved options are applied and changes are saved.
    /// </summary>
    private void AddMenu(World world)
    {
        if (GameHost.IsHeadless || tree.Servers.Get<UiServer>() is null)
            return;
        var play = GameHost.Project is not null && UsesPlayerSettings(args);
        var options = new NeonWorld(world, RendererDisplay.Of(tree), UserSettings.Current);
        options.Capture(tree.Window?.ScreenBounds.Size is { } size ? new Vector2I((int)size.X, (int)size.Y) : null);
        if (play)
            options.ApplySaved();
        for (var i = 0; i < args.Count; i++)
        {
            if (args[i] == "--menu")
                _menuPage = i + 1 < args.Count && !args[i + 1].StartsWith('-') ? args[i + 1] : NeonOptions.Display;
            if (args[i] != "--option" || i + 1 == args.Count)
                continue;
            var eq = args[i + 1].IndexOf('=');
            if (eq > 0 && NeonOptions.Find(args[i + 1][..eq]) is { } option &&
                float.TryParse(args[i + 1][(eq + 1)..], NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
                Log.Info($"[Neon] --option {option.Key} = {options.Apply(option, value)}");
            else
                Log.Error($"[Neon] --option {args[i + 1]}: expected an option key (NeonOptions) = a number.");
        }

        world.SetResource(new NeonMenu(tree, options, play));
    }

    /// <summary><c>x,y,z,yaw[,pitch]</c>, or null.</summary>
    public static (Vector3 Feet, float Yaw, float Pitch)? ParseView(string text)
    {
        var parts = text.Split(',');
        if (parts.Length is not (4 or 5))
            return null;
        var values = new float[5];
        for (var i = 0; i < parts.Length; i++)
            if (!float.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out values[i]))
                return null;
        return (new Vector3(values[0], values[1], values[2]), values[3], values[4]);
    }

    /// <summary>What follows <paramref name="name"/> (the last one), or null.</summary>
    internal static string? Argument(IReadOnlyList<string> args, string name)
    {
        for (var i = args.Count - 2; i >= 0; i--)
            if (args[i] == name)
                return args[i + 1];
        return null;
    }
}

/// <summary>Runs <see cref="NeonDev"/>.</summary>
public static partial class NeonDevSystems
{
    [System]
    [After(typeof(ApartmentSystems), "Raise")]
    [After(typeof(FirstPersonControllerSystems), "Prepare")]
    [Before(typeof(FirstPersonControllerSystems), "Look")]
    private static void Run(World world) => world.Resource<NeonDev>().Update(world.Resource<ScheduleTime>().Delta);

    [System]
    private static void SaveProbes(EventReader<LightProbesBaked> baked, Lookup<LightProbes> probes, Res<NeonDev> dev)
    {
        foreach (ref readonly var it in baked)
            if (dev.Value.ProbesPath is { } path && probes[it.Volume].Data.Value is { } data)
                Log.Info($"[Neon] The baked light probes are saved in {ResourceSaver.Save(data, path)}.");
    }
}
