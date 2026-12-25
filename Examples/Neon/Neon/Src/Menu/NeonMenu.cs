using System.Globalization;
using System.Text;
using MainframeEngine;
using MainframeEngine.Ecs;
using Silk.NET.Input;

namespace Neon;

/// <summary>
/// The pause menu: <c>pause</c> (Escape, gamepad Start) opens it over the running city and closes it again, as the Forest's
/// does. Pages: <b>Display</b>, <b>Graphics</b>, <b>Camera</b>, <b>Audio</b> and <b>Controls</b>, every
/// <see cref="NeonOptions"/> row applied live and saved to the player's settings when the menu closes, plus Resume and Quit.
/// Key rebinding is the engine's <see cref="SettingsMenu"/> in Neon's colours.
/// </summary>
/// <remarks>
/// The document <c>Assets/UI/menu.rml</c> is generated from <see cref="NeonOptions.All"/> (<see cref="BuildRml"/>; <c>--write-menu</c>) and styled by
/// <c>menu.rcss</c>. Its controls send <see cref="UiAction"/>s: an option's key with the new value, or one of the actions below. While it is open the player stands still
/// and the mouse is free; the rain, the traffic and the holograms go on behind it, so a change shows at once. Escape and Start toggle it even while
/// a slider has focus; gamepad B closes it. <c>pause</c> does not open it while the player is seated: there Esc stands up (<see cref="Chair"/>). A world resource.
/// Closed, it does nothing per frame but look at two buttons: 0 B.
/// </remarks>
public sealed class NeonMenu
{
    /// <summary>The menu's document.</summary>
    public const string Source = "Assets/UI/menu.rml";

    /// <summary>The menu's pages, in navigation order.</summary>
    public static readonly string[] Pages = [NeonOptions.Display, NeonOptions.Graphics, NeonOptions.Camera, NeonOptions.Audio, NeonOptions.Controls];

    /// <summary>The menu's UI layer: above the game's, below the frame-rate readout (100) and the key rebinding (90).</summary>
    public const int LayerOrder = 50;

    /// <summary>The key rebinding document (<see cref="SettingsMenuOptions.Source"/>).</summary>
    public const string KeysSource = "Assets/UI/keys.rml";

    // Which column of the Graphics page each group takes.
    private static readonly string[] RightColumnGroups = ["City", "Weather"];

    private static readonly (string Keys, string What)[] KeyReference =
    [
        ("W A S D", "Move"),
        ("Mouse", "Look"),
        ("Shift", "Sprint"),
        ("C", "Crouch"),
        ("Space", "Jump"),
        ("E", "Use"),
        ("Esc", "Menu"),
        ("F2", "Photo"),
        ("F3", "Frame rate"),
        ("F12", "Developer overlay"),
    ];

    private static readonly StringName[] s_keys = [.. NeonOptions.All.Select(o => (StringName)o.Key)];
    private static readonly StringName[] s_texts = [.. NeonOptions.All.Select(o => (StringName)(o.Key + "_t"))];

    private readonly SceneTree _tree;
    private readonly List<(StringName Action, string Value)> _actions = [];
    private bool _changed;
    private bool _unsaved;
    private bool _backHeld;
    private bool _keysOpen;

    /// <summary>Adds the menu, hidden. The player stops releasing the mouse on <c>pause</c> itself: the menu does.</summary>
    /// <param name="tree">The tree.</param>
    /// <param name="options">What its options act on.</param>
    /// <param name="persist">Whether closing writes the settings file (off in tests and scripted runs).</param>
    public NeonMenu(SceneTree tree, NeonWorld options, bool persist)
    {
        _tree = tree;
        World = options;
        Persist = persist;
        tree.World.Resource<PlayerControl>().ReleaseMouseOnPause = false;
        Entity = tree.World.Spawn(new UiPage(Source) { Layer = LayerOrder, Visible = false }, default(WithScene));
        Refresh();
    }

    /// <summary>The entity with its <see cref="UiPage"/>.</summary>
    public Entity Entity { get; }

    /// <summary>The page shown (<see cref="Pages"/>).</summary>
    public string Page { get; private set; } = NeonOptions.Display;

    public bool IsOpen { get; private set; }

    /// <summary>What the options act on.</summary>
    public NeonWorld World { get; }

    /// <summary>Whether closing writes the settings file (off in tests and scripted runs).</summary>
    public bool Persist { get; }

    /// <summary>How many times the settings were written (tests).</summary>
    public int Saves { get; private set; }

    /// <summary>Opens the menu (on <paramref name="page"/> when given), stopping the player and freeing the mouse.</summary>
    public void Open(string? page = null)
    {
        if (page is not null && Array.IndexOf(Pages, page) >= 0)
            Page = page;
        if (!IsOpen)
            Show(true);
        Refresh(); // every value: the F3 readout and the window may have changed
    }

    /// <summary>Closes the menu, gives control back to the player and saves changed settings.</summary>
    public void Close()
    {
        if (!IsOpen)
            return;
        Show(false);
        Save();
    }

    /// <summary>Opens the key rebinding over the menu (the engine's <see cref="SettingsMenu"/> in Neon's colours).</summary>
    public void OpenKeys() => SettingsMenu.Open(_tree, new SettingsMenuOptions { Tabs = SettingsTabs.Controls, Source = KeysSource, Settings = World.User });

    /// <summary>Opens the menu, or closes it.</summary>
    public void Toggle()
    {
        if (IsOpen)
            Close();
        else
            Open();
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
    public void Set(NeonOption option, float value)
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

    /// <summary>Writes the settings if they changed since the last save.</summary>
    public void Save()
    {
        if (!_unsaved)
            return;
        _unsaved = false;
        if (!Persist || World.User is not { FilePath: not null } user)
            return;
        try
        {
            user.Save();
            Saves++;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Warning($"[Neon] Could not save the settings: {e.Message}");
        }
    }

    /// <summary>What the player pressed on the menu, done in the next <see cref="Update"/>.</summary>
    internal void Take(in UiAction action)
    {
        if (action.Page == Entity)
            _actions.Add((action.Action, action.Value));
    }

    /// <summary>One frame: the buttons that open and close it, and what was pressed on it.</summary>
    internal void Update(InputState input, bool seated)
    {
        // The key rebinding is on top and takes Escape and B for itself, also the press that closes it.
        var keysWereOpen = _keysOpen;
        _keysOpen = SettingsMenu.Find(_tree) is not null;
        var back = false;
        for (var pad = 0; pad < InputState.MaxGamepads; pad++)
            back |= input.IsGamepadButtonPressed(pad, ButtonName.B);
        if (!_keysOpen && !keysWereOpen)
        {
            if (input.IsActionJustPressed("pause") && (IsOpen || !seated))
                Toggle();
            if (back && !_backHeld)
                Close();
        }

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
            case "keys":
                OpenKeys();
                break;
            case "quit":
                Save();
                _tree.World.Resource<GameExit>().Quit();
                break;
            case "less" or "more" when NeonOptions.Find(value) is { } stepper:
                Set(stepper, World.Value(stepper) + (action == "more" ? 1f : -1f));
                break;
            default:
                // A slider also tells when a refresh moved it: only a value that is another one counts.
                if (NeonOptions.Find(action) is { } option && float.TryParse(value, CultureInfo.InvariantCulture, out var number) &&
                    MathF.Abs(option.Clamp(World, number) - World.Value(option)) >= 1e-5f)
                    Set(option, number);
                break;
        }
    }

    private void Show(bool open)
    {
        IsOpen = open;
        var world = _tree.World;
        ref var page = ref world.Get<UiPage>(Entity);
        page.Visible = open;
        page.Modal = open;
        ref var control = ref world.Resource<PlayerControl>();
        control.Enabled = !open;
        if (open)
            _tree.Input.MouseMode = MouseMode.Visible;
        else if (World.HasPlayer && World.Player.CaptureMouse && control.MayCapture)
            _tree.Input.MouseMode = MouseMode.Captured;
    }

    // Every value the document shows.
    private void Refresh()
    {
        _changed = false;
        var values = _tree.World.Resource<UiPages>()[Entity];
        values.Set("page", Page);
        for (var i = 0; i < NeonOptions.All.Length; i++)
        {
            var option = NeonOptions.All[i];
            var value = World.Value(option);
            if (option.Kind == NeonOptionKind.Slider)
                values.Set(s_keys[i], value);
            else if (option.Kind == NeonOptionKind.Toggle)
                values.Set(s_keys[i], value > 0.5f);
            else
                values.Set(s_keys[i], (int)value);
            values.Set(s_texts[i], option.Describe(World, value));
        }
    }

    // ── The document ─────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>The menu's RML: navigation, the five pages (rows from <see cref="NeonOptions.All"/>) and the tooltip.</summary>
    public static string BuildRml()
    {
        var b = new StringBuilder(48 * 1024);
        b.Append("<rml><head><title>Paused</title>")
            .Append("<link type=\"text/rcss\" href=\"/Assets/UI/widgets/widgets.rcss\"/>")
            .Append("<link type=\"text/rcss\" href=\"/Assets/UI/menu.rcss\"/>")
            .Append("</head><body data-model=\"page\"><div id=\"scrim\"></div><div id=\"scanlines\"></div>");

        // Navigation.
        b.Append("<div id=\"nav\"><div class=\"brand\"><div class=\"brand-kicker\">// SYSTEM CONFIG</div>")
            .Append("<div class=\"brand-title\">NEON</div><div class=\"brand-state\"><span class=\"pulse\"></span>PAUSED // 20F</div></div>")
            .Append("<button id=\"resume\" class=\"nav-item resume\" action=\"resume\"><span class=\"nav-i\">&gt;&gt;</span>Resume</button>");
        for (var i = 0; i < Pages.Length; i++)
        {
            var page = Pages[i];
            b.Append("<button id=\"nav-").Append(page).Append("\" class=\"nav-item\" data-class-active=\"page == '").Append(page)
                .Append("'\" action=\"show\" value=\"").Append(page).Append("\"><span class=\"nav-i\">0").Append(i + 1).Append("</span>")
                .Append(Title(page)).Append("</button>");
        }

        b.Append("<div class=\"nav-gap\"></div><button id=\"quit\" class=\"nav-item quit\" action=\"quit\"><span class=\"nav-i\">XX</span>Quit</button>")
            .Append("<div id=\"nav-foot\"><div><span class=\"key\">ESC</span>Resume</div><div><span class=\"key\">B</span>Back on a gamepad</div></div></div>");

        // Panel.
        b.Append("<div id=\"panel\"><div class=\"corner tl\"></div><div class=\"corner tr\"></div><div class=\"corner bl\"></div><div class=\"corner br\"></div>")
            .Append("<div class=\"panel-head\">");
        foreach (var page in Pages)
            b.Append("<h1 data-class-hidden=\"page != '").Append(page).Append("'\">").Append(Title(page)).Append("</h1>");
        b.Append("<div class=\"head-note\">Changes apply at once and are saved when you resume.</div>")
            .Append("<button id=\"reset\" class=\"reset\" action=\"reset\">Defaults</button>")
            .Append("</div><div class=\"panel-body\">");

        AppendPage(b, NeonOptions.Display, static o => o.Group == "Image");
        AppendPage(b, NeonOptions.Graphics, static o => Array.IndexOf(RightColumnGroups, o.Group) >= 0);
        AppendPage(b, NeonOptions.Camera, static o => o.Group == "Lens");

        // Audio.
        b.Append("<div class=\"page\" data-class-hidden=\"page != 'audio'\"><div class=\"columns\"><div class=\"col\">");
        AppendGroups(b, NeonOptions.OnPage(NeonOptions.Audio));
        b.Append("<div class=\"note\">Everything you hear is synthesised when Neon loads: no recordings.</div>")
            .Append("</div><div class=\"col-gap\"></div><div class=\"col\"></div></div></div>");

        // Controls, with the keys for reference.
        b.Append("<div class=\"page\" data-class-hidden=\"page != 'controls'\"><div class=\"columns\"><div class=\"col\">");
        AppendGroups(b, NeonOptions.OnPage(NeonOptions.Controls));
        b.Append("<button id=\"rebind\" class=\"action\" action=\"keys\">Rebind keys and buttons</button>")
            .Append("</div><div class=\"col-gap\"></div><div class=\"col\"><div class=\"group\"><div class=\"group-title\">Keys</div>");
        foreach (var (keys, what) in KeyReference)
            b.Append("<div class=\"opt\"><div class=\"opt-label\">").Append(what).Append("</div><div class=\"opt-val keys\">").Append(keys).Append("</div></div>");
        b.Append("</div><div class=\"note\">Gamepad: left stick to move, right stick to look, A to jump, B to crouch, X to use, Start for this menu.</div>")
            .Append("</div></div></div>");

        b.Append("</div></div><div id=\"tooltip\"></div></body></rml>");
        return b.ToString();
    }

    private static void AppendPage(StringBuilder b, string page, Func<NeonOption, bool> rightColumn)
    {
        b.Append("<div class=\"page\" data-class-hidden=\"page != '").Append(page).Append("'\"><div class=\"columns\"><div class=\"col\">");
        AppendGroups(b, NeonOptions.OnPage(page).Where(o => !rightColumn(o)));
        b.Append("</div><div class=\"col-gap\"></div><div class=\"col\">");
        AppendGroups(b, NeonOptions.OnPage(page).Where(rightColumn));
        b.Append("</div></div></div>");
    }

    private static string Title(string page) => page switch
    {
        NeonOptions.Display => "Display",
        NeonOptions.Graphics => "Graphics",
        NeonOptions.Camera => "Camera",
        NeonOptions.Audio => "Audio",
        _ => "Controls",
    };

    private static void AppendGroups(StringBuilder b, IEnumerable<NeonOption> options)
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

    private static void AppendRow(StringBuilder b, NeonOption option)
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
            case NeonOptionKind.Slider:
                b.Append("<input type=\"range\" min=\"").Append(F(option.Min)).Append("\" max=\"").Append(F(option.Max))
                    .Append("\" step=\"").Append(F(option.Step > 0f ? option.Step : (option.Max - option.Min) / 100f))
                    .Append("\" action=\"").Append(key).Append("\" data-value=\"").Append(key).Append("\"/><div class=\"opt-val\">{{").Append(key).Append("_t}}</div>");
                break;
            case NeonOptionKind.Toggle:
                b.Append("<div class=\"seg\"><button data-class-on=\"!").Append(key).Append("\" action=\"").Append(key)
                    .Append("\" value=\"0\">Off</button><button data-class-on=\"").Append(key).Append("\" action=\"").Append(key)
                    .Append("\" value=\"1\">On</button></div>");
                break;
            case NeonOptionKind.Stepper:
                b.Append("<div class=\"stepper\"><button action=\"less\" value=\"").Append(key).Append("\">&lt;</button><div class=\"step-val\">{{")
                    .Append(key).Append("_t}}</div><button action=\"more\" value=\"").Append(key).Append("\">&gt;</button></div>");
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

/// <summary>Runs the <see cref="NeonMenu"/>, once there is one.</summary>
public static partial class NeonMenuSystems
{
    [System]
    private static void Listen(EventReader<UiAction> actions, ResMut<NeonMenu> menu)
    {
        foreach (ref readonly var action in actions)
            menu.Value?.Take(action);
    }

    [System]
    [After(typeof(NeonMenuSystems), nameof(Listen))]
    [Before(typeof(FirstPersonControllerSystems), "Look")]
    [Before(typeof(ChairSystems), "Move")]
    private static void Run(World world)
    {
        if (world.Resource<NeonMenu>() is not { } menu)
            return;
        var seated = false;
        foreach (var chunk in world.Query<Walker>())
            foreach (ref readonly var walker in chunk.ReadColumn<Walker>())
                seated |= walker.Locked;
        menu.Update(world.Resource<InputState>(), seated);
    }
}
