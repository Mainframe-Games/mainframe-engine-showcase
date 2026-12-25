using MainframeEngine;
using MainframeEngine.Ecs;
using DrawingColor = System.Drawing.Color;

namespace Neon;

/// <summary>
/// The wall TV, on the entity with its <see cref="Appliance"/>: <c>interact</c> turns it on, flips through <see cref="ChannelCount"/> channels and turns it off after the last. The
/// picture is the emission of the <see cref="Screen"/>'s material; <see cref="TvPicture"/> draws the channels.
/// </summary>
[Component]
public struct Tv()
{
    /// <summary>The channel shown while on (0-based).</summary>
    public int Channel;

    public int ChannelCount = 3;

    /// <summary>The screen's material (emission is the picture): this TV's own.</summary>
    public ResourceHandle<Material> Screen;

    /// <summary>How bright the picture is.</summary>
    public float Brightness = 2.6f;

    /// <summary>What <c>interact</c> does: on at the first channel, the next, off after the last.</summary>
    public void Press(ref Appliance power)
    {
        if (!power.IsOn)
            (Channel, power.IsOn) = (0, true);
        else if (Channel == ChannelCount - 1)
            power.IsOn = false;
        else
            Channel++;
    }
}

/// <summary>
/// The stereo, on the entity with its <see cref="Appliance"/>: <c>interact</c> plays the first track, skips to the next, and stops after the last. The music itself is
/// <see cref="NeonStereo"/>'s; this is what it should play.
/// </summary>
[Component]
public struct Stereo()
{
    /// <summary>The track playing while on (0-based).</summary>
    public int Track;

    public int TrackCount = 2;

    /// <summary>The display's material: this stereo's own.</summary>
    public ResourceHandle<Material> Display;

    /// <summary>What <c>interact</c> does: the first track, the next, off after the last.</summary>
    public void Press(ref Appliance power)
    {
        if (!power.IsOn)
            (Track, power.IsOn) = (0, true);
        else if (Track == TrackCount - 1)
            power.IsOn = false;
        else
            Track++;
    }

    /// <summary>Plays <paramref name="track"/>, or stops with −1.</summary>
    public void Play(ref Appliance power, int track)
    {
        power.IsOn = track >= 0;
        if (power.IsOn)
            Track = Math.Clamp(track, 0, TrackCount - 1);
    }
}

/// <summary>Runs the <see cref="Tv"/> and the <see cref="Stereo"/>.</summary>
public static partial class MediaSystems
{
    [System]
    [After(typeof(InteractorSystems), "Reach")]
    private static void Use(EventReader<Used> used, LookupMut<Appliance> appliances, LookupMut<Tv> tvs, LookupMut<Stereo> stereos)
    {
        foreach (ref readonly var use in used)
        {
            if (tvs.Has(use.Target))
                tvs[use.Target].Press(ref appliances[use.Target]);
            else if (stereos.Has(use.Target))
                stereos[use.Target].Press(ref appliances[use.Target]);
        }
    }

    [System]
    [After(typeof(MediaSystems), nameof(Use))]
    private static void ShowTv(in Tv tv, ref Appliance power)
    {
        power.WhenOn = tv.Channel == tv.ChannelCount - 1 ? Verbs.TurnOff : Verbs.NextChannel;
        if (tv.Screen.Value is not StandardMaterial3D screen)
            return;
        var energy = power.IsOn ? tv.Brightness : 0f;
        if (screen.EmissionEnergy == energy)
            return;
        screen.EmissionColor = DrawingColor.White;
        screen.EmissionEnergy = energy;
    }

    [System]
    [After(typeof(MediaSystems), nameof(Use))]
    private static void ShowStereo(in Stereo stereo, ref Appliance power)
    {
        power.WhenOff = Verbs.PlayMusic;
        power.WhenOn = stereo.Track == stereo.TrackCount - 1 ? Verbs.StopMusic : Verbs.NextTrack;
        var energy = power.IsOn ? 4f : 0.3f;
        if (stereo.Display.Value is StandardMaterial3D display && display.EmissionEnergy != energy)
            display.EmissionEnergy = energy;
    }
}
