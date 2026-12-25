using MainframeEngine;
using MainframeEngine.Ecs;
using Silk.NET.Input;

namespace Forest;

/// <summary>
/// The frame-rate readout in the top-right corner: frames per second, the average frame time and the slowest frame of
/// the last half second. F3 toggles it. <see cref="ForestGame"/> adds it unless the run is a screenshot,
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
    private static void Count(Entity entity, ref FpsHud hud, ref UiPage page, Res<ForestGame> game, Res<InputState> input, Res<ScheduleTime> time, ResMut<UiPages> pages)
    {
        var down = input.Value.IsKeyPressed(Key.F3);
        if (down && !hud.KeyDown)
            hud.Shown = !hud.Shown;
        hud.KeyDown = down;
        page.Visible = hud.Shown && game.Value.Tree.Recorder is not { IsRecording: true };
        if (!hud.Sample(time.Value.Delta))
            return;
        var values = pages.Value[entity];
        values.Set("fps", hud.Fps);
        values.Set("ms", hud.FrameMs);
        values.Set("max", hud.MaxFrameMs);
    }
}
