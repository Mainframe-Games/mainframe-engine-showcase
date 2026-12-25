using System.Numerics;
using MainframeEngine;
using MainframeEngine.Ecs;

namespace Forest.Tests;

/// <summary>The log cabin's door (a toggle the interact action drives, an eased swing) and its place on the map.</summary>
public sealed class CabinTests
{
    private static Entity Hang(ControllerHarness h, CabinDoor door) => h.World.Spawn(new LocalTransform(), default(GlobalTransform), door);

    private static float Turn(ControllerHarness h, Entity door)
    {
        var q = h.World.Read<LocalTransform>(door).Rotation;
        return float.RadiansToDegrees(2f * MathF.Atan2(q.Y, q.W));
    }

    [Fact]
    public void TheDoorSwingsOpenAndShutEased()
    {
        using var h = new ControllerHarness();
        var hinge = Hang(h, new CabinDoor { OpenDegrees = -100f, SwingSeconds = 0.5f });
        ref var door = ref h.World.Get<CabinDoor>(hinge);
        h.Run(1);
        Assert.Equal(0f, door.Openness);

        door.IsOpen = true;
        h.RunSeconds(0.25f);
        Assert.InRange(door.Openness, 0.3f, 0.7f);
        Assert.InRange(Turn(h, hinge), -80f, -20f); // eased: past a quarter of the way, short of the end
        h.RunSeconds(0.5f);
        Assert.Equal(1f, door.Openness);
        Assert.Equal(-100f, Turn(h, hinge), 3);

        door.IsOpen = false;
        h.RunSeconds(0.75f);
        Assert.Equal(0f, door.Openness);
        Assert.Equal(0f, Turn(h, hinge), 3);
    }

    [Fact]
    public void ThePlayerOpensTheDoorWithInteractWhenInReachAndLookingAtIt()
    {
        using var h = new ControllerHarness();
        var hinge = Hang(h, new CabinDoor());
        var player = h.AddPlayer(new Vector3(0.4f, 0f, 1.6f)); // facing north (−Z), at the door
        h.RunSeconds(0.2f);
        Assert.True(h.World.Resource<InteractPrompt>().Shown);

        h.Tap("interact");
        h.RunSeconds(1f);
        Assert.Equal((true, 1f), (h.World.Read<CabinDoor>(hinge).IsOpen, h.World.Read<CabinDoor>(hinge).Openness));
        Assert.Equal(InteractPrompt.Close, h.World.Resource<InteractPrompt>().Verb);

        // Out of reach (or looking away) the action does nothing.
        player.Position = new Vector3(0.4f, 0.02f, 6f);
        h.RunSeconds(0.2f);
        h.Tap("interact");
        h.RunSeconds(0.2f);
        Assert.True(h.World.Read<CabinDoor>(hinge).IsOpen);
        Assert.False(h.World.Resource<InteractPrompt>().Shown);
    }

    /// <summary>The cabin square to the axes at the origin: its door wall faces +Z, the door's middle at x ≈ 1.4.</summary>
    internal static Dictionary<string, Entity> SpawnCabin(ControllerHarness h)
    {
        var bin = ForestAssets.Resolve(ForestAssets.CabinBuffer);
        if (!File.Exists(bin) || File.ReadAllText(bin).StartsWith("version https://git-lfs", StringComparison.Ordinal))
            Assert.Skip("The Forest's LFS art is not checked out (git lfs pull).");
        var names = new Dictionary<string, Entity>();
        h.World.Get<LocalTransform>(ForestCabin.Spawn(h.World, names, 0f)) = new LocalTransform();
        return names;
    }

    [Fact]
    public void TheShutDoorKeepsThePlayerOutAndTheOpenOneLetsThemIn()
    {
        using var h = new ControllerHarness();
        var names = SpawnCabin(h);
        var player = h.AddPlayer(new Vector3(1.4f, 0f, 5.5f)); // facing north (−Z), at the steps
        h.RunSeconds(0.3f);

        h.Hold("move_forward");
        h.RunSeconds(3f);
        Assert.True(player.Position.Z > 2.5f, $"the shut door let the player through to {player.Position}");

        h.World.Get<CabinDoor>(names[ForestCabin.Door]).IsOpen = true;
        h.RunSeconds(3f);
        h.Release("move_forward");
        Assert.True(player.Position.Z < 1.5f, $"the open door kept the player out at {player.Position}");
        Assert.InRange(player.Position.Y, 0.4f, 0.6f); // on the floor (0.45 m above the pad)
    }

    [Fact]
    public void TheRoomTracksTheCamera()
    {
        using var h = new ControllerHarness();
        h.World.SetResource(new SceneEnvironment { AmbientEnergy = 2f, VolumetricFogDensity = 0.01f });
        var entity = h.World.Spawn(new LocalTransform(), default(GlobalTransform), new CabinInterior { BlendSeconds = 0.5f, HalfExtents = new Vector3(4f, 2f, 4f) });
        ref var room = ref h.World.Get<CabinInterior>(entity);
        var camera = h.AddCamera(new Vector3(0f, 0f, 10f));
        ref var eye = ref h.World.Get<LocalTransform>(camera).Translation;
        h.Run(2);
        Assert.False(room.CameraInside);
        Assert.Equal(0f, room.Enclosure);

        eye = Vector3.Zero;
        h.RunSeconds(0.25f);
        Assert.True(room.CameraInside);
        Assert.InRange(room.Enclosure, 0.2f, 0.8f);
        h.RunSeconds(0.35f);
        Assert.Equal(1f, room.Enclosure);
        ref var environment = ref h.World.Resource<SceneEnvironment>();
        Assert.Equal(2f * room.AmbientInside, environment.AmbientEnergy, 4);
        Assert.Equal(0.01f * room.FogInside, environment.VolumetricFogDensity, 5);

        eye = new Vector3(0f, 0f, 10f);
        h.RunSeconds(0.25f);
        Assert.False(room.CameraInside);
        Assert.InRange(room.Enclosure, 0.2f, 0.8f);
        h.RunSeconds(0.35f);
        Assert.Equal(0f, room.Enclosure);
        Assert.Equal((2f, 0.01f), (environment.AmbientEnergy, environment.VolumetricFogDensity));
    }

    [Fact]
    public void TheCabinShotAndSpurStandOnThePad()
    {
        var r9 = ValleyLayout.Shots[^1];
        Assert.Equal("r9-cabin", r9.Name);
        // The camera stands inside the footprint (the cabin's walls are at ±3.3 × ±2.8 m), looking across the room.
        var local = r9.Eye - ValleyLayout.CabinCentre;
        Assert.True(local.Length() < 3f, $"R9 at {r9.Eye} is {local.Length():0.0} m from the cabin's centre");
        Assert.True(ValleyGenerator.CabinPadMask(r9.Eye.X, r9.Eye.Y) >= 1f);
        Assert.True(ValleyGenerator.CabinPadMask(r9.Target.X, r9.Target.Y) >= 1f);
        Assert.NotNull(ForestAssets.FindProp("Rockingchair_01"));
        Assert.Null(ForestAssets.FindProp("lava_lamp"));
    }
}
