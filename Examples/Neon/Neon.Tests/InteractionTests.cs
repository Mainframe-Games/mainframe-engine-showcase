using System.Numerics;
using MainframeEngine;
using MainframeEngine.Ecs;

namespace Neon.Tests;

/// <summary>The interaction framework on its own: doors, the locked front door, a light switch, reach and the safety net.</summary>
public sealed class InteractionTests
{
    /// <summary>A hinged door in the harness wall's opening: hinge at x = 0.5, the leaf along −X, swinging to −Z.</summary>
    private static Entity AddDoor(ControllerHarness h)
    {
        var place = new LocalTransform(new Vector3(0.5f, 0f, 0f));
        var door = h.World.Spawn(place, default(GlobalTransform), new Interactable(Verbs.Open), new Door(place) { OpenDegrees = -100f, Seconds = 0.5f });
        AddLeaf(h, door, new Vector3(0.96f, 2.15f, 0.06f), new Vector3(-0.5f, 1.075f, 0f));
        return door;
    }

    private static void AddLeaf(ControllerHarness h, Entity door, Vector3 size, Vector3 centre) =>
        h.World.Spawn(new LocalTransform(), default(GlobalTransform), new Parent(door), new Body3D(BodyMode.Static) { Layer = NeonLayers.World | NeonLayers.Interact }, new Collider3D(new BoxShape3D { Size = size }, centre));

    private static void Toggle(ControllerHarness h, Entity door) => h.World.Get<Door>(door).IsOpen = !h.World.Read<Door>(door).IsOpen;

    private static float Turn(ControllerHarness h, Entity door)
    {
        var q = h.World.Read<LocalTransform>(door).Rotation;
        return float.RadiansToDegrees(2f * MathF.Atan2(q.Y, q.W));
    }

    private static Entity AddSwitch(ControllerHarness h, Vector3 place, Vector3 size, LightSwitch strips = default)
    {
        var lightSwitch = h.AddUsable(place, size, Verbs.TurnOff);
        h.World.Add(lightSwitch, new Appliance { IsOn = true });
        h.World.Add(lightSwitch, strips);
        return lightSwitch;
    }

    /// <summary>While the mouse is captured, a button brings the place where the hidden pointer was left.</summary>
    [Fact]
    public void AClickWhileCapturedDoesNotTurnTheView()
    {
        using var h = new ControllerHarness();
        var player = h.AddPlayer();
        h.Input.MouseMode = MouseMode.Captured;
        h.Run(2);
        h.Tree.PushInput(new InputEventMouseMotion { Relative = new Vector2(30, -20), Position = new Vector2(30, -20) });
        h.Run(1);
        var (yaw, pitch) = (player.Walker.Yaw, player.Walker.Pitch);
        Assert.True(yaw < 0f && pitch > 0f);
        h.Tree.PushInput(new InputEventMouseButton { Button = Silk.NET.Input.MouseButton.Left, Pressed = true, Position = new Vector2(1280, 720) });
        h.Run(2);
        Assert.Equal((yaw, pitch), (player.Walker.Yaw, player.Walker.Pitch));
    }

    [Fact]
    public void TheDoorSwingsOpenAndShutEased()
    {
        using var h = new ControllerHarness();
        var door = AddDoor(h);

        Toggle(h, door);
        h.RunSeconds(0.25f);
        Assert.Equal(Verbs.Close, h.World.Read<Interactable>(door).Verb);
        Assert.InRange(h.World.Read<Door>(door).Openness, 0.3f, 0.7f);
        Assert.InRange(Turn(h, door), -80f, -20f); // eased: past a quarter of the way, short of the end
        h.RunSeconds(0.5f);
        Assert.Equal(1f, h.World.Read<Door>(door).Openness);
        Assert.Equal(-100f, Turn(h, door), 3);

        Toggle(h, door);
        h.RunSeconds(0.75f);
        Assert.Equal(0f, h.World.Read<Door>(door).Openness);
        Assert.Equal(Verbs.Open, h.World.Read<Interactable>(door).Verb);
        Assert.Equal(0f, Turn(h, door), 3);
    }

    [Fact]
    public void TheShutDoorBlocksThePlayerAndInteractOpensItToLetThemThrough()
    {
        using var h = new ControllerHarness();
        h.AddWallWithOpening();
        var door = AddDoor(h);
        var player = h.AddPlayer(new Vector3(0f, 0f, 2.5f)); // facing the door (−Z)

        h.Hold("move_forward");
        h.RunSeconds(2.5f);
        h.Release("move_forward");
        h.RunSeconds(0.2f);
        Assert.True(player.Position.Z > 0.2f, $"the shut door let the player through to {player.Position}");
        Assert.Equal(door, h.Hand.Target);
        Assert.Equal(Verbs.Open, h.Hand.Verb);

        h.PressInteract();
        Assert.True(h.World.Read<Door>(door).IsOpen);
        h.RunSeconds(0.8f);
        h.Hold("move_forward");
        h.RunSeconds(2f);
        h.Release("move_forward");
        Assert.True(player.Position.Z < -1.5f, $"the open door kept the player at {player.Position}");

        // Shut again behind them, it blocks the way back.
        Toggle(h, door);
        h.RunSeconds(0.8f);
        player.Face(180f);
        h.Hold("move_forward");
        h.RunSeconds(2.5f);
        h.Release("move_forward");
        Assert.True(player.Position.Z < -0.2f, $"the shut door let the player back through to {player.Position}");
    }

    [Fact]
    public void TheFrontDoorIsAlwaysLocked()
    {
        using var h = new ControllerHarness();
        h.AddWallWithOpening();
        var front = h.World.Spawn(new LocalTransform(), default(GlobalTransform), new Interactable(Verbs.Locked), default(FrontDoor));
        AddLeaf(h, front, new Vector3(1f, 2.2f, 0.08f), new Vector3(0f, 1.1f, 0f));
        var player = h.AddPlayer(new Vector3(0f, 0f, 1.5f));
        h.RunSeconds(0.2f);

        Assert.Equal(front, h.Hand.Target);
        Assert.Equal(Verbs.Locked, h.Hand.Verb);
        for (var i = 0; i < 3; i++)
            h.PressInteract();
        Assert.Equal(3, h.World.Read<FrontDoor>(front).Attempts);
        Assert.Equal(Verbs.Locked, h.Hand.Verb);

        h.Hold("move_forward");
        h.RunSeconds(3f);
        h.Release("move_forward");
        Assert.True(player.Position.Z > 0.2f, $"the front door let the player out to {player.Position}");
    }

    [Fact]
    public void TheSwitchTurnsTheLightsAndTheFixturesGlowOffAndOn()
    {
        using var h = new ControllerHarness();
        var glow = new StandardMaterial3D { ResourceName = "LED_Test", EmissionColor = System.Drawing.Color.White, EmissionEnergy = 5f };
        var lightSwitch = AddSwitch(h, new Vector3(0f, 1.2f, -1f), new Vector3(0.16f, 0.2f, 0.16f), new LightSwitch { Strips = ResourceHandle.Of<Material>(glow), StripEnergy = 5f });
        var light = h.World.Spawn(new LocalTransform(new Vector3(0f, 2.5f, -2f)), new OmniLightSource { Energy = 3f }, new RoomLight(lightSwitch, 3f));
        // Eyes 1.63 m up, 1.5 m from the switch: look down at it.
        h.AddPlayer(new Vector3(0f, 0f, 0.5f), pitchDegrees: -16f);
        h.RunSeconds(0.2f);

        Assert.Equal(lightSwitch, h.Hand.Target);
        Assert.Equal(Verbs.TurnOff, h.Hand.Verb);
        h.PressInteract();
        Assert.False(h.World.Read<Appliance>(lightSwitch).IsOn);
        Assert.Equal(0f, h.World.Read<OmniLightSource>(light).Energy);
        Assert.Equal(0f, glow.EmissionEnergy);
        Assert.Equal(Verbs.TurnOn, h.Hand.Verb);

        h.PressInteract();
        Assert.True(h.World.Read<Appliance>(lightSwitch).IsOn);
        Assert.Equal(3f, h.World.Read<OmniLightSource>(light).Energy);
        Assert.Equal(5f, glow.EmissionEnergy);
    }

    [Fact]
    public void TheSwitchDoesNotBlockThePlayer()
    {
        using var h = new ControllerHarness();
        AddSwitch(h, new Vector3(0f, 0.9f, -1f), new Vector3(0.4f));
        var player = h.AddPlayer(new Vector3(0f, 0f, 0.5f));
        h.Hold("move_forward");
        h.RunSeconds(1.5f);
        h.Release("move_forward");
        Assert.True(player.Position.Z < -2f, $"the switch's box stopped the player at {player.Position}");
    }

    [Fact]
    public void NothingIsInReachBeyondTheReachOrBehindAWall()
    {
        using var h = new ControllerHarness();
        var lightSwitch = AddSwitch(h, new Vector3(0f, 1.63f, -3f), new Vector3(0.16f, 0.2f, 0.16f));
        var player = h.AddPlayer();
        h.RunSeconds(0.2f);
        Assert.True(h.Hand.Target.IsNull); // 3 m: out of reach

        player.Position = new Vector3(0f, 0.02f, -1.5f);
        h.RunSeconds(0.2f);
        Assert.Equal(lightSwitch, h.Hand.Target);

        h.AddBox(new Vector3(0f, 1.5f, -2.4f), new Vector3(2f, 3f, 0.1f)); // between the eyes and the switch
        h.RunSeconds(0.2f);
        Assert.True(h.Hand.Target.IsNull);
        h.PressInteract();
        Assert.True(h.World.Read<Appliance>(lightSwitch).IsOn);
        Assert.Equal(0, h.Hand.Uses);
    }

    [Fact]
    public void TheSafetyNetPutsAFallingPlayerBackAtTheSpawn()
    {
        using var h = new ControllerHarness(floor: false);
        h.AddBox(new Vector3(0f, -0.5f, 0f), new Vector3(4f, 1f, 4f));
        // As in the scene file.
        var net = h.World.Spawn(new LocalTransform(new Vector3(0f, -13f, 0f)), default(GlobalTransform), new FallSafety(), new Collider3D(new BoxShape3D { Size = new Vector3(400f, 10f, 400f) }), new Trigger3D());
        var player = h.AddPlayer(new Vector3(20f, 0f, 0f)); // off the floor's edge
        h.RunSeconds(3f);
        Assert.Equal(1, h.World.Read<FallSafety>(net).Respawns);
        h.RunSeconds(1f);
        Assert.True(Vector3.Distance(player.Position, Vector3.Zero) < 0.2f, $"not back at the spawn: {player.Position}");
        Assert.True(player.IsOnFloor);
    }
}
