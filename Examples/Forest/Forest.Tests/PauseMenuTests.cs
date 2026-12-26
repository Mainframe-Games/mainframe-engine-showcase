using System.Numerics;
using MainframeEngine;
using MainframeEngine.Ecs;
using Silk.NET.Input;

namespace Forest.Tests;

/// <summary>A plain <see cref="IForestDisplay"/>: the renderer switches without a GPU.</summary>
internal sealed class FakeDisplay : IForestDisplay
{
    public AntiAliasing AntiAliasing { get; set; } = AntiAliasing.Taa;

    public Scaling3DMode Scaling3DMode { get; set; } = Scaling3DMode.Taau;

    public float Scaling3DScale { get; set; } = 0.75f;

    public bool VSync { get; set; } = true;
}

/// <summary>The parts of the Forest scene the menu acts on, with the Forest's look (the profile and lens files' values).</summary>
internal static class MenuScene
{
    /// <summary>Puts them in a world that has a <see cref="Valley"/>, the resource, as if it had just been built.</summary>
    public static void AddTo(World world)
    {
        world.SetResource(new SceneEnvironment
        {
            FogEnabled = true,
            FogDensity = 0.0015f,
            VolumetricFogEnabled = true,
            VolumetricFogDensity = 0.004f,
            WindStrength = 0.35f,
            PostProcess = new PostProcessProfile
            {
                Tonemapper = Tonemapper.Agx,
                AutoExposureEnabled = true,
                GlowEnabled = true,
                SsaoEnabled = true,
                SsaoIntensity = 1.1f,
                AdjustmentEnabled = true,
            },
            CameraAttributes = new CameraAttributesPractical { VignetteIntensity = 0.2f, FilmGrainIntensity = 0.015f },
        });
        var sun = Quaternion.CreateFromYawPitchRoll(float.DegreesToRadians(180f - ValleyLayout.SunAzimuthDegrees), float.DegreesToRadians(-ValleyLayout.SunElevationDegrees), 0f);
        world.Spawn(new LocalTransform(Vector3.Zero, sun), new DirectionalLightSource
        {
            Shadow = new LightShadow { Resolution = 1024 },
            ShadowMaxDistance = 140f,
            ShadowCascades = 4,
            LightAngularDistance = 0.5f,
            ContactShadows = true,
        });
        world.Spawn(new LocalTransform(), new LightProbeBake { WhenStale = true });

        using var parts = new World();
        var names = new Dictionary<string, Entity>
        {
            ["Terrain"] = parts.Spawn(new Terrain()),
            ["Trees"] = parts.Spawn(new MainframeEngine.Ecs.Forest { Lod1Distance = 50f, Lod2Distance = 55f, MaxDistance = 400f, VoxelDistance = 50f, ShadowLod1Distance = 22f, ImpostorDistance = 85f, ImpostorShadowDensity = 0.8f }),
            ["Bushes"] = parts.Spawn(new MainframeEngine.Ecs.Forest { Lod1Distance = 18f, Lod2Distance = 40f, MaxDistance = 75f }),
        };
        world.Resource<Valley>().Entities = EntityScene.FromWorld(parts, names).Spawn(world);
    }

    /// <summary>What the options act on, in a world with every target they need.</summary>
    public static ForestWorld World(ForestSettings? settings = null)
    {
        var world = new World();
        world.SetResource(new Valley(null!, []));
        world.SetResource(new ForestMix(new ServerRegistry()));
        world.Spawn(new FpsHud());
        world.Spawn(new LocalTransform(), new FirstPersonController());
        AddTo(world);
        var options = new ForestWorld(world, new FakeDisplay(), settings ?? new ForestSettings());
        options.Capture();
        return options;
    }
}

/// <summary>RmlUi is process-global: the tests that start a <see cref="UiServer"/> run one at a time.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class MenuCollection
{
    public const string Name = "Menu";
}

/// <summary>The pause menu's settings model (ADR 0180): the option table, defaults, clamping, persistence and mapping.</summary>
public sealed class ForestOptionsTests
{
    [Fact]
    public void EveryOptionHasAUniqueKeyAPageAndAValidRange()
    {
        Assert.Equal(ForestOptions.All.Length, ForestOptions.All.Select(o => o.Key).Distinct().Count());
        foreach (var option in ForestOptions.All)
        {
            Assert.Contains(option.Page, PauseMenu.Pages);
            Assert.Matches("^[a-z_0-9]+$", option.Key);
            Assert.Same(option, ForestOptions.Find(option.Key));
            if (option.Kind == ForestOptionKind.Slider)
                Assert.True(option.Max > option.Min, option.Key);
            if (option.Kind == ForestOptionKind.Choice)
                Assert.True(option.Choices.Length >= 2, option.Key);
        }

        Assert.Null(ForestOptions.Find("nope"));
        // What Brogan asked for is there.
        foreach (var key in new[]
                 {
                     "upscaling", "render_scale", "aa", "shadow_res", "shadow_distance", "pcss", "contact_shadows", "ssao",
                     "ssao_intensity", "volumetric_fog", "volumetric_density", "haze", "light_shafts", "glow", "tonemapper",
                     "exposure", "auto_exposure", "grade", "dof", "grain", "vignette", "aberration", "fov", "vsync", "fps",
                     "grass_density", "grass_distance", "wind", "sun_elevation", "sun_azimuth", "master", "ambience", "water",
                     "footsteps", "mute",
                 })
            Assert.NotNull(ForestOptions.Find(key));
    }

    [Fact]
    public void ClampSnapsSlidersToTheirStepsAndRangeAndSwitchesAndChoicesToWholeValues()
    {
        var scale = ForestOptions.Find("render_scale")!;
        Assert.Equal(0.75f, scale.Clamp(0.76f));
        Assert.Equal(0.5f, scale.Clamp(0.1f));
        Assert.Equal(1f, scale.Clamp(7f));
        Assert.Equal(0.5f, scale.Clamp(float.NaN));
        var exposure = ForestOptions.Find("exposure")!;
        Assert.Equal(-0.3f, exposure.Clamp(-0.27f), 5);
        var ssao = ForestOptions.Find("ssao")!;
        Assert.Equal(1f, ssao.Clamp(0.7f));
        Assert.Equal(0f, ssao.Clamp(0.2f));
        var aa = ForestOptions.Find("aa")!;
        Assert.Equal(2f, aa.Clamp(9f));
        Assert.Equal(0f, aa.Clamp(-1f));
        Assert.Equal(1f, aa.Clamp(1.4f));
    }

    [Fact]
    public void ReadoutsDescribeTheValue()
    {
        Assert.Equal("75 %", ForestOptions.Find("render_scale")!.Describe(0.75f));
        Assert.Equal("140 m", ForestOptions.Find("shadow_distance")!.Describe(140f));
        Assert.Equal("+0.5 EV", ForestOptions.Find("exposure")!.Describe(0.5f));
        Assert.Equal("-1.0 EV", ForestOptions.Find("exposure")!.Describe(-1f));
        Assert.Equal("0.0 EV", ForestOptions.Find("exposure")!.Describe(0.01f));
        Assert.Equal("On", ForestOptions.Find("ssao")!.Describe(1f));
        Assert.Equal("FXAA", ForestOptions.Find("aa")!.Describe(1f));
        Assert.Equal("25°", ForestOptions.Find("sun_elevation")!.Describe(25f));
    }

    [Fact]
    public void DefaultsAreTheScenesOwnValuesAndAFreshSettingsFile()
    {
        var world = MenuScene.World();
        Assert.Equal(0f, world.DefaultOf(ForestOptions.Find("upscaling")!)); // TAAU
        Assert.Equal(0.75f, world.DefaultOf(ForestOptions.Find("render_scale")!));
        Assert.Equal(1f, world.DefaultOf(ForestOptions.Find("shadow_res")!)); // 1024
        Assert.Equal(140f, world.DefaultOf(ForestOptions.Find("shadow_distance")!));
        Assert.Equal(1f, world.DefaultOf(ForestOptions.Find("haze")!)); // 100 % of the look
        Assert.Equal(1f, world.DefaultOf(ForestOptions.Find("wind")!));
        Assert.Equal(1.1f, world.DefaultOf(ForestOptions.Find("ssao_intensity")!), 4);
        Assert.Equal(0f, world.DefaultOf(ForestOptions.Find("exposure")!));
        Assert.Equal(0.15f, world.DefaultOf(ForestOptions.Find("grain")!), 4);
        Assert.Equal(25f, world.DefaultOf(ForestOptions.Find("sun_elevation")!), 3);
        Assert.Equal(25f, world.DefaultOf(ForestOptions.Find("sun_azimuth")!), 3);
        Assert.Equal(90f, world.DefaultOf(ForestOptions.Find("fov")!));
        Assert.Equal(1f, world.DefaultOf(ForestOptions.Find("master")!));
        Assert.Equal(0f, world.DefaultOf(ForestOptions.Find("mute")!));

        // A changed settings file does not move the defaults of what it stores.
        world.Settings.HorizontalFov = 70f;
        Assert.Equal(90f, world.DefaultOf(ForestOptions.Find("fov")!));
    }

    [Fact]
    public void EveryOptionReadsBackWhatWasApplied()
    {
        var world = MenuScene.World();
        foreach (var option in ForestOptions.All.Where(o => o.Store != ForestOptionStore.Derived))
        {
            float[] values = option.Kind switch
            {
                ForestOptionKind.Toggle => [0f, 1f, 0f],
                ForestOptionKind.Choice => Enumerable.Range(0, option.Choices.Length).Select(i => (float)i).Reverse().ToArray(),
                _ => [option.Min, option.Max, option.Min + 0.4f * (option.Max - option.Min)],
            };
            foreach (var value in values)
            {
                var applied = world.Apply(option, value);
                Assert.Equal(option.Clamp(value), applied);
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
        var upscaling = ForestOptions.Find("upscaling")!;
        Assert.Equal("DLSS", upscaling.Choices[3]);

        world.Apply(upscaling, 3);
        world.Apply(ForestOptions.Find("render_scale")!, 0.65f);
        Assert.Equal((Scaling3DMode.Dlss, 0.65f), (display.Scaling3DMode, display.Scaling3DScale));

        // At 100 % DLSS stays on, as DLAA; native is without it.
        world.Apply(ForestOptions.Find("render_scale")!, 1f);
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
        var display = world.Display;
        ref var sun = ref world.Sun;
        var env = world.Environment;
        var profile = world.Profile;
        var lens = world.Lens;

        void Set(string key, float value) => world.Apply(ForestOptions.Find(key)!, value);

        Set("upscaling", 1);
        Set("render_scale", 0.6f);
        Assert.Equal((Scaling3DMode.Fsr, 0.6f), (display.Scaling3DMode, display.Scaling3DScale));
        Set("upscaling", 2);
        Assert.Equal(1f, display.Scaling3DScale);
        Assert.Equal(0.6f, world.Value(ForestOptions.Find("render_scale")!)); // kept for when an upscaler comes back
        Set("aa", 1);
        Assert.Equal(AntiAliasing.Fxaa, display.AntiAliasing);
        Set("vsync", 0);
        Assert.False(display.VSync);

        Set("shadow_res", 3);
        Assert.Equal(4096, sun.Shadow.Resolution);
        Set("shadow_distance", 200f);
        Assert.Equal(200f, sun.ShadowMaxDistance);
        Set("pcss", 0);
        Assert.Equal(0f, sun.LightAngularDistance);
        Set("pcss", 1);
        Assert.Equal(0.5f, sun.LightAngularDistance);
        Set("contact_shadows", 0);
        Assert.False(sun.ContactShadows);

        Set("haze", 2f);
        Assert.Equal(0.003f, env.FogDensity, 6);
        Set("volumetric_density", 0.5f);
        Assert.Equal(0.002f, env.VolumetricFogDensity, 6);
        Set("wind", 3f);
        Assert.Equal(1.05f, env.WindStrength, 5);

        Set("ssao", 0);
        Assert.False(profile.SsaoEnabled);
        Set("tonemapper", 1);
        Assert.Equal(Tonemapper.GodotAces, profile.Tonemapper);
        Set("exposure", 1f);
        Assert.Equal(2f, profile.TonemapExposure, 4);
        Set("glow", 0f);
        Assert.False(profile.GlowEnabled);
        Set("glow", 2f);
        Assert.True(profile.GlowEnabled);
        Assert.Equal(0.6f, profile.GlowIntensity, 4);
        Set("grade", 0);
        Assert.False(profile.AdjustmentEnabled);
        Set("light_shafts", 1);
        Assert.True(profile.LightShaftsEnabled);

        Set("dof", 1);
        Set("dof_distance", 20f);
        Assert.True(lens.DofBlurFarEnabled);
        Assert.Equal(20f, lens.DofBlurFarDistance);
        Set("aberration", 0.5f);
        Assert.Equal(2f, lens.ChromaticAberrationIntensity, 4);

        Set("grass_density", 0.5f);
        Assert.Equal(0.5f, world.Terrain.FoliageDensity);

        Set("sun_elevation", 25f); // the baked direction: a stale bake may still re-bake
        Assert.True(world.BakesWhenStale);
        Set("sun_elevation", 60f);
        Assert.False(world.BakesWhenStale); // moved on purpose: no background re-bake
        Set("sun_azimuth", 180f);
        Assert.Equal(60f, world.SunAngles().Elevation, 2);
        Assert.Equal(180f, world.SunAngles().Azimuth, 2);

        Set("fps", 0);
        Assert.False(world.Fps.Shown);
        Set("fov", 100f);
        Assert.Equal(100f, world.Settings.HorizontalFov);
        Set("mute", 1);
        Assert.Equal(0f, world.Settings.Audio.Volume(AudioBusLayout.MasterBus));
    }

    [Fact]
    public void QualityStartsAtMediumWithTheScenesOwnValues()
    {
        var world = MenuScene.World();
        var quality = ForestOptions.Find("quality")!;
        Assert.Equal(ForestQuality.Medium, world.Value(quality));
        Assert.Equal(ForestQuality.Medium, world.DefaultOf(quality));
        Assert.Empty(world.Settings.Graphics);
    }

    [Fact]
    public void HighIsEveryPresetOptionAtItsMaximumAndLowNeverExceedsTheDefault()
    {
        var world = MenuScene.World();
        var quality = ForestOptions.Find("quality")!;
        var defaults = ForestQuality.Options.ToDictionary(o => o.Key, o => world.DefaultOf(ForestOptions.Find(o.Key)!));

        world.Apply(quality, ForestQuality.High);
        foreach (var (key, _) in ForestQuality.Options)
        {
            var option = ForestOptions.Find(key)!;
            var max = option.Kind == ForestOptionKind.Choice ? option.Choices.Length - 1 : option.Max;
            Assert.Equal(max, world.Value(option), 3);
        }

        Assert.Equal(ForestQuality.High, world.Value(quality));
        Assert.Equal(1500f, world.Trees.MaxDistance);
        Assert.Equal(250f, world.Trees.ImpostorDistance);
        Assert.Equal(100f, world.Trees.Lod1Distance, 3);
        Assert.Equal(100f, world.Trees.VoxelDistance, 3);
        Assert.Equal(44f, world.Trees.ShadowLod1Distance, 3);
        Assert.Equal(110f, world.Trees.Lod2Distance, 3);
        Assert.Equal(225f, world.Bushes.MaxDistance);
        Assert.Equal(120f, world.Bushes.Lod2Distance, 3);
        Assert.Equal(2f, world.Terrain.FoliageDistance);
        Assert.Equal(2f, world.Terrain.LodBias);

        world.Apply(quality, ForestQuality.Low);
        Assert.Equal(ForestQuality.Low, world.Value(quality));
        foreach (var (key, _) in ForestQuality.Options)
            Assert.True(world.Value(ForestOptions.Find(key)!) <= defaults[key], $"{key}: Low is above the default");

        world.Apply(quality, ForestQuality.Medium);
        Assert.Equal(ForestQuality.Medium, world.Value(quality));
        Assert.Empty(world.Settings.Graphics);
    }

    [Fact]
    public void ChangingAPresetOptionShowsCustomAndCustomChangesNothing()
    {
        var world = MenuScene.World();
        var quality = ForestOptions.Find("quality")!;
        world.Apply(quality, ForestQuality.High);
        world.Apply(ForestOptions.Find("shadow_distance")!, 200f);
        Assert.Equal(ForestQuality.Custom, world.Value(quality));

        world.Apply(quality, ForestQuality.Custom);
        Assert.Equal(200f, world.Value(ForestOptions.Find("shadow_distance")!));

        // A taste option is not part of the preset.
        world.Apply(quality, ForestQuality.High);
        world.Apply(ForestOptions.Find("haze")!, 2f);
        Assert.Equal(ForestQuality.High, world.Value(quality));
    }

    [Fact]
    public void TheQualityComesBackFromTheOptionsItSavedAndResetIsMedium()
    {
        var settings = new ForestSettings();
        var world = MenuScene.World(settings);
        var quality = ForestOptions.Find("quality")!;
        world.Apply(quality, ForestQuality.High);
        Assert.DoesNotContain("quality", settings.Graphics.Keys);

        var restarted = MenuScene.World(settings);
        restarted.ApplySaved();
        Assert.Equal(ForestQuality.High, restarted.Value(quality));

        restarted.Reset(ForestOptions.Graphics);
        Assert.Equal(ForestQuality.Medium, restarted.Value(quality));
        Assert.Empty(settings.Graphics);
    }

    [Fact]
    public void OnlyChangedSceneOptionsAreStoredAndResetRestoresThePage()
    {
        var world = MenuScene.World();
        world.Apply(ForestOptions.Find("ssao")!, 0f);
        world.Apply(ForestOptions.Find("haze")!, 1f); // its default: nothing to store
        world.Apply(ForestOptions.Find("master")!, 0.5f);
        Assert.Equal(["ssao"], world.Settings.Graphics.Keys);
        Assert.Equal(0.5f, world.Settings.Audio.MasterVolume);

        world.Apply(ForestOptions.Find("ssao")!, 1f);
        Assert.Empty(world.Settings.Graphics);

        world.Apply(ForestOptions.Find("shadow_res")!, 3f);
        world.Apply(ForestOptions.Find("exposure")!, -1f);
        world.Reset(ForestOptions.Graphics);
        Assert.Empty(world.Settings.Graphics);
        Assert.Equal(1024, world.Sun.Shadow.Resolution);
        Assert.Equal(1f, world.Profile.TonemapExposure, 4);
        Assert.Equal(0.5f, world.Settings.Audio.MasterVolume); // another page

        world.Reset(ForestOptions.Audio);
        Assert.Equal(1f, world.Settings.Audio.MasterVolume);
    }

    [Fact]
    public void SettingsRoundTripThroughTheJsonFileAndApplyAtStart()
    {
        var path = Path.Combine(Directory.CreateTempSubdirectory("forest-menu").FullName, "settings.json");
        var world = MenuScene.World();
        world.Apply(ForestOptions.Find("shadow_res")!, 2f);
        world.Apply(ForestOptions.Find("tonemapper")!, 1f);
        world.Apply(ForestOptions.Find("haze")!, 0.5f);
        world.Apply(ForestOptions.Find("mute")!, 1f);
        world.Apply(ForestOptions.Find("water")!, 0.25f);
        world.Settings.Graphics["removed_option"] = 3f; // from an older build
        world.Settings.Save(path);

        var loaded = ForestSettings.LoadOrDefault(path);
        Assert.Equal(world.Settings.Graphics, loaded.Graphics);
        Assert.True(loaded.Audio.Muted);
        Assert.Equal(0.25f, loaded.Audio.WaterVolume);

        // A fresh scene with the loaded file: the saved values apply, the unknown key is dropped.
        var fresh = MenuScene.World(loaded);
        fresh.ApplySaved();
        Assert.Equal(2048, fresh.Sun.Shadow.Resolution);
        Assert.Equal(Tonemapper.GodotAces, fresh.Profile.Tonemapper);
        Assert.Equal(0.00075f, fresh.Environment.FogDensity, 6);
        Assert.DoesNotContain("removed_option", fresh.Settings.Graphics.Keys);
        Assert.Equal(1f, fresh.DefaultOf(ForestOptions.Find("haze")!)); // the defaults are still the scene's

        // Out-of-range values in a hand-edited file are clamped.
        loaded.Graphics["render_scale"] = 9f;
        var clamped = MenuScene.World(loaded);
        clamped.ApplySaved();
        Assert.Equal(1f, clamped.RenderScale);
    }

    [Fact]
    public void AnOldSettingsFileWithoutGraphicsLoads()
    {
        var path = Path.Combine(Directory.CreateTempSubdirectory("forest-menu").FullName, "settings.json");
        File.WriteAllText(path, """{ "HorizontalFov": 80, "Audio": { "MasterVolume": 0.5 } }""");
        var loaded = ForestSettings.LoadOrDefault(path);
        Assert.Equal(80f, loaded.HorizontalFov);
        Assert.Empty(loaded.Graphics);
        Assert.False(loaded.Audio.Muted);
    }

    // ADR 0181's reference-resolution scaling scales dp with the window: a px length (or a px media query) would not follow.
    [Fact]
    public void TheStyleSheetIsAuthoredInDpAndEveryShotHasAThumbnail()
    {
        var content = Path.Combine(AppContext.BaseDirectory, "Assets", "UI");
        var rcss = File.ReadAllText(Path.Combine(content, "menu.rcss"));
        Assert.DoesNotMatch(@"\d+(\.\d+)?px\b", rcss);
        Assert.Contains("@media (max-width: 1599dp)", rcss, StringComparison.Ordinal);
        foreach (var shot in ValleyLayout.Shots)
            Assert.True(File.Exists(Path.Combine(content, "shots", shot.Name + ".jpg")), shot.Name);
        Assert.Equal(0, ValleyLayout.Shots.Length % 3); // the Cameras page's rows of three cards have no empty slot
        var rml = PauseMenu.BuildRml();
        Assert.Equal(rml.ReplaceLineEndings(), File.ReadAllText(Path.Combine(content, "menu.rml")).ReplaceLineEndings()); // else: Forest.Desktop --write-menu Assets/UI/menu.rml
        Assert.DoesNotContain("data-visible", rml, StringComparison.Ordinal); // RmlUi's keeps the space: data-class-hidden
    }

    [Theory]
    [InlineData(new string[0], true)]
    [InlineData(new[] { "--no-fps" }, true)]
    [InlineData(new[] { "--shot", "1" }, false)]
    [InlineData(new[] { "--benchmark" }, false)]
    [InlineData(new[] { "--autowalk" }, false)]
    [InlineData(new[] { "--menu", "graphics" }, false)]
    [InlineData(new[] { "--camera", "flyover" }, false)]
    public void SavedSettingsApplyInPlayButNotInCapturesOrMeasurements(string[] args, bool applies) =>
        Assert.Equal(applies, ForestDev.UsesPlayerSettings(args));
}

/// <summary>The Cameras page's views (<see cref="ForestCameras"/>) and the menu's control of the player.</summary>
public sealed class ForestCamerasTests
{
    private static (ControllerHarness Harness, TestPlayer Player, ForestCameras Cameras) Setup()
    {
        var h = new ControllerHarness(); // without a valley the ground is at 0
        var player = h.AddPlayer(new Vector3(64, 0, 200), captureMouse: true);
        h.Run(2);
        return (h, player, h.World.Resource<ForestCameras>());
    }

    // The view: what the camera with the highest priority sees.
    private static Entity Seen(ControllerHarness h)
    {
        var seen = default(Entity);
        var highest = int.MinValue;
        foreach (var chunk in h.World.Query<CameraView>())
        {
            var views = chunk.ReadColumn<CameraView>();
            for (var i = 0; i < views.Length; i++)
                if (views[i].Enabled && views[i].Priority > highest)
                    (highest, seen) = (views[i].Priority, chunk.Entities[i]);
        }

        return seen;
    }

    private static Vector3 At(ControllerHarness h, Entity camera) => h.World.Read<LocalTransform>(camera).Translation;

    [Fact]
    public void CamerasSwitchBetweenThePlayerTheShotsTheFlyOverAndTheFreeCamera()
    {
        var (h, player, cameras) = Setup();
        using var _ = h;
        Assert.Equal(ForestCameraMode.Player, cameras.Mode);

        cameras.ShowShot(2);
        Assert.Equal(ForestCameraMode.Shot, cameras.Mode);
        Assert.Equal(cameras.CinematicCamera, Seen(h));
        Assert.False(h.Control.Enabled);
        Assert.Equal(MouseMode.Hidden, h.Input.MouseMode);
        var (eye, _) = ForestDev.ShotPose(ValleyLayout.Shots[2], static (_, _) => 0f);
        Assert.Equal(eye, At(h, cameras.CinematicCamera));
        Assert.Equal(ValleyLayout.Shots[2].Fov, h.World.Read<CameraView>(cameras.CinematicCamera).Fov);

        // Left and right step through the shots (and wrap).
        h.Hold("move_left");
        h.Run(1);
        h.Release("move_left");
        h.Run(1);
        Assert.Equal(1, cameras.ShotIndex);
        cameras.ShowShot(-1);
        Assert.Equal(ValleyLayout.Shots.Length - 1, cameras.ShotIndex);
        Assert.Null(h.World.Read<CameraView>(cameras.CinematicCamera).Attributes.Value); // R8 keeps the world's lens…
        cameras.ShowShot(4);
        Assert.True(h.World.Read<CameraView>(cameras.CinematicCamera).Attributes.Value!.DofBlurNearEnabled); // …R5 is a photo shot

        cameras.StartFreeFly();
        Assert.Equal(ForestCameraMode.FreeFly, cameras.Mode);
        Assert.Equal(cameras.FreeCamera, Seen(h));
        Assert.Equal(MouseMode.Captured, h.Input.MouseMode);
        var start = At(h, cameras.FreeCamera);
        h.Hold("move_forward");
        h.Run(30);
        h.Release("move_forward");
        Assert.True(Vector3.Distance(start, At(h, cameras.FreeCamera)) > 2.5f);

        cameras.ReturnToPlayer();
        Assert.Equal(player.Walker.Camera, Seen(h));
        Assert.True(h.Control.Enabled);
        Assert.False(h.World.Read<FreeFlyCamera>(cameras.FreeCamera).Enabled);
        Assert.Equal(MouseMode.Captured, h.Input.MouseMode);
    }

    [Fact]
    public void TheFlyOverFliesAtASteadySpeedAndLoopsOrHandsBackThePlayer()
    {
        var (h, _, cameras) = Setup();
        using var _ = h;
        cameras.StartFlyOver();
        Assert.Equal(ForestCameraMode.FlyOver, cameras.Mode);
        Assert.InRange(cameras.FlyOverLength, 350f, 700f);
        var camera = cameras.CinematicCamera;
        var previous = At(h, camera);
        for (var i = 0; i < 120; i++)
        {
            h.Run(1);
            var step = Vector3.Distance(previous, At(h, camera));
            Assert.InRange(step, ForestCameras.FlyOverSpeed / 60f * 0.8f, ForestCameras.FlyOverSpeed / 60f * 1.2f);
            previous = At(h, camera);
        }

        // Loops past its end…
        var loop = (int)(cameras.FlyOverLength / ForestCameras.FlyOverSpeed * 60f);
        h.Run(loop);
        Assert.Equal(ForestCameraMode.FlyOver, cameras.Mode);
        Assert.InRange(cameras.FlyOverDistance, 0f, 30f);

        // …or hands the view back.
        cameras.Loop = false;
        h.Run(loop);
        Assert.Equal(ForestCameraMode.Player, cameras.Mode);
    }

    [Fact]
    public void TheFlyOverClearsTheGroundBetweenItsPoints()
    {
        // A hill on the first leg (north from the trailhead), lower at the spline's points than between them: the curve
        // sagged into rising ground there.
        static float Ground(float x, float z) => 8f * MathF.Exp(-((x - 61f) * (x - 61f) + (z - 184f) * (z - 184f)) / 120f);
        var rail = new FlightRail(Ground, null, closed: true);
        for (var d = 0f; d < rail.Length; d += 0.5f)
        {
            var p = rail.PointAt(d);
            Assert.True(p.Y >= Ground(p.X, p.Z) + FlightRail.MinClearance - 0.05f, $"the fly-over is {p.Y - Ground(p.X, p.Z):0.00} m above the ground at {p}");
        }
    }

    [Fact]
    public void TheMenuStopsThePlayerAndGivesControlBackToTheView()
    {
        var (h, player, cameras) = Setup();
        using var _ = h;
        cameras.MenuOpen = true;
        Assert.False(h.Control.Enabled);
        Assert.Equal(MouseMode.Visible, h.Input.MouseMode);
        var feet = player.Position;
        h.Hold("move_forward");
        h.Run(30);
        Assert.Equal(feet, player.Position);
        cameras.MenuOpen = false;
        Assert.Equal(MouseMode.Captured, h.Input.MouseMode);
        h.Run(30);
        Assert.NotEqual(feet, player.Position);
        h.Release("move_forward");

        cameras.StartFlyOver();
        cameras.MenuOpen = true;
        cameras.MenuOpen = false;
        Assert.Equal(MouseMode.Hidden, h.Input.MouseMode); // a cinematic hides the cursor
        Assert.False(h.Control.Enabled);
    }

    [Fact]
    public void FlyingAndShotsAllocateNothingPerFrame()
    {
        var (h, _, cameras) = Setup();
        using var _ = h;
        cameras.StartFlyOver();
        h.Run(60);
        var before = GC.GetAllocatedBytesForCurrentThread();
        h.Run(300);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }
}

/// <summary>The menu document over a headless UI server: Escape, the pages, clicks and sliders reach the game.</summary>
[Collection(MenuCollection.Name)]
public sealed class PauseMenuTests
{
    private sealed class MenuHarness : IDisposable
    {
        public MenuHarness(Vector2 viewport)
        {
            H = new ControllerHarness(uiViewport: viewport);
            MenuScene.AddTo(H.World);
            H.AddPlayer(new Vector3(64, 0, 200), captureMouse: true);
            FpsHudSystems.Spawn(H.World);
            World = new ForestWorld(H.World, new FakeDisplay(), new ForestSettings());
            World.Capture();
            Cameras = H.World.Resource<ForestCameras>();
            SettingsPath = Path.Combine(Directory.CreateTempSubdirectory("forest-menu").FullName, "settings.json");
            Menu = new PauseMenu(H.World, World, Cameras, SettingsPath);
            H.World.SetResource(Menu);
            H.Run(2);
        }

        public ControllerHarness H { get; }
        public ForestWorld World { get; }
        public ForestCameras Cameras { get; }
        public PauseMenu Menu { get; }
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
        Assert.Equal(MouseMode.Visible, m.H.Input.MouseMode);
        Assert.False(m.H.Control.Enabled);
        Assert.True(m.View.IsLoaded);

        // A held key repeats: still one toggle.
        m.Key(Key.Escape, true);
        m.Key(Key.Escape, true);
        m.H.Run(1);
        m.Key(Key.Escape, false);
        m.H.Run(1);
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
    public void ThePagesShowTheirRowsAndClicksApplyOptions()
    {
        using var m = new MenuHarness(new Vector2(1920, 1080));
        m.Menu.Open(ForestOptions.Graphics);
        m.H.Run(2);
        foreach (var option in ForestOptions.All)
            Assert.True(m.View.GetElementById("opt-" + option.Key) is { IsValid: true }, option.Key);

        // A segmented choice: ACES (the second button of the tonemapper row).
        m.View.QuerySelector("#opt-tonemapper .seg button:nth-child(2)")!.PerformClick();
        m.H.Run(2);
        Assert.Equal(Tonemapper.GodotAces, m.World.Profile.Tonemapper);
        Assert.True(m.View.QuerySelector("#opt-tonemapper .seg button:nth-child(2)")!.IsClassSet("on"));

        // A switch, and the dependent row greys out.
        m.View.QuerySelector("#opt-ssao .seg button:nth-child(1)")!.PerformClick();
        m.H.Run(2);
        Assert.False(m.World.Profile.SsaoEnabled);
        Assert.True(m.View.GetElementById("opt-ssao_intensity")!.IsClassSet("dim"));

        // A slider: its value reaches the scene and the readout.
        var slider = m.View.QuerySelector("#opt-shadow_distance input")!;
        slider.Value = "200";
        m.H.Run(2);
        Assert.Equal(200f, m.World.Sun.ShadowMaxDistance);
        Assert.Contains("200 m", m.View.QuerySelector("#opt-shadow_distance .opt-val")!.InnerRml, StringComparison.Ordinal);

        // The pages switch; Reset restores the page.
        m.View.GetElementById("nav-audio")!.PerformClick();
        m.H.Run(2);
        Assert.Equal(ForestOptions.Audio, m.Menu.Page);
        m.Menu.ShowPage(ForestOptions.Graphics);
        m.View.GetElementById("reset")!.PerformClick();
        m.H.Run(2);
        Assert.Equal(Tonemapper.Agx, m.World.Profile.Tonemapper);
        Assert.Equal(140f, m.World.Sun.ShadowMaxDistance);

        // Closing saves (once).
        m.View.GetElementById("resume")!.PerformClick();
        m.H.Run(2);
        Assert.False(m.Menu.IsOpen);
        Assert.Equal(1, m.Menu.Saves);
        Assert.True(File.Exists(m.SettingsPath));
    }

    [Fact]
    public void TheCamerasPageStartsAViewAndClosesTheMenu()
    {
        using var m = new MenuHarness(new Vector2(1920, 1080));
        m.Menu.Open(PauseMenu.CamerasPage);
        m.H.Run(2);
        m.View.GetElementById("shot-4")!.PerformClick();
        m.H.Run(2);
        Assert.False(m.Menu.IsOpen);
        Assert.Equal(ForestCameraMode.Shot, m.Cameras.Mode);
        Assert.Equal(3, m.Cameras.ShotIndex);

        // Escape in a shot comes back to the menu, on the Cameras page.
        m.Tap(Key.Escape);
        Assert.True(m.Menu.IsOpen);
        Assert.Equal(PauseMenu.CamerasPage, m.Menu.Page);
        Assert.Equal("R4 · Vista", PauseMenu.StateOf(m.Cameras));
        m.View.GetElementById("cam-flyover")!.PerformClick();
        m.H.Run(2);
        Assert.Equal(ForestCameraMode.FlyOver, m.Cameras.Mode);
        m.Tap(Key.Escape);
        m.View.GetElementById("cam-player")!.PerformClick();
        m.H.Run(2);
        Assert.Equal(ForestCameraMode.Player, m.Cameras.Mode);
    }

    [Theory]
    [InlineData(1920, 1080)]
    [InlineData(1280, 720)]
    public void TheLayoutFitsTheWindow(int width, int height)
    {
        using var m = new MenuHarness(new Vector2(width, height));
        m.Menu.Open(ForestOptions.Graphics);
        m.H.Run(3);
        var panel = m.View.GetElementById("panel")!.Bounds;
        Assert.True(panel.X >= 0 && panel.Y >= 0 && panel.X + panel.Width <= width && panel.Y + panel.Height <= height,
            $"panel {panel.X},{panel.Y} {panel.Width}x{panel.Height} in {width}x{height}");
        var quit = m.View.GetElementById("quit")!.Bounds;
        Assert.True(quit.Y + quit.Height <= height, $"quit at {quit.Y}");
        // Every row's control stays inside the panel.
        foreach (var option in ForestOptions.OnPage(ForestOptions.Graphics))
        {
            var row = m.View.GetElementById("opt-" + option.Key)!.Bounds;
            Assert.True(row.X >= panel.X && row.X + row.Width <= panel.X + panel.Width + 1, $"{option.Key}: {row.X} + {row.Width}");
        }
    }

    [Fact]
    public void AClosedMenuAllocatesNothingPerFrame()
    {
        using var m = new MenuHarness(new Vector2(1280, 720));
        m.Menu.Open();
        m.H.Run(3);
        m.Menu.Close();
        var motion = new InputEventMouseMotion { Relative = new Vector2(1, 0) };
        for (var i = 0; i < 60; i++) // the input path's first events grow its working lists
        {
            m.H.Tree.PushInput(motion);
            m.H.Run(1);
        }

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 200; i++)
        {
            m.H.Tree.PushInput(motion);
            m.H.Run(1);
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }
}
