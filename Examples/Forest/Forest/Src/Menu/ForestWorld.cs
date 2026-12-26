using System.Numerics;
using MainframeEngine;
using MainframeEngine.Ecs;
using Trees3D = MainframeEngine.Ecs.Forest;

namespace Forest;

/// <summary>The renderer switches the menu changes (the Vulkan renderer in the game, a plain object in tests).</summary>
public interface IForestDisplay
{
    AntiAliasing AntiAliasing { get; set; }

    Scaling3DMode Scaling3DMode { get; set; }

    float Scaling3DScale { get; set; }

    bool VSync { get; set; }
}

/// <summary>The game's renderer as an <see cref="IForestDisplay"/>.</summary>
public sealed class RendererDisplay(IRenderer renderer, IVulkanContext vulkan) : IForestDisplay
{
    public AntiAliasing AntiAliasing { get => vulkan.AntiAliasing; set => vulkan.AntiAliasing = value; }

    public Scaling3DMode Scaling3DMode { get => vulkan.Scaling3DMode; set => vulkan.Scaling3DMode = value; }

    public float Scaling3DScale { get => vulkan.Scaling3DScale; set => vulkan.Scaling3DScale = value; }

    public bool VSync { get => renderer.VSync; set => renderer.VSync = value; }

    /// <summary>What really upscales the 3D view, for the frame-rate readout: DLSS is TAAU on a machine that cannot run it.</summary>
    public static string UpscalerName(Scaling3DMode active, float scale) => (active, scale >= 0.999f) switch
    {
        (Scaling3DMode.Dlss, true) => "DLAA",
        (Scaling3DMode.Dlss, false) => "DLSS",
        (_, true) => "Native",
        (Scaling3DMode.Taau, _) => "TAAU",
        (Scaling3DMode.Fsr, _) => "FSR 1",
        _ => "Bilinear",
    };

    /// <summary>The tree's renderer, or null without a Vulkan one (headless).</summary>
    public static RendererDisplay? Of(SceneTree? tree) =>
        tree?.Servers.Render is { Vulkan: { } vulkan } render ? new RendererDisplay(render.Renderer, vulkan) : null;
}

/// <summary>
/// What the pause menu's options act on (ADR 0180): the Forest's sun, environment, post profile, lens, probes, terrain, player, audio and frame-rate readout, the
/// renderer, and the player's <see cref="ForestSettings"/>. <see cref="Capture"/> finds them and records the scene's own values: the defaults of the
/// <see cref="ForestOptionStore.Scene"/> options and the baselines the relative ones (haze, glow, wind: "100 %") scale. What the scene does not have is a value of its own
/// here, so an option of it changes nothing.
/// </summary>
/// <param name="world">The world, or null for the defaults only.</param>
/// <param name="display">The renderer's switches, or null without a renderer.</param>
/// <param name="settings">The persisted settings the options read and write.</param>
public sealed class ForestWorld(World? world, IForestDisplay? display, ForestSettings settings)
{
    private readonly SceneEnvironment _noEnvironment = new();
    private readonly PostProcessProfile _noProfile = new();
    private readonly CameraAttributesPractical _noLens = new();
    private Entity _sun, _probes, _terrain, _trees, _bushes, _player, _fps, _land;
    private DirectionalLightSource _noSun = new();
    private LocalTransform _noPlace = new();
    private LightProbeBake _noProbes;
    private Terrain _noTerrain = new();
    private Trees3D _noTrees = new(), _noBushes = new();
    private FirstPersonController _noPlayer = new();
    private FpsHud _noFps = new() { Shown = false };

    /// <summary>The persisted settings the options read and write.</summary>
    public ForestSettings Settings { get; } = settings;

    /// <summary>The renderer's switches.</summary>
    public IForestDisplay Display { get; } = display ?? new NoDisplay();

    public SceneEnvironment Environment => world?.Resource<SceneEnvironment>() ?? _noEnvironment;

    public PostProcessProfile Profile => Environment.PostProcess ?? _noProfile;

    public CameraAttributesPractical Lens => Environment.CameraAttributes ?? _noLens;

    public ref DirectionalLightSource Sun => ref Of(_sun, ref _noSun);

    /// <summary>The valley's ground, or what every tile of the large land takes.</summary>
    public ref Terrain Terrain => ref OnLand ? ref world!.Get<LandDetail>(_land).Ground : ref Of(_terrain, ref _noTerrain);

    /// <summary>The valley's trees (not the bushes or the mountains' far conifers).</summary>
    public ref Trees3D Trees => ref OnLand ? ref world!.Get<LandDetail>(_land).Trees : ref Of(_trees, ref _noTrees);

    public ref Trees3D Bushes => ref OnLand ? ref world!.Get<LandDetail>(_land).Bushes : ref Of(_bushes, ref _noBushes);

    public ref FpsHud Fps => ref Of(_fps, ref _noFps);

    private bool OnLand => world is not null && world.IsAlive(_land);

    /// <summary>Whether there is a player to come back to.</summary>
    public bool HasPlayer => !_player.IsNull;

    /// <summary>The upscaler choice: 0 TAAU, 1 FSR 1, 2 native resolution, 3 DLSS (<see cref="ApplyScaling"/>).</summary>
    public int Upscaler { get; set; }

    /// <summary>The 3D render scale used when <see cref="Upscaler"/> is not native.</summary>
    public float RenderScale { get; set; } = 0.75f;

    // The scene's own values, which the relative options scale (captured once).
    public float BaseFogDensity { get; set; }

    public float BaseVolumetricFogDensity { get; set; }

    public float BaseGlowIntensity { get; set; } = 0.3f;

    public float BaseWindStrength { get; set; }

    public float BaseTonemapExposure { get; set; } = 1f;

    public float BaseAngularDistance { get; set; } = 0.5f;

    public float BaseTreeLod1 { get; set; } = 50f;

    public float BaseTreeLod2 { get; set; } = 55f;

    public float BaseTreeVoxels { get; set; } = 50f;

    public float BaseTreeShadowLod1 { get; set; } = 22f;

    public float BaseBushLod1 { get; set; } = 18f;

    public float BaseBushLod2 { get; set; } = 40f;

    public float BaseBushDistance { get; set; } = 75f;

    /// <summary>The <see cref="ForestOptionStore.Scene"/> options' values when captured: their "Reset to defaults".</summary>
    public Dictionary<string, float> Defaults { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Finds what the options act on and records the defaults and baselines. Call it once the valley is there, before applying saved settings or <c>--option</c>s.
    /// </summary>
    public void Capture()
    {
        if (world is not null)
        {
            _sun = First<DirectionalLightSource>(world);
            _probes = First<LightProbeBake>(world);
            _player = First<FirstPersonController>(world);
            _fps = First<FpsHud>(world);
            _land = First<LandDetail>(world);
            var valley = world.Resource<Valley>();
            (_terrain, _trees, _bushes) = (valley.Find("Terrain"), valley.Find("Trees"), valley.Find("Bushes"));
        }

        CaptureBaselines();
    }

    /// <summary>Gives the player the look settings.</summary>
    public void ApplyToPlayer() => Of(_player, ref _noPlayer).ApplySettings(Settings);

    /// <summary>Sets the buses' volumes.</summary>
    public void ApplyAudio()
    {
        if (world is not null)
            world.Resource<ForestMix>().Apply(Settings.Audio);
    }

    /// <summary>Records the baselines, the upscaler state and every scene option's current value as its default.</summary>
    public void CaptureBaselines()
    {
        BaseFogDensity = Environment.FogDensity;
        BaseVolumetricFogDensity = Environment.VolumetricFogDensity;
        BaseWindStrength = Environment.WindStrength;
        BaseGlowIntensity = Profile.GlowIntensity > 0f ? Profile.GlowIntensity : 0.3f;
        BaseTonemapExposure = Profile.TonemapExposure > 0f ? Profile.TonemapExposure : 1f;
        if (Sun.LightAngularDistance > 0f)
            BaseAngularDistance = Sun.LightAngularDistance;
        BaseSunAngles = SunAngles();
        (BaseTreeLod1, BaseTreeLod2) = (Trees.Lod1Distance, Trees.Lod2Distance);
        (BaseTreeVoxels, BaseTreeShadowLod1) = (Trees.VoxelDistance, Trees.ShadowLod1Distance);
        (BaseBushLod1, BaseBushLod2, BaseBushDistance) = (Bushes.Lod1Distance, Bushes.Lod2Distance, Bushes.MaxDistance);
        var scale = Display.Scaling3DScale;
        Upscaler = Display.Scaling3DMode switch
        {
            Scaling3DMode.Dlss => 3,
            _ when scale >= 0.999f => 2,
            Scaling3DMode.Fsr => 1,
            _ => 0,
        };
        RenderScale = scale >= 0.999f ? 0.75f : scale;

        Defaults.Clear();
        foreach (var option in ForestOptions.All)
            if (option.Store == ForestOptionStore.Scene)
                Defaults[option.Key] = option.Clamp(option.Get(this));
    }

    /// <summary>The value "Reset to defaults" restores.</summary>
    public float DefaultOf(ForestOption option)
    {
        if (option.Store == ForestOptionStore.Scene)
            return Defaults.TryGetValue(option.Key, out var value) ? value : option.Clamp(option.Get(this));
        if (option.Store == ForestOptionStore.Derived)
            return option.Default;
        var fresh = new ForestWorld(null, null, new ForestSettings());
        return option.Clamp(option.Get(fresh));
    }

    /// <summary>The live value of <paramref name="option"/>, made valid.</summary>
    public float Value(ForestOption option) => option.Clamp(option.Get(this));

    /// <summary>
    /// Sets <paramref name="option"/> (clamped) on the game and records it in <see cref="Settings"/>: a scene option's
    /// value is stored only while it differs from its default. Returns the value applied.
    /// </summary>
    public float Apply(ForestOption option, float value)
    {
        value = option.Clamp(value);
        option.Set(this, value);
        if (option.Store == ForestOptionStore.Scene)
        {
            if (MathF.Abs(value - DefaultOf(option)) < 1e-4f)
                Settings.Graphics.Remove(option.Key);
            else
                Settings.Graphics[option.Key] = value;
        }

        return value;
    }

    /// <summary>Applies the saved graphics options (<see cref="ForestSettings.Graphics"/>); unknown keys are ignored.</summary>
    public void ApplySaved()
    {
        foreach (var (key, value) in Settings.Graphics.ToArray())
        {
            if (ForestOptions.Find(key) is { Store: ForestOptionStore.Scene } option)
                Apply(option, value);
            else
                Settings.Graphics.Remove(key);
        }
    }

    /// <summary>Restores every option of <paramref name="page"/> to its default.</summary>
    public void Reset(string page)
    {
        foreach (var option in ForestOptions.All)
            if (option.Page == page)
                Apply(option, DefaultOf(option));
    }

    /// <summary>Applies <see cref="Upscaler"/> and <see cref="RenderScale"/> to the renderer.</summary>
    public void ApplyScaling()
    {
        if (Upscaler == 2)
        {
            if (Display.Scaling3DMode == Scaling3DMode.Dlss)
                Display.Scaling3DMode = Scaling3DMode.Taau; // at a scale of 1 DLSS still runs, as DLAA
            Display.Scaling3DScale = 1f;
            return;
        }

        Display.Scaling3DMode = Upscaler switch
        {
            1 => Scaling3DMode.Fsr,
            3 => Scaling3DMode.Dlss,
            _ => Scaling3DMode.Taau,
        };
        Display.Scaling3DScale = RenderScale;
    }

    /// <summary>The sun's elevation above the horizon and azimuth from north (clockwise, degrees), from its rotation.</summary>
    public (float Elevation, float Azimuth) SunAngles()
    {
        if (_sun.IsNull)
            return (ValleyLayout.SunElevationDegrees, ValleyLayout.SunAzimuthDegrees);
        // The light shines along its −Z: +Z is towards the sun (ValleyLayout.TowardsSun's convention, north −Z).
        var towards = Vector3.Transform(Vector3.UnitZ, SunPlace.Rotation);
        var elevation = float.RadiansToDegrees(MathF.Asin(Math.Clamp(towards.Y, -1f, 1f)));
        var azimuth = float.RadiansToDegrees(MathF.Atan2(towards.X, -towards.Z));
        if (azimuth < 0f)
            azimuth += 360f;
        if (azimuth >= 357.5f)
            azimuth -= 360f; // north reads as 0°, not 360°
        return (elevation, azimuth);
    }

    /// <summary>The sun's angles when captured (the direction the light probes were baked for).</summary>
    public (float Elevation, float Azimuth) BaseSunAngles { get; set; } = (ValleyLayout.SunElevationDegrees, ValleyLayout.SunAzimuthDegrees);

    /// <summary>
    /// Points the sun (pitch down by the elevation, then turn from north to the azimuth). Away
    /// from the baked direction the probes stop baking when stale (<see cref="LightProbeBake.WhenStale"/>): their
    /// bake no longer matches the sun on purpose, and a minute-long background bake per launch (or per slider move before
    /// the first check) would take the probes away meanwhile. The lighting is approximate, as the menu says.
    /// </summary>
    public void SetSunAngles(float elevation, float azimuth)
    {
        if (_sun.IsNull)
            return;
        SunPlace.Rotation = Quaternion.CreateFromYawPitchRoll(float.DegreesToRadians(180f - azimuth), float.DegreesToRadians(-elevation), 0f);
        if (MathF.Abs(elevation - BaseSunAngles.Elevation) > 0.5f || MathF.Abs(azimuth - BaseSunAngles.Azimuth) > 0.5f)
            Of(_probes, ref _noProbes).WhenStale = false;
    }

    /// <summary>Whether the light probes are baked again when they are stale.</summary>
    internal bool BakesWhenStale => Of(_probes, ref _noProbes).WhenStale;

    private ref LocalTransform SunPlace => ref Of(_sun, ref _noPlace);

    private ref T Of<T>(Entity entity, ref T none) where T : unmanaged
    {
        if (world is not null && world.IsAlive(entity) && world.Has<T>(entity))
            return ref world.Get<T>(entity);
        return ref none;
    }

    private static Entity First<T>(World world) where T : unmanaged
    {
        foreach (var chunk in world.Query<T>())
            return chunk.Entities[0];
        return default;
    }

    private sealed class NoDisplay : IForestDisplay
    {
        public AntiAliasing AntiAliasing { get; set; }

        public Scaling3DMode Scaling3DMode { get; set; }

        public float Scaling3DScale { get; set; } = 0.75f;

        public bool VSync { get; set; }
    }
}
