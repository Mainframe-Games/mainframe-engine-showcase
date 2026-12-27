using System.Numerics;
using MainframeEngine;
using MainframeEngine.Ecs;
using Trees = MainframeEngine.Ecs.Forest;

namespace Forest.Tests;

/// <summary>The large land's places, its map, its fly-over and the fish in its waters (docs/design/forest-world.md).</summary>
public sealed class LandTests
{
    private static readonly Lazy<TerrainWorld> s_land = new(static () => ResourceLoader.Load<TerrainWorld>(ForestLand.LandPath));

    [Fact]
    public void EveryPlaceIsOnLandAndHasAnIcon()
    {
        Assert.Equal(PlaceKind.Cabin, LandPlaces.All[0].Kind);
        Assert.Equal(LandPlaces.All.Length, LandPlaces.All.Select(static it => it.Name).Distinct().Count());
        Assert.All(LandPlaces.All, static place =>
        {
            var arrival = place.ToWorld(place.Arrival);
            Assert.True(s_land.Value.HeightAt(arrival.X, arrival.Y) > 0.5f, $"one arrives at {place.Name} in the sea");
            Assert.True(File.Exists(AssetDatabase.Current.ToAbsolutePath(place.Icon.TrimStart('/'))), place.Icon);
        });
    }

    [Fact]
    public void EachModelIsAboutAsHighAsTheMapOfTheLand()
    {
        foreach (var place in LandPlaces.All.Where(static it => it.Pad > 0f))
            Assert.Equal(place.Level, s_land.Value.HeightAt(place.At.X, place.At.Y), 6f); // a vertex every 16 m: the tiles are finer
    }

    [Fact]
    public void NoIconOfTheMapIsOverAnother()
    {
        var icons = WorldMap.Arrange();
        for (var i = 0; i < icons.Length; i++)
            for (var j = i + 1; j < icons.Length; j++)
                Assert.True(Vector2.Distance(icons[i], icons[j]) > 24f, $"{LandPlaces.All[i].Name} and {LandPlaces.All[j].Name}");
    }

    [Fact]
    public void TheMapHasNorthAtTheTop()
    {
        Assert.Equal(Vector2.Zero, WorldMap.OnPicture(new Vector2(ForestLand.Corner)));
        Assert.True(WorldMap.OnPicture(new Vector2(0f, -100f)).Y < WorldMap.OnPicture(Vector2.Zero).Y);
        Assert.Equal(Vector2.One, WorldMap.OnPicture(new Vector2(ForestLand.Corner + ForestLand.SizeMeters)));
    }

    [Fact]
    public void TheFlyOverStaysAboveTheLand()
    {
        static float Ground(float x, float z) => MathF.Max(s_land.Value.HeightAt(x, z), 0f);
        var rail = new FlightRail(Ground, null, closed: true, LandPlaces.Flight, 24f, 6f);
        Assert.InRange(rail.Length, 8_000f, 20_000f);
        for (var d = 0f; d < rail.Length; d += 6f)
        {
            var p = rail.PointAt(d);
            Assert.True(p.Y - Ground(p.X, p.Z) > 20f, $"{p.Y - Ground(p.X, p.Z):0.0} m above the ground at {p}");
        }
    }

    [Fact]
    public void AFishThatIsReeledInWhileItRestsIsLanded()
    {
        var random = new ForestRandom(5);
        var landed = 0;
        for (var i = 0; i < 40; i++)
        {
            var end = Fight(Fish.Bite(FishingWater.Lake, ref random), static fight => !fight.IsRunning || fight.Tension < 0.45f, ref random, out var seconds);
            landed += end == FightEnd.Landed ? 1 : 0;
            Assert.InRange(seconds, 2f, 120f);
        }

        Assert.InRange(landed, 34, 40);
    }

    [Fact]
    public void ReelingWithoutAPauseSnapsTheLineOfALargeFishAndNotReelingLosesIt()
    {
        var random = new ForestRandom(5);
        var large = new Fish(FishKind.Pike, 9f);
        Assert.Equal(FightEnd.Snapped, Fight(large, static _ => true, ref random, out _));
        Assert.NotEqual(FightEnd.Landed, Fight(large, static _ => false, ref random, out _));
    }

    [Fact]
    public void EachWaterHasItsFish()
    {
        var random = new ForestRandom(9);
        for (var i = 0; i < 200; i++)
        {
            Assert.Equal(FishKind.Bass, Fish.Bite(FishingWater.Sea, ref random).Kind);
            Assert.Contains(Fish.Bite(FishingWater.River, ref random).Kind, new[] { FishKind.Trout, FishKind.Perch });
            var fish = Fish.Bite(FishingWater.Lake, ref random);
            Assert.InRange(fish.Kg, fish.Kind.LightKg, fish.Kind.HeavyKg);
        }

        Assert.All(FishKind.All, static kind => Assert.True(File.Exists(AssetDatabase.Current.ToAbsolutePath($"Assets/Art/Fish/{kind.Model}.gltf")), kind.Model));
    }

    private static FightEnd Fight(Fish fish, Func<FishFight, bool> reels, ref ForestRandom random, out float seconds)
    {
        var fight = new FishFight(fish, 18f);
        for (seconds = 0f; seconds < 300f; seconds += 1f / 60f)
            if (fight.Update(reels(fight), 1f / 60f, ref random) is var end and not FightEnd.None)
                return end;
        return FightEnd.None;
    }

    [Fact]
    public void TheGraphicsOptionsReachEveryTile()
    {
        using var world = new World();
        world.Spawn(new LandDetail());
        var (trees, bushes, far) = (world.Spawn(LandTrees.TreeDetail, new LandPlants()), world.Spawn(LandTrees.BushDetail, new LandPlants { Bushes = true }), world.Spawn(LandTrees.TreeDetail));
        var ground = world.Spawn(new Terrain());
        ref var detail = ref world.Get<LandDetail>(FirstOf<LandDetail>(world));
        (detail.Trees.MaxDistance, detail.Bushes.MaxDistance, detail.Ground.FoliageDensity) = (333f, 44f, 0.5f);

        LandDetailSystems.Follow(world);

        Assert.Equal(333f, world.Read<Trees>(trees).MaxDistance);
        Assert.Equal(44f, world.Read<Trees>(bushes).MaxDistance);
        Assert.Equal(LandTrees.TreeDetail.MaxDistance, world.Read<Trees>(far).MaxDistance); // a stand-in keeps its own
        Assert.Equal(0.5f, world.Read<Terrain>(ground).FoliageDensity);
    }

    [Fact]
    public void TheWalkIsALoopWithoutTreesInTheWay()
    {
        Assert.Equal(LandPlaces.Walk[0], LandPlaces.Walk[^1]);
        Assert.All(LandPlaces.Walk, static at => Assert.False(LandPlaces.IsClear(at.X, at.Y, 3f), $"A tree can stand at {at}."));
    }

    [Fact]
    public void ThePlayerWaitsForTheGroundToCome()
    {
        using var harness = new ControllerHarness(floor: false);
        var camp = Array.Find(LandPlaces.All, static it => it.Kind == PlaceKind.Camp)!;
        var player = harness.AddPlayer(new Vector3(-1130f, 0f, -30f));
        harness.World.Spawn(new ForestLandscape { Art = false, Trees = false, GroundCover = false, Sea = false, Places = false, Radius = 100f });
        var valley = harness.World.Resource<Valley>();

        while (!valley.IsThere)
        {
            harness.Run(1);
            Thread.Sleep(2);
        }

        player.Position = new Vector3(camp.At.X, 0f, camp.At.Y); // no tile is there
        for (var frame = 0; !valley.HasLanded; frame++)
        {
            Assert.True(frame < 20_000, "The ground did not come.");
            harness.Run(1);
            Thread.Sleep(2);
        }

        harness.Run(90);
        Assert.Equal(valley.Ground!.HeightAt(camp.At.X, camp.At.Y), player.Position.Y, 0.1f);
        Assert.True(harness.World.Resource<Terrains>().TryGetHeight(camp.At.X, camp.At.Y, out _));
    }

    private static Entity FirstOf<T>(World world) where T : unmanaged
    {
        foreach (var chunk in world.Query<T>())
            return chunk.Entities[0];
        return default;
    }
}
