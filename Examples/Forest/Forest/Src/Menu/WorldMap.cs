using System.Globalization;
using System.Numerics;
using MainframeEngine;
using MainframeEngine.Ecs;
using MainframeEngine.UI.Rml;
using Silk.NET.Input;

namespace Forest;

/// <summary>
/// The map of the land (docs/design/forest-world.md#the-map): <c>map</c> (M, D-pad down) opens it over the running world. It shows all <see cref="LandPlaces"/> from the start, the
/// player as an arrow that points where they look, and takes them to the place they pick. A world resource; closed it does nothing but look at two buttons.
/// </summary>
/// <remarks>The document is <c>Assets/UI/map.rml</c>; its picture and icons are drawn by <c>Tools/world/map_picture.py</c> from the land's own map.</remarks>
public sealed class WorldMap
{
    /// <summary>The map's document.</summary>
    public const string Source = "Assets/UI/map.rml";

    /// <summary>The width and height of the picture in the document, dp.</summary>
    public const float Side = 920f;

    /// <summary>How far apart two icons above each other are at least, dp.</summary>
    public const float IconStep = 36f;

    private const float LabelRoom = 130f; // to the right of an icon, dp
    private const int LeastFrames = 6; // the streaming needs a few to see that the view is elsewhere

    private static readonly StringName s_travel = "travel", s_close = "close";
    private static readonly StringName s_shown = "x", s_down = "y", s_turn = "turn", s_to = "to";

    private static readonly RmlStructType<Row> s_row = new RmlStructType<Row>()
        .Member("name", static r => r.Name).Member("icon", static r => r.Icon).Member("far", static r => r.Far)
        .Member("x", static r => r.X).Member("y", static r => r.Y).Member("flip", static r => r.Flip);

    private readonly World _world;
    private readonly Entity _entity;
    private readonly Vector2[] _icons = Arrange();
    private string? _picked;
    private bool _wantsClose, _backHeld;
    private LandPlace? _to;
    private int _frames;

    internal WorldMap(World world)
    {
        _world = world;
        _entity = world.Spawn(new UiPage(Source) { Layer = PauseMenu.LayerOrder - 5, Visible = false }, default(WithScene));
        Refresh(new SceneView());
    }

    public bool IsOpen { get; private set; }

    /// <summary>Where the player is being taken, while the ground there is not loaded yet.</summary>
    public LandPlace? Destination => _to;

    /// <summary>A place of the land on the picture: 0 to 1 from its western and northern edges.</summary>
    public static Vector2 OnPicture(Vector2 at) => (at - new Vector2(ForestLand.Corner)) / ForestLand.SizeMeters;

    /// <summary>The centres of the icons of <see cref="LandPlaces.All"/>, in dp of the picture: at their places, but none over another.</summary>
    public static Vector2[] Arrange()
    {
        var places = LandPlaces.All;
        var at = new Vector2[places.Length];
        for (var i = 0; i < at.Length; i++)
            at[i] = Vector2.Clamp(OnPicture(places[i].At) * Side, new Vector2(22f), new Vector2(Side - 22f));
        for (var round = 0; round < 200; round++)
        {
            var moved = false;
            for (var i = 0; i < at.Length; i++)
                for (var j = i + 1; j < at.Length; j++)
                {
                    var between = at[j] - at[i];
                    var way = places[j].At.Y >= places[i].At.Y ? 0.5f : -0.5f; // the northern one stays above
                    var missing = IconStep - between.Y * way * 2f;
                    if (MathF.Abs(between.X) >= IconStep || missing <= 0.01f)
                        continue;
                    (at[i].Y, at[j].Y, moved) = (at[i].Y - missing * way, at[j].Y + missing * way, true);
                }

            if (!moved)
                break;
        }

        return at;
    }

    /// <summary>What the player pressed on the map, done in the next <see cref="Update"/>.</summary>
    internal void Take(in UiAction action)
    {
        if (action.Page != _entity)
            return;
        if (action.Action == s_travel)
            _picked = action.Value;
        else if (action.Action == s_close)
            _wantsClose = true;
    }

    /// <summary>Opens the map, or closes it.</summary>
    public void Show(bool open)
    {
        if (open == IsOpen)
            return;
        IsOpen = open;
        ref var page = ref _world.Get<UiPage>(_entity);
        page.Visible = page.Modal = open;
        _world.Resource<ForestCameras>().MenuOpen = open;
        if (open)
            Refresh(_world.Resource<SceneView>());
    }

    /// <summary>Takes the player to a place. The map stays until the ground there is loaded.</summary>
    public void Travel(LandPlace place)
    {
        var cameras = _world.Resource<ForestCameras>();
        cameras.ReturnToPlayer();
        Show(true);
        (_to, _frames) = (place, 0);
        Stand(_world, place);
        _world.Resource<UiPages>()[_entity].Set(s_to, place.Name);
    }

    // On its own: what a lambda keeps is made when the method that has it begins, also in the frames without a pick.
    private void Pick(string name)
    {
        if (Array.Find(LandPlaces.All, it => it.Name == name) is { } picked)
            Travel(picked);
    }

    /// <summary>One frame: the buttons, what was pressed on it, and the arrow.</summary>
    internal void Update(InputState input)
    {
        if (_to is { } place)
        {
            Stand(_world, place); // nothing carries them yet
            _frames = _world.Resource<WorldStreaming>().IsSettled ? _frames + 1 : 0; // since the last tile came
            if (_frames >= LeastFrames)
                Arrive();
            _picked = null;
            _wantsClose = false;
            return;
        }

        var back = input.IsActionPressed("pause");
        for (var pad = 0; pad < InputState.MaxGamepads; pad++)
            back |= input.IsGamepadButtonPressed(pad, ButtonName.B);
        if (input.IsActionJustPressed("map"))
            Show(!IsOpen && !(_world.Resource<PauseMenu>()?.IsOpen ?? false));
        else if (IsOpen && (_wantsClose || (back && !_backHeld)))
            Show(false);
        _backHeld = back;
        _wantsClose = false;

        if (_picked is { } name)
        {
            _picked = null;
            Pick(name);
        }

        if (IsOpen)
            Point(_world.Resource<SceneView>());
    }

    private void Arrive()
    {
        _to = null;
        _world.Resource<UiPages>()[_entity].Set(s_to, "");
        Show(false);
        _world.Resource<ForestGame>().Tree.Servers.Render?.ResetTemporalHistory(); // a cut
    }

    /// <summary>Stands the player before a place, looking at it.</summary>
    internal static void Stand(World world, LandPlace place)
    {
        var at = place.ToWorld(place.Arrival);
        var look = place.ArrivalYawDegrees is { } yaw ? new Vector2(MathF.Sin(float.DegreesToRadians(yaw)), MathF.Cos(float.DegreesToRadians(yaw))) : place.At - at;
        var height = world.Resource<Valley>().Ground?.HeightAt(at.X, at.Y) ?? 0f;
        foreach (var chunk in world.Query<LocalTransform, FirstPersonController, Walker>())
        {
            chunk.Column<LocalTransform>()[0].Translation = new Vector3(at.X, height + 0.03f, at.Y);
            ref var walker = ref chunk.Column<Walker>()[0];
            (walker.Yaw, walker.Pitch) = (MathF.Atan2(-look.X, -look.Y), 0f);
        }
    }

    private void Point(SceneView view)
    {
        if (!view.HasCamera)
            return;
        var at = Vector2.Clamp(OnPicture(new Vector2(view.Position.X, view.Position.Z)), Vector2.Zero, Vector2.One) * Side;
        var values = _world.Resource<UiPages>()[_entity];
        values.Set(s_shown, at.X);
        values.Set(s_down, at.Y);
        values.Set(s_turn, float.RadiansToDegrees(MathF.Atan2(view.Forward.X, -view.Forward.Z)));
    }

    private void Refresh(SceneView view)
    {
        var values = _world.Resource<UiPages>()[_entity];
        values.Set(s_to, "");
        values.Set(s_shown, 0f);
        values.Set(s_down, 0f);
        values.Set(s_turn, 0f);
        var rows = values.List("places", s_row);
        rows.Clear();
        for (var i = 0; i < LandPlaces.All.Length; i++)
        {
            var place = LandPlaces.All[i];
            var far = view.HasCamera ? Vector2.Distance(place.At, new Vector2(view.Position.X, view.Position.Z)) : 0f;
            rows.Add(new Row(place.Name, place.Icon, far < 995f ? string.Create(CultureInfo.InvariantCulture, $"{MathF.Round(far / 10f) * 10f:0} m") : string.Create(CultureInfo.InvariantCulture, $"{far / 1000f:0.0} km"),
                _icons[i].X, _icons[i].Y, HasNeighbour(i)));
        }

        values.Changed("places");
        Point(view);
    }

    // Whether another icon is where the name would be.
    private bool HasNeighbour(int icon)
    {
        for (var i = 0; i < _icons.Length; i++)
        {
            var from = _icons[i] - _icons[icon];
            if (i != icon && from.X is > IconStep / 2f and < LabelRoom && MathF.Abs(from.Y) < IconStep * 0.75f)
                return true;
        }

        return _icons[icon].X > Side - LabelRoom;
    }

    /// <summary>One place, as the document sees it. <paramref name="Flip"/>: its name is to the left of the icon.</summary>
    private sealed record Row(string Name, string Icon, string Far, float X, float Y, bool Flip);
}

/// <summary>Runs the <see cref="WorldMap"/> of a scene with a <see cref="ForestLandscape"/>.</summary>
public static partial class WorldMapSystems
{
    [System]
    private static void Listen(EventReader<UiAction> actions, ResMut<WorldMap> map)
    {
        foreach (ref readonly var action in actions)
            map.Value?.Take(action);
    }

    [System]
    [After(typeof(WorldMapSystems), nameof(Listen))]
    [After(typeof(PauseMenuSystems), "Run")]
    [Before(typeof(FirstPersonControllerSystems), "Look")]
    private static void Run(World world)
    {
        if (world.Resource<WorldMap>() is not { } map)
        {
            // The pause menu comes when there is a player, a UI, and the ground.
            if (world.Resource<PauseMenu>() is null || world.Resource<Valley>().Ground is not LandGround)
                return;
            world.SetResource(map = new WorldMap(world));
        }

        map.Update(world.Resource<InputState>());
    }
}
