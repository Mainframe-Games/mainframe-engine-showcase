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

    internal bool Captured, Down;
}

/// <summary>
/// Adds up how far the mouse went, from its motion events. <see cref="InputState.MousePosition"/> cannot tell while the mouse is captured: motion counts on from zero there, and
/// a button sets it to where the hidden pointer was left, so that each click would throw the view about.
/// </summary>
public sealed class MouseMotion : IInputServer
{
    private Vector2 _moved;

    /// <inheritdoc/>
    public bool HandleInput(InputEvent inputEvent)
    {
        if (inputEvent is InputEventMouseMotion motion)
            _moved += motion.Relative;
        return false;
    }

    /// <summary>The way since the last call.</summary>
    internal Vector2 Take()
    {
        var moved = _moved;
        _moved = Vector2.Zero;
        return moved;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
    }
}

/// <summary>Reads <see cref="MouseLook"/>.</summary>
public static partial class MouseLookSystems
{
    [System]
    private static void Read(ResMut<MouseLook> look, ResMut<MouseMotion> motion, Res<InputState> input)
    {
        ref var mouse = ref look.Value;
        var moved = motion.Value.Take();
        var captured = input.Value is { MouseMode: MouseMode.Captured, IsWindowFocused: true };
        mouse.Moved = captured && mouse.Captured ? moved : Vector2.Zero; // not the way to where it was caught
        mouse.Captured = captured;
        var down = input.Value.IsMouseButtonPressed(Silk.NET.Input.MouseButton.Left);
        mouse.Clicked = down && !mouse.Down;
        mouse.Down = down;
    }
}
