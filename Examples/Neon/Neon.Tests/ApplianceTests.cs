using System.Numerics;
using MainframeEngine;
using MainframeEngine.Ecs;

namespace Neon.Tests;

/// <summary>
/// The apartment's things to use: the shower and its misting glass, the taps, the TV's channels, the stereo, the
/// blinds and their panels, and sitting at the computer, each found and used as the player would (looking at it and
/// pressing <c>interact</c>). Skipped when the model's LFS buffer is not checked out.
/// </summary>
public sealed class ApplianceTests
{
    private static ControllerHarness Load(out Apartment apartment)
    {
        var h = new ControllerHarness(floor: false);
        apartment = h.AddApartment();
        return h;
    }

    /// <summary>A player standing at <paramref name="feet"/> (XZ) looking at <paramref name="target"/>.</summary>
    private static TestPlayer StandLookingAt(ControllerHarness h, Vector2 feet, Vector3 target)
    {
        var player = h.AddPlayer(new Vector3(feet.X, 0f, feet.Y));
        h.RunSeconds(0.3f);
        player.LookAt(target);
        h.Run(2);
        return player;
    }

    private static Vector3 PlaceOf(ControllerHarness h, Entity entity) => h.World.Read<GlobalTransform>(entity).Translation;

    private static bool IsOn(ControllerHarness h, Entity appliance) => h.World.Read<Appliance>(appliance).IsOn;

    private static List<bool> Emitting(ControllerHarness h, Entity appliance)
    {
        var emitting = new List<bool>();
        foreach (var chunk in h.World.Query<ParticleEmitter3D, RunsWith>())
            for (var i = 0; i < chunk.Count; i++)
                if (chunk.ReadColumn<RunsWith>()[i].Appliance == appliance)
                    emitting.Add(chunk.ReadColumn<ParticleEmitter3D>()[i].Emitting);
        return emitting;
    }

    private static void AssertBlinds(ControllerHarness h, Apartment apartment, float openness, string room)
    {
        var blinds = apartment.Blinds.Where(b => b.Key.StartsWith("Blinds_" + room, StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(blinds);
        Assert.All(blinds, b => Assert.Equal(openness, h.World.Read<Blinds>(b.Value).Openness));
    }

    [Fact]
    public void TheShowerValveRunsTheWaterAndMistsTheGlass()
    {
        using var h = Load(out var apartment);
        var shower = apartment.Shower;
        var glass = (StandardMaterial3D)h.World.Read<Shower>(shower).Glass.Value!;
        StandLookingAt(h, new Vector2(-5.0f, -3.4f), new Vector3(-5.25f, 1.15f, -5.44f));
        Assert.Equal(shower, h.Hand.Target);
        Assert.Equal(Verbs.TurnOn, h.Hand.Verb);
        var clear = glass.AlbedoColor.A;
        h.PressInteract();
        Assert.True(IsOn(h, shower));
        Assert.Equal([true, true], Emitting(h, shower)); // the water and the steam
        Assert.Equal(Verbs.TurnOff, h.Hand.Verb);
        h.RunSeconds(10f);
        Assert.True(h.World.Read<Shower>(shower).Mist > 0.4f, $"mist {h.World.Read<Shower>(shower).Mist}");
        Assert.True(glass.AlbedoColor.A > clear);
        h.PressInteract();
        Assert.False(IsOn(h, shower));
        h.RunSeconds(15f);
        Assert.Equal(0f, h.World.Read<Shower>(shower).Mist);
        Assert.Equal(clear, glass.AlbedoColor.A);
    }

    [Fact]
    public void TheKitchenTapRuns()
    {
        using var h = Load(out var apartment);
        var tap = apartment.Taps["Kitchen"];
        StandLookingAt(h, new Vector2(1.7f, -4.3f), PlaceOf(h, tap));
        h.PressInteract();
        Assert.True(IsOn(h, tap));
        Assert.Equal([true], Emitting(h, tap));
        h.PressInteract();
        Assert.False(IsOn(h, tap));
        Assert.Equal([false], Emitting(h, tap));
    }

    [Fact]
    public void TheTvFlipsThroughItsChannelsThenTurnsOff()
    {
        using var h = Load(out var apartment);
        var tv = apartment.Tv;
        var screen = (StandardMaterial3D)h.World.Read<Tv>(tv).Screen.Value!;
        StandLookingAt(h, new Vector2(5.7f, 2.0f), new Vector3(6.9f, 1.5f, 2.0f));
        Assert.Equal(Verbs.TurnOn, h.Hand.Verb);
        h.PressInteract();
        Assert.True(IsOn(h, tv));
        Assert.True(screen.EmissionEnergy > 0f);
        for (var channel = 0; channel < 3; channel++)
        {
            Assert.Equal(channel, h.World.Read<Tv>(tv).Channel);
            Assert.Equal(channel < 2 ? Verbs.NextChannel : Verbs.TurnOff, h.Hand.Verb);
            h.PressInteract();
        }

        Assert.False(IsOn(h, tv));
        Assert.Equal(0f, screen.EmissionEnergy);
    }

    [Fact]
    public void TheStereoPlaysSkipsAndStops()
    {
        using var h = Load(out var apartment);
        var stereo = apartment.Stereo;
        StandLookingAt(h, new Vector2(5.9f, 1.6f), PlaceOf(h, stereo));
        Assert.Equal(Verbs.PlayMusic, h.Hand.Verb);
        h.PressInteract();
        Assert.Equal((true, 0), (IsOn(h, stereo), h.World.Read<Stereo>(stereo).Track));
        Assert.Equal(Verbs.NextTrack, h.Hand.Verb);
        h.PressInteract();
        Assert.Equal((true, 1), (IsOn(h, stereo), h.World.Read<Stereo>(stereo).Track));
        Assert.Equal(Verbs.StopMusic, h.Hand.Verb);
        h.PressInteract();
        Assert.False(IsOn(h, stereo));
        h.World.Get<Stereo>(stereo).Play(ref h.World.Get<Appliance>(stereo), 1);
        Assert.Equal((true, 1), (IsOn(h, stereo), h.World.Read<Stereo>(stereo).Track));
    }

    [Fact]
    public void TheLivingRoomPanelClosesAndOpensItsBlinds()
    {
        using var h = Load(out var apartment);
        var panel = apartment.BlindsPanels["Living"];
        Assert.Equal(3, apartment.Blinds.Values.Count(b => h.World.Read<Blinds>(b).Panel == panel));
        AssertBlinds(h, apartment, 1f, "");
        StandLookingAt(h, new Vector2(1.6f, 4.6f), PlaceOf(h, panel));
        Assert.Equal(Verbs.CloseBlinds, h.Hand.Verb);
        h.PressInteract();
        h.RunSeconds(4f);
        AssertBlinds(h, apartment, 0f, "Living");
        AssertBlinds(h, apartment, 1f, "Computer"); // another room's
        Assert.Equal(Verbs.OpenBlinds, h.Hand.Verb);
        h.PressInteract();
        h.RunSeconds(4f);
        AssertBlinds(h, apartment, 1f, "Living");
    }

    [Fact]
    public void SittingAtTheComputerLocksTheBodyAndStandingUpPutsItBack()
    {
        using var h = Load(out var apartment);
        var seat = apartment.Seat;
        var at = PlaceOf(h, seat);
        var player = StandLookingAt(h, new Vector2(-4.0f, 2.0f), new Vector3(-5.2f, 0.7f, 2.0f));
        var start = player.Position;
        Assert.Equal(Verbs.Sit, h.Hand.Verb);
        h.PressInteract();
        Assert.True(h.World.Read<Chair>(seat).IsSeated);
        Assert.True(player.Walker.Locked);
        h.RunSeconds(1f);
        Assert.True(MathF.Abs(player.Position.X - at.X) < 0.01f);
        Assert.Equal(h.World.Read<Chair>(seat).EyeHeight, player.HeadHeight, 2);
        Assert.True(h.Hand.Target.IsNull); // no prompt while seated
        h.Hold("move_forward");
        h.RunSeconds(0.5f);
        h.Release("move_forward");
        Assert.True(MathF.Abs(player.Position.X - at.X) < 0.01f); // seated: no walking off

        h.PressInteract(); // E types into the computer while seated
        Assert.True(h.World.Read<Chair>(seat).IsSeated);
        h.Hold("pause");
        h.Run(1);
        h.Release("pause");
        h.Run(1);
        Assert.False(h.World.Read<Chair>(seat).IsSeated);
        h.RunSeconds(1f);
        Assert.False(player.Walker.Locked);
        Assert.True(Vector3.Distance(player.Position, start) < 0.05f);
    }

    [Fact]
    public void TheBalconyChairsFaceTheCityAndCanBeSatIn()
    {
        using var h = Load(out var apartment);
        Assert.Equal(2, apartment.BalconyChairs.Count);
        foreach (var balconyChair in apartment.BalconyChairs)
            Assert.True(Places.Forward(h.World.Read<GlobalTransform>(balconyChair)).Z > 0.99f, "the chair faces away from the city"); // the city is +Z

        var chair = apartment.BalconyChairs[0];
        var at = PlaceOf(h, chair);
        var player = StandLookingAt(h, new Vector2(at.X, 5.6f), at + new Vector3(0f, 0.5f, 0f));
        var start = player.Position;
        Assert.Equal(Verbs.Sit, h.Hand.Verb);
        h.PressInteract();
        Assert.True(h.World.Read<Chair>(chair).IsSeated);
        Assert.True(player.Walker.Locked);
        h.RunSeconds(1f);
        Assert.True(Vector3.Distance(player.Position, at with { Y = player.Position.Y }) < 0.01f);
        Assert.Equal(h.World.Read<Chair>(chair).EyeHeight, player.HeadHeight, 2);
        Assert.True(MathF.Cos(player.Walker.Yaw) < -0.99f, "seated, the view does not face the city"); // yaw 180 looks at +Z
        Assert.Equal(h.World.Read<Chair>(chair).LookPitch, player.Walker.PitchDegrees, 1);

        h.PressInteract(); // nothing takes the keyboard out here: E stands up
        h.Run(1);
        Assert.False(h.World.Read<Chair>(chair).IsSeated);
        h.RunSeconds(1f);
        Assert.False(player.Walker.Locked);
        Assert.True(Vector3.Distance(player.Position, start) < 0.05f);
    }

    [Fact]
    public void SeatedTypingRunsTerminalCommandsOnTheApartment()
    {
        using var h = Load(out var apartment);
        var computer = h.World.Resource<Computer>();
        Assert.Equal(6, apartment.MonitorScreens.Count);
        Assert.All(apartment.MonitorScreens, s => Assert.NotNull(s.EmissionTexture));
        StandLookingAt(h, new Vector2(-4.0f, 2.0f), new Vector3(-5.2f, 0.7f, 2.0f));
        h.PressInteract();
        Assert.True(h.World.Read<Chair>(apartment.Seat).IsSeated);

        void Type(string text)
        {
            foreach (var c in text)
                h.Tree.PushInput(new InputEventText { Character = c });
            h.Tree.PushInput(new InputEventKey { Key = Silk.NET.Input.Key.Enter, Pressed = true });
            h.Run(2);
        }

        Type("lights living off");
        Assert.False(IsOn(h, apartment.Switches["Living"]));
        Type("music play");
        Assert.True(IsOn(h, apartment.Stereo));
        Type("blinds close");
        Assert.All(apartment.BlindsPanels.Values, p => Assert.False(IsOn(h, p)));
        Type("tv on");
        Assert.True(IsOn(h, apartment.Tv));
        Assert.NotNull(((StandardMaterial3D)h.World.Read<Tv>(apartment.Tv).Screen.Value!).EmissionTexture);
        Assert.Contains(computer.Terminal.Lines, l => l.Contains("living lights off", StringComparison.Ordinal));
        Type("exit");
        Assert.False(h.World.Read<Chair>(apartment.Seat).IsSeated);
    }

    [Fact]
    public void RunningEverythingAllocatesNothingPerFrame()
    {
        using var h = Load(out var apartment);
        h.AddPlayer(new Vector3(2f, 0f, 2f));
        foreach (var appliance in (Entity[])[apartment.Shower, apartment.Taps["Kitchen"], apartment.Tv, apartment.Stereo])
            h.World.Get<Appliance>(appliance).IsOn = true;
        h.World.Get<Appliance>(apartment.BlindsPanels["Living"]).IsOn = false;
        h.RunSeconds(8f);
        // The smallest of a few windows (a stray runtime allocation in one window is not the game's).
        var smallest = long.MaxValue;
        for (var i = 0; i < 5; i++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            h.Run(30);
            smallest = Math.Min(smallest, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        Assert.Equal(0, smallest);
    }
}
