using System.Numerics;
using MainframeEngine;
using MainframeEngine.Ecs;
using MainframeEngine.Trees;

namespace Forest.Tests;

/// <summary>The axe in the player's hands and a tree that is chopped down with it, on the real physics (docs/design/forest.md#woodcutting).</summary>
public sealed class WoodcuttingWorldTests
{
    [Fact]
    public void HoldingChopFellsTheTreeInFrontOfThePlayer()
    {
        using var harness = new ControllerHarness();
        var trees = Plant(harness, new TreePlacement(new Vector3(0f, -0.15f, -2f), 0.7f, 0.5f, 0), new TreePlacement(new Vector3(9f, -0.15f, 9f), 0f, 0.5f, 0));
        harness.AddPlayer(new Vector3(0f, 0f, -0.6f)).Walker.AddLook(0f, -18f);
        harness.Run(5);
        var cutting = harness.World.Resource<Woodcutting>();

        harness.Hold("chop");
        RunUntil(harness, () => cutting.Blows > 0);
        var tree = Assert.Single(cutting.Trees);
        Assert.True(trees.IsTaken(0));
        Assert.False(trees.IsTaken(1));
        Assert.Equal(CutTreeState.Standing, tree.State);
        RunUntil(harness, () => cutting.Chips > 0);

        RunUntil(harness, () => tree.State == CutTreeState.Falling, 120);
        harness.Release("chop");
        Assert.InRange(cutting.Blows, 4, 60);
        Assert.True(tree.Falls.Z > 0.6f, $"cut from +Z, so it falls there: {tree.Falls} {Tell(harness)}"); // the notch faces the player
        var top = tree.Crown.Max.Y;
        RunUntil(harness, () => tree.State == CutTreeState.Down, 40);
        var log = harness.World.Read<LocalTransform>(tree.Root);
        Assert.InRange(CutTree.Lean(log), 1.2f, 1.9f); // it lies
        var tip = tree.OnLog(harness.World, new Vector3(0f, top, 0f));
        Assert.True(tip.Z - tree.Place.Z > top * 0.6f, $"tip {tip}");
        Assert.True(tree.Crashes > 0);
        Assert.True(harness.World.IsAlive(tree.Stump));
    }

    [Fact]
    public void ATreeOfATileFallsToo()
    {
        using var harness = new ControllerHarness();
        var tile = new Vector3(-250f, 0f, 520f); // the cell of the tile and its place in it, as in the large land
        Plant(harness, tile, new TreePlacement(new Vector3(0f, -0.15f, -2f) - tile, 0.7f, 0.5f, 0));
        harness.AddPlayer(new Vector3(0f, 0f, -0.6f)).Walker.AddLook(0f, -18f);
        harness.Run(5);
        var cutting = harness.World.Resource<Woodcutting>();

        harness.Hold("chop");
        RunUntil(harness, () => cutting.Trees is [{ State: not CutTreeState.Standing }], 120);

        Assert.Equal(new Vector3(0f, -0.15f, -2f), cutting.Trees[0].Place);
    }

    [Fact]
    public void WhateverTheSplintersTheTreeFallsTowardsTheNotch()
    {
        for (var seed = 1UL; seed <= 6UL; seed++)
        {
            using var harness = new ControllerHarness();
            Plant(harness, new TreePlacement(new Vector3(0f, -0.15f, -2f), 0.7f, 0.5f, 0));
            harness.AddPlayer(new Vector3(0f, 0f, -0.6f)).Walker.AddLook(0f, -18f);
            harness.Run(5);
            var cutting = harness.World.Resource<Woodcutting>();
            cutting.Seed(seed * 7919UL);
            harness.Hold("chop");
            RunUntil(harness, () => cutting.Trees is [{ State: not CutTreeState.Standing }], 120);
            Assert.True(cutting.Trees[0].Falls.Z > 0.85f, $"seed {seed}: {cutting.Trees[0].Falls} {Tell(harness)}");
        }
    }

    [Fact]
    public void TheViewStaysWhereThePlayerLooksWhileTheAxeSwings()
    {
        using var harness = new ControllerHarness();
        Plant(harness, new TreePlacement(new Vector3(0f, -0.15f, -2f), 0.7f, 0.5f, 0));
        var player = harness.AddPlayer(new Vector3(0f, 0f, -0.6f));
        player.Walker.AddLook(0f, -5f);
        harness.Run(5);
        var cutting = harness.World.Resource<Woodcutting>();
        var before = harness.World.Read<LocalTransform>(player.Walker.Camera);
        var axe = harness.World.Read<LocalTransform>(cutting.Axe).Translation;
        var moved = 0f;

        harness.Hold("chop");
        RunUntil(harness, () =>
        {
            var camera = harness.World.Read<LocalTransform>(player.Walker.Camera);
            Assert.Equal((before.Translation, before.Rotation), (camera.Translation, camera.Rotation));
            moved = MathF.Max(moved, Vector3.Distance(axe, harness.World.Read<LocalTransform>(cutting.Axe).Translation));
            return cutting.Blows >= 2;
        });
        Assert.Equal(-5f, player.Walker.PitchDegrees, 3);
        Assert.True(moved > 0.2f, $"the arms swing: {moved} m");
    }

    [Fact]
    public void LookingStraightAheadChopsAtTheChest()
    {
        using var harness = new ControllerHarness();
        Plant(harness, new TreePlacement(new Vector3(0f, -0.15f, -2f), 0.7f, 0.5f, 0));
        harness.AddPlayer(new Vector3(0f, 0f, -0.6f));
        harness.Run(5);
        var cutting = harness.World.Resource<Woodcutting>();
        harness.Hold("chop");
        RunUntil(harness, () => cutting.Blows >= 4, 20);
        var wood = Assert.Single(cutting.Trees).Wood;
        var (least, at) = (1f, 0);
        for (var layer = 0; layer < wood.Height; layer++)
            if (wood.Sections[layer].Area / wood.WholeAreaOf(layer) is var left && left < least)
                (least, at) = (left, layer);
        Assert.True(least < 0.95f);
        Assert.InRange(at, wood.Shape.LayerAt(0.9f), wood.Shape.LayerAt(1.5f));
    }

    [Fact]
    public void ATreeThatFallsIntoWaterSplashesAndFloats()
    {
        using var harness = new ControllerHarness(floor: false);
        harness.AddBox(new Vector3(0f, -2f, -9.2f), new Vector3(40f, 4f, 20f)); // the bank ends at z = 0.8
        harness.AddBox(new Vector3(0f, -4.5f, 0f), new Vector3(80f, 1f, 80f));
        harness.AddRiver(drop: 0.05f, length: 80f, top: -0.3f, depth: 3.5f);
        Plant(harness, new TreePlacement(new Vector3(0f, -0.15f, -2f), 0.7f, 0.5f, 0));
        harness.AddPlayer(new Vector3(0f, 0f, -0.6f));
        harness.Run(5);
        var cutting = harness.World.Resource<Woodcutting>();
        harness.Hold("chop");
        RunUntil(harness, () => cutting.Trees is [{ State: not CutTreeState.Standing }], 120);
        harness.Release("chop");
        var tree = cutting.Trees[0];
        var heard = false;
        RunUntil(harness, () => (heard |= cutting.Effects.LastSound == WoodSound.Splash) && tree.Splashes >= 2, 20);
        RunUntil(harness, () => tree.State == CutTreeState.Down, 30);
        Assert.True(tree.IsAfloat(harness.World), Tell(harness));

        // Its branches hold on to the bank here. Farther out nothing but the water carries it.
        harness.World.Get<LocalTransform>(tree.Root).Translation = new Vector3(0f, 1f, 14f);
        harness.RunSeconds(8f);
        Assert.InRange(harness.World.Read<LocalTransform>(tree.Root).Translation.Y, -1.2f, 0.8f); // the water is at −0.3, its bed at −4
        Assert.InRange(harness.World.Read<Floating3D>(tree.Root).Submerged, 0.4f, 0.95f);
    }

    [Fact]
    public void ASwingAtNothingCutsNothing()
    {
        using var harness = new ControllerHarness();
        harness.AddPlayer();
        harness.Run(3);
        harness.Tap("chop");
        harness.RunSeconds(1.5f);
        var cutting = harness.World.Resource<Woodcutting>();
        Assert.Equal((1, 0), (cutting.Swings, cutting.Blows));
        Assert.False(cutting.IsSwinging);
    }

    [Fact]
    public void AWallIsNotCut()
    {
        using var harness = new ControllerHarness();
        harness.AddBox(new Vector3(0f, 1.5f, -1.5f), new Vector3(3f, 3f, 0.4f));
        harness.AddPlayer();
        harness.Run(3);
        harness.Tap("chop");
        harness.RunSeconds(1.5f);
        var cutting = harness.World.Resource<Woodcutting>();
        Assert.Equal(0, cutting.Blows);
        Assert.Equal(WoodSound.Thud, cutting.Effects.LastSound);
    }

    [Fact]
    public void HoldingTheAxeAllocatesNothing()
    {
        using var harness = new ControllerHarness();
        Plant(harness, new TreePlacement(new Vector3(0f, -0.15f, -2f), 0f, 0.5f, 0));
        harness.AddPlayer(new Vector3(0f, 0f, -0.6f));
        harness.Hold("move_right", 0.3f);
        harness.Run(240);
        Assert.Equal(0, Allocations.SmallestWindow(() => harness.Run(120)));
    }

    private static TreePlacements Plant(ControllerHarness harness, params TreePlacement[] trees) => Plant(harness, Vector3.Zero, trees);

    private static TreePlacements Plant(ControllerHarness harness, Vector3 origin, params TreePlacement[] trees)
    {
        var placements = new TreePlacements(ForestVegetation.CreateTreeSpecies(clusters: true), trees);
        var place = new WorldPosition(default, origin).Normalized();
        harness.World.Spawn(new LocalTransform(place.Offset), default(GlobalTransform), place.Cell, new MainframeEngine.Ecs.Forest(ResourceHandle.Of(placements)));
        return placements;
    }

    // The trees are cut on a worker. Every frame waits for it, so the seconds are the game's and not the machine's.
    private static void RunUntil(ControllerHarness harness, Func<bool> done, float seconds = 10f)
    {
        for (var frame = 0; !done(); frame++)
        {
            Assert.True(frame < seconds * 60f, $"It did not happen. {Tell(harness)}");
            harness.Run(1);
            harness.World.Resource<Woodcutting>().WaitForWorker();
        }
    }

    private static string Tell(ControllerHarness harness)
    {
        var cutting = harness.World.Resource<Woodcutting>();
        return $"{cutting.Swings} swings, {cutting.Blows} blows, {cutting.Effects.LastSound}, {string.Join("; ", cutting.Trees.Select(tree => $"{tree.State} at {tree.Place} {tree.Footing}, {tree.Falling:0.0} s, {harness.World.Read<LocalTransform>(tree.Root).Rotation}"))}";
    }
}
