using System.Numerics;
using MainframeEngine;
using MainframeEngine.Ecs;

namespace Forest;

/// <summary>
/// <c>--fish [seconds]</c>: a scripted player on the jetty of the land casts, strikes, reels a fish in and holds it up, again and again. For films and for looking at
/// <see cref="Fishing"/> without hands; the seconds are how long the first bite takes at most.
/// </summary>
public sealed class FishDemo
{
    private const float DrawSeconds = 0.9f;

    private bool _started;
    private float _time;
    private FishingState _last;

    /// <summary>The run that the game's arguments ask for, or null.</summary>
    public static FishDemo? From(IReadOnlyList<string> args) => args.Contains("--fish") ? new FishDemo() : null;

    /// <summary>One frame.</summary>
    public void Update(World world, float delta)
    {
        Entity player = default;
        foreach (var chunk in world.Query<FirstPersonController, Walker>())
            player = chunk.Entities[0];
        if (player.IsNull)
            return;
        var input = world.Resource<InputState>();
        var fishing = world.Resource<Fishing>();
        ref var walker = ref world.Get<Walker>(player);
        if (!_started)
        {
            _started = true;
            var jetty = Array.Find(LandPlaces.All, static it => it.Kind == PlaceKind.Fishing)!;
            var at = jetty.ToWorld(new Vector2(0f, 9f));
            world.Get<LocalTransform>(player).Translation = new Vector3(at.X, jetty.Level + 1.4f, at.Y); // it drops onto the planks
            (walker.Yaw, walker.Pitch) = (MathF.Atan2(-jetty.Front.X, -jetty.Front.Y), -0.02f);
        }

        _time = fishing.State == _last ? _time + delta : 0f;
        _last = fishing.State;
        Press(input, "rod", fishing.State == FishingState.Away && _time > 1.2f);
        Press(input, "chop", fishing.State switch
        {
            FishingState.Ready => _time > 0.8f,
            FishingState.Drawn => _time < DrawSeconds,
            FishingState.Bite => _time > 0.35f,
            FishingState.Fighting => _time > 0.4f && !(fishing.Fight.IsRunning && fishing.Fight.Tension > 0.45f) && fishing.Fight.Tension < 0.85f,
            FishingState.Caught => _time > 5f,
            _ => false,
        });
        if (fishing.State == FishingState.Fighting)
        {
            // The eyes stay on the fish.
            var from = world.Read<LocalTransform>(player).Translation;
            var way = fishing.Float - from;
            var turn = MathF.IEEERemainder(MathF.Atan2(-way.X, -way.Z) - walker.Yaw, MathF.Tau);
            walker.AddLook(float.RadiansToDegrees(turn) * (1f - MathF.Exp(-1.5f * delta)), 0f);
        }
    }

    private static void Press(InputState input, string action, bool down)
    {
        if (down)
            input.ActionPress(action, 1f);
        else if (input.IsActionPressed(action))
            input.ActionRelease(action);
    }
}
