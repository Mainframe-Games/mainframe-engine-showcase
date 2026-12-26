using System.Numerics;
using MainframeEngine;
using MainframeEngine.Ecs;
using Silk.NET.Input;

namespace Neon.Tests;

/// <summary>A plain <see cref="INeonDisplay"/>: the renderer switches without a GPU.</summary>
internal sealed class FakeDisplay : INeonDisplay
{
    public AntiAliasing AntiAliasing { get; set; } = AntiAliasing.Taa;

    public Scaling3DMode Scaling3DMode { get; set; } = Scaling3DMode.Taau;

    public float Scaling3DScale { get; set; } = 1f;

    public float TaaSharpness { get; set; } = 0.25f;
}

/// <summary>The parts of Neon's scene the menu acts on, with Neon's look.</summary>
internal static class MenuScene
{
    public static void AddTo(World world)
    {
        world.SetResource(new SceneEnvironment
        {
            FogEnabled = true,
            FogDensity = 0.0026f,
            FogHeightDensity = 0.012f,
            VolumetricFogDensity = 0.004f,
            PostProcess = NeonLook.CreateProfile(), // its own: the loaded files are shared between tests
            CameraAttributes = NeonLook.CreateLens(),
        });
        world.Spawn(new LocalTransform(), new DirectionalLightSource { ShadowMaxDistance = 40f });
        world.Spawn(new LocalTransform(), new LightProbes { Energy = 1.5f });
    }

    /// <summary>What the options act on, in a world with every target they need but the city.</summary>
    public static NeonWorld World(UserSettings? user = null)
    {
        var world = new World();
        world.SetResource(new RainDensity());
        world.SetResource<City>(null!);
        world.SetResource<CityTraffic>(null!);
        world.SetResource<Apartment>(null!);
        world.Spawn(new FpsHud());
        world.Spawn(new LocalTransform(), new FirstPersonController());
        AddTo(world);
        var options = new NeonWorld(world, new FakeDisplay(), user ?? new UserSettings(new ConfigFile()));
        options.Capture();
        return options;
    }
}

/// <summary>The pause menu's settings model: the option table, defaults, clamping, presets and persistence.</summary>
public sealed class NeonOptionsTests
{
    [Fact]
    public void EveryOptionHasAUniqueKeyAPageAndAValidRange()
    {
        var world = MenuScene.World();
        Assert.Equal(NeonOptions.All.Length, NeonOptions.All.Select(o => o.Key).Distinct().Count());
        foreach (var option in NeonOptions.All)
        {
            Assert.Contains(option.Page, NeonMenu.Pages);
            Assert.Matches("^[a-z_0-9]+$", option.Key);
            Assert.Same(option, NeonOptions.Find(option.Key));
            if (option.Kind == NeonOptionKind.Slider)
                Assert.True(option.Max > option.Min, option.Key);
            if (option.Kind is NeonOptionKind.Choice or NeonOptionKind.Stepper)
                Assert.True(option.ChoicesIn(world).Length >= 2, option.Key);
        }

        Assert.Null(NeonOptions.Find("nope"));
        foreach (var page in NeonMenu.Pages)
            Assert.NotEmpty(NeonOptions.OnPage(page));
        Assert.True(NeonOptions.All.Length >= 45, $"{NeonOptions.All.Length} options");
    }

    [Fact]
    public void ThePresetsSetOnlyRealOptionsAndReadBack()
    {
        var world = MenuScene.World();
        var preset = NeonOptions.Find("preset")!;
        Assert.Equal(NeonOptions.Presets.Length, preset.Choices.Length - 1); // and Custom
        for (var i = 0; i < NeonOptions.Presets.Length; i++)
        {
            foreach (var (key, _) in NeonOptions.Presets[i].Values)
                Assert.NotNull(NeonOptions.Find(key));
            Assert.Equal(preset.Choices[i], NeonOptions.Presets[i].Name);
        }

        // Off-tree the city and apartment are missing, so what they own cannot match; the display options still apply.
        world.ApplyPreset(0);
        Assert.Equal(AntiAliasing.Fxaa, world.Display!.AntiAliasing);
        Assert.Equal(0.6f, world.RenderScale);
        Assert.Equal(Scaling3DMode.Fsr, world.Display.Scaling3DMode);
        Assert.False(world.Profile!.SsaoEnabled);
        world.ApplyPreset(99); // "Custom" changes nothing
        Assert.Equal(AntiAliasing.Fxaa, world.Display.AntiAliasing);
    }

    [Fact]
    public void ClampSnapsSlidersAndKeepsChoicesInRange()
    {
        var world = MenuScene.World();
        var scale = NeonOptions.Find("render_scale")!;
        Assert.Equal(0.75f, scale.Clamp(world, 0.76f));
        Assert.Equal(0.5f, scale.Clamp(world, 0.1f));
        Assert.Equal(0.5f, scale.Clamp(world, float.NaN));
        Assert.Equal(1f, NeonOptions.Find("ssao")!.Clamp(world, 0.7f));
        Assert.Equal(2f, NeonOptions.Find("aa")!.Clamp(world, 9f));
        var fps = NeonOptions.Find("max_fps")!;
        Assert.Equal(7f, fps.Clamp(world, 40f));
        Assert.Equal(0f, fps.Clamp(world, -3f));
    }

    [Fact]
    public void ReadoutsDescribeTheValue()
    {
        var world = MenuScene.World();
        Assert.Equal("75 %", NeonOptions.Find("render_scale")!.Describe(world, 0.75f));
        Assert.Equal("+0.5 EV", NeonOptions.Find("exposure")!.Describe(world, 0.5f));
        Assert.Equal("0.0 EV", NeonOptions.Find("exposure")!.Describe(world, 0.01f));
        Assert.Equal("On", NeonOptions.Find("ssao")!.Describe(world, 1f));
        Assert.Equal("FXAA", NeonOptions.Find("aa")!.Describe(world, 1f));
        Assert.Equal("144", NeonOptions.Find("max_fps")!.Describe(world, 5f));
        Assert.Equal("1920 × 1080", NeonOptions.Find("resolution")!.Describe(world, world.WindowSizeIndex));
    }

    [Fact]
    public void TheGrainIsGoneFromNeonsLookAndTheRainIsLight()
    {
        Assert.Equal(0f, NeonLook.CreateLens().FilmGrainIntensity);
        var lens = Path.Combine(AppContext.BaseDirectory, NeonLook.LensPath);
        Assert.DoesNotContain("FilmGrain", File.ReadAllText(lens), StringComparison.Ordinal);
        var world = MenuScene.World();
        Assert.Equal(0f, world.DefaultOf(NeonOptions.Find("grain")!));
        Assert.Equal(NeonRain.DefaultDensity, world.Value(NeonOptions.Find("rain")!));
        Assert.True(NeonRain.DefaultDensity < 0.5f);
    }

    [Fact]
    public void DefaultsAreTheScenesOwnValues()
    {
        var world = MenuScene.World();
        Assert.Equal(2f, world.DefaultOf(NeonOptions.Find("upscaling")!)); // native
        Assert.Equal(1f, world.DefaultOf(NeonOptions.Find("haze")!)); // 100 % of the look
        Assert.Equal(1f, world.DefaultOf(NeonOptions.Find("glow")!));
        Assert.Equal(0f, world.DefaultOf(NeonOptions.Find("exposure")!));
        Assert.Equal(40f, world.DefaultOf(NeonOptions.Find("moon_distance")!));
        Assert.Equal(90f, world.DefaultOf(NeonOptions.Find("fov")!));
    }

    [Fact]
    public void EveryOptionReadsBackWhatWasApplied()
    {
        var world = MenuScene.World();
        foreach (var option in NeonOptions.All)
        {
            if (option.Store == NeonOptionStore.Derived || option.Page == NeonOptions.Graphics && option.Group is "City" or "Weather" && option.Key is not ("haze" or "street_haze" or "volumetric_fog" or "volumetric_density"))
                continue; // the city's own options need a built city (CityMenuTests)
            float[] values = option.Kind switch
            {
                NeonOptionKind.Toggle => [0f, 1f, 0f],
                NeonOptionKind.Choice or NeonOptionKind.Stepper => Enumerable.Range(0, option.ChoicesIn(world).Length).Select(i => (float)i).Reverse().ToArray(),
                _ => [option.Min, option.Max, option.Min + 0.4f * (option.Max - option.Min)],
            };
            foreach (var value in values)
            {
                var applied = world.Apply(option, value);
                Assert.Equal(option.Clamp(world, value), applied);
                Assert.True(MathF.Abs(applied - world.Value(option)) <= MathF.Max(option.Step, 1e-3f) * 0.51f,
                    $"{option.Key}: applied {applied}, read back {world.Value(option)}");
            }
        }
    }

    [Fact]
    public void DlssIsAChoiceAndNativeTurnsItOff()
    {
        var world = MenuScene.World();
        var display = world.Display!;
        var upscaling = NeonOptions.Find("upscaling")!;
        Assert.Equal("DLSS", upscaling.Choices[3]);

        world.Apply(upscaling, 3);
        world.Apply(NeonOptions.Find("render_scale")!, 0.65f);
        Assert.Equal((Scaling3DMode.Dlss, 0.65f), (display.Scaling3DMode, display.Scaling3DScale));

        // At 100 % DLSS stays on, as DLAA; native is without it.
        world.Apply(NeonOptions.Find("render_scale")!, 1f);
        Assert.Equal((Scaling3DMode.Dlss, 1f), (display.Scaling3DMode, display.Scaling3DScale));
        world.Apply(upscaling, 2);
        Assert.Equal((Scaling3DMode.Taau, 1f), (display.Scaling3DMode, display.Scaling3DScale));

        // A project that starts with DLSS shows it in the row.
        display.Scaling3DMode = Scaling3DMode.Dlss;
        world.CaptureBaselines();
        Assert.Equal(3f, world.Value(upscaling));
    }

    [Theory]
    [InlineData(Scaling3DMode.Dlss, 0.75f, "DLSS")]
    [InlineData(Scaling3DMode.Dlss, 1f, "DLAA")]
    [InlineData(Scaling3DMode.Taau, 0.75f, "TAAU")]
    [InlineData(Scaling3DMode.Taau, 1f, "Native")]
    public void TheReadoutNamesWhatRuns(Scaling3DMode active, float scale, string name) =>
        Assert.Equal(name, RendererDisplay.UpscalerName(active, scale));

    [Fact]
    public void OptionsSetTheEnginesRuntimeProperties()
    {
        var world = MenuScene.World();
        var display = (FakeDisplay)world.Display!;
        var env = world.Environment!;
        var profile = world.Profile!;
        var lens = world.Lens!;

        void Set(string key, float value) => world.Apply(NeonOptions.Find(key)!, value);

        Set("upscaling", 1);
        Set("render_scale", 0.6f);
        Assert.Equal((Scaling3DMode.Fsr, 0.6f), (display.Scaling3DMode, display.Scaling3DScale));
        Set("upscaling", 2);
        Assert.Equal(1f, display.Scaling3DScale);
        Set("aa", 1);
        Assert.Equal(AntiAliasing.Fxaa, display.AntiAliasing);
        Set("sharpen", 0.5f);
        Assert.Equal(0.5f, display.TaaSharpness);

        Set("haze", 2f);
        Assert.Equal(0.0052f, env.FogDensity, 6);
        Set("street_haze", 0f);
        Assert.Equal(0f, env.FogHeightDensity);
        Set("volumetric_fog", 1);
        Assert.True(env.VolumetricFogEnabled);

        Set("ssao", 0);
        Assert.False(profile.SsaoEnabled);
        Set("tonemapper", 1);
        Assert.Equal(Tonemapper.GodotAces, profile.Tonemapper);
        Set("exposure", 1f);
        Assert.Equal(2.2f, profile.TonemapExposure, 4);
        Set("glow", 0f);
        Assert.False(profile.GlowEnabled);
        Set("glow", 2f);
        Assert.True(profile.GlowEnabled);
        Assert.Equal(1.1f, profile.GlowIntensity, 4);
        Set("glow_threshold", 3f);
        Assert.Equal(3f, profile.GlowHdrThreshold);

        Set("dof", 1);
        Set("dof_distance", 20f);
        Assert.True(lens.DofBlurFarEnabled);
        Assert.Equal(20f, lens.DofBlurFarDistance);
        Set("aberration", 0.5f);
        Assert.Equal(2f, lens.ChromaticAberrationIntensity, 4);
        Set("grain", 0.5f);
        Assert.Equal(0.05f, lens.FilmGrainIntensity, 4);

        Set("fps", 0);
        Assert.False(world.Fps.Shown);
        Set("fov", 100f);
        Assert.Equal(100f, world.Player.HorizontalFov);
        Set("sensitivity", 0.3f);
        Assert.Equal(0.3f, world.Player.MouseSensitivity);
        Set("head_bob", 0);
        Assert.False(world.Player.HeadBob);
    }

    [Fact]
    public void OnlyChangedSceneOptionsAreStoredAndResetRestoresThePage()
    {
        var world = MenuScene.World();
        var config = world.User!.Config;
        world.Apply(NeonOptions.Find("ssao")!, 0f);
        world.Apply(NeonOptions.Find("haze")!, 1f); // its default: nothing to store
        Assert.Equal(["ssao"], config.GetSectionKeys(NeonWorld.Section));

        world.Apply(NeonOptions.Find("ssao")!, 1f);
        Assert.Empty(config.GetSectionKeys(NeonWorld.Section));

        world.Apply(NeonOptions.Find("exposure")!, -1f);
        world.Apply(NeonOptions.Find("bounce")!, 3f);
        world.Reset(NeonOptions.Camera);
        Assert.Equal(1.1f, world.Profile!.TonemapExposure, 4);
        Assert.Equal(3f, world.Probes.Energy); // another page
    }

    [Fact]
    public void SavedOptionsApplyAtStartAndUnknownKeysAreDropped()
    {
        var path = Path.Combine(Directory.CreateTempSubdirectory("neon-menu").FullName, "settings.json");
        var user = new UserSettings(new ConfigFile());
        var world = MenuScene.World(user);
        world.Apply(NeonOptions.Find("tonemapper")!, 1f);
        world.Apply(NeonOptions.Find("haze")!, 0.5f);
        user.Config.SetValue(NeonWorld.Section, "removed_option", 3.0); // from an older build
        user.Config.SetValue(NeonWorld.Section, "render_scale", 9.0);   // hand-edited
        user.Config.Save(path);

        var fresh = MenuScene.World(UserSettings.Load(path));
        fresh.ApplySaved();
        Assert.Equal(Tonemapper.GodotAces, fresh.Profile!.Tonemapper);
        Assert.Equal(0.0013f, fresh.Environment!.FogDensity, 6);
        Assert.Equal(1f, fresh.RenderScale);
        Assert.DoesNotContain("removed_option", fresh.User!.Config.GetSectionKeys(NeonWorld.Section));
        Assert.Equal(1f, fresh.DefaultOf(NeonOptions.Find("haze")!)); // the defaults are still the scene's
    }

    // Reference-resolution scaling scales dp with the window: a px length (or a px media query) would not follow.
    [Fact]
    public void TheStyleSheetsAreAuthoredInDpAndTheDocumentUsesDataClassHidden()
    {
        var ui = Path.Combine(AppContext.BaseDirectory, "Assets", "UI");
        foreach (var sheet in (ReadOnlySpan<string>)["menu.rcss", "keys.rcss"])
            Assert.DoesNotMatch(@"\d+(\.\d+)?px\b", File.ReadAllText(Path.Combine(ui, sheet)));
        var rml = NeonMenu.BuildRml();
        Assert.DoesNotContain("data-visible", rml, StringComparison.Ordinal); // RmlUi's keeps the space
        foreach (var option in NeonOptions.All)
            Assert.Contains("id=\"opt-" + option.Key + "\"", rml, StringComparison.Ordinal);
        Assert.Equal(rml.ReplaceLineEndings(), File.ReadAllText(Path.Combine(AppContext.BaseDirectory, NeonMenu.Source)).ReplaceLineEndings()); // else: Neon.Desktop --write-menu Assets/UI/menu.rml
        Assert.True(File.Exists(Path.Combine(AppContext.BaseDirectory, NeonMenu.KeysSource)));
    }
}

/// <summary>The city's options, on a built city.</summary>
public sealed class CityMenuTests
{
    [Fact]
    public void TheCitysOptionsReachItsShadersAndParts()
    {
        Art.Need(CityKit.TowersBufferPath);
        using var h = new ControllerHarness(floor: false);
        MenuScene.AddTo(h.World);
        h.World.Spawn(new LocalTransform(), default(GlobalTransform), new NeonCity { Rain = false, Traffic = false });
        h.Run(1);
        var city = h.World.Resource<City>();
        var world = new NeonWorld(h.World, new FakeDisplay(), new UserSettings(new ConfigFile()));
        world.Capture();
        void Set(string key, float value) => world.Apply(NeonOptions.Find(key)!, value);

        Assert.True(city.Crowd && city.Holograms);
        Set("city_detail", 0f);
        Set("city_lights", 0.5f);
        Set("neon", 1.5f);
        Set("reflections", 0.25f);
        Set("crowd", 0f);
        Set("holograms", 0f);
        Set("puddles", 0f);
        Assert.False(city.Detail);
        Assert.Equal(0.5f, city.LitWindows);
        Assert.Equal(1.5f, city.NeonBrightness);
        Assert.Equal(0.25f, city.StreetReflections);
        Assert.False(city.Crowd);
        Assert.False(h.World.Read<MultiMeshInstance>(city.Parts["Crowd"]).Visible);
        Assert.False(city.Holograms);
        Assert.False(h.World.Read<MultiMeshInstance>(city.Parts["HologramKoi"]).Visible);
        Assert.False(city.PuddleReflections);
        foreach (var material in city.FacadeMaterials)
            Assert.Equal(0.5f, (float)material.GetShaderParameter("lit_scale")!);
    }
}

/// <summary>The menu document over a headless UI server: Escape, the pages, clicks and sliders reach the game.</summary>
[Collection(MenuCollection.Name)]
public sealed class NeonMenuTests
{
    private sealed class MenuHarness : IDisposable
    {
        public MenuHarness(Vector2 viewport, bool persist = false)
        {
            H = new ControllerHarness(uiViewport: viewport);
            MenuScene.AddTo(H.World);
            Player = H.AddPlayer();
            Player.Controller.CaptureMouse = true;
            FpsHudSystems.Spawn(H.World, shown: false);
            SettingsPath = Path.Combine(Directory.CreateTempSubdirectory("neon-menu").FullName, "settings.json");
            World = new NeonWorld(H.World, new FakeDisplay(), UserSettings.Load(SettingsPath));
            World.Capture();
            Menu = new NeonMenu(H.Tree, World, persist);
            H.World.SetResource(Menu);
            H.Run(2);
        }

        public ControllerHarness H { get; }
        public TestPlayer Player { get; }
        public NeonWorld World { get; }
        public NeonMenu Menu { get; }
        public string SettingsPath { get; }

        /// <summary>The menu's document.</summary>
        public UiView View => H.World.Resource<UiPages>().ViewOf(Menu.Entity)!;

        public bool Shown => H.World.Read<UiPage>(Menu.Entity).Visible;

        public void Key(Key key, bool pressed) => H.Tree.PushInput(new InputEventKey { Key = key, Pressed = pressed });

        public void Tap(Key key)
        {
            Key(key, true);
            H.Run(1);
            Key(key, false);
            H.Run(1);
        }

        public void Dispose() => H.Dispose();
    }

    [Fact]
    public void EscapeOpensTheMenuStopsThePlayerAndClosesItAgain()
    {
        using var m = new MenuHarness(new Vector2(1920, 1080));
        Assert.False(m.Menu.IsOpen);
        Assert.False(m.Shown);
        m.H.Input.MouseMode = MouseMode.Captured;

        m.Tap(Key.Escape);
        Assert.True(m.Menu.IsOpen);
        Assert.True(m.Shown);
        Assert.True(m.View.IsLoaded);
        Assert.Equal(MouseMode.Visible, m.H.Input.MouseMode);
        Assert.False(m.H.Control.Enabled);
        var feet = m.Player.Position;
        m.H.Hold("move_forward");
        m.H.Run(30);
        m.H.Release("move_forward");
        Assert.Equal(feet, m.Player.Position);

        m.Tap(Key.Escape);
        Assert.False(m.Menu.IsOpen);
        Assert.Equal(MouseMode.Captured, m.H.Input.MouseMode); // the player's pause did not release it again
        Assert.True(m.H.Control.Enabled);

        // Gamepad: Start opens, B closes.
        m.H.Tree.PushInput(new InputEventGamepadButton { Button = ButtonName.Start, Pressed = true });
        m.H.Tree.PushInput(new InputEventGamepadButton { Button = ButtonName.Start, Pressed = false });
        m.H.Run(1);
        Assert.True(m.Menu.IsOpen);
        m.H.Tree.PushInput(new InputEventGamepadButton { Button = ButtonName.B, Pressed = true });
        m.H.Run(1);
        Assert.False(m.Menu.IsOpen);
    }

    [Fact]
    public void EscapeDoesNotOpenItWhileThePlayerIsSeated()
    {
        using var m = new MenuHarness(new Vector2(1280, 720));
        m.Player.Walker.Locked = true; // seated: Esc stands up instead
        m.Tap(Key.Escape);
        Assert.False(m.Menu.IsOpen);
        m.Player.Walker.Locked = false;
        m.Tap(Key.Escape);
        Assert.True(m.Menu.IsOpen);
    }

    [Fact]
    public void ThePagesShowTheirRowsAndClicksApplyOptions()
    {
        using var m = new MenuHarness(new Vector2(1920, 1080), persist: true);
        m.Menu.Open(NeonOptions.Graphics);
        m.H.Run(2);
        foreach (var option in NeonOptions.All)
            Assert.True(m.View.GetElementById("opt-" + option.Key) is { IsValid: true }, option.Key);
        m.Menu.ShowPage("nope");
        Assert.Equal(NeonOptions.Graphics, m.Menu.Page);

        // A segmented choice (ACES), a switch, a slider with its readout, a stepper.
        m.View.QuerySelector("#opt-tonemapper .seg button:nth-child(2)")!.PerformClick();
        m.View.QuerySelector("#opt-ssao .seg button:nth-child(1)")!.PerformClick();
        m.View.QuerySelector("#opt-moon_distance input")!.Value = "60";
        var fps = m.World.Value(NeonOptions.Find("max_fps")!);
        m.View.QuerySelector("#opt-max_fps button:last-child")!.PerformClick();
        m.H.Run(2);
        Assert.Equal(Tonemapper.GodotAces, m.World.Profile!.Tonemapper);
        Assert.True(m.View.QuerySelector("#opt-tonemapper .seg button:nth-child(2)")!.IsClassSet("on"));
        Assert.False(m.World.Profile.SsaoEnabled);
        Assert.Equal(60f, m.World.Moon.ShadowMaxDistance);
        Assert.Contains("60 m", m.View.QuerySelector("#opt-moon_distance .opt-val")!.InnerRml, StringComparison.Ordinal);
        Assert.Equal(fps + 1f, m.World.Value(NeonOptions.Find("max_fps")!));

        // The pages switch; Reset restores the page.
        m.View.GetElementById("nav-audio")!.PerformClick();
        m.H.Run(2);
        Assert.Equal(NeonOptions.Audio, m.Menu.Page);
        m.View.GetElementById("nav-graphics")!.PerformClick();
        m.H.Run(2);
        m.View.GetElementById("reset")!.PerformClick();
        m.H.Run(2);
        Assert.True(m.World.Profile.SsaoEnabled);
        Assert.Equal(40f, m.World.Moon.ShadowMaxDistance);

        // Closing saves (once).
        m.View.GetElementById("resume")!.PerformClick();
        m.H.Run(2);
        Assert.False(m.Menu.IsOpen);
        m.Menu.Close();
        Assert.Equal(1, m.Menu.Saves);
        Assert.True(File.Exists(m.SettingsPath));
    }

    [Fact]
    public void NothingIsWrittenInScriptedRuns()
    {
        using var m = new MenuHarness(new Vector2(1280, 720));
        m.Menu.Open();
        m.Menu.Set(NeonOptions.Find("ssao")!, 0f);
        m.Menu.Close();
        Assert.Equal(0, m.Menu.Saves);
        Assert.False(File.Exists(m.SettingsPath));
    }

    [Fact]
    public void AClosedMenuAllocatesNothingPerFrame()
    {
        using var m = new MenuHarness(new Vector2(1280, 720));
        m.Menu.Open();
        m.H.Run(3);
        m.Menu.Close();
        m.H.Run(480);
        var before = GC.GetAllocatedBytesForCurrentThread();
        m.H.Run(200);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Theory]
    [InlineData(new string[0], true)]
    [InlineData(new[] { "--show-fps" }, true)]
    [InlineData(new[] { "--view", "0,0,0,0" }, false)]
    [InlineData(new[] { "--menu", "graphics" }, false)]
    public void SavedSettingsApplyInPlayButNotInCaptures(string[] args, bool applies) => Assert.Equal(applies, NeonDev.UsesPlayerSettings(args));
}
