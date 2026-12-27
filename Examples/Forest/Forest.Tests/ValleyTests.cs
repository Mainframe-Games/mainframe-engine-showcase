using System.Numerics;
using MainframeEngine;
using MainframeEngine.Ecs;
using MainframeEngine.Trees;

namespace Forest.Tests;

/// <summary>The generated valley: determinism, the layout's rules (one bridge crossing, clear paths) and a headless build.</summary>
public sealed class ValleyTests
{
    private static readonly Lazy<ValleyGenerator> Shared = new(() => ValleyGenerator.Generate());

    private static ValleyGenerator Valley => Shared.Value;

    [Fact]
    public void TheSameSeedGeneratesTheSameValley()
    {
        var other = ValleyGenerator.Generate();
        Assert.Equal(Hash(Valley.Heights), Hash(other.Heights));
        Assert.Equal(Valley.BridgeCentre, other.BridgeCentre);

        var data = Valley.CreateTerrainData();
        var again = other.CreateTerrainData();
        Valley.PaintWeights(data);
        other.PaintWeights(again);
        Assert.Equal(Hash(data.BedHeights), Hash(again.BedHeights));
        Assert.Equal(TreesHash(Valley, data), TreesHash(other, again));
    }

    [Fact]
    public void AnotherSeedGeneratesAnotherValley() =>
        Assert.NotEqual(Hash(Valley.Heights), Hash(ValleyGenerator.Generate(2).Heights));

    [Fact]
    public void TheValleyFallsFromTheOutcropToThePond()
    {
        var head = Valley.StreamCurve.GetPointPosition(0);
        Assert.InRange(head.Y, 14f, 20f);
        Assert.True(Valley.SurfaceAtZ(40f) - Valley.SurfaceAtZ(45f) > 2.5f, "the fall drops several metres");
        Assert.InRange(Valley.SurfaceAtZ(ValleyLayout.PondCentre.Y - ValleyLayout.PondRadii.Y - 2f), ValleyLayout.PondLevel - 0.05f, ValleyLayout.PondLevel + 0.5f);
        // The ridges stand well above the floor: east higher than west.
        var floor = Valley.GroundHeight(Valley.StreamXAtZ(128f), 128f);
        Assert.True(Valley.GroundHeight(250f, 128f) - floor > 35f);
        Assert.True(Valley.GroundHeight(4f, 128f) - floor > 12f);
    }

    [Fact]
    public void ThePathCrossesTheStreamOnceAtTheBridge()
    {
        Assert.Equal(1, Valley.PathStreamCrossings());
        Assert.True(Valley.StreamField.Distance(Valley.BridgeCentre.X, Valley.BridgeCentre.Y) < 0.6f);
        Assert.True(Valley.BridgeBankHeight > Valley.BridgeWaterLevel + 1f);
    }

    [Fact]
    public void ThePathLoopIsAFewMinutesWalk()
    {
        var length = 0f;
        var path = Valley.PathPolyline;
        for (var i = 0; i < path.Length - 1; i++)
            length += Vector2.Distance(path[i], path[i + 1]);
        Assert.InRange(length / 2.5f / 60f, 2.5f, 5f); // minutes at walk speed
    }

    [Fact]
    public void NoSolidPropStandsInTheWayOnThePath()
    {
        var props = ForestVegetation.PlaceProps(Valley, static (_, _) => 0f);
        foreach (var prop in props.Skip(1).Where(static prop => prop.Collision)) // the first is the bridge
        {
            var half = new Vector2(prop.Prop.Size.X * prop.Scale.X, prop.Prop.Size.Z * prop.Scale.Z) / 2f;
            var (sin, cos) = MathF.SinCos(float.DegreesToRadians(prop.YawDegrees));
            foreach (var p in Valley.PathPolyline)
            {
                var away = p - prop.Position;
                var local = new Vector2(away.X * cos - away.Y * sin, away.X * sin + away.Y * cos);
                var gap = Vector2.Max(Vector2.Abs(local) - half, Vector2.Zero).Length();
                Assert.True(gap > 0.5f, $"{prop.Prop.AssetId} at {prop.Position} is {gap:0.00} m from the path at {p}"); // the player is 0.6 m wide
            }
        }
    }

    [Fact]
    public void TreesKeepClearOfThePathTheWaterTheBridgeAndTheShots()
    {
        var data = Valley.CreateTerrainData();
        var trees = Trees(Valley, data);
        Assert.InRange(trees.Length, 1500, 3000); // with G8e.7's understorey and denser pines (ADR 0175)
        foreach (var tree in trees)
        {
            var p = new Vector2(tree.Position.X, tree.Position.Z);
            Assert.True(Valley.PathField.Distance(p.X, p.Y) >= ForestVegetation.PathClearance - 0.05f, $"tree at {p} on the path");
            Assert.True(Valley.StreamEdgeDistance(p.X, p.Y) > 1f, $"tree at {p} in the stream");
            Assert.True(ValleyGenerator.PondEdgeDistance(p.X, p.Y) > 1f, $"tree at {p} in the pond");
            Assert.True(Vector2.Distance(p, Valley.BridgeCentre) > 6.9f, $"tree at {p} on the bridge");
            foreach (var (centre, radius) in ValleyLayout.Clearings)
                Assert.True(Vector2.Distance(p, centre) >= radius, $"tree at {p} in the clearing at {centre}");
        }

        // Every zone has its species.
        var species = trees.Select(t => t.Species).ToHashSet();
        foreach (var expected in (int[])[ForestVegetation.PineLarge, ForestVegetation.AspenMedium, ForestVegetation.OakLarge, ForestVegetation.AshMedium,
                     ForestVegetation.BirchLarge, ForestVegetation.BeechMedium, ForestVegetation.SpruceLarge, ForestVegetation.FirMedium])
            Assert.Contains(expected, species);
        Assert.Equal(ForestVegetation.FirMedium + 1, ForestVegetation.CreateTreeSpecies().Length);
    }

    [Fact]
    public void ShotCamerasAndViewCorridorsStayClearOfTrees()
    {
        // ADR 0178: the recomposed shots look into the sun past no trunk at the lens, and the corridors hold.
        var data = Valley.CreateTerrainData();
        var trees = Trees(Valley, data);
        foreach (var shot in ValleyLayout.Shots)
            foreach (var tree in trees)
                Assert.True(Vector2.Distance(new Vector2(tree.Position.X, tree.Position.Z), shot.Eye) >= 2.5f,
                    $"a tree at {tree.Position} stands at {shot.Name}'s camera");
        foreach (var (from, towards, halfAngle, reach) in ValleyLayout.ViewCorridors)
            foreach (var tree in trees)
            {
                var offset = new Vector2(tree.Position.X, tree.Position.Z) - from;
                var inside = offset.Length() < reach && offset.Length() > 0.1f &&
                             Vector2.Dot(Vector2.Normalize(offset), Vector2.Normalize(towards - from)) > MathF.Cos(float.DegreesToRadians(halfAngle));
                Assert.False(inside, $"a tree at {tree.Position} stands in the view corridor from {from}");
            }
    }

    [Fact]
    public void ThePathIsWalkable()
    {
        var data = Valley.CreateTerrainData();
        var grid = data.Grid;
        var bed = data.BedHeights.ToArray();
        foreach (var p in Valley.PathPolyline)
        {
            var slope = float.RadiansToDegrees(MathF.Acos(grid.SmoothNormalAt(bed, p.X, p.Y).Y));
            Assert.True(slope < 35f, $"the path at {p} is {slope:0}° steep");
        }
    }

    // The game's way: the valley is built on a worker and joins the running scene.
    private static Valley Build(ControllerHarness h, List<string>? stages = null)
    {
        h.World.Spawn(new ForestValley { Art = false }, new LocalTransform()); // no LFS content in CI
        var valley = h.World.Resource<Valley>();
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (!valley.IsThere)
        {
            h.Run(1);
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(120), $"The build is stuck in {valley.Load?.Stage} ({valley.Load?.StageText}).");
            Assert.Null(valley.Load?.Error);
            if (stages is not null && valley.Load is { } load && (stages.Count == 0 || stages[^1] != load.StageText))
                stages.Add(load.StageText);
            Thread.Sleep(1);
        }

        return valley;
    }

    [Fact]
    public void TheValleyJoinsTheRunningSceneWithThePlayerOnTheGroundAtTheTrailhead()
    {
        using var h = new ControllerHarness(floor: false);
        var spawn = ValleyLayout.Spawn;
        var player = h.AddPlayer(new Vector3(spawn.X, 40f, spawn.Y));
        var stages = new List<string>();
        var valley = Build(h, stages);
        var ground = valley.Ground!;
        Assert.Contains("Growing trees", stages);
        Assert.Contains("Carving the stream", stages);
        Assert.Equal(1f, h.World.Read<Terrain>(valley.Find("Terrain")).FoliageDistance); // farther only behind the loading screen
        Assert.InRange(player.Position.Y - ground.HeightAt(spawn.X, spawn.Y), -0.05f, 0.1f);

        h.RunSeconds(1f);
        Assert.True(player.IsOnFloor, $"the player stands at {player.Position}");
        Assert.InRange(player.Position.Y - ground.HeightAt(player.Position.X, player.Position.Z), -0.05f, 0.1f);
        Assert.Equal(0f, h.Water.WaterDepthAt(player.Position));

        // Water: the stream in pool 1 and the pond (terrain water layer).
        var pool = ValleyLayout.StreamPoints[4].Position;
        Assert.True(h.Water.WaterDepthAt(new Vector3(pool.X, 0f, pool.Z)) > 0.5f);
        var pond = ValleyLayout.PondCentre;
        Assert.True(h.Water.WaterDepthAt(new Vector3(pond.X, 0f, pond.Y)) > 1f);
        Assert.InRange(h.Water.SurfaceHeightAt(new Vector3(pond.X, 0f, pond.Y)), ValleyLayout.PondLevel - 0.05f, ValleyLayout.PondLevel + 0.01f);

        // The bridge's walkway spans the stream above the water.
        var shape = Assert.IsType<ValleyGround>(ground).Generator;
        var bridge = valley.Find("BridgeWalkway");
        Assert.Equal("wood", h.World.Read<FootstepSurface>(bridge).Name.Value);
        var centre = new Vector3(shape.BridgeCentre.X, 0f, shape.BridgeCentre.Y);
        Assert.True(h.World.Read<LocalTransform>(bridge).Translation.Y > h.Water.SurfaceHeightAt(centre) + 0.5f);

        Assert.InRange(Placements(h, valley, "Trees"), 1500, 3000);
        Assert.True(Placements(h, valley, "Bushes") > 100);
    }

    private static int Placements(ControllerHarness h, Valley valley, string forest) => h.World.Read<MainframeEngine.Ecs.Forest>(valley.Find(forest)).Trees.Value!.Count;

    [Fact]
    public void TwoBuildsGiveTheSameEntities()
    {
        var first = Signature();
        Assert.InRange(first.Count, 15, int.MaxValue);
        Assert.Equal(first, Signature());
    }

    // Every entity of a build: its place, what it draws and the shape it has for physics.
    private static List<string> Signature()
    {
        using var world = new World();
        var lines = new List<string>();
        foreach (var entity in ValleyBuilder.Build(new ForestValley { Art = false }).Scene.Spawn(world).All)
        {
            var line = world.TryGet<LocalTransform>(entity, out var place) ? $"{place.Translation} {place.Rotation} {place.Scale}" : "nowhere";
            if (world.TryGet<MeshInstance>(entity, out var instance) && instance.Mesh.Value is { } mesh)
                line += $" mesh {mesh.SurfaceCount} #{Hash([.. mesh.GetSurface(0).Positions.SelectMany(static p => new[] { p.X, p.Y, p.Z })]):x}";
            if (world.TryGet<MainframeEngine.Ecs.Forest>(entity, out var forest) && forest.Trees.Value is { } trees)
                line += $" trees {trees.Count}";
            if (world.TryGet<Collider3D>(entity, out var collider))
                line += $" {collider.Shape.Value?.GetType().Name} {collider.Offset}";
            lines.Add(line);
        }

        return lines;
    }

    [Fact]
    public void FootstepsUseTheTerrainLayersTags()
    {
        Assert.Equal("leaves", FootstepSurface.OfLayer("needles"));
        Assert.Equal("moss", FootstepSurface.OfLayer("moss"));
        Assert.Null(FootstepSurface.OfLayer(null));
        // The splat order matches the generator's channels.
        Assert.Equal(ValleyGenerator.Grass, ForestAssets.LayerIndex("grass"));
        Assert.Equal(ValleyGenerator.Rock, ForestAssets.LayerIndex("rock"));
        Assert.Equal(ValleyGenerator.Needles, ForestAssets.LayerIndex("needles"));
        Assert.Equal(ValleyGenerator.Mud, ForestAssets.LayerIndex("mud"));
    }

    [Fact]
    public void ReferenceShotsAndTheBenchmarkStayOnTheMap()
    {
        foreach (var shot in ValleyLayout.Shots)
        {
            Assert.InRange(shot.Eye.X, 0f, ValleyLayout.SizeMeters);
            Assert.InRange(shot.Eye.Y, 0f, ValleyLayout.SizeMeters);
            Assert.NotNull(ForestDev.FindShot(shot.Name));
        }

        Assert.Equal(ValleyLayout.Shots[0], ForestDev.FindShot("1"));
        Assert.Equal(ValleyLayout.Shots[2], ForestDev.FindShot("r3"));
        foreach (var p in ForestBenchmark.Spline)
            Assert.True(p.X is > 0f and < ValleyLayout.SizeMeters && p.Z is > 0f and < ValleyLayout.SizeMeters);
        Assert.Equal(new Vector2I(1920, 1080), ForestDev.ParseResolution("1920x1080"));
        Assert.Equal(3f, ForestBenchmark.Percentile([1f, 2f, 3f, 4f], 0.5f) + 1f);
    }

    private static TreePlacement[] Trees(ValleyGenerator valley, TerrainData data)
    {
        var grid = data.Grid;
        var bed = data.BedHeights.ToArray();
        return ForestVegetation.PlaceTrees(valley, (x, z) => grid.HeightAt(bed, x, z),
            (x, z) => float.RadiansToDegrees(MathF.Acos(grid.SmoothNormalAt(bed, x, z).Y)));
    }

    private static ulong TreesHash(ValleyGenerator valley, TerrainData data)
    {
        var hash = 14695981039346656037ul;
        foreach (var tree in Trees(valley, data))
        {
            foreach (var value in (ReadOnlySpan<float>)[tree.Position.X, tree.Position.Y, tree.Position.Z, tree.Yaw, tree.Scale, tree.Species])
                hash = (hash ^ BitConverter.SingleToUInt32Bits(value)) * 1099511628211ul;
        }

        return hash;
    }

    private static ulong Hash(ReadOnlySpan<float> values)
    {
        var hash = 14695981039346656037ul;
        foreach (var value in values)
            hash = (hash ^ BitConverter.SingleToUInt32Bits(value)) * 1099511628211ul;
        return hash;
    }
}
