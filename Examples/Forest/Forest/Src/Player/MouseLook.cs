using System.Numerics;
using MainframeEngine;
using MainframeEngine.Ecs;

namespace Forest;

/// <summary>How far the mouse went since the last frame while it is captured, for the player's view and the free camera: a world resource.</summary>
public struct MouseLook
{
    /// <summary>In the mouse's counts, +Y down.</summary>
    public Vector2 Moved;

    /// <summary>The left button went down.</summary>
    public bool Clicked;

    internal Vector2 Last;
    internal bool Captured, Down;
}

/// <summary>Reads <see cref="MouseLook"/>.</summary>
public static partial class MouseLookSystems
{
    [System]
    private static void Read(ResMut<MouseLook> look, Res<InputState> input)
    {
        ref var mouse = ref look.Value;
        var place = input.Value.MousePosition;
        var captured = input.Value is { MouseMode: MouseMode.Captured, IsWindowFocused: true };
        // While it is captured the engine counts the motion on from where the mouse was, so its first value after that says nothing.
        mouse.Moved = captured && mouse.Captured ? place - mouse.Last : Vector2.Zero;
        mouse.Captured = captured;
        mouse.Last = place;
        var down = input.Value.IsMouseButtonPressed(Silk.NET.Input.MouseButton.Left);
        mouse.Clicked = down && !mouse.Down;
        mouse.Down = down;
    }
}
