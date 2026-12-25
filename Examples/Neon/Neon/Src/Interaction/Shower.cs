using MainframeEngine;
using MainframeEngine.Ecs;
using DrawingColor = System.Drawing.Color;

namespace Neon;

/// <summary>
/// The walk-in shower, on the entity with its <see cref="Appliance"/>: while the water runs (its streaks and steam <see cref="RunsWith"/> it) the shower's glass slowly mists, over
/// about 20 s, and clears over 12 s after.
/// </summary>
/// <param name="glass">The glass's material: this shower's own copy.</param>
[Component]
public struct Shower(ResourceHandle<Material> glass)
{
    /// <summary>The glass's material: this shower's own copy.</summary>
    public ResourceHandle<Material> Glass = glass;

    /// <summary>The colour of the glass when it is clear (ARGB).</summary>
    public int Clear = (glass.Value as StandardMaterial3D)?.AlbedoColor.ToArgb() ?? 0;

    /// <summary>How misted the glass is, 0 (clear) to 1.</summary>
    public float Mist;
}

/// <summary>Mists the shower's glass.</summary>
public static partial class ShowerSystems
{
    [System]
    [After(typeof(ApplianceSystems), "Use")]
    private static void Mist(ref Shower shower, in Appliance water, Res<ScheduleTime> time)
    {
        var target = water.IsOn ? 1f : 0f;
        if (shower.Mist == target)
            return;
        shower.Mist = Ease.Toward(shower.Mist, target, time.Value.Delta / (water.IsOn ? 20f : 12f));
        if (shower.Glass.Value is not StandardMaterial3D glass)
            return;
        var m = Ease.Smooth(shower.Mist);
        var clear = DrawingColor.FromArgb(shower.Clear);
        glass.AlbedoColor = DrawingColor.FromArgb(Mix(clear.A, 170, m), Mix(clear.R, 215, m), Mix(clear.G, 220, m), Mix(clear.B, 228, m));
        glass.Roughness = 0.04f + 0.5f * m;
    }

    private static int Mix(int from, int to, float t) => (int)(from + (to - from) * t);
}
