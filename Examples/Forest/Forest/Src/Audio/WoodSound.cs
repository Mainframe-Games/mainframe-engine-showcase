namespace Forest;

/// <summary>What is heard when a tree is cut down (<see cref="ForestSoundBank.Woodcutting"/>).</summary>
public enum WoodSound
{
    /// <summary>An axe bites into green wood.</summary>
    Chop,

    /// <summary>The axe goes through the air.</summary>
    Swish,

    /// <summary>The axe hits something that it does not cut.</summary>
    Thud,

    /// <summary>The wood that is left gives a little.</summary>
    Creak,

    /// <summary>It breaks: fibres tear for seconds.</summary>
    Break,

    /// <summary>The crown goes through the air and through other crowns.</summary>
    Fall,

    /// <summary>The tree hits the ground.</summary>
    Crash,

    /// <summary>The trunk goes into water.</summary>
    Splash,
}
