namespace Forest;

/// <summary>Whether the player's body listens to the player: a world resource. The pause menu and the other cameras turn it off.</summary>
public struct PlayerControl()
{
    /// <summary>The player walks, looks around and uses things.</summary>
    public bool Enabled = true;

    /// <summary><c>pause</c> (Escape, Start) lets go of the mouse. Off when a pause menu opens on it.</summary>
    public bool ReleaseMouseOnPause = true;

    /// <summary>Whether the mouse may be captured (the <c>++ --no-capture</c> game argument turns it off).</summary>
    public bool MayCapture = true;
}
