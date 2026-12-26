using System.Globalization;
using System.Numerics;
using MainframeEngine;
using MainframeEngine.Ecs;

namespace Forest;

/// <summary>What the angler is doing.</summary>
public enum FishingState
{
    /// <summary>The rod is away: the axe is in the hands.</summary>
    Away,

    /// <summary>The rod is in the hands, the float hangs from its tip.</summary>
    Ready,

    /// <summary>The rod is drawn back, the farther the longer.</summary>
    Drawn,

    /// <summary>The float is in the air.</summary>
    Flying,

    /// <summary>It lies on the water.</summary>
    Waiting,

    /// <summary>A fish has it: strike now.</summary>
    Bite,

    /// <summary>The fish is on the hook.</summary>
    Fighting,

    /// <summary>It is shown to the player.</summary>
    Caught,

    /// <summary>The line comes back empty.</summary>
    Reeling,
}

/// <summary>
/// Fishing (docs/design/forest-world.md#fishing): <c>rod</c> (R, D-pad left) takes the rod out and puts it away. <c>chop</c> (left button, right trigger) held and let go casts the float
/// into any water that is deep enough: the lake, a river, the sea. When it goes under, one press strikes, and holding it reels the fish in (<see cref="FishFight"/>). A world resource.
/// </summary>
public sealed class Fishing
{
    /// <summary>Metres of water that the float needs.</summary>
    public const float LeastDepth = 0.35f;

    /// <summary>Seconds in which a bite can be struck.</summary>
    public const float BiteSeconds = 1.2f;

    private const float LongestDraw = 1.1f, SlowestCast = 6.5f, FastestCast = 17.5f;

    private const string RodAction = "rod", HoldAction = "chop";
    private static readonly StringName s_shown = "shown", s_hint = "hint", s_key = "key", s_fight = "fight", s_tension = "tension", s_line = "line", s_name = "name", s_size = "weight";

    private readonly RodView _view = new();
    private ForestRandom _random = new(0xF154UL);
    private Grasp _grasp = RodView.Rest;
    private Vector3 _float, _velocity, _aim;
    private float _time, _until, _drawn, _dip, _bend, _dry;
    private int _nibbles;
    private bool _held;
    private FishFight _fight;
    private Entity _page;
    private string _message = "";
    private int _lineShown = -1;

    /// <summary>Other fish and other waits.</summary>
    internal void Seed(ulong seed) => _random = new ForestRandom(seed);

    public FishingState State { get; private set; }

    /// <summary>The last fish, in <see cref="FishingState.Caught"/>.</summary>
    public Fish Catch { get; private set; }

    /// <summary>How many were caught.</summary>
    public int Count { get; private set; }

    /// <summary>The fight that is going on.</summary>
    public FishFight Fight => _fight;

    /// <summary>Where the float is.</summary>
    public Vector3 Float => _float;

    /// <summary>One frame, after that of the axe, which places the arms.</summary>
    internal void Update(World world, float delta)
    {
        Entity player = default;
        foreach (var chunk in world.Query<FirstPersonController, Walker>())
            player = chunk.Entities[0];
        if (player.IsNull || !world.Resource<Valley>().IsThere || !world.IsAlive(world.Read<Walker>(player).Head))
            return;
        var walker = world.Read<Walker>(player);
        var input = world.Resource<InputState>();
        var woodcutting = world.Resource<Woodcutting>();
        var may = world.Resource<PlayerControl>() is { Enabled: true } control && (!control.MayCapture || !world.Read<FirstPersonController>(player).CaptureMouse || world.Resource<MouseLook>().Captured);
        var head = world.Read<GlobalTransform>(walker.Head).ToTransform3D();
        var pressed = may && input.IsActionPressed(HoldAction);
        var (press, release) = (pressed && !_held, !pressed && _held);
        _held = pressed;
        if (may && input.IsActionJustPressed(RodAction) && !woodcutting.IsSwinging)
            Go(State == FishingState.Away ? FishingState.Ready : FishingState.Away);
        if (State != FishingState.Away || _view.IsThere)
            _view.Spawn(world, walker.Head);

        if (State != FishingState.Away)
            Step(world, head, walker, press, pressed, release, delta);
        var target = RodView.Pose(State, _drawn, _time, _fight, pressed);
        _grasp = Grasp.Lerp(_grasp, target, 1f - MathF.Exp(-delta * (State == FishingState.Flying ? 22f : 9f)));
        woodcutting.Other = State == FishingState.Away ? null : _grasp;
        if (_view.IsThere)
            _view.Show(world, this, woodcutting.Held, walker, head, _bend, State != FishingState.Away && woodcutting.IsShown, delta);
        Tell(world, input, head);
    }

    private void Go(FishingState state)
    {
        (State, _time) = (state, 0f);
        if (state is FishingState.Away or FishingState.Ready)
            (_message, _bend, _dip) = ("", 0f, 0f);
    }

    private void Step(World world, in Transform3D head, in Walker walker, bool press, bool holds, bool release, float delta)
    {
        _time += delta;
        var waters = world.Resource<WaterQueries>();
        var wantedBend = 0f;
        var reels = false;
        switch (State)
        {
            case FishingState.Ready:
                _float = Vector3.Lerp(_float, _view.Tip - Vector3.UnitY * 0.55f, 1f - MathF.Exp(-delta * 14f));
                if (press)
                    Go(FishingState.Drawn);
                break;

            case FishingState.Drawn:
                _drawn = Math.Clamp(_time / LongestDraw, 0f, 1f);
                _float = Vector3.Lerp(_float, _view.Tip - Vector3.UnitY * 0.35f, 1f - MathF.Exp(-delta * 14f));
                if (!release && holds)
                    break;
                _aim = Vector3.Normalize(new Vector3(-MathF.Sin(walker.Yaw), 0f, -MathF.Cos(walker.Yaw)));
                var rise = Math.Clamp(walker.Pitch + 0.5f, 0.3f, 0.95f);
                _velocity = (_aim * MathF.Cos(rise) + Vector3.UnitY * MathF.Sin(rise)) * float.Lerp(SlowestCast, FastestCast, _drawn);
                Go(FishingState.Flying);
                _view.Play(world, FishingSound.Cast, head.Origin + _aim, 4f, ref _random);
                break;

            case FishingState.Flying:
                if (_time < 0.12f)
                {
                    _float = _view.Tip; // the rod is still on its way forward
                    break;
                }

                _velocity.Y -= 9.81f * delta;
                _velocity *= MathF.Exp(-0.12f * delta);
                _float += _velocity * delta;
                var ground = world.Resource<Valley>().Ground?.HeightAt(_float.X, _float.Z) ?? float.MinValue;
                if (waters.TrySample(_float, out var water) && water.ColumnDepth > 0f && _float.Y <= water.SurfaceHeight)
                {
                    _float.Y = water.SurfaceHeight;
                    _view.Splash(world, _float, small: true);
                    _view.Play(world, FishingSound.Plop, _float, 5f, ref _random);
                    if (water.ColumnDepth < LeastDepth)
                    {
                        Say(FishingState.Reeling, "Too shallow here. Cast into deeper water.");
                        break;
                    }

                    Go(FishingState.Waiting);
                    Wait(world);
                }
                else if (_float.Y <= ground || _time > 6f)
                {
                    Say(FishingState.Reeling, "No fish on dry land. Cast into the water.");
                }

                break;

            case FishingState.Waiting:
                Drift(waters, delta);
                _dip = MathF.Max(_dip - delta * 0.5f, 0f);
                if (press)
                {
                    Say(FishingState.Reeling, "");
                    break;
                }

                if (_time < _until)
                    break;
                if (_nibbles-- > 0)
                {
                    _dip = 0.12f; // it only tastes
                    _view.Play(world, FishingSound.Plop, _float, 2f, ref _random, -10f);
                    (_time, _until) = (0f, _random.Range(0.7f, 2.4f));
                    break;
                }

                Go(FishingState.Bite);
                _view.Splash(world, _float, small: true);
                _view.Play(world, FishingSound.Plop, _float, 6f, ref _random);
                break;

            case FishingState.Bite:
                Drift(waters, delta);
                _dip = MathF.Min(_dip + delta * 3f, 0.5f);
                wantedBend = 0.12f;
                if (press)
                {
                    var fish = Fish.Bite(WaterAt(world, _float), ref _random);
                    _fight = new FishFight(fish, Vector2.Distance(new Vector2(_float.X, _float.Z), new Vector2(head.Origin.X, head.Origin.Z)));
                    Go(FishingState.Fighting);
                    _message = "Hold to reel in. Let go while it pulls.";
                    _view.Splash(world, _float, small: false);
                    _view.Play(world, FishingSound.Splash, _float, 8f, ref _random);
                }
                else if (_time > BiteSeconds)
                {
                    Go(FishingState.Waiting);
                    Wait(world);
                    _message = "Too late, it is gone. Strike when the float goes under.";
                }

                break;

            case FishingState.Fighting:
                reels = holds;
                var ran = _fight.IsRunning;
                var end = _fight.Update(holds, delta, ref _random);
                wantedBend = 0.15f + 0.85f * _fight.Tension;
                Follow(waters, head.Origin, delta);
                if (_fight.IsRunning && !ran && _fight.Distance < 22f)
                {
                    _view.Splash(world, _float with { Y = _float.Y + _dip }, small: false);
                    _view.Play(world, FishingSound.Splash, _float, 8f, ref _random);
                }

                if (end == FightEnd.Snapped)
                {
                    _view.Play(world, FishingSound.Snap, head.Origin + _aim, 4f, ref _random);
                    Say(FishingState.Reeling, "The line broke. Let go of the reel while the fish pulls.");
                }
                else if (end == FightEnd.Lost)
                {
                    Say(FishingState.Reeling, "It got off the hook. Keep the line tight.");
                }
                else if (end == FightEnd.Landed)
                {
                    Catch = _fight.Fish;
                    Count++;
                    Go(FishingState.Caught);
                    _message = "";
                    _view.Splash(world, _float, small: false);
                    _view.Play(world, FishingSound.Splash, _float, 8f, ref _random);
                    Log.Info(string.Create(CultureInfo.InvariantCulture, $"[Forest] Caught: {Catch.Kind.Name}, {Catch.Kg:0.00} kg, {Catch.Length * 100f:0} cm."));
                }

                break;

            case FishingState.Caught:
                _float = _view.Tip - Vector3.UnitY * 0.5f;
                if (_time > 1f && press)
                    Go(FishingState.Ready);
                break;

            case FishingState.Reeling:
                reels = true;
                var way = _view.Tip - Vector3.UnitY * 0.5f - _float;
                var step = 16f * delta;
                if (way.Length() <= step)
                {
                    var last = _message;
                    Go(FishingState.Ready);
                    (_message, _dry) = (last, 4f);
                }
                else
                {
                    _float += Vector3.Normalize(way) * step;
                    var lowest = MathF.Max(waters.TrySample(_float, out var under) && under.ColumnDepth > 0f ? under.SurfaceHeight : float.MinValue, world.Resource<Valley>().Ground?.HeightAt(_float.X, _float.Z) ?? float.MinValue);
                    _float.Y = MathF.Max(_float.Y, lowest);
                }

                break;
        }

        if (State == FishingState.Ready && _message.Length > 0 && (_dry -= delta) <= 0f)
            _message = "";
        _bend += (wantedBend - _bend) * (1f - MathF.Exp(-delta * 10f));
        _view.Reel(world, reels ? State == FishingState.Fighting ? 1f : 1.35f : State == FishingState.Fighting && _fight.IsRunning ? 1.8f : 0f);
    }

    private void Say(FishingState state, string message)
    {
        Go(state);
        _message = message;
    }

    // Until the next touch. Fish like the place with the jetty.
    private void Wait(World world)
    {
        var good = Array.Find(LandPlaces.All, static it => it.Kind == PlaceKind.Fishing) is { } place && Vector2.Distance(place.At, new Vector2(_float.X, _float.Z)) < 60f;
        (_time, _until, _nibbles) = (0f, _random.Range(4f, 14f) * (good ? 0.6f : 1f), _random.Range(0, 3));
    }

    // The float goes with the water, as far as the line lets it.
    private void Drift(WaterQueries waters, float delta)
    {
        if (!waters.TrySample(_float, out var water))
            return;
        var flow = new Vector3(water.Flow.X, 0f, water.Flow.Z);
        var from = _float - _view.Tip;
        if (new Vector2(from.X, from.Z).Length() > 26f && Vector3.Dot(flow, from) > 0f)
            flow = default;
        _float += flow * (0.6f * delta);
        _float.Y = water.SurfaceHeight;
    }

    // The fish has the float: at the end of the line, to one side or the other.
    private void Follow(WaterQueries waters, Vector3 from, float delta)
    {
        var now = new Vector2(_float.X - from.X, _float.Z - from.Z);
        var angle = MathF.Atan2(now.X, now.Y) + _fight.Side * (_fight.IsRunning ? 0.35f : 0.06f) * delta;
        var at = new Vector3(from.X + MathF.Sin(angle) * _fight.Distance, _float.Y, from.Z + MathF.Cos(angle) * _fight.Distance);
        _dip = _fight.IsRunning ? 0.35f : 0.12f;
        if (waters.TrySample(at, out var water) && water.ColumnDepth > 0.1f)
            at.Y = water.SurfaceHeight;
        else
            (at.X, at.Z) = (from.X + MathF.Sin(MathF.Atan2(now.X, now.Y)) * _fight.Distance, from.Z + MathF.Cos(MathF.Atan2(now.X, now.Y)) * _fight.Distance); // not onto the shore
        _float = at;
    }

    private static FishingWater WaterAt(World world, Vector3 at) => world.Resource<Valley>().Ground switch
    {
        LandGround land when at.Y < 1.5f && land.Land.HeightAt(at.X, at.Z) < 0f => FishingWater.Sea,
        LandGround land when land.Land.WaterLevelAt(at.X, at.Z) is not null => FishingWater.Lake,
        LandGround => FishingWater.River,
        _ => FishingWater.Lake, // the old valley's pond
    };

    /// <summary>How deep the float is drawn under the surface.</summary>
    internal float Dip => _dip;

    private void Tell(World world, InputState input, in Transform3D head)
    {
        if (GameHost.IsHeadless || world.Resource<ForestGame>().Tree.Servers.Get<UiServer>() is null)
            return;
        if (!world.IsAlive(_page))
            _page = world.Spawn(new UiPage("Assets/UI/fishing.rml") { Layer = 21, AutoFocus = false }, default(WithScene));
        var values = world.Resource<UiPages>()[_page];
        var enabled = world.Resource<PlayerControl>().Enabled;
        var hint = _message;
        var key = "";
        if (hint.Length == 0 && State == FishingState.Away && NearJetty(head.Origin))
            (hint, key) = ("Fishing rod", KeyOf(input, "rod", "R"));
        else if (hint.Length == 0 && State == FishingState.Ready && Count == 0)
            (hint, key) = ("Hold to draw back, let go to cast", KeyOf(input, "chop", "Left"));
        else if (State == FishingState.Bite)
            (hint, key) = ("Strike!", KeyOf(input, "chop", "Left"));
        values.Set(s_shown, enabled && hint.Length > 0);
        values.Set(s_hint, hint);
        values.Set(s_key, key);
        values.Set(s_fight, enabled && State == FishingState.Fighting);
        values.Set(s_tension, State == FishingState.Fighting ? Math.Clamp(_fight.Tension, 0f, 1f) * 100f : 0f);
        var metres = State == FishingState.Fighting ? (int)MathF.Ceiling(_fight.Distance) : 0;
        if (metres != _lineShown)
            values.Set(s_line, _lineShown = metres);
        var caught = enabled && State == FishingState.Caught;
        if (!caught)
        {
            values.Set(s_name, "");
            values.Set(s_size, "");
        }
        else if (values.Get(s_name, "").Length == 0)
        {
            values.Set(s_name, Catch.Kind.Name);
            values.Set(s_size, string.Create(CultureInfo.InvariantCulture, $"{Catch.Kg:0.0} kg · {Catch.Length * 100f:0} cm"));
        }
    }

    private static bool NearJetty(Vector3 eye)
    {
        foreach (var place in LandPlaces.All)
            if (place.Kind == PlaceKind.Fishing && Vector2.DistanceSquared(place.At, new Vector2(eye.X, eye.Z)) < 14f * 14f)
                return true;
        return false;
    }

    private static string KeyOf(InputState input, string action, string otherwise)
    {
        if (input.Map.GetAction(action) is { } it)
            foreach (var binding in it.Bindings)
                if (binding.Kind == InputBindingKind.Key)
                    return binding.DisplayName();
        return otherwise;
    }
}

/// <summary>Runs <see cref="Fishing"/>.</summary>
public static partial class FishingSystems
{
    [System]
    [After(typeof(WoodcuttingSystems), "Chop")]
    private static void Run(World world) => world.Resource<Fishing>().Update(world, world.Resource<ScheduleTime>().Delta);
}
