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

    // No blow lands higher than this, metres from the eye: who looks straight ahead chops at the chest, and need not look down for it.
    private const float Highest = -0.5f;

    private const float Contact = AxeSwing.Raise + AxeSwing.Strike; // the blade meets the wood

    private const uint AxeSees = CollisionLayers.Default;

    private readonly List<CutTree> _trees = [];
    private readonly Woodchips _chips = new();
    private readonly WoodcuttingEffects _effects = new();
    private readonly Dictionary<(Entity Forest, int Index), Task<(TreeCutaway Tree, ArrayMesh?[] Slabs)>> _ready = [];
    private readonly List<(CutTree Tree, Vector3 At, float Speed)> _crashes = [];
    private ForestRandom _random = new(0xF311UL);
    private Material? _wood;
    private Entity _axe;
    private readonly Entity[] _arms = new Entity[6]; // glove, forearm, upper arm; right, then left
    private readonly Vector3[] _rolls = new Vector3[2];
    private Grasp _hit, _held, _from;
    private bool _down;
    private Task<BlowResult>? _work;
    private CutTree? _worked;
    private Vector3 _workedAt, _workedBack;
    private float _time = -1f, _shake, _shakeTime, _lagYaw, _lagPitch, _lastYaw, _lastPitch;
    private bool _landed, _missed;

    /// <summary>Other splinters and other chances for the blows to come.</summary>
    internal void Seed(ulong seed) => _random = new ForestRandom(seed);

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

    /// <summary>What the arms hold instead of the axe, as they would without a step or a turn; null: the axe.</summary>
    internal Grasp? Other { get; set; }

    /// <summary>How the arms hold it in this frame, in the space of the upright body.</summary>
    internal Grasp Held => _held;

    /// <summary>Whether the arms are seen: the player has the view.</summary>
    internal bool IsShown { get; private set; }

    /// <summary>Waits until the worker is done, for tests: they count frames, and a busy machine may run hundreds of them before the worker gets a turn.</summary>
    internal void WaitForWorker()
    {
        _work?.Wait();
        foreach (var tree in _ready.Values)
            tree.Wait();
    }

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
            Spawn(world, player, walker.Head);

        Finish(world);
        foreach (var tree in _trees)
            tree.Update(world, delta);
        Crash(world, walker.Camera);
        Splash(world);

        var view = world.Read<GlobalTransform>(walker.Head).ToTransform3D();
        var may = world.Resource<PlayerControl>() is { Enabled: true } control && (!control.MayCapture || !world.Read<FirstPersonController>(player).CaptureMouse || world.Resource<MouseLook>().Captured);
        if ((_time < 0f || _time >= Contact + After) && may && Other is null && world.Resource<InputState>().IsActionPressed("chop"))
        {
            _time = 0f;
            (_landed, _missed) = (false, false);
            _from = _held;
            _down = Blows % 2 == 0;
            Swings++;
            Aim(world, player, view, prepare: true); // the tree is made ready while the axe goes up
        }

        if (_time >= 0f)
            Swing(world, player, view, delta);
        Hold(world, player, walker, view, delta);
        ShakeCamera(world, walker.Camera, delta);
    }

    /// <summary>The player has a layer of its own, so what falls or flies does not push it.</summary>
    private void Spawn(World world, Entity player, Entity head)
    {
        _wood ??= new ShaderMaterial { ResourceName = "Cut wood", Shader = ResourceLoader.Load<Shader>("Assets/Shaders/cut_wood.slang") };
        var skin = new ShaderMaterial { ResourceName = "Axe", Shader = ResourceLoader.Load<Shader>("Assets/Shaders/axe.slang") };
        var axe = AxeModel.Create(skin);
        _axe = Show(axe);
        var (fore, upper) = (ArmModel.Sleeve(upper: false, skin), ArmModel.Sleeve(upper: true, skin));
        for (var arm = 0; arm < 2; arm++)
            (_arms[arm * 3], _arms[arm * 3 + 1], _arms[arm * 3 + 2]) = (Show(ArmModel.Glove(arm == 1, skin)), Show(fore), Show(upper));
        _effects.Spawn(world);
        world.Get<Body3D>(player).Layer = 1 << 6;

        Entity Show(ArrayMesh mesh) =>
            world.Spawn(new LocalTransform(), default(GlobalTransform), new Parent(head), new MeshInstance(ResourceHandle.Of<Mesh>(mesh)) { CastsShadows = false, GIMode = GIMode.Dynamic });
    }

    // What the axe would hit: what the player looks at, or the same trunk farther down.
    private (CutTree? Tree, (Entity Forest, int Index) InForest, Vector3 At, bool Solid) Aim(World world, Entity player, in Transform3D view, bool prepare, float lift = 0f)
    {
        var eye = view.Origin + Vector3.UnitY * lift;
        var seen = AimAlong(world, player, eye, -Vector3.Normalize(view.Basis.Z), Reach, prepare);
        var above = seen.At.Y - (eye.Y + Highest);
        if (!seen.Solid || above <= 0f)
            return seen;
        var lower = seen.At - Vector3.UnitY * above - eye;
        var chosen = AimAlong(world, player, eye, Vector3.Normalize(lower), lower.Length() + 0.6f, prepare);
        var isTree = chosen.Tree is not null || !chosen.InForest.Forest.IsNull; // and not the slope before it
        return isTree ? chosen : seen;
    }

    private (CutTree? Tree, (Entity Forest, int Index) InForest, Vector3 At, bool Solid) AimAlong(World world, Entity player, Vector3 from, Vector3 forward, float reach, bool prepare)
    {
        foreach (var tree in _trees)
        {
            if (tree.State != CutTreeState.Standing || Vector2.Distance(new Vector2(from.X, from.Z), new Vector2(tree.Place.X, tree.Place.Z)) > Reach + 1.5f)
                continue;
            if (_worked != tree && FindWood(tree, from, forward, reach, out var hit))
                return (tree, default, tree.ToWorld(hit), true);
        }

        if (!world.Resource<PhysicsDirectSpaceState3D>().RayCast(from, from + forward * reach, out var solid, AxeSees, player))
            return default;
        if (!world.TryGet<Parent>(solid.Entity, out var parent) || !world.TryGet<MainframeEngine.Ecs.Forest>(parent.Value, out var look) || look.Trees.Value is not { } trees)
            return (null, default, solid.Position, true);
        var origin = PlaceOf(world, parent.Value);
        var foot = solid.Position - origin;
        var (best, nearest) = (-1, 4f);
        for (var i = 0; i < trees.Count; i++)
        {
            var tree = trees[i];
            var away = Vector2.DistanceSquared(new Vector2(tree.Position.X, tree.Position.Z), new Vector2(foot.X, foot.Z));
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
                var tree = TreeCutaway.Of(species, place, look.ValueJitter, look.HueJitter, origin);
                return (tree, CutTree.MeshAll(tree.Wood, tree.Bark, wood));
            }));
        }

        return (null, (parent.Value, best), solid.Position, true);
    }

    /// <summary>Where a forest is in the world: a tile of the large land is in a cell of its own, and its transform counts from there.</summary>
    internal static Vector3 PlaceOf(World world, Entity forest)
    {
        var place = world.TryGet<GlobalTransform>(forest, out var global) ? global.Translation : Vector3.Zero;
        return world.TryGet<WorldCell>(forest, out var cell) ? place + cell.RelativeTo(default) : place;
    }

    // Where the axe meets a cut tree. Where the cut already goes through, the axe goes for the wood beside it: that is what anybody would aim at.
    private static bool FindWood(CutTree tree, Vector3 from, Vector3 forward, float reach, out Vector3 hit)
    {
        var (eye, way) = (tree.ToTree(from), tree.ToTree(tree.Place + forward));
        if (tree.Wood.RayCast(eye, way, reach, out hit))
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
            if (!tree.Wood.RayCast(start, way, reach, out var other) || Vector3.Distance(start, other) >= nearest)
                continue;
            (nearest, hit) = (Vector3.Distance(start, other), other); // what is left in front goes first
        }

        return nearest < float.MaxValue;
    }

    private void Swing(World world, Entity player, in Transform3D view, float delta)
    {
        var next = _time + delta;
        if (!_landed && next >= Contact)
        {
            // At the bottom of the swing: it waits here for a tree that is not ready, or for the blow before.
            _time = Contact;
            if (_work is not null)
                return;
            var down = _down;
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

        if (_time < AxeSwing.Raise + 0.06f && next >= AxeSwing.Raise + 0.06f)
            _effects.Play(world, WoodSound.Swish, view.Origin - view.Basis.Z);
        _time = next;
        if (_time >= Contact + After + AxeSwing.Return)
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
        var forward = -view.Basis.Z;
        if (!solid)
        {
            _missed = true;
            return;
        }

        // The edge comes from the right, downwards and level in turn, so that the cut opens. The wedge goes in straight ahead all the same: a slanted notch would send the tree to the side.
        var flat = Vector3.Normalize(new Vector3(forward.X, 0f, forward.Z));
        var side = Vector3.Cross(flat, Vector3.UnitY);
        var pitch = (down ? -0.62f : 0.07f) + MathF.Asin(Math.Clamp(forward.Y, -1f, 1f)) * 0.45f;
        var direction = flat * MathF.Cos(pitch) + Vector3.UnitY * MathF.Sin(pitch);
        var haft = Vector3.Normalize(side + Vector3.UnitY * _random.Range(-0.09f, 0.05f));
        haft = Vector3.Normalize(haft - direction * Vector3.Dot(haft, direction));
        _hit = AxeSwing.Hit(ToBody(at - view.Origin, view), down);
        var blade = Vector3.Transform(-Vector3.UnitZ, _hit.Turn);
        _hit = _hit with { Hand = _hit.Hand + blade * (tree is null ? 0.004f : 0.045f) };

        var local = tree?.ToTree(at) ?? default;
        if (tree is null || local.Y < 0.12f || local.Y > TrunkVoxels.Top - 0.4f)
        {
            _effects.Play(world, WoodSound.Thud, at);
            return;
        }

        Blows++;
        _effects.Play(world, WoodSound.Chop, at);
        var back = Vector3.Normalize(-flat + Vector3.UnitY * 0.35f);
        _effects.Splinter(world, at - flat * 0.02f, back);
        var wobble = Vector3.Cross(direction, haft) * _random.Range(-0.008f, 0.008f);
        var cut = new AxeCut(local, tree.ToTree(tree.Place + direction), tree.ToTree(tree.Place + haft), _random.Range(0.08f, 0.105f), 0.23f, 0.066f, Blows)
        {
            Point = tree.ToTree(at + wobble),
        };
        var (cutaway, footing, wood) = (tree.Tree, tree.Footing, _wood!);
        (_worked, _workedAt, _workedBack) = (tree, at, back);
        _work = Task.Run(() => CutTree.Work(cutaway, cut, footing, wood));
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

    // Where a falling trunk goes under water: spray, rings and noise, one place of it after the other.
    private void Splash(World world)
    {
        foreach (var tree in _trees)
        {
            if (tree.State != CutTreeState.Falling)
                continue;
            for (var place = 0; place < CutTree.SplashPlaces; place++)
            {
                if (!tree.Dips(world, place, out var at, out var speed) || speed < 0.8f)
                    continue;
                var size = Math.Clamp(speed / 9f, 0.12f, 1f) * Math.Clamp(tree.Mass / 1500f, 0.4f, 1f);
                _effects.Splash(world, at, tree.LiesAlong(world), size);
                if (tree.Splashes++ < 3)
                    _effects.Play(world, WoodSound.Splash, at, float.Lerp(-12f, 4f, size));
            }
        }
    }

    // Seconds from the contact until the next blow can start.
    private float After => _missed ? AxeSwing.Through : AxeSwing.Stuck + AxeSwing.Free;

    // Where the hands hold the axe in this moment, and how the arms go with it. The view stays where the player looks.
    private void Hold(World world, Entity player, in Walker walker, in Transform3D view, float delta)
    {
        var shown = IsShown = IsPlayersView(world, walker.Camera);
        var carry = Other ?? AxeSwing.Carry;

        // It follows the view a little late, and sways with the steps.
        var ease = 1f - MathF.Exp(-delta * 14f);
        _lagYaw += (Math.Clamp(MathF.IEEERemainder(walker.Yaw - _lastYaw, MathF.Tau) / MathF.Max(delta, 1e-3f) * 0.012f, -0.06f, 0.06f) - _lagYaw) * ease;
        _lagPitch += (Math.Clamp((walker.Pitch - _lastPitch) / MathF.Max(delta, 1e-3f) * 0.012f, -0.06f, 0.06f) - _lagPitch) * ease;
        (_lastYaw, _lastPitch) = (walker.Yaw, walker.Pitch);
        var phase = walker.Distance / 0.75f * MathF.PI;
        var sway = walker.BobAmplitude * 0.45f;
        var pitch = Quaternion.CreateFromAxisAngle(Vector3.UnitX, walker.Pitch);
        var bob = world.Read<LocalTransform>(walker.Camera).Translation; // set anew every frame, before this
        var rest = carry with
        {
            Hand = Vector3.Transform(carry.Hand + bob * 0.7f + new Vector3(MathF.Sin(phase) * sway + _lagYaw * 0.7f, MathF.Cos(phase * 2f) * sway * 0.6f - _lagPitch * 0.7f, 0f), pitch),
            Turn = pitch * Quaternion.CreateFromYawPitchRoll(-_lagYaw, -_lagPitch, MathF.Sin(phase) * sway * 0.8f) * carry.Turn,
        };

        var time = _time;
        Grasp grasp;
        if (time < 0f)
        {
            grasp = rest;
        }
        else if (time < Contact || !_landed)
        {
            // Where it will hit is not known before it does, but well enough to swing there.
            var aim = Aim(world, player, view, prepare: false, lift: _down ? 0.03f : -0.01f);
            _hit = AxeSwing.Hit(aim.Solid ? ToBody(aim.At - view.Origin, view) : new Vector3(0f, Math.Clamp(1.2f * MathF.Sin(walker.Pitch), -0.55f, Highest), -1.2f), _down);
            var t = Math.Clamp((time - AxeSwing.Raise) / AxeSwing.Strike, 0f, 1f);
            grasp = time < AxeSwing.Raise ? AxeSwing.Raising(_from, AxeSwing.Top(_hit), time / AxeSwing.Raise) : AxeSwing.Striking(_hit, t * 0.985f);
        }
        else
        {
            time -= Contact;
            var home = Math.Clamp((time - After) / AxeSwing.Return, 0f, 1f);
            if (_missed)
            {
                grasp = AxeSwing.Striking(_hit, 1f + Math.Min(time, After) / AxeSwing.Strike);
            }
            else
            {
                // The haft rings, then it is levered.
                var ring = MathF.Exp(time * -26f) * MathF.Sin(time * 170f) * 0.022f;
                grasp = AxeSwing.Freeing(_hit, Math.Clamp((time - AxeSwing.Stuck) / AxeSwing.Free, 0f, 1f));
                grasp = grasp with { Turn = Quaternion.CreateFromAxisAngle(Vector3.UnitX, ring) * grasp.Turn };
            }

            grasp = Grasp.Lerp(grasp, rest, AxeSwing.Smooth(home));
        }

        _held = grasp;
        var toHead = Quaternion.Conjugate(pitch);
        Place(world, _axe, new LocalTransform(grasp.Axe, grasp.Turn), shown && Other is null);
        for (var arm = 0; arm < 2; arm++)
        {
            var bent = Arms.Reach(grasp, arm == 1, ref _rolls[arm], 1f - MathF.Exp(-delta * 30f));
            Place(world, _arms[arm * 3], bent.Glove, shown);
            Place(world, _arms[arm * 3 + 1], bent.Forearm, shown);
            Place(world, _arms[arm * 3 + 2], bent.UpperArm, shown);
        }

        void Place(World world, Entity part, in LocalTransform place, bool shown)
        {
            ref var look = ref world.Get<MeshInstance>(part);
            if (look.Visible != shown)
                look.Visible = shown;
            ref var transform = ref world.Get<LocalTransform>(part);
            (transform.Translation, transform.Rotation, transform.Scale) = (Vector3.Transform(place.Translation, toHead), toHead * place.Rotation, place.Scale);
        }
    }

    // A way in the world as the upright body sees it.
    private static Vector3 ToBody(Vector3 way, in Transform3D view)
    {
        var right = Vector3.Normalize(new Vector3(view.Basis.X.X, 0f, view.Basis.X.Z));
        var back = Vector3.Cross(right, Vector3.UnitY);
        return new Vector3(Vector3.Dot(way, right), way.Y, Vector3.Dot(way, back));
    }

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
