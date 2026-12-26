using System.Numerics;
using MainframeEngine;
using MainframeEngine.Ecs;
using MainframeEngine.Trees;

namespace Forest;

/// <summary>
/// <c>--chop x,z[,degrees]</c>: a scripted player walks up to the tree nearest to that place, from the side that <c>degrees</c> names, cuts a notch, goes round it for the rest,
/// steps away and watches it fall. For films and for looking at woodcutting without hands.
/// </summary>
public sealed class ChopDemo
{
    private enum Step
    {
        Start,
        Approach,
        Notch,
        Round,
        BackCut,
        Watch,
    }

    private readonly Vector2 _near;
    private readonly float _side;
    private Step _step;
    private Vector3 _tree;
    private float _radius, _time, _angle;
    private int _swings;

    private ChopDemo(Vector2 near, float side) => (_near, _side) = (near, side);

    /// <summary>Seconds that the camera has watched the tree fall.</summary>
    public float Watched => _step == Step.Watch ? _time : 0f;

    /// <summary>The run that the game's arguments ask for, or null.</summary>
    public static ChopDemo? From(IReadOnlyList<string> args)
    {
        if (ForestDev.Argument(args, "--chop") is not { } text)
            return null;
        var v = Array.ConvertAll(text.Split(','), static s => float.Parse(s, System.Globalization.CultureInfo.InvariantCulture));
        return new ChopDemo(new Vector2(v[0], v[1]), v.Length > 2 ? float.DegreesToRadians(v[2]) : 0f);
    }

    /// <summary>One frame.</summary>
    public void Update(World world, ForestGround ground, float delta)
    {
        Entity player = default;
        foreach (var chunk in world.Query<FirstPersonController, Walker>())
            player = chunk.Entities[0];
        if (player.IsNull)
            return;
        var input = world.Resource<InputState>();
        var cutting = world.Resource<Woodcutting>();
        ref var walker = ref world.Get<Walker>(player);
        ref var place = ref world.Get<LocalTransform>(player);
        _time += delta;
        var tree = cutting.Trees.Count > 0 ? cutting.Trees[^1] : null;
        var distance = _radius + 1.1f;
        switch (_step)
        {
            case Step.Start:
                if (!Find(world))
                    break; // the tile is not there yet
                _angle = _side;
                place.Translation = Beside(_angle, distance + 3.2f, ground);
                walker.Yaw = YawTo(place.Translation, _tree);
                Go(Step.Approach);
                break;
            case Step.Approach:
                Look(ref walker, place.Translation, _tree + new Vector3(0f, 1.0f, 0f), delta, 3f);
                if (Flat(place.Translation, _tree) > distance)
                {
                    input.ActionPress("move_forward", 0.75f);
                    break;
                }

                input.ActionRelease("move_forward");
                Go(Step.Notch);
                break;
            case Step.Notch or Step.BackCut:
                // It works its way from one side of the cut to the other and back.
                if (cutting.Swings != _swings)
                    _swings = cutting.Swings;
                var across = (_swings % 6) switch { 0 or 3 => 0f, 1 or 2 => 0.55f, _ => -0.55f } * _radius;
                var side = new Vector3(-MathF.Cos(_angle), 0f, MathF.Sin(_angle)) * across;
                Look(ref walker, place.Translation, _tree + side + new Vector3(0f, 1.35f, 0f), delta, 7f);
                if (_time > 0.35f)
                    input.ActionPress("chop", 1f);
                if (tree is { State: not CutTreeState.Standing })
                {
                    input.ActionRelease("chop");
                    Go(Step.Watch);
                }
                else if (_step == Step.Notch && tree is not null && Left(tree) < 0.44f)
                {
                    input.ActionRelease("chop");
                    Go(Step.Round);
                }

                break;
            case Step.Round:
                // Round the tree sideways, the eyes on the cut.
                var turned = MathF.IEEERemainder(MathF.Atan2(place.Translation.X - _tree.X, place.Translation.Z - _tree.Z) - _side, MathF.Tau);
                Look(ref walker, place.Translation, _tree + new Vector3(0f, 1.35f, 0f), delta, 8f);
                input.ActionPress("move_right", 0.9f);
                var off = Flat(place.Translation, _tree) - distance;
                Lean(input, off);
                if (MathF.Abs(turned) < 2.75f)
                    break;
                input.ActionRelease("move_right");
                Lean(input, 0f);
                _angle = _side + turned;
                Go(Step.BackCut);
                break;
            default:
                // Out of its way, back and to the side, the eyes on the crown; then to the stump.
                if (tree is null)
                    break;
                var retreating = _time is > 0.4f and < 3.4f;
                input.ActionPress("move_back", retreating ? 0.7f : 0f);
                input.ActionPress("move_right", retreating ? 1f : 0f);
                if (_time < 7.5f)
                {
                    var height = MathF.Min(1f + _time * 2.6f, 5f);
                    Look(ref walker, place.Translation, tree.OnLog(world, new Vector3(0f, height, 0f)), delta, 2.6f);
                    break;
                }

                Look(ref walker, place.Translation, _tree + new Vector3(0f, 0.8f, 0f), delta, 2.6f);
                input.ActionPress("move_forward", Math.Clamp(Flat(place.Translation, _tree) - distance - 0.3f, 0f, 1f));
                break;
        }
    }

    private void Go(Step step) => (_step, _time) = (step, 0f);

    // In the large land each tile has its own trees.
    private bool Find(World world)
    {
        var best = float.MaxValue;
        foreach (var chunk in world.Query<MainframeEngine.Ecs.Forest, GlobalTransform>())
        {
            var forests = chunk.ReadColumn<MainframeEngine.Ecs.Forest>();
            var places = chunk.ReadColumn<GlobalTransform>();
            for (var n = 0; n < chunk.Count; n++)
                if (forests[n].Collision && forests[n].Trees.Value is { } trees)
                    Nearest(trees, places[n].ToTransform3D().Origin, ref best);
        }

        if (best > 30f)
            return false;
        Log.Info($"[Forest] --chop: trunk {_radius:0.00} m at {_tree}.");
        return true;
    }

    private void Nearest(TreePlacements trees, Vector3 origin, ref float best)
    {
        for (var i = 0; i < trees.Count; i++)
        {
            var tree = trees[i];
            var at = origin + tree.Position;
            var away = Vector2.Distance(_near, new Vector2(at.X, at.Z));
            if (tree.Species < 0 || tree.Scale < 0.45f || away >= best)
                continue;
            (best, _tree) = (away, at);
            var mesh = trees.Species[tree.Species].GetVariant(TreePlacements.VariantOf(tree.Position, trees.Species[tree.Species].VariantCount))!;
            _radius = mesh.TrunkRadius * tree.Scale;
        }
    }

    private static float Left(CutTree tree)
    {
        var least = 1f;
        for (var layer = 0; layer < tree.Wood.Height; layer++)
            least = MathF.Min(least, tree.Wood.Sections[layer].Area / tree.Wood.WholeAreaOf(layer));
        return least;
    }

    private static void Lean(InputState input, float off)
    {
        input.ActionPress("move_forward", Math.Clamp(off * 2f, 0f, 1f));
        input.ActionPress("move_back", Math.Clamp(-off * 2f, 0f, 1f));
    }

    private Vector3 Beside(float angle, float distance, ForestGround ground)
    {
        var at = _tree + new Vector3(MathF.Sin(angle), 0f, MathF.Cos(angle)) * distance;
        return at with { Y = ground.HeightAt(at.X, at.Z) + 0.05f };
    }

    private static float Flat(Vector3 a, Vector3 b) => new Vector2(a.X - b.X, a.Z - b.Z).Length();

    private static float YawTo(Vector3 from, Vector3 to) => MathF.Atan2(from.X - to.X, from.Z - to.Z);

    private static void Look(ref Walker walker, Vector3 feet, Vector3 at, float delta, float speed)
    {
        var eyes = feet + new Vector3(0f, walker.HeadHeight, 0f);
        var pitch = MathF.Atan2(at.Y - eyes.Y, MathF.Max(Flat(at, eyes), 0.2f));
        var ease = 1f - MathF.Exp(-speed * delta);
        walker.AddLook(float.RadiansToDegrees(MathF.IEEERemainder(YawTo(eyes, at) - walker.Yaw, MathF.Tau)) * ease, float.RadiansToDegrees(pitch - walker.Pitch) * ease);
    }
}
