using System.Globalization;
using System.Text;
using MainframeEngine;
using MainframeEngine.Ecs;
using Silk.NET.Input;

namespace Forest;

/// <summary>
/// The Forest's pause menu (ADR 0180): <c>pause</c> (Escape, gamepad Start) opens it over the running world and closes
/// it again. Pages: <b>Graphics</b>, <b>Audio</b> and <b>Controls</b> (every <see cref="ForestOptions"/> row, applied
/// live, saved to the player's <c>settings.json</c> when the menu closes) and <b>Cameras</b> (the fly-over, the reference
/// shots R1–R8, a free camera, back to the player: <see cref="ForestCameras"/>), plus Resume and Quit.
/// </summary>
/// <remarks>
/// The document <c>Assets/UI/menu.rml</c> is generated from <see cref="ForestOptions.All"/> (<see cref="BuildRml"/>; <c>--write-menu</c>) and styled by
/// <c>menu.rcss</c>. Its controls send <see cref="UiAction"/>s: an option's key with the new value, or one of the actions below. While it is open the player stands still
/// and the mouse is free; the world keeps running (wind, water, birds, a fly-over behind the menu). Escape and Start toggle it even while a slider has focus; gamepad
/// B closes it. A world resource. Closed, it does nothing per frame but look at two buttons: 0 B.
/// </remarks>
public sealed class PauseMenu
{
    /// <summary>The menu's document.</summary>
    public const string Source = "Assets/UI/menu.rml";

    public const string CamerasPage = "cameras";

    /// <summary>The menu's pages, in navigation order.</summary>
    public static readonly string[] Pages = [ForestOptions.Graphics, ForestOptions.Audio, ForestOptions.Controls, CamerasPage];

    /// <summary>The menu's UI layer: above the game's, below the frame-rate readout (100).</summary>
    public const int LayerOrder = 50;

    private static readonly StringName[] s_keys = [.. ForestOptions.All.Select(o => (StringName)o.Key)];
    private static readonly StringName[] s_texts = [.. ForestOptions.All.Select(o => (StringName)(o.Key + "_t"))];

    private readonly World _world;
    private readonly List<(StringName Action, string Value)> _actions = [];
    private bool _changed;
    private bool _unsaved;
    private bool _backHeld;

    /// <summary>Adds the menu, hidden. The player stops releasing the mouse on <c>pause</c> itself: the menu does.</summary>
    /// <param name="world">The world.</param>
    /// <param name="options">What its options act on.</param>
    /// <param name="cameras">The views of its Cameras page.</param>
    /// <param name="settingsPath">Where the settings are saved, or null for tests and scripted runs, which do not.</param>
    public PauseMenu(World world, ForestWorld options, ForestCameras cameras, string? settingsPath)
    {
        _world = world;
        World = options;
        Cameras = cameras;
        SettingsPath = settingsPath;
        world.Resource<PlayerControl>().ReleaseMouseOnPause = false;
        Entity = world.Spawn(new UiPage(Source) { Layer = LayerOrder, Visible = false }, default(WithScene));
        Refresh();
    }

    /// <summary>The entity with its <see cref="UiPage"/>.</summary>
    public Entity Entity { get; }

    /// <summary>The page shown (<see cref="Pages"/>).</summary>
    public string Page { get; private set; } = ForestOptions.Graphics;

    public bool IsOpen { get; private set; }

    public ForestWorld World { get; }

    public ForestCameras Cameras { get; }

    /// <summary>Where the settings are saved (null: not saved, as in tests and scripted runs).</summary>
    public string? SettingsPath { get; }

    /// <summary>How many times the settings were written (tests).</summary>
    public int Saves { get; private set; }

    /// <summary>Opens the menu (on <paramref name="page"/> when given), stopping the player and freeing the mouse.</summary>
    public void Open(string? page = null)
    {
        if (page is not null && Array.IndexOf(Pages, page) >= 0)
            Page = page;
        Show(true);
        Refresh(); // every value: the scene may have changed (F3, --set, a camera)
    }

    /// <summary>Closes the menu, gives control back to the camera mode and saves changed settings.</summary>
    public void Close()
    {
        if (!IsOpen)
            return;
        Show(false);
        Save();
    }

    /// <summary>Opens the menu, or closes it. Outside the player's view it opens on the Cameras page.</summary>
    public void Toggle()
    {
        if (IsOpen)
            Close();
        else
            Open(Cameras.Mode == ForestCameraMode.Player ? null : CamerasPage);
    }

    /// <summary>Shows a page (unknown names are ignored).</summary>
    public void ShowPage(string page)
    {
        if (Array.IndexOf(Pages, page) < 0)
            return;
        Page = page;
        _changed = true;
    }

    /// <summary>Sets an option from the menu (applied live, saved when the menu closes).</summary>
    public void Set(ForestOption option, float value)
    {
        World.Apply(option, value);
        _unsaved = true;
        _changed = true;
    }

    /// <summary>"Reset to defaults" for the current page.</summary>
    public void ResetPage()
    {
        World.Reset(Page);
        _unsaved = true;
        _changed = true;
    }

    /// <summary>Writes the settings if they changed since the last save (no-op without <see cref="SettingsPath"/>).</summary>
    public void Save()
    {
        if (!_unsaved || SettingsPath is null)
            return;
        try
        {
            World.Settings.Save(SettingsPath);
            _unsaved = false;
            Saves++;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Warning($"[Forest] Could not save the settings to '{SettingsPath}': {e.Message}");
        }
    }

    /// <summary>What the player pressed on the menu, done in the next <see cref="Update"/>.</summary>
    internal void Take(in UiAction action)
    {
        if (action.Page == Entity)
            _actions.Add((action.Action, action.Value));
    }

    /// <summary>One frame: the buttons that open and close it, and what was pressed on it.</summary>
    internal void Update(InputState input)
    {
        if (input.IsActionJustPressed("pause") && !(_world.Resource<WorldMap>()?.IsOpen ?? false)) // the map closes on it
            Toggle();
        var back = false;
        for (var pad = 0; pad < InputState.MaxGamepads; pad++)
            back |= input.IsGamepadButtonPressed(pad, ButtonName.B);
        if (back && !_backHeld)
            Close();
        _backHeld = back;

        for (var i = 0; i < _actions.Count; i++)
            Do(_actions[i].Action.Value, _actions[i].Value);
        _actions.Clear();
        if (IsOpen && _changed)
            Refresh();
    }

    private void Do(string action, string value)
    {
        switch (action)
        {
            case "show":
                ShowPage(value);
                break;
            case "reset":
                ResetPage();
                break;
            case "resume":
                Close();
                break;
            case "quit":
                Save();
                _world.Resource<GameExit>().Quit();
                break;
            case "flyover":
                Cameras.StartFlyOver();
                Close();
                break;
            case "freefly":
                Cameras.StartFreeFly();
                Close();
                break;
            case "player":
                Cameras.ReturnToPlayer();
                Close();
                break;
            case "goshot" when int.TryParse(value, CultureInfo.InvariantCulture, out var shot):
                Cameras.ShowShot(shot);
                Close();
                break;
            default:
                // A slider also tells when a refresh moved it: only a value that is another one counts.
                if (ForestOptions.Find(action) is { } option && float.TryParse(value, CultureInfo.InvariantCulture, out var number) &&
                    MathF.Abs(option.Clamp(number) - World.Value(option)) >= 1e-5f)
                    Set(option, number);
                break;
        }
    }

    private void Show(bool open)
    {
        IsOpen = open;
        ref var page = ref _world.Get<UiPage>(Entity);
        page.Visible = open;
        page.Modal = open;
        Cameras.MenuOpen = open;
    }

    // Every value the document shows.
    private void Refresh()
    {
        _changed = false;
        var values = _world.Resource<UiPages>()[Entity];
        values.Set("page", Page);
        values.Set("state", StateOf(Cameras));
        values.Set("land", _world.Resource<Valley>().Ground is LandGround);
        values.Set("cam", (int)Cameras.Mode);
        values.Set("shot", Cameras.Mode == ForestCameraMode.Shot ? Cameras.ShotIndex : -1);
        for (var i = 0; i < ForestOptions.All.Length; i++)
        {
            var option = ForestOptions.All[i];
            var value = World.Value(option);
            if (option.Kind == ForestOptionKind.Slider)
                values.Set(s_keys[i], value);
            else if (option.Kind == ForestOptionKind.Toggle)
                values.Set(s_keys[i], value > 0.5f);
            else
                values.Set(s_keys[i], (int)value);
            values.Set(s_texts[i], option.Describe(value));
        }
    }

    /// <summary>The line under the title: what the view is.</summary>
    public static string StateOf(ForestCameras cameras) => cameras.Mode switch
    {
        ForestCameraMode.FlyOver => "Fly-over",
        ForestCameraMode.Shot => $"R{cameras.ShotIndex + 1} · {ShotTitle(ValleyLayout.Shots[cameras.ShotIndex])}",
        ForestCameraMode.FreeFly => "Free camera",
        _ => "Paused",
    };

    /// <summary>A shot's display name: <c>r7-fall-close</c> → "Fall close".</summary>
    public static string ShotTitle(in ReferenceShot shot)
    {
        var name = shot.Name;
        var dash = name.IndexOf('-');
        if (dash >= 0)
            name = name[(dash + 1)..];
        name = name.Replace('-', ' ');
        return name.Length == 0 ? name : char.ToUpperInvariant(name[0]) + name[1..];
    }

    // ── The document ─────────────────────────────────────────────────────────────────────────────────────────

    // Which column of the Graphics page each group takes.
    private static readonly string[] RightColumnGroups = ["Atmosphere", "Sun (lighting bake approximate)", "Camera and post-processing"];

    private static readonly (string Keys, string What)[] KeyReference =
    [
        ("W A S D", "Move"),
        ("Mouse", "Look"),
        ("Shift", "Sprint"),
        ("C", "Crouch"),
        ("Space", "Jump"),
        ("E", "Open a door"),
        ("Left button", "Chop, or cast and reel in"),
        ("R", "Fishing rod"),
        ("F", "Torch"),
        ("M", "Map"),
        ("Esc", "Menu"),
        ("F3", "Frame rate"),
        ("F12", "Developer overlay"),
    ];

    /// <summary>The menu's RML: navigation, the four pages (rows from <see cref="ForestOptions.All"/>) and the tooltip.</summary>
    public static string BuildRml()
    {
        var b = new StringBuilder(32 * 1024);
        b.Append("<rml><head><title>Paused</title>")
            .Append("<link type=\"text/rcss\" href=\"/Assets/UI/widgets/widgets.rcss\"/>")
            .Append("<link type=\"text/rcss\" href=\"/Assets/UI/menu.rcss\"/>")
            .Append("</head><body data-model=\"page\"><div id=\"scrim\"></div>");

        // Navigation.
        b.Append("<div id=\"nav\"><div class=\"brand\"><div class=\"brand-kicker\">MAINFRAME ENGINE</div>")
            .Append("<div class=\"brand-title\">Forest</div><div class=\"brand-state\">{{state}}</div></div>")
            .Append("<button id=\"resume\" class=\"nav-item resume\" action=\"resume\">Resume</button>");
        foreach (var page in Pages)
            b.Append("<button id=\"nav-").Append(page).Append("\" class=\"nav-item\" data-class-active=\"page == '").Append(page)
                .Append("'\" action=\"show\" value=\"").Append(page).Append("\">").Append(Title(page)).Append("</button>");
        b.Append("<div class=\"nav-gap\"></div><button id=\"quit\" class=\"nav-item quit\" action=\"quit\">Quit</button>")
            .Append("<div id=\"nav-foot\"><div><span class=\"key\">Esc</span>Resume</div><div><span class=\"key\">B</span>Back on a gamepad</div></div></div>");

        // Panel.
        b.Append("<div id=\"panel\"><div class=\"panel-head\">");
        foreach (var page in Pages)
            b.Append("<h1 data-class-hidden=\"page != '").Append(page).Append("'\">").Append(Title(page)).Append("</h1>");
        b.Append("<div class=\"head-note\" data-class-hidden=\"page == 'cameras'\">Changes apply at once and are saved when you resume.</div>")
            .Append("<div class=\"head-note\" data-class-hidden=\"page != 'cameras'\">Pick a view. Esc brings you back here.</div>")
            .Append("<button id=\"reset\" class=\"reset\" data-class-hidden=\"page == 'cameras'\" action=\"reset\">Reset to defaults</button>")
            .Append("</div><div class=\"panel-body\">");

        // Graphics: two columns of groups.
        b.Append("<div class=\"page\" data-class-hidden=\"page != 'graphics'\"><div class=\"columns\"><div class=\"col\">");
        AppendGroups(b, ForestOptions.OnPage(ForestOptions.Graphics).Where(o => Array.IndexOf(RightColumnGroups, o.Group) < 0));
        b.Append("</div><div class=\"col-gap\"></div><div class=\"col\">");
        AppendGroups(b, ForestOptions.OnPage(ForestOptions.Graphics).Where(o => Array.IndexOf(RightColumnGroups, o.Group) >= 0));
        b.Append("</div></div></div>");

        // Audio.
        b.Append("<div class=\"page\" data-class-hidden=\"page != 'audio'\"><div class=\"columns\"><div class=\"col\">");
        AppendGroups(b, ForestOptions.OnPage(ForestOptions.Audio));
        b.Append("<div class=\"note\">Everything you hear is a recording in the public domain. The sources are in docs/design/forest.md.</div>")
            .Append("</div><div class=\"col-gap\"></div><div class=\"col\"></div></div></div>");

        // Controls, with the keys for reference.
        b.Append("<div class=\"page\" data-class-hidden=\"page != 'controls'\"><div class=\"columns\"><div class=\"col\">");
        AppendGroups(b, ForestOptions.OnPage(ForestOptions.Controls));
        b.Append("</div><div class=\"col-gap\"></div><div class=\"col\"><div class=\"group\"><div class=\"group-title\">Keys</div>");
        foreach (var (keys, what) in KeyReference)
            b.Append("<div class=\"opt\"><div class=\"opt-label\">").Append(what).Append("</div><div class=\"opt-val keys\">")
                .Append(keys).Append("</div></div>");
        b.Append("</div><div class=\"note\">Gamepad: left stick to move, right stick to look, A to jump, B to crouch, X to open a door, left on the D-pad for the fishing rod, Start for this menu.</div>")
            .Append("</div></div></div>");

        // Cameras.
        b.Append("<div class=\"page\" data-class-hidden=\"page != 'cameras'\"><div class=\"heroes\">")
            .Append("<button id=\"cam-player\" class=\"hero\" data-class-on=\"cam == 0\" action=\"player\"><div class=\"hero-title\">Return to player</div>")
            .Append("<div class=\"hero-sub\">Walk the forest.</div></button>")
            .Append("<button id=\"cam-flyover\" class=\"hero\" data-class-on=\"cam == 1\" action=\"flyover\"><div class=\"hero-title\">Fly-over</div>")
            .Append("<div class=\"hero-sub\">A loop over the woods and the water.</div></button>")
            .Append("<button id=\"cam-free\" class=\"hero last\" data-class-on=\"cam == 3\" action=\"freefly\"><div class=\"hero-title\">Free camera</div>")
            .Append("<div class=\"hero-sub\">Fly anywhere: WASD, Space up, C down, Shift faster.</div></button></div>")
            .Append("<div class=\"note\" data-class-hidden=\"!land\">Press M for the map: it takes you to every place.</div>")
            .Append("<div data-class-hidden=\"land\"><div class=\"group-title\">Reference shots</div><div class=\"shots\">");
        for (var i = 0; i < ValleyLayout.Shots.Length; i++)
        {
            var shot = ValleyLayout.Shots[i];
            var n = i.ToString(CultureInfo.InvariantCulture);
            b.Append("<button id=\"shot-").Append(i + 1).Append("\" class=\"shot\" data-class-on=\"shot == ").Append(n)
                .Append("\" action=\"goshot\" value=\"").Append(n).Append("\"><img src=\"/Assets/UI/shots/").Append(shot.Name)
                .Append(".jpg\"/><div class=\"shot-caption\"><span class=\"shot-tag\">R").Append(i + 1).Append("</span><span class=\"shot-name\">")
                .Append(Escape(ShotTitle(shot))).Append("</span></div></button>");
        }

        b.Append("</div><div class=\"note\">In a shot, A and D (or left and right) step through the shots. ")
            .Append("The photo shots R4 and R5 add their own depth of field.</div></div></div>");

        b.Append("</div></div><div id=\"tooltip\"></div></body></rml>");
        return b.ToString();
    }

    private static string Title(string page) => page switch
    {
        ForestOptions.Graphics => "Graphics",
        ForestOptions.Audio => "Audio",
        ForestOptions.Controls => "Controls",
        _ => "Cameras",
    };

    private static void AppendGroups(StringBuilder b, IEnumerable<ForestOption> options)
    {
        string? group = null;
        foreach (var option in options)
        {
            if (option.Group != group)
            {
                if (group is not null)
                    b.Append("</div>");
                group = option.Group;
                b.Append("<div class=\"group\"><div class=\"group-title\">").Append(Escape(group)).Append("</div>");
            }

            AppendRow(b, option);
        }

        if (group is not null)
            b.Append("</div>");
    }

    private static void AppendRow(StringBuilder b, ForestOption option)
    {
        var key = option.Key;
        b.Append("<div id=\"opt-").Append(key).Append("\" class=\"opt\"");
        if (option.Hint is { } hint)
            b.Append(" title=\"").Append(Escape(hint)).Append('"');
        if (option.DimWhen is { } dim)
            b.Append(" data-class-dim=\"").Append(Escape(dim)).Append('"');
        b.Append("><div class=\"opt-label\">").Append(Escape(option.Label)).Append("</div><div class=\"opt-ctl\">");
        switch (option.Kind)
        {
            case ForestOptionKind.Slider:
                b.Append("<input type=\"range\" min=\"").Append(F(option.Min)).Append("\" max=\"").Append(F(option.Max))
                    .Append("\" step=\"").Append(F(option.Step > 0f ? option.Step : (option.Max - option.Min) / 100f))
                    .Append("\" action=\"").Append(key).Append("\" data-value=\"").Append(key).Append("\"/><div class=\"opt-val\">{{").Append(key).Append("_t}}</div>");
                break;
            case ForestOptionKind.Toggle:
                b.Append("<div class=\"seg\"><button data-class-on=\"!").Append(key).Append("\" action=\"").Append(key)
                    .Append("\" value=\"0\">Off</button><button data-class-on=\"").Append(key).Append("\" action=\"").Append(key)
                    .Append("\" value=\"1\">On</button></div>");
                break;
            default:
                b.Append("<div class=\"seg\">");
                for (var c = 0; c < option.Choices.Length; c++)
                    b.Append("<button data-class-on=\"").Append(key).Append(" == ").Append(c).Append("\" action=\"")
                        .Append(key).Append("\" value=\"").Append(c).Append("\">").Append(Escape(option.Choices[c])).Append("</button>");
                b.Append("</div>");
                break;
        }

        b.Append("</div></div>");
    }

    private static string F(float v) => v.ToString("0.#####", CultureInfo.InvariantCulture);

    private static string Escape(string text) =>
        text.Replace("&", "&amp;", StringComparison.Ordinal).Replace("<", "&lt;", StringComparison.Ordinal)
            .Replace(">", "&gt;", StringComparison.Ordinal).Replace("\"", "&quot;", StringComparison.Ordinal);
}

/// <summary>Runs the <see cref="PauseMenu"/>, once there is one.</summary>
public static partial class PauseMenuSystems
{
    [System]
    private static void Listen(EventReader<UiAction> actions, ResMut<PauseMenu> menu)
    {
        foreach (ref readonly var action in actions)
            menu.Value?.Take(action);
    }

    [System]
    [After(typeof(PauseMenuSystems), nameof(Listen))]
    [Before(typeof(FirstPersonControllerSystems), "Look")]
    private static void Run(World world) => world.Resource<PauseMenu>()?.Update(world.Resource<InputState>());
}
