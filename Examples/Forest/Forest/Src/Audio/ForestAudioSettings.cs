using MainframeEngine;

namespace Forest;

/// <summary>The player's audio volumes (linear 0–1 sliders over the bus layout's levels), saved in <see cref="ForestSettings"/>.</summary>
public sealed class ForestAudioSettings
{
    public float MasterVolume { get; set; } = 1f;

    public float AmbienceVolume { get; set; } = 1f;

    public float WaterVolume { get; set; } = 1f;

    public float FoleyVolume { get; set; } = 1f;

    /// <summary>Mutes everything (the master bus) without losing the volumes.</summary>
    public bool Muted { get; set; }

    /// <summary>The volume of <paramref name="bus"/> (1 for buses it does not control).</summary>
    public float Volume(string bus) => Math.Clamp(bus switch
    {
        AudioBusLayout.MasterBus => Muted ? 0f : MasterVolume,
        ForestAudio.AmbienceBus or ForestAudio.InteriorBus => AmbienceVolume,
        ForestAudio.WaterBus => WaterVolume,
        ForestAudio.FoleyBus => FoleyVolume,
        _ => 1f,
    }, 0f, 1f);
}
