using MainframeEngine;
using MainframeEngine.Ecs;

namespace Neon.Tests;

public sealed class ProjectTests
{
    private const string ScenePath = "Assets/Scenes/neon.mfscene";

    private static ProjectSettings Load() => ProjectSettings.Load(Path.Combine(AppContext.BaseDirectory, "project.mfproj"));

    [Fact]
    public void ProjectFileNamesTheNeonScene()
    {
        var settings = Load();
        Assert.Equal("Neon Demo", settings.Name);
        Assert.Equal("Neon Demo", settings.ToEngineOptions().GameName);
        Assert.Equal(ScenePath, settings.MainScene);
        Assert.True(File.Exists(Path.Combine(AppContext.BaseDirectory, settings.MainScene!)));
        Assert.Equal(AntiAliasing.Taa, settings.Rendering.AntiAliasing);
    }

    [Theory]
    [InlineData("move_forward")]
    [InlineData("move_back")]
    [InlineData("move_left")]
    [InlineData("move_right")]
    [InlineData("jump")]
    [InlineData("sprint")]
    [InlineData("crouch")]
    [InlineData("interact")]
    [InlineData("pause")]
    [InlineData("photo")]
    public void KeyboardActionsHaveAKey(string action) =>
        Assert.Contains(Load().Input.GetAction(action)!.Bindings, b => b.Kind == InputBindingKind.Key);

    [Theory]
    [InlineData("move_forward")]
    [InlineData("move_left")]
    [InlineData("look_left")]
    [InlineData("look_up")]
    [InlineData("jump")]
    [InlineData("sprint_toggle")]
    [InlineData("crouch_toggle")]
    [InlineData("interact")]
    [InlineData("pause")]
    [InlineData("photo")]
    public void GamepadActionsHaveAPadBinding(string action) =>
        Assert.Contains(Load().Input.GetAction(action)!.Bindings, b => b.Kind is InputBindingKind.GamepadButton or InputBindingKind.GamepadAxis);

    [Fact]
    public void ThereIsNoWading() => Assert.Null(Load().Input.GetAction("wade"));

    [Fact]
    public void SceneHasTheMoonTheNightTheCityTheApartmentThePlayerAndTheSafetyNet()
    {
        using var world = new World();
        var scene = EntityScene.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, ScenePath)));
        var entities = scene.Spawn(world);
        Assert.True(world.Has<DirectionalLightSource>(entities["Moon"]));
        Assert.Equal(1, world.Query<DirectionalLightSource>().EntityCount); // the sky's sun
        Assert.Equal(0, world.Query<OmniLightSource>().EntityCount); // the apartment brings its own, the city has none
        Assert.Equal(CityLayout.DefaultSeed, world.Read<NeonCity>(entities["City"]).Seed);
        Assert.False(world.Read<NeonApartment>(entities["Apartment"]).ShowResident);
        Assert.True(world.Has<NeonAudio>(entities["Audio"]));
        Assert.True(world.Has<LightProbes>(entities["Lighting"]));
        Assert.False(world.Read<LightProbeBake>(entities["Lighting"]).WhenStale); // the committed bake is what the game shows

        var player = entities["Player"];
        Assert.True(world.Has<FirstPersonController>(player) && world.Has<Character3D>(player));
        Assert.Equal(1, world.Query<CameraView>().EntityCount);
        Assert.True(world.Read<CameraView>(entities["Camera"]).Far >= CityLayout.SkylineRadii[^1] + 100f);
        var net = entities["FallSafety"];
        Assert.Equal(world.Read<LocalTransform>(player).Translation, world.Read<FallSafety>(net).RespawnPosition);
        Assert.True(world.Has<Trigger3D>(net) && world.Has<Collider3D>(net));

        var environment = scene.Environment!;
        Assert.Equal(SkyEnvironmentType.Procedural, environment.Sky!.Mode);
        Assert.True(environment.Sky.SkyColor.Length() < 0.1f, "not a night sky");
        Assert.True(environment.Sky.HorizonColor.X > environment.Sky.SkyColor.X * 5f, "no glow at the horizon");
        Assert.True(environment.FogEnabled);
        Assert.Equal(NeonLook.ProfilePath, environment.PostProcess!.ResourcePath); // the look is a file that edit mode tunes
        Assert.Equal(NeonLook.LensPath, environment.CameraAttributes!.ResourcePath);
        Assert.True(environment.PostProcess.GlowEnabled);
        Assert.Equal(Tonemapper.Agx, environment.PostProcess.Tonemapper);
    }

    [Fact]
    public void TheViewFlagParses()
    {
        Assert.Equal((new System.Numerics.Vector3(1f, 3f, -2.5f), 90f, -10f), NeonDev.ParseView("1,3,-2.5,90,-10"));
        Assert.Equal(0f, NeonDev.ParseView("1,0,2,180")!.Value.Pitch);
        Assert.Null(NeonDev.ParseView("1,2,3"));
        Assert.Null(NeonDev.ParseView("1,2,x,4"));
    }
}
