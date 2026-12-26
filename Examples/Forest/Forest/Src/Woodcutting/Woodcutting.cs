using System.Numerics;
using MainframeEngine;
using MainframeEngine.Ecs;
using MainframeEngine.Trees;

namespace Forest;

/// <summary>
/// The player's axe and the trees it was used on (docs/design/forest.md#woodcutting): a world resource. The first blow takes the tree out of the <see cref="MainframeEngine.Ecs.Forest"/>
/// and puts one in its place whose lowest metres are voxels; every blow cuts them, throws out the wood that is missing and asks <see cref="TreeBalance"/> whether the rest still holds.
/// The slow parts run on a worker, so the game does not stop for them.
/// </summary>
public sealed class Woodcutting
{
    /// <summary>How far away a trunk can be hit, metres from the eye.</summary>
    public const float Reach = 2.3f;

    // One swing: up over the shoulder, down, a moment in the wood, back.
    private const float WindUp = 0.36f, Strike = 0.13f, Stuck = 0.13f, Back = 0.38f;

    private const uint AxeSees = CollisionLayers.Default;

    private readonly List<CutTree> _trees = [];
    private readonly Woodchips _chips = new();
    private readonly WoodcuttingEffects _effects = new();
    private readonly Dictionary<(Entity Forest, int Index), Task<(TreeCutaway Tree, ArrayMesh?[] Slabs)>> _ready = [];
    private readonly List<(CutTree Tree, Vector3 At, float Speed)> _crashes = [];
    private ForestRandom _random = new(0xF311UL);
    private Material? _wood;
    private Entity _axe;
    private AxePose _hit, _held;
    private Task<BlowResult>? _work;
    private CutTree? _worked;
    private Vector3 _workedAt, _workedBack;
    private float _time = -1f, _shake, _shakeTime, _lagYaw, _lagPitch, _lastYaw, _lastPitch;
    private bool _landed, _missed;

    /// <summary>Swings so far, and those that cut wood.</summary>
    public int Swings { get; private set; }

    /// <inheritdoc cref="Swings"/>
    public int Blows { get; private set; }

    /// <summary>The trees that were hit.</summary>
    internal IReadOnlyList<CutTree> Trees => _trees;

    internal WoodcuttingEffects Effects => _effects;

    internal int Chips => _chips.Count;

    /// <summary>A swing is going on.</summary>
    public bool IsSwinging => _time >= 0f;

    internal Entity Axe => _axe;

    /// <summary>A contact of a falling tree.</summary>
    internal void Hear(in ContactBegan contact)
    {
        foreach (var tree in _trees)
            if (tree.State == CutTreeState.Falling && (contact.Body == tree.Root || contact.Other == tree.Root) && contact.Other != tree.Stump && contact.Body != tree.Stump)
                _crashes.Add((tree, contact.Position, contact.Velocity.Length()));
    }

    /// <summary>One frame.</summary>
    internal void Update(World world, float delta)
    {
        Entity player = default;
        foreach (var chunk in world.Query<FirstPersonController, Walker>())
            player = chunk.Entities[0];
        var valley = world.Resource<Valley>();
        if (player.IsNull || !world.IsAlive(world.Read<Walker>(player).Camera) || (!valley.IsThere && !valley.Source.IsNull))
            return;
        var walker = world.Read<Walker>(player);
        if (_axe.IsNull || !world.IsAlive(_axe))
            Spawn(world, player, walker.Camera);

        Finish(world);
        foreach (var tree in _trees)
            tree.Update(world, delta);
        Crash(world, walker.Camera);

        var view = world.Read<GlobalTransform>(walker.Camera).ToTransform3D();
        var may = world.Resource<PlayerControl>() is { Enabled: true } control && (!control.MayCapture || !world.Read<FirstPersonController>(player).CaptureMouse || world.Resource<MouseLook>().Captured);
        if (_time < 0f && may && world.Resource<InputState>().IsActionPressed("chop"))
        {
            _time = 0f;
            (_landed, _missed) = (false, false);
            Swings++;
            Aim(world, player, view, prepare: true); // the tree is made ready while the axe goes up
        }

        if (_time >= 0f)
            Swing(world, player, view, delta);
        Hold(world, walker, view, delta);
        ShakeCamera(world, walker.Camera, delta);
    }

    /// <summary>The player has a layer of its own, so what falls or flies does not push it.</summary>
    private void Spawn(World world, Entity player, Entity camera)
    {
        _wood ??= new ShaderMaterial { ResourceName = "Cut wood", Shader = ResourceLoader.Load<Shader>("Assets/Shaders/cut_wood.slang") };
        var axe = AxeModel.Create(new ShaderMaterial { ResourceName = "Axe", Shader = ResourceLoader.Load<Shader>("Assets/Shaders/axe.slang") });
        _axe = world.Spawn(new LocalTransform(), default(GlobalTransform), new Parent(camera), new MeshInstance(ResourceHandle.Of<Mesh>(axe)) { CastsShadows = false, GIMode = GIMode.Dynamic });
        _effects.Spawn(world);
        world.Get<Body3D>(player).Layer = 1 << 6;
        _held = Rest;
    }

    // What the axe would hit.
    private (CutTree? Tree, (Entity Forest, int Index) InForest, Vector3 At, bool Solid) Aim(World world, Entity player, in Transform3D view, bool prepare, float lift = 0f)
    {
        var forward = -Vector3.Normalize(view.Basis.Z);
        var from = view.Origin + Vector3.UnitY * lift;
        foreach (var tree in _trees)
        {
            if (tree.State != CutTreeState.Standing || Vector2.Distance(new Vector2(from.X, from.Z), new Vector2(tree.Place.X, tree.Place.Z)) > Reach + 1.5f)
                continue;
            if (_worked != tree && FindWood(tree, from, forward, out var hit))
                return (tree, default, tree.ToWorld(hit), true);
        }

        if (!world.Resource<PhysicsDirectSpaceState3D>().RayCast(from, from + forward * Reach, out var solid, AxeSees, player))
            return default;
        if (!world.TryGet<Parent>(solid.Entity, out var parent) || !world.TryGet<MainframeEngine.Ecs.Forest>(parent.Value, out var look) || look.Trees.Value is not { } trees)
            return (null, default, solid.Position, true);
        var (best, nearest) = (-1, 4f);
        for (var i = 0; i < trees.Count; i++)
        {
            var tree = trees[i];
            var away = Vector2.DistanceSquared(new Vector2(tree.Position.X, tree.Position.Z), new Vector2(solid.Position.X, solid.Position.Z));
            if (tree.Species >= 0 && away < nearest)
                (best, nearest) = (i, away);
        }

        if (best < 0)
            return (null, default, solid.Position, true);
        if (prepare && !_ready.ContainsKey((parent.Value, best)))
        {
            var (species, place, wood) = (trees.Species[trees[best].Species], trees[best], _wood!);
            _ready.Add((parent.Value, best), Task.Run(() =>
            {
                var tree = TreeCutaway.Of(species, place, look.ValueJitter, look.HueJitter);
                return (tree, CutTree.MeshAll(tree.Wood, tree.Bark, wood));
            }));
        }

        return (null, (parent.Value, best), solid.Position, true);
    }

    // Where the axe meets a cut tree. Where the cut already goes through, the axe goes for the wood beside it: that is what anybody would aim at.
    private static bool FindWood(CutTree tree, Vector3 from, Vector3 forward, out Vector3 hit)
    {
        var (eye, way) = (tree.ToTree(from), tree.ToTree(tree.Place + forward));
        if (tree.Wood.RayCast(eye, way, Reach, out hit))
            return true;
        var side = Vector3.Normalize(Vector3.Cross(way, Vector3.UnitY));
        var past = tree.Wood.Shape.CentreOf(tree.Wood.Shape.LayerAt(1f)) - new Vector2(eye.X, eye.Z);
        var radius = tree.Wood.Shape.RadiusOf(tree.Wood.Shape.LayerAt(1f));
        var toMiddle = Vector2.Dot(past, new Vector2(side.X, side.Z));
        if (MathF.Abs(toMiddle) > radius + 0.05f || Vector2.Dot(past, new Vector2(way.X, way.Z)) < 0f)
            return false;
        var nearest = float.MaxValue;
        for (var step = -12; step <= 12; step++)
        {
            var start = eye + side * (toMiddle + step / 12f * radius);
            if (!tree.Wood.RayCast(start, way, Reach, out var other) || Vector3.Distance(start, other) >= nearest)
                continue;
            (nearest, hit) = (Vector3.Distance(start, other), other); // what is left in front goes first
        }

        return nearest < float.MaxValue;
    }

    private void Swing(World world, Entity player, in Transform3D view, float delta)
    {
        var next = _time + delta;
        if (!_landed && next >= WindUp + Strike)
        {
            // At the bottom of the swing: it waits here for a tree that is not ready, or for the blow before.
            _time = WindUp + Strike;
            if (_work is not null)
                return;
            var down = Blows % 2 == 0;
            var aim = Aim(world, player, view, prepare: true, lift: down ? 0.03f : -0.01f);
            if (!aim.InForest.Forest.IsNull)
            {
                if (!_ready[aim.InForest].IsCompleted)
                    return;
                Take(world, aim.InForest);
                aim = Aim(world, player, view, prepare: false, lift: down ? 0.03f : -0.01f);
            }

            _landed = true;
            Land(world, view, aim.Tree, aim.At, aim.Solid, down);
        }

        if (_time < WindUp && next >= WindUp)
            _effects.Play(world, WoodSound.Swish, view.Origin - view.Basis.Z);
        _time = next;
        if (_time >= WindUp + Strike + (_missed ? 0f : Stuck) + Back)
            _time = -1f;
    }

    // The tree leaves the forest and stands there as itself, all in this frame.
    private void Take(World world, (Entity Forest, int Index) which)
    {
        var (tree, slabs) = _ready[which].GetAwaiter().GetResult();
        _ready.Remove(which);
        world.Read<MainframeEngine.Ecs.Forest>(which.Forest).Trees.Value!.Take(which.Index);
        _trees.Add(new CutTree(world, tree, slabs, _wood!));
    }

    private void Land(World world, in Transform3D view, CutTree? tree, Vector3 at, bool solid, bool down)
    {
        var (right, up, forward) = (view.Basis.X, view.Basis.Y, -view.Basis.Z);
        if (!solid)
        {
            _missed = true;
            _hit = AxePose.WithEdgeAt(new Vector3(-0.15f, -0.25f, -1.15f), new Vector3(-0.8f, 0.05f, -0.6f), new Vector3(-0.35f, -0.35f, -0.8f));
            return;
        }

        // The edge goes in a little from the left, downwards and level in turn, so that the cut opens; the haft lies along the edge, towards the right hand.
        var flat = Vector3.Normalize(new Vector3(forward.X, 0f, forward.Z));
        var side = Vector3.Cross(flat, Vector3.UnitY);
        var way = flat * 0.955f + side * 0.295f;
        var pitch = (down ? -0.62f : 0.07f) + MathF.Asin(Math.Clamp(forward.Y, -1f, 1f)) * 0.45f;
        var direction = way * MathF.Cos(pitch) + Vector3.UnitY * MathF.Sin(pitch);
        var haft = Vector3.Normalize(flat * 0.295f - side * 0.955f + Vector3.UnitY * _random.Range(-0.02f, 0.16f));
        haft = Vector3.Normalize(haft - direction * Vector3.Dot(haft, direction));
        var bite = tree is null ? 0.005f : 0.05f;
        var edge = at + direction * bite - view.Origin;
        _hit = AxePose.WithEdgeAt(new Vector3(Vector3.Dot(edge, right), Vector3.Dot(edge, up), -Vector3.Dot(edge, forward)), InView(haft, right, up, forward), InView(direction, right, up, forward));

        _shake = MathF.Max(_shake, 0.008f);
        var local = tree?.ToTree(at) ?? default;
        if (tree is null || local.Y < 0.12f || local.Y > TrunkVoxels.Top - 0.4f)
        {
            _effects.Play(world, WoodSound.Thud, at);
            return;
        }

        Blows++;
        _effects.Play(world, WoodSound.Chop, at);
        var back = Vector3.Normalize(-way + Vector3.UnitY * 0.35f);
        _effects.Splinter(world, at - way * 0.02f, back);
        var wobble = Vector3.Cross(direction, haft) * _random.Range(-0.008f, 0.008f);
        var cut = new AxeCut(local, tree.ToTree(tree.Place + direction), tree.ToTree(tree.Place + haft), _random.Range(0.08f, 0.105f), 0.23f, 0.066f, Blows)
        {
            Point = tree.ToTree(at + wobble),
        };
        var (cutaway, footing, wood) = (tree.Tree, tree.Footing, _wood!);
        (_worked, _workedAt, _workedBack) = (tree, at, back);
        _work = Task.Run(() => CutTree.Work(cutaway, cut, footing, wood));

        static Vector3 InView(Vector3 way, Vector3 right, Vector3 up, Vector3 forward) => new(Vector3.Dot(way, right), Vector3.Dot(way, up), -Vector3.Dot(way, forward));
    }

    // Shows what the worker made of the last blow.
    private void Finish(World world)
    {
        if (_work is not { IsCompleted: true } work || _worked is not { } tree)
            return;
        (_work, _worked) = (null, null);
        var result = work.GetAwaiter().GetResult();
        _chips.Throw(world, tree, result.Chips, _workedBack, ref _random);
        var before = tree.Footing.Load;
        tree.Footing = result.Footing;
        foreach (var (slab, mesh) in result.Slabs)
            tree.Show(world, slab, mesh);
        if (result.Felled is { } parts)
        {
            tree.Fall(world, parts);
            _effects.Play(world, WoodSound.Break, _workedAt);
            _effects.Play(world, WoodSound.Fall, tree.ToWorld(tree.Crown.Center), -2f);
            _effects.Shed(world, tree.ToWorld(tree.Crown.Center));
            Log.Info($"[Forest] A tree of {tree.Mass:0} kg falls towards {tree.Falls.X:0.00}, {tree.Falls.Z:0.00}.");
        }
        else if (result.Footing.Load > 0.55f && result.Footing.Load > before)
        {
            _effects.Play(world, WoodSound.Creak, _workedAt, float.Lerp(-9f, 0f, Math.Clamp((result.Footing.Load - 0.55f) / 0.45f, 0f, 1f)));
        }
    }

    // The first hard contacts of a falling tree: noise, dust along the trunk, leaves, and the ground shakes.
    private void Crash(World world, Entity camera)
    {
        foreach (var (tree, at, speed) in _crashes)
        {
            if (tree.Crashes >= 3 || speed < (tree.Crashes == 0 ? 2.5f : 5f) || tree.Falling < 0.4f)
                continue;
            var first = tree.Crashes++ == 0;
            _effects.Play(world, WoodSound.Crash, at, first ? 0f : -6f);
            var heavy = Math.Clamp(tree.Mass / 2500f, 0.25f, 1.3f);
            var away = Vector3.Distance(world.Read<GlobalTransform>(camera).Translation, at);
            _shake = MathF.Max(_shake, 0.045f * heavy * MathF.Exp(-away / 22f) * (first ? 1f : 0.5f));
            _effects.Puff(world, at);
            if (!first)
                continue;
            for (var i = 1; i <= 4; i++)
            {
                var along = tree.OnLog(world, new Vector3(0f, tree.Crown.Max.Y * i / 5f, 0f));
                along.Y = world.Resource<Valley>().Ground?.HeightAt(along.X, along.Z) + 0.2f ?? along.Y;
                _effects.Puff(world, along);
            }

            _effects.Shed(world, tree.OnLog(world, tree.Crown.Center) + Vector3.UnitY);
            _effects.Shed(world, tree.OnLog(world, tree.Crown.Center * 0.7f) + Vector3.UnitY);
        }

        _crashes.Clear();
    }

    private static readonly AxePose Rest = AxePose.Of(new Vector3(0.36f, -0.50f, -0.50f), new Vector3(-0.10f, 0.80f, -0.42f), new Vector3(-0.42f, -0.30f, -0.80f));
    private static readonly AxePose Raised = AxePose.Of(new Vector3(0.40f, -0.20f, -0.46f), new Vector3(0.42f, 0.88f, 0.28f), new Vector3(-0.35f, 0.42f, -0.85f));

    // Where the hands hold the axe in this moment.
    private void Hold(World world, in Walker walker, in Transform3D view, float delta)
    {
        ref var look = ref world.Get<MeshInstance>(_axe);
        var shown = IsPlayersView(world, walker.Camera);
        if (look.Visible != shown)
            look.Visible = shown;

        // It follows the view a little late, and sways with the steps.
        var ease = 1f - MathF.Exp(-delta * 14f);
        _lagYaw += (Math.Clamp(MathF.IEEERemainder(walker.Yaw - _lastYaw, MathF.Tau) / MathF.Max(delta, 1e-3f) * 0.012f, -0.06f, 0.06f) - _lagYaw) * ease;
        _lagPitch += (Math.Clamp((walker.Pitch - _lastPitch) / MathF.Max(delta, 1e-3f) * 0.012f, -0.06f, 0.06f) - _lagPitch) * ease;
        (_lastYaw, _lastPitch) = (walker.Yaw, walker.Pitch);
        var phase = walker.Distance / 0.75f * MathF.PI;
        var sway = walker.BobAmplitude * 0.45f;
        var rest = new AxePose(Rest.Grip + new Vector3(MathF.Sin(phase) * sway + _lagYaw * 0.7f, MathF.Cos(phase * 2f) * sway * 0.6f - _lagPitch * 0.7f, 0f),
            Quaternion.CreateFromYawPitchRoll(-_lagYaw, -_lagPitch, MathF.Sin(phase) * sway * 0.8f) * Rest.Turn);

        AxePose pose;
        var time = _time;
        if (time < 0f)
        {
            pose = rest;
        }
        else if (time < WindUp)
        {
            pose = AxePose.Lerp(_time <= delta ? _held : rest, Raised, Smooth(time / WindUp));
        }
        else if (!_landed || time < WindUp + Strike)
        {
            // It is not known yet where exactly it will hit; the last blow is a good guess, and in two frames of it nobody sees the difference.
            var t = Math.Clamp((time - WindUp) / Strike, 0f, 1f);
            pose = AxePose.Lerp(Raised, Guess(), t * t * 0.96f);
        }
        else
        {
            var after = time - WindUp - Strike - (_missed ? 0f : Stuck);
            if (after < 0f)
            {
                var ring = MathF.Exp((time - WindUp - Strike) * -28f) * MathF.Sin((time - WindUp - Strike) * 190f) * 0.018f;
                pose = _hit with { Turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, ring) * _hit.Turn };
            }
            else
            {
                // Out the way it went in, then home.
                var t = Smooth(after / Back);
                var pull = Vector3.Transform(Vector3.UnitZ, _hit.Turn) * MathF.Min(after / Back * 0.5f, 0.12f);
                var home = AxePose.Lerp(_hit with { Grip = _hit.Grip + pull }, rest, t);
                pose = home;
            }
        }

        _held = pose;
        ref var place = ref world.Get<LocalTransform>(_axe);
        (place.Translation, place.Rotation) = (pose.Grip, pose.Turn);

        static float Smooth(float t) => t * t * (3f - 2f * t);
    }

    private AxePose Guess() => _hit.Turn == default ? AxePose.WithEdgeAt(new Vector3(0f, -0.05f, -1.1f), new Vector3(-0.95f, 0.05f, -0.3f), new Vector3(0.28f, -0.3f, -0.9f)) : _hit;

    // A camera of the menu or of a scripted run may have the view: then nobody holds an axe into it.
    private static bool IsPlayersView(World world, Entity camera)
    {
        var mine = world.Read<CameraView>(camera).Priority;
        foreach (var chunk in world.Query<CameraView>())
            foreach (ref readonly var other in chunk.ReadColumn<CameraView>())
                if (other.Priority > mine)
                    return false;
        return true;
    }

    private void ShakeCamera(World world, Entity camera, float delta)
    {
        if (_shake <= 0f)
            return;
        _shakeTime += delta;
        _shake = _shake < 2e-4f ? 0f : _shake * MathF.Exp(-delta * 4.5f);
        world.Get<LocalTransform>(camera).Rotation = _shake == 0f
            ? Quaternion.Identity
            : Quaternion.CreateFromYawPitchRoll(MathF.Sin(_shakeTime * 47f) * _shake * 0.5f, MathF.Sin(_shakeTime * 61f + 1f) * _shake, MathF.Sin(_shakeTime * 39f + 2f) * _shake * 0.6f);
    }
}

/// <summary>Runs <see cref="Woodcutting"/>.</summary>
public static partial class WoodcuttingSystems
{
    [System]
    [After(typeof(FirstPersonControllerSystems), "Look")]
    private static void Chop(World world, EventReader<ContactBegan> contacts)
    {
        var woodcutting = world.Resource<Woodcutting>();
        foreach (ref readonly var contact in contacts)
            woodcutting.Hear(contact);
        woodcutting.Update(world, world.Resource<ScheduleTime>().Delta);
    }
}
