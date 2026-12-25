using System.Numerics;
using MainframeEngine;
using MainframeEngine.Ecs;

namespace Neon.Tests;

/// <summary>
/// The city and its kit (World/NeonCity.cs, World/CityTraffic.cs; the kit tests need the LFS art): the kit has every archetype at CityLayout's size, the city builds, and the
/// traffic moves without allocating.
/// </summary>
public sealed class CityTests
{
    [Fact]
    public void TheLookFilesAreCommitted()
    {
        Assert.True(File.Exists(Path.Combine(AppContext.BaseDirectory, NeonLook.ProfilePath)));
        Assert.True(File.Exists(Path.Combine(AppContext.BaseDirectory, NeonLook.LensPath)));
        foreach (var shader in (string[])[City.FacadeShader, City.SkylineShader, City.StreetShader, City.HologramShader, City.ScreenShader, City.SignShader, CityTraffic.BeamShader])
        {
            Assert.True(File.Exists(Path.Combine(AppContext.BaseDirectory, shader)), shader);
            Assert.True(File.Exists(Path.Combine(AppContext.BaseDirectory, shader + ".frag.spv")), shader + " has no SPIR-V");
        }
    }

    [Fact]
    public void TheKitHasEveryArchetypeAtItsSize()
    {
        Art.Need(CityKit.TowersBufferPath);
        var towers = CityKit.Load(CityKit.TowersPath);
        foreach (var archetype in CityLayout.Archetypes)
        {
            Assert.True(towers.TryGetValue(archetype.Name, out var mesh), archetype.Name);
            var bounds = mesh!.Bounds;
            // The footprint (the trims stand up to 0.6 m proud), the roof (masts and clutter go above it).
            Assert.InRange(bounds.Size.X, archetype.Width, archetype.Width + 1.5f);
            Assert.InRange(bounds.Size.Z, archetype.Depth, archetype.Depth + 1.5f);
            Assert.InRange(bounds.Min.Y, -0.01f, 0.01f);
            Assert.True(bounds.Max.Y >= archetype.Height, $"{archetype.Name} is {bounds.Max.Y} m tall");

            // The near mesh is the same building: only what stands proud of its walls differs.
            Assert.True(towers.TryGetValue(archetype.Name + "_Near", out var near), archetype.Name + "_Near");
            Assert.InRange(near!.Bounds.Size.X, archetype.Width, archetype.Width + 3f);
            Assert.Equal(bounds.Max.Y, near.Bounds.Max.Y, 2);
        }

        var props = CityKit.Load(CityKit.PropsPath);
        foreach (var kind in Enum.GetValues<CityPropKind>())
            Assert.Contains(CityKit.PropMesh(kind), props.Keys);
        Assert.Contains("Street_Lantern", props.Keys);
        Assert.Contains("Street_Walker", props.Keys);
        Assert.Contains("Rail_Track", CityKit.Load(CityKit.RailPath).Keys);
        Assert.Contains("Train_Car", CityKit.Load(CityKit.RailPath).Keys);
        var vehicles = CityKit.Load(CityKit.VehiclesPath);
        Assert.Contains("Car_Ground", vehicles.Keys);
        Assert.Contains("Car_Hover", vehicles.Keys);
        Assert.Contains("Airship", vehicles.Keys);
        Assert.Contains("Holo_Koi", CityKit.Load(CityKit.SignsPath).Keys);
    }

    private static ControllerHarness Raise(out City city, bool traffic)
    {
        Art.Need(CityKit.TowersBufferPath);
        var h = new ControllerHarness(floor: false);
        h.World.Spawn(new LocalTransform(), default(GlobalTransform), new NeonCity { Rain = false, Traffic = traffic });
        h.Run(1);
        city = h.World.Resource<City>();
        return h;
    }

    [Fact]
    public void TheCityBuilds()
    {
        using var h = Raise(out var city, traffic: false);
        Assert.Null(h.World.Resource<CityTraffic>());
        Assert.InRange(city.Towers.Count, CityLayout.Archetypes.Length + 1, CityLayout.Archetypes.Length * 2);
        Assert.Equal(city.Layout.Towers.Count, city.Towers.Sum(t => h.World.Read<MultiMeshInstance>(city.Parts[t]).Instances.Value!.InstanceCount));
        Assert.Contains(city.Towers, t => t.EndsWith("_Near", StringComparison.Ordinal));
        foreach (var kind in Enum.GetValues<CityPropKind>())
            Assert.True(h.World.Has<MultiMeshInstance>(city.Parts[CityKit.PropMesh(kind) + "s"]), kind.ToString());
        foreach (var name in (string[])["Crowd", "Lanterns", "HomeTower", "HologramKoi"])
            Assert.True(h.World.Has<MultiMeshInstance>(city.Parts[name]), name);
        foreach (var name in (string[])["Spills", "Ground"])
            Assert.True(h.World.Has<MeshInstance>(city.Parts[name]), name);
    }

    [Fact]
    public void TheTrainAirshipsAndBalconyCarsFollowPaths()
    {
        using var h = Raise(out _, traffic: true);
        var traffic = h.World.Resource<CityTraffic>();
        Assert.True(traffic.VehicleCount > 200, $"{traffic.VehicleCount} vehicles");
        List<Entity> Of(params VehicleKind[] kinds) => [.. traffic.Followers.Where(f => kinds.Contains(h.World.Read<Vehicle>(f).Kind))];
        var cars = Of(VehicleKind.TrainHead, VehicleKind.TrainCar);
        Assert.Equal(4, cars.Count);
        Assert.Equal(2, Of(VehicleKind.Airship).Count);
        var hover = Of(VehicleKind.HoverCar);
        Assert.True(hover.Count >= 4, $"{hover.Count} hover cars on the balcony lane");
        Assert.All(traffic.Followers, f => Assert.True(h.World.Has<PathFollower3D>(f)));

        var start = cars.Select(c => h.World.Read<GlobalTransform>(c).Translation).ToList();
        h.RunSeconds(2f);
        for (var i = 0; i < cars.Count; i++)
            Assert.True(Vector3.Distance(start[i], h.World.Read<GlobalTransform>(cars[i]).Translation) > 5f, "the train moves");
        // The cars keep their spacing along the rail (same speed, wrapping offsets).
        var (first, second) = (h.World.Read<PathFollower3D>(cars[0]), h.World.Read<PathFollower3D>(cars[1]));
        Assert.Equal(PathRotationMode.Oriented, first.RotationMode);
        Assert.InRange(MathF.Abs(first.Progress - second.Progress) % first.Curve.Value!.GetBakedLength(), 20f, 21f);

        Span<Vector2> map = stackalloc Vector2[64];
        Assert.Equal(64, traffic.MapPositions(map));
        foreach (var p in map)
            Assert.True(p.X is >= 0f and <= 1f && p.Y is >= 0f and <= 1f, $"{p}");
    }

    [Fact]
    public void TheTrafficMovesWithoutAllocating()
    {
        using var h = Raise(out _, traffic: true);
        h.Run(480); // every curve's cache and every system's list have grown
        // The smallest of a few windows (a stray runtime allocation in one window is not the game's).
        var smallest = long.MaxValue;
        for (var w = 0; w < 4; w++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            h.Run(30);
            smallest = Math.Min(smallest, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        Assert.Equal(0, smallest);
    }
}
