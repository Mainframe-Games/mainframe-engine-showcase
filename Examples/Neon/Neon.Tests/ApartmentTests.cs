using System.Numerics;
using MainframeEngine;
using MainframeEngine.Ecs;

namespace Neon.Tests;

/// <summary>
/// The apartment from <c>Tools/apartment/build_apartment.py</c>, built as in the game: its doors, switches and
/// sockets, a walk through every room and up the stairs, and the containment (the railing, the front door). Skipped
/// when the model's LFS buffer is not checked out.
/// </summary>
public sealed class ApartmentTests
{
    // Where the scene file puts the player.
    private static readonly Vector3 SceneSpawn = new(5.1f, 0.02f, -4f);

    private const float SceneSpawnYaw = 180f;

    private static ControllerHarness Load(out Apartment apartment, bool showResident = false)
    {
        var h = new ControllerHarness(floor: false);
        apartment = h.AddApartment(showResident);
        return h;
    }

    private static TestPlayer AddPlayer(ControllerHarness h, Vector2 feet, float yaw)
    {
        var player = h.AddPlayer(new Vector3(feet.X, 0f, feet.Y), yaw);
        h.RunSeconds(0.3f);
        return player;
    }

    private static ArrayMesh MeshOf(ControllerHarness h, Apartment apartment, string name) => (ArrayMesh)h.World.Read<MeshInstance>(apartment.Meshes[name]).Mesh.Value!;

    private static StandardMaterial3D StripsOf(ControllerHarness h, Entity lightSwitch) => (StandardMaterial3D)h.World.Read<LightSwitch>(lightSwitch).Strips.Value!;

    [Fact]
    public void TheModelsNodesBecomeDoorsSwitchesLightsAndSockets()
    {
        using var h = Load(out var apartment);
        foreach (var name in new[] { "Door_Bath", "Door_Computer", "Door_Bed2" })
            Assert.False(h.World.Read<Door>(apartment.Doors[name]).Slides, name);
        Assert.True(h.World.Read<Door>(apartment.Doors["Door_Balcony"]).Slides);
        Assert.True(h.World.Has<FrontDoor>(apartment.Doors["Door_Front"]));
        Assert.Equal(["Balcony", "Bath", "Bed2", "Computer", "Living", "Loft"], apartment.Switches.Keys.Order());
        Assert.Equal(16, apartment.Lights.Count);
        foreach (var (room, lightSwitch) in apartment.Switches)
        {
            Assert.Contains(apartment.Lights.Values, l => h.World.Read<RoomLight>(l).Switch == lightSwitch);
            var strips = StripsOf(h, lightSwitch);
            Assert.Equal("LED_" + room, strips.ResourceName);
            Assert.True(strips.EmissionEnergy > 1f, room);
        }

        foreach (var socket in new[] { "Spawn", "Seat", "Seat_Balcony_1", "Seat_Balcony_2", "Shower", "Tap_Kitchen", "Tap_Bath", "Tv", "Stereo", "Blinds_Living_1", "Valve_Shower", "Panel_Blinds_Living", "Zone_Living", "Zone_Balcony" })
            Assert.True(apartment.Sockets.ContainsKey(socket), socket);
        Assert.Equal(5, apartment.Lights.Keys.Count(l => l.StartsWith("Light_Living", StringComparison.Ordinal)));
        Assert.Equal(4, apartment.Lights.Values.Count(l => h.World.Read<OmniLightSource>(l).Shadow.Casts));
    }

    [Fact]
    public void TheScenesSpawnIsTheModels()
    {
        using var h = Load(out var apartment);
        var (position, yaw) = apartment.Spawn;
        Assert.True(Vector3.Distance(position, SceneSpawn) < 0.05f, $"model {position}, scene {SceneSpawn}");
        Assert.Equal(SceneSpawnYaw, MathF.Abs(yaw), 1);
    }

    [Fact]
    public void ASwitchTurnsItsRoomsLightsAndGlowOffAndOn()
    {
        using var h = Load(out var apartment);
        var living = apartment.Switches["Living"];
        var lights = apartment.Lights.Values.Where(l => h.World.Read<RoomLight>(l).Switch == living).ToList();
        var energy = StripsOf(h, living).EmissionEnergy;
        h.World.Get<Appliance>(living).IsOn = false;
        h.Run(1);
        Assert.All(lights, l => Assert.Equal(0f, h.World.Read<OmniLightSource>(l).Energy));
        Assert.Equal(0f, StripsOf(h, living).EmissionEnergy);
        Assert.True(h.World.Read<OmniLightSource>(apartment.Lights["Light_Bath_1"]).Energy > 0f); // other rooms stay lit
        h.World.Get<Appliance>(living).IsOn = true;
        h.Run(1);
        Assert.All(lights, l => Assert.True(h.World.Read<OmniLightSource>(l).Energy > 0f));
        Assert.Equal(energy, StripsOf(h, living).EmissionEnergy);
    }

    /// <summary>
    /// From the spawn, through every room: the kitchen, the bathroom and the computer room (opening their doors with
    /// <c>interact</c>), up the stairs to bedroom 2 and the loft, down again and out through the slider to the balcony.
    /// </summary>
    [Fact]
    public void ThePlayerWalksThroughEveryRoomAndUpTheStairs()
    {
        using var h = Load(out var apartment);
        var player = AddPlayer(h, new Vector2(SceneSpawn.X, SceneSpawn.Z), SceneSpawnYaw);

        var route = "";
        void Walk(float x, float z, string where)
        {
            Assert.True(h.WalkTo(player, new Vector2(x, z)), $"{where}: stuck at {player.Position}, heading for ({x}, {z}); {h.Blocked}\nwalked:\n{route}");
            route += $"  {where}: {player.Position}\n";
        }

        void Open(string door, float yaw)
        {
            player.Face(yaw);
            h.Run(2);
            Assert.Equal(apartment.Doors[door], h.Hand.Target);
            h.PressInteract();
            Assert.True(h.World.Read<Door>(apartment.Doors[door]).IsOpen, door);
            h.RunSeconds(1f);
        }

        Walk(2f, -4.2f, "the kitchen");
        Walk(-0.9f, -4.2f, "under the landing");
        Walk(-0.9f, -3.15f, "the bathroom door");
        Open("Door_Bath", 90f);
        Walk(-2.5f, -3.15f, "the bathroom's doorway");
        Walk(-4.5f, -3f, "the bathroom");
        Walk(-2.5f, -3.15f, "out of the bathroom");
        Walk(-0.9f, -3.15f, "out of the bathroom");
        Walk(0f, -2f, "the living room");
        Walk(0f, 4.45f, "past the stairs");
        Walk(-0.9f, 4.45f, "the computer room door");
        Open("Door_Computer", 90f);
        Walk(-2.5f, 4.45f, "the computer room's doorway");
        Walk(-4f, 3f, "the computer room");
        Walk(-2.5f, 4.45f, "out of the computer room");
        Walk(-0.95f, 4.6f, "the foot of the stairs");
        Walk(-0.95f, -1.4f, "up the stairs");
        Assert.InRange(player.Position.Y, 2.9f, 3.2f);
        Walk(-2.3f, -3.55f, "bedroom 2's door");
        Open("Door_Bed2", 90f);
        Walk(-4.2f, -3.55f, "bedroom 2's doorway");
        Walk(-4.5f, -2.8f, "bedroom 2");
        Walk(-2.3f, -3.55f, "out of bedroom 2");
        Walk(-2.2f, -0.5f, "the hall");
        Walk(-3.5f, 1f, "the loft");
        Walk(-3.5f, 4f, "the loft's window");
        Assert.InRange(player.Position.Y, 2.9f, 3.2f);
        Walk(-2.2f, -1.1f, "the top of the stairs");
        Walk(-0.95f, -1.1f, "the top of the stairs");
        Walk(-0.95f, 4.6f, "down the stairs");
        Assert.InRange(player.Position.Y, -0.1f, 0.2f);
        Walk(2.7f, 4.6f, "the slider");
        Open("Door_Balcony", 180f);
        Walk(2.7f, 6.8f, "the balcony");
        Assert.InRange(player.Position.Y, -0.1f, 0.2f);
    }

    [Theory]
    [InlineData(2.7f, 6.5f, 180f)]
    [InlineData(6f, 7.2f, -90f)]
    [InlineData(-6f, 7.2f, 90f)]
    [InlineData(6.5f, 7.5f, -135f)]
    public void TheRailingKeepsThePlayerOnTheBalcony(float x, float z, float yaw)
    {
        using var h = Load(out _);
        var player = AddPlayer(h, new Vector2(x, z), yaw);
        h.Hold("move_forward");
        h.Hold("sprint");
        for (var i = 0; i < 12; i++) // run and jump at it for 4 s
        {
            h.Hold("jump");
            h.Run(2);
            h.Release("jump");
            h.Run(18);
        }

        h.Release("sprint");
        h.Release("move_forward");
        h.RunSeconds(1f);
        var p = player.Position; // a jump in the corner may end on top of the railing, which leads nowhere: back down from there
        Assert.True(p.Z < 8f - 0.25f && MathF.Abs(p.X) < 7.2f - 0.25f, $"the player got to {p}");
        Assert.True(h.WalkTo(player, new Vector2(2.7f, 6.5f)), $"stuck at {player.Position}; {h.Blocked}");
        p = player.Position;
        Assert.True(p.Y > -0.1f && p.Y < 0.2f, $"the player got to {p}");
    }

    [Fact]
    public void TheFrontDoorKeepsThePlayerIn()
    {
        using var h = Load(out var apartment);
        var player = AddPlayer(h, new Vector2(5.1f, -4.2f), 0f); // facing the front door (−Z)
        h.Hold("move_forward");
        h.RunSeconds(2f);
        h.Release("move_forward");
        h.Run(2);
        var front = apartment.Doors["Door_Front"];
        Assert.Equal(front, h.Hand.Target);
        Assert.Equal(Verbs.Locked, h.Hand.Verb);
        h.PressInteract();
        Assert.Equal(1, h.World.Read<FrontDoor>(front).Attempts);
        h.Hold("move_forward");
        h.RunSeconds(2f);
        h.Release("move_forward");
        Assert.True(player.Position.Z > -5.5f + 0.25f, $"the player got through the front door to {player.Position}");
    }

    [Fact]
    public void ShutDoorsBlockAndOpenOnesLetThePlayerThrough()
    {
        using var h = Load(out var apartment);
        var player = AddPlayer(h, new Vector2(-0.9f, -3.15f), 90f); // in front of the bathroom door, facing west
        h.Hold("move_forward");
        h.RunSeconds(2f);
        h.Release("move_forward");
        Assert.True(player.Position.X > -1.5f, $"the shut bathroom door let the player through to {player.Position}");
        h.World.Get<Door>(apartment.Doors["Door_Bath"]).IsOpen = true;
        h.RunSeconds(1f);
        h.Hold("move_forward");
        h.RunSeconds(2f);
        h.Release("move_forward");
        Assert.True(player.Position.X < -2.5f, $"the open bathroom door kept the player at {player.Position}");
    }

    // A solid's top must face up and its underside down: a flipped face is culled or lit from the wrong side.
    [Theory]
    [InlineData("Furn_Island")]
    [InlineData("Mezzanine")]
    [InlineData("Decor_Slab")]
    [InlineData("Furn_Counter")]
    [InlineData("Floor")]
    public void SolidsFaceOutwards(string meshName)
    {
        using var h = Load(out var apartment);
        var mesh = MeshOf(h, apartment, meshName);
        var triangles = new List<(Vector3 Normal, float Y)>();
        for (var s = 0; s < mesh.SurfaceCount; s++)
        {
            var surface = mesh.GetSurface(s);
            for (var i = 0; i + 2 < surface.Indices.Length; i += 3)
            {
                var (a, b, c) = (surface.Positions[surface.Indices[i]], surface.Positions[surface.Indices[i + 1]], surface.Positions[surface.Indices[i + 2]]);
                triangles.Add((Vector3.Cross(b - a, c - a), a.Y));
            }
        }

        var top = triangles.Max(t => t.Y);
        var bottom = triangles.Min(t => t.Y);
        foreach (var (normal, y) in triangles)
        {
            if (MathF.Abs(normal.Y) < normal.Length() * 0.9f)
                continue; // only the flat faces say which way is out
            if (y == top)
                Assert.True(normal.Y > 0f, $"{meshName} has a top face pointing down");
            if (y == bottom)
                Assert.True(normal.Y < 0f, $"{meshName} has a bottom face pointing up");
        }
    }

    [Fact]
    public void TheBedsHeadIsAgainstTheWestWall()
    {
        using var h = Load(out var apartment);
        var bounds = MeshOf(h, apartment, "Furn_Bed").Bounds;
        Assert.InRange(bounds.Min.X, -7f, -6.9f);
        Assert.InRange(bounds.Max.X, -4.95f, -4.85f);
    }

    [Fact]
    public void TheRacksLightsBlink()
    {
        using var h = Load(out var apartment);
        Assert.IsType<ShaderMaterial>(h.World.Read<MeshInstance>(apartment.Meshes[Apartment.RackLeds]).Material.Value);
        var surface = MeshOf(h, apartment, Apartment.RackLeds).GetSurface(0);
        Assert.True(surface.Positions.Length / 4 > 200, $"{surface.Positions.Length / 4} lights");
        Assert.Contains(surface.UVs, uv => uv.X >= 1f && uv.X < 2f); // activity
        Assert.Contains(surface.UVs, uv => uv.X >= 3f && uv.X < 4f); // heartbeat
    }

    [Fact]
    public void TheBedIsEmptyByDefault()
    {
        using var h = Load(out var apartment);
        Assert.Null(apartment.Resident);
    }

    [Fact]
    public void SheLiesOnTheBedAndHerIdleLoops()
    {
        using var h = Load(out var apartment, showResident: true);
        Art.Need(NeonResident.BufferPath);
        h.Run(2);
        Entity[] all = [.. apartment.Resident!.All];
        var animated = all.First(e => h.World.Has<Animator>(e));
        var clip = h.World.Read<Animator>(animated).Clip;
        Assert.Equal(NeonResident.IdleClip, clip.Value);
        var place = Places.Under(h.World, animated, default).Origin;
        Assert.InRange(place.X, -6.3f, -5.3f);
        Assert.InRange(place.Z, 1.6f, 3.4f);

        // Her textures and cutouts survive NeonResident's PBR pass.
        var materials = all.Where(e => h.World.Has<MeshInstance>(e))
            .Select(e => h.World.Read<MeshInstance>(e).Mesh.Value!)
            .SelectMany(m => Enumerable.Range(0, m.SurfaceCount).Select(s => m.GetSurface(s)!.Material))
            .OfType<StandardMaterial3D>()
            .ToDictionary(m => m.ResourceName!);
        Assert.NotNull(materials["Skin"].AlbedoTexture);
        Assert.Equal(AlphaMode.Opaque, materials["Skin"].Transparency);
        foreach (var name in (string[])["Hair", "Lingerie", "Stocking", "Eye"])
        {
            Assert.NotNull(materials[name].AlbedoTexture);
            Assert.Equal(AlphaMode.Cutout, materials[name].Transparency);
        }

        Assert.True(materials["Hair"].DoubleSided);

        // She moves, and comes back to where she was when the clip closes.
        var skeleton = all.First(e => h.World.Has<Skeleton>(e));
        var length = h.World.Read<Animator>(animated).Library.Value!.Get(NeonResident.IdleClip)!.Length;
        Assert.Equal(8f, (float)length, 1);
        h.World.Get<Animator>(animated).Paused = true;
        var (start, later, end) = (HeadAt(0), HeadAt(2), HeadAt(length - 0.001));
        Assert.True(Vector3.Distance(start, later) > 0.001f, "the head does not move");
        Assert.True(Vector3.Distance(start, end) < 0.002f, "the loop does not close");

        Vector3 HeadAt(double seconds)
        {
            h.World.Get<Animator>(animated).Seek(seconds);
            h.Run(1);
            var pose = h.World.Resource<Skeletons>().PoseOf(skeleton)!;
            return pose.GlobalOf(pose.FindBone("head")).Origin;
        }
    }
}
