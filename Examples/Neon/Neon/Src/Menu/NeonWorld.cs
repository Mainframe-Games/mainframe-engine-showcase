using System.Globalization;
using MainframeEngine;
using MainframeEngine.Ecs;

namespace Neon;

/// <summary>The renderer switches the menu changes (the Vulkan renderer in the game, a plain object in tests).</summary>
public interface INeonDisplay
{
    AntiAliasing AntiAliasing { get; set; }

    Scaling3DMode Scaling3DMode { get; set; }

    float Scaling3DScale { get; set; }

    float TaaSharpness { get; set; }
}

/// <summary>The game's renderer as an <see cref="INeonDisplay"/>.</summary>
public sealed class RendererDisplay(IVulkanContext vulkan) : INeonDisplay
{
    public AntiAliasing AntiAliasing { get => vulkan.AntiAliasing; set => vulkan.AntiAliasing = value; }

    public Scaling3DMode Scaling3DMode { get => vulkan.Scaling3DMode; set => vulkan.Scaling3DMode = value; }

    public float Scaling3DScale { get => vulkan.Scaling3DScale; set => vulkan.Scaling3DScale = value; }

    public float TaaSharpness { get => vulkan.TaaSharpness; set => vulkan.TaaSharpness = value; }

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
        tree?.Servers.Render is { Vulkan: { } vulkan } ? new RendererDisplay(vulkan) : null;
}

/// <summary>
/// What the pause menu's options act on: the scene's moon, environment, post profile, lens, probes, city, apartment, player
/// and frame-rate readout, the renderer, and the engine's <see cref="UserSettings"/> (window, volumes).
/// <see cref="Capture"/> finds them and records the scene's own values: the defaults of the <see cref="NeonOptionStore.Scene"/>
/// options and the baselines the relative ones (haze, glow: "100 %") scale. Scene options the player changed are saved in
/// the settings file under <see cref="Section"/>, only while they differ from the default, so a changed look still reaches
/// players who never touched that option. What the scene does not have is null, or a value of its own here, so an option of it changes nothing.
/// </summary>
/// <param name="world">The world, or null for the defaults only.</param>
/// <param name="display">The renderer's switches, or null without a renderer.</param>
/// <param name="user">The engine's user settings; null runs without them (headless tools).</param>
public sealed class NeonWorld(World? world = null, INeonDisplay? display = null, UserSettings? user = null)
{
    /// <summary>The settings file's section of the menu's own options.</summary>
    public const string Section = "neon";

    private static readonly (int Width, int Height)[] CommonSizes =
    [
        (1280, 720), (1366, 768), (1440, 900), (1600, 900), (1920, 1080), (1920, 1200), (2560, 1080), (2560, 1440), (3440, 1440), (3840, 2160),
    ];

    private readonly List<Entity> _shadowLights = [];
    private bool _roomShadows = true;
    private Entity _moon, _probes, _player, _fps;
    private DirectionalLightSource _noMoon = new() { ShadowMaxDistance = 40f };
    private LightProbes _noProbes = new() { Energy = 1.5f };
    private FirstPersonController _noPlayer = new();
    private FpsHud _noFps = new();
    private RainDensity _noRain = new();

    /// <summary>The engine's user settings; null runs without them (headless tools).</summary>
    public UserSettings? User { get; } = user;

    /// <summary>The renderer's switches.</summary>
    public INeonDisplay? Display { get; } = display;

    public SceneEnvironment? Environment => world?.Resource<SceneEnvironment>();

    public PostProcessProfile? Profile => Environment?.PostProcess;

    public CameraAttributesPractical? Lens => Environment?.CameraAttributes;

    public City? City => world?.Resource<City>();

    public CityTraffic? Traffic => world?.Resource<CityTraffic>();

    public ref DirectionalLightSource Moon => ref Of(_moon, ref _noMoon);

    public ref LightProbes Probes => ref Of(_probes, ref _noProbes);

    public ref FirstPersonController Player => ref Of(_player, ref _noPlayer);

    public ref FpsHud Fps => ref Of(_fps, ref _noFps);

    public ref RainDensity Rain
    {
        get
        {
            if (world is not null)
                return ref world.Resource<RainDensity>();
            return ref _noRain;
        }
    }

    /// <summary>Whether there is a player.</summary>
    public bool HasPlayer => !_player.IsNull;

    /// <summary>The window sizes offered, as "1920 × 1080" (the displays' bigger ones are left out).</summary>
    public string[] WindowSizeNames { get; set; } = [.. CommonSizes.Select(s => SizeName(s.Width, s.Height))];

    /// <summary>The window size as an index into <see cref="WindowSizeNames"/>.</summary>
    public int WindowSizeIndex
    {
        get
        {
            var size = User?.WindowSize;
            var index = size is { } s ? Array.IndexOf(WindowSizeNames, SizeName(s.X, s.Y)) : -1;
            return index >= 0 ? index : Math.Max(Array.IndexOf(WindowSizeNames, SizeName(1920, 1080)), 0);
        }

        set
        {
            if (User is null || (uint)value >= (uint)WindowSizeNames.Length)
                return;
            var parts = WindowSizeNames[value].Split('×', StringSplitOptions.TrimEntries);
            User.WindowSize = new Vector2I(int.Parse(parts[0], CultureInfo.InvariantCulture), int.Parse(parts[1], CultureInfo.InvariantCulture));
        }
    }

    /// <summary>The upscaler choice: 0 TAAU, 1 FSR 1, 2 native resolution, 3 DLSS (<see cref="ApplyScaling"/>).</summary>
    public int Upscaler { get; set; }

    /// <summary>The 3D render scale used when <see cref="Upscaler"/> is not native.</summary>
    public float RenderScale { get; set; } = 0.75f;

    /// <summary>Whether the room lights that cast shadows do (the others never do).</summary>
    public bool RoomShadows
    {
        get => _roomShadows;
        set
        {
            _roomShadows = value;
            foreach (var light in _shadowLights)
                world!.Get<OmniLightSource>(light).Shadow.Casts = value;
        }
    }

    /// <summary>The room lights the scene gave shadows.</summary>
    public IReadOnlyList<Entity> ShadowLights => _shadowLights;

    // The scene's own values, which the relative options scale (captured once).
    public float BaseFogDensity { get; set; }

    public float BaseFogHeightDensity { get; set; }

    public float BaseGlowIntensity { get; set; } = 0.55f;

    public float BaseTonemapExposure { get; set; } = 1f;

    /// <summary>The <see cref="NeonOptionStore.Scene"/> options' values when captured: their "Reset to defaults".</summary>
    public Dictionary<string, float> Defaults { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Finds what the options act on and records the defaults and baselines. Call it once the city and the apartment are there, before
    /// applying saved settings or <c>--option</c> overrides.
    /// </summary>
    /// <param name="screen">The display's size, which leaves out the bigger window sizes.</param>
    public void Capture(Vector2I? screen = null)
    {
        if (screen is { X: > 0 } limit)
            WindowSizeNames = [.. CommonSizes.Where(s => s.Width <= limit.X && s.Height <= limit.Y).Select(s => SizeName(s.Width, s.Height))];
        if (world is not null)
        {
            _moon = First<DirectionalLightSource>(world);
            _probes = First<LightProbes>(world);
            _player = First<FirstPersonController>(world);
            _fps = First<FpsHud>(world);
            if (world.Resource<Apartment>() is { } apartment)
                foreach (var light in apartment.Lights.Values)
                    if (world.Read<OmniLightSource>(light).Shadow.Casts)
                        _shadowLights.Add(light);
        }

        CaptureBaselines();
    }

    /// <summary>Records the baselines, the upscaler state and every scene option's current value as its default.</summary>
    public void CaptureBaselines()
    {
        if (Environment is { } env)
        {
            BaseFogDensity = env.FogDensity;
            BaseFogHeightDensity = env.FogHeightDensity;
        }

        if (Profile is { } profile)
        {
            BaseGlowIntensity = profile.GlowIntensity > 0f ? profile.GlowIntensity : 0.55f;
            BaseTonemapExposure = profile.TonemapExposure > 0f ? profile.TonemapExposure : 1f;
        }

        if (Display is { } display)
        {
            var scale = display.Scaling3DScale;
            Upscaler = display.Scaling3DMode switch
            {
                Scaling3DMode.Dlss => 3,
                _ when scale >= 0.999f => 2,
                Scaling3DMode.Fsr => 1,
                _ => 0,
            };
            RenderScale = scale >= 0.999f ? 0.75f : scale;
        }

        Defaults.Clear();
        foreach (var option in NeonOptions.All)
            if (option.Store == NeonOptionStore.Scene)
                Defaults[option.Key] = option.Clamp(this, option.Get(this));
    }

    /// <summary>The value "Reset to defaults" restores to a scene option.</summary>
    public float DefaultOf(NeonOption option) =>
        Defaults.TryGetValue(option.Key, out var value) ? value : option.Clamp(this, option.Get(this));

    /// <summary>The live value of <paramref name="option"/>, made valid.</summary>
    public float Value(NeonOption option) => option.Clamp(this, option.Get(this));

    /// <summary>
    /// Sets <paramref name="option"/> (clamped) on the game and records a scene option in the settings file while it differs
    /// from its default. Returns the value applied.
    /// </summary>
    public float Apply(NeonOption option, float value)
    {
        value = option.Clamp(this, value);
        option.Set(this, value);
        if (option.Store == NeonOptionStore.Scene && User is { } user)
        {
            if (MathF.Abs(value - DefaultOf(option)) < 1e-4f)
                user.Config.EraseSectionKey(Section, option.Key);
            else
                user.Config.SetValue(Section, option.Key, (double)value);
        }

        return value;
    }

    /// <summary>Applies the saved scene options; unknown keys are dropped.</summary>
    public void ApplySaved()
    {
        if (User is not { } user)
            return;
        foreach (var key in user.Config.GetSectionKeys(Section).ToArray())
        {
            if (NeonOptions.Find(key) is { Store: NeonOptionStore.Scene } option)
                Apply(option, (float)user.Config.GetDouble(Section, key, DefaultOf(option)));
            else
                user.Config.EraseSectionKey(Section, key);
        }
    }

    /// <summary>Restores every option of <paramref name="page"/> to its default.</summary>
    public void Reset(string page)
    {
        foreach (var option in NeonOptions.All)
            if (option.Page == page && option.Store == NeonOptionStore.Scene)
                Apply(option, DefaultOf(option));
        switch (page)
        {
            case NeonOptions.Display:
                User?.Reset(UserSettingsSection.Display);
                break;
            case NeonOptions.Graphics:
                if (User is { } user && GameHost.Project is { } project)
                    user.Shadows = project.Rendering.Shadows;
                break;
            case NeonOptions.Audio:
                User?.Reset(UserSettingsSection.Audio);
                break;
        }
    }

    /// <summary>Applies <see cref="Upscaler"/> and <see cref="RenderScale"/> to the renderer.</summary>
    public void ApplyScaling()
    {
        if (Display is not { } display)
            return;
        if (Upscaler == 2)
        {
            if (display.Scaling3DMode == Scaling3DMode.Dlss)
                display.Scaling3DMode = Scaling3DMode.Taau; // at a scale of 1 DLSS still runs, as DLAA
            display.Scaling3DScale = 1f;
            return;
        }

        display.Scaling3DMode = Upscaler switch
        {
            1 => Scaling3DMode.Fsr,
            3 => Scaling3DMode.Dlss,
            _ => Scaling3DMode.Taau,
        };
        display.Scaling3DScale = RenderScale;
    }

    /// <summary>The preset every option of which matches, or the "Custom" index.</summary>
    public int CurrentPreset()
    {
        var presets = NeonOptions.Presets;
        for (var i = 0; i < presets.Length; i++)
        {
            var matches = true;
            foreach (var (key, value) in presets[i].Values)
            {
                if (NeonOptions.Find(key) is { } option && MathF.Abs(Value(option) - option.Clamp(this, value)) > 1e-3f)
                {
                    matches = false;
                    break;
                }
            }

            if (matches)
                return i;
        }

        return presets.Length;
    }

    /// <summary>Applies preset <paramref name="index"/>; "Custom" changes nothing.</summary>
    public void ApplyPreset(int index)
    {
        if ((uint)index >= (uint)NeonOptions.Presets.Length)
            return;
        foreach (var (key, value) in NeonOptions.Presets[index].Values)
            if (NeonOptions.Find(key) is { } option)
                Apply(option, value);
    }

    private static string SizeName(int width, int height) => string.Create(CultureInfo.InvariantCulture, $"{width} × {height}");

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
}
