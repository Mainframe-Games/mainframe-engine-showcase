using System.Numerics;
using MainframeEngine;
using MainframeEngine.Ecs;

namespace Neon;

/// <summary>
/// The wall TV: <c>interact</c> turns it on, flips through <see cref="ChannelCount"/> channels and turns it off after
/// the last. The picture is <see cref="Screen"/>'s emission (this TV's own material): a channel's
/// <see cref="ChannelTexture"/> when one is set (the TV's sub-viewport feeds), else a flat channel colour.
/// </summary>
[Component]
public struct Tv()
{
    /// <summary>How bright the picture is.</summary>
    public float Brightness = 3f;
}

/// <summary>What was the signal ChannelChanged: send it with an <see cref="EventWriter{T}"/>, read it with an <see cref="EventReader{T}"/>.</summary>
public readonly record struct TvChannelChanged(Entity Source, int Value);

// 1.x: what else Tv had. Port it, then delete this comment.
//
// private static readonly Vector3[] Fallback = [new(0.2f, 0.55f, 1f), new(1f, 0.25f, 0.65f), new(0.95f, 0.75f, 0.25f)];
//
// /// <summary>The channel shown while on (0-based).</summary>
// public int Channel { get; private set; }
//
// public int ChannelCount { get; set; } = 3;
//
// /// <summary>The screen's material (emission is the picture).</summary>
// public StandardMaterial3D? Screen { get; set; }
//
// /// <summary>Per channel, the picture (null: the channel's flat colour).</summary>
// public Func<int, Texture2D?>? ChannelTexture { get; set; }
//
// public override string Verb => !IsOn ? Verbs.TurnOn : Channel == ChannelCount - 1 ? Verbs.TurnOff : Verbs.NextChannel;
//
// public override void Interact()
// {
//     if (!IsOn)
//     {
//         Channel = 0;
//         SetOn(true);
//         return;
//     }
//
//     if (Channel == ChannelCount - 1)
//     {
//         SetOn(false);
//         return;
//     }
//
//     Channel++;
//     ShowPicture();
//     ChannelChanged?.Invoke(Channel);
// }
//
// protected override void OnSwitched(bool on) => ShowPicture();
//
// private void ShowPicture()
// {
//     if (Screen is not { } screen)
//         return;
//     if (!IsOn)
//     {
//         screen.EmissionEnergy = 0f;
//         screen.EmissionTexture = null;
//         return;
//     }
//
//     var texture = ChannelTexture?.Invoke(Channel);
//     screen.EmissionTexture = texture;
//     var c = texture is null ? Fallback[Channel % Fallback.Length] : Vector3.One;
//     screen.EmissionColor = System.Drawing.Color.FromArgb(255, (int)(c.X * 255), (int)(c.Y * 255), (int)(c.Z * 255));
//     screen.EmissionEnergy = Brightness;
// }

/// <summary>
/// The stereo: <c>interact</c> plays the first track, skips to the next, and stops after the last. The music itself is
/// the audio's (it listens to <see cref="TrackChanged"/>); this keeps the state and lights the stereo's display.
/// </summary>
[Component]
public struct Stereo : ITag;

/// <summary>What was the signal TrackChanged: send it with an <see cref="EventWriter{T}"/>, read it with an <see cref="EventReader{T}"/>.</summary>
public readonly record struct StereoTrackChanged(Entity Source, int Value);

// 1.x: what else Stereo had. Port it, then delete this comment.
//
// /// <summary>The track playing while on (0-based).</summary>
// public int Track { get; private set; }
//
// public int TrackCount { get; set; } = 2;
//
// /// <summary>The display's glow (this stereo's own material).</summary>
// public StandardMaterial3D? Display { get; set; }
//
// public override string Verb => !IsOn ? Verbs.PlayMusic : Track == TrackCount - 1 ? Verbs.StopMusic : Verbs.NextTrack;
//
// public override void Interact()
// {
//     if (!IsOn)
//     {
//         Track = 0;
//         SetOn(true);
//     }
//     else if (Track == TrackCount - 1)
//     {
//         SetOn(false);
//     }
//     else
//     {
//         Track++;
//         TrackChanged?.Invoke(Track);
//     }
// }
//
// /// <summary>Plays <paramref name="track"/> (or stops with -1), as the terminal's <c>music</c> command does.</summary>
// public void Play(int track)
// {
//     if (track < 0)
//     {
//         SetOn(false);
//         return;
//     }
//
//     Track = Math.Clamp(track, 0, TrackCount - 1);
//     if (!IsOn)
//         SetOn(true);
//     else
//         TrackChanged?.Invoke(Track);
// }
//
// protected override void OnSwitched(bool on)
// {
//     if (Display is not null)
//         Display.EmissionEnergy = on ? 4f : 0.3f;
//     if (IsInsideTree)
//         TrackChanged?.Invoke(on ? Track : -1);
// }
