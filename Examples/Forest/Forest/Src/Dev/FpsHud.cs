using System.Diagnostics;
using MainframeEngine;
using MainframeEngine.Ecs;
using Silk.NET.Input;

namespace Forest;

/// <summary>
/// The frame-rate readout in the top-right corner: frames per second, the average frame time and the slowest frame of
/// the last half second, and the upscaler that runs with its render scale. F3 toggles it. <see cref="ForestGame"/> adds it unless the run is a screenshot,
/// benchmark or autowalk (clean captures) or <c>++ --no-fps</c> was given. The values are published twice a second as
/// numbers (formatted by RmlUi), so it allocates nothing per frame. It is hidden while the game is being recorded
/// (<see cref="SceneTree.Recorder"/>).
/// </summary>
public struct FpsHud()
{
    /// <summary>How often the readout updates.</summary>
    public const float RefreshSeconds = 0.5f;

    /// <summary>Whether the player wants to see it.</summary>
    public bool Shown = true;

    /// <summary>Frames per second over the last refresh window.</summary>
    public float Fps;

    /// <summary>The average frame time in milliseconds over the last refresh window.</summary>
    public float FrameMs;

    /// <summary>The slowest frame in milliseconds over the last refresh window.</summary>
    public float MaxFrameMs;

    private float _elapsed, _slowest;
    private int _frames;

    internal bool KeyDown;
    private long _last;

    /// <summary>A frame at <paramref name="timestamp"/> of the <see cref="Stopwatch"/>: real time, since the game's own is the same every frame in a run with <c>--fixed-fps</c>.</summary>
    public bool Tick(long timestamp)
    {
        var delta = _last == 0 ? 0f : (float)Stopwatch.GetElapsedTime(_last, timestamp).TotalSeconds;
        _last = timestamp;
        return Sample(delta);
    }

    /// <summary>Adds one frame's time; true when a refresh window closed and the values changed.</summary>
    public bool Sample(float deltaSeconds)
    {
        if (deltaSeconds <= 0f)
            return false;
        _elapsed += deltaSeconds;
        _frames++;
        _slowest = MathF.Max(_slowest, deltaSeconds);
        if (_elapsed < RefreshSeconds)
            return false;

        Fps = _frames / _elapsed;
        FrameMs = 1000f * _elapsed / _frames;
        MaxFrameMs = 1000f * _slowest;
        _elapsed = 0f;
        _frames = 0;
        _slowest = 0f;
        return true;
    }
}

/// <summary>Counts the frames for <see cref="FpsHud"/>.</summary>
public static partial class FpsHudSystems
{
    /// <summary>Spawns the readout on its own UI layer above the game's.</summary>
    public static Entity Spawn(World world) => world.Spawn(new UiPage("Assets/UI/fps.rml") { Layer = 100, AutoFocus = false }, new FpsHud());

    [System(Schedule.PostUpdate)]
    private static void Count(Entity entity, ref FpsHud hud, ref UiPage page, Res<ForestGame> game, Res<InputState> input, ResMut<UiPages> pages)
    {
        var down = input.Value.IsKeyPressed(Key.F3);
        if (down && !hud.KeyDown)
            hud.Shown = !hud.Shown;
        hud.KeyDown = down;
        page.Visible = hud.Shown && game.Value.Tree.Recorder is not { IsRecording: true };
        hud.Tick(Stopwatch.GetTimestamp());
        var values = pages.Value[entity];
        values.Set("fps", hud.Fps);
        values.Set("ms", hud.FrameMs);
        values.Set("max", hud.MaxFrameMs);
        if (game.Value.Tree.Servers.Render is { Vulkan: { } vulkan })
        {
            values.Set("upscaler", RendererDisplay.UpscalerName(vulkan.ActiveScaling3DMode, vulkan.Scaling3DScale));
            values.Set("scale", MathF.Round(100f * vulkan.Scaling3DScale));
        }
    }
}
