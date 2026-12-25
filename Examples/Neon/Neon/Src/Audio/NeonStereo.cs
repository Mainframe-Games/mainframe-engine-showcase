using System.Numerics;
using MainframeEngine;
using MainframeEngine.Ecs;

namespace Neon;

/// <summary>
/// The music of the <see cref="Stereo"/>: <see cref="NeonMusic.Songs"/>, a <see cref="MusicPlayer"/> each, on the
/// <see cref="NeonAudio.MusicBus"/>. Adaptive music has no place, so this gives it one: every frame it sets the
/// playing song's level from the listener's distance to <see cref="Position"/> (inverse, full within
/// <see cref="UnitSize"/>) and its <see cref="NeonMusic.MuffleParameter"/> from <see cref="Muffle"/>, which
/// <see cref="NeonAudioSystems"/> sets from the listener's room and the doors in between. A world resource. Nothing
/// allocates per frame.
/// </summary>
public sealed class NeonStereo
{
    private readonly Entity[] _songs = new Entity[NeonMusic.Songs.Count];
    private readonly bool[] _loaded = new bool[NeonMusic.Songs.Count];
    private int _muffleIndex = -1;
    private bool _snapped;

    /// <summary>Where the stereo is (world space).</summary>
    public Vector3 Position { get; set; }

    /// <summary>0: the listener is in the room with the stereo; 1: far off behind closed doors.</summary>
    public float Muffle { get; set; }

    /// <summary>The music's level at the stereo (dB, on top of the Music bus).</summary>
    public float VolumeDb { get; set; }

    /// <summary>Distance within which the music is at full level (m).</summary>
    public float UnitSize { get; set; } = 3f;

    /// <summary>The quietest the distance makes it (dB below <see cref="VolumeDb"/>).</summary>
    public float MaxDistanceDropDb { get; set; } = 24f;

    /// <summary>The stems' folder (null: <see cref="NeonMusic.CacheFolder"/>).</summary>
    public string? StemFolder { get; set; }

    /// <summary>Load the songs into memory instead of streaming them (tests: exact, no streaming thread).</summary>
    public bool InMemory { get; set; }

    /// <summary>The song that plays, −1 for none.</summary>
    public int Current { get; private set; } = -1;

    /// <summary>The song that plays, or null.</summary>
    public NeonSong? CurrentSong => Current >= 0 ? NeonMusic.Songs[Current] : null;

    /// <summary>The entities with the songs' <see cref="MusicPlayer"/>s.</summary>
    public IReadOnlyList<Entity> Songs => _songs;

    /// <summary>Spawns the players. The stems are rendered (or found in the cache) now with <paramref name="preload"/>, else at a song's first play.</summary>
    public void Spawn(World world, bool preload)
    {
        for (var i = 0; i < _songs.Length; i++)
        {
            _songs[i] = world.Spawn(new MusicPlayer { Bus = AudioBusName.Of(NeonAudio.MusicBus), Playing = false, VolumeDb = VolumeDb });
            if (preload)
                Load(i, ref world.Get<MusicPlayer>(_songs[i]));
        }
    }

    /// <summary>Plays song <paramref name="index"/> and stops any other; −1 stops the music.</summary>
    internal void Play(int index, LookupMut<MusicPlayer> players)
    {
        if (index == Current || !players.Has(_songs[0]))
            return;
        if (Current >= 0)
            players[_songs[Current]].Playing = false;
        Current = index;
        _snapped = false;
        if (index < 0)
            return;
        ref var player = ref players[_songs[index]];
        Load(index, ref player);
        player.Playing = true;
    }

    /// <summary>Sets the playing song's level and muffle for a listener at <paramref name="listener"/>.</summary>
    internal void Place(Vector3 listener, LookupMut<MusicPlayer> players, MusicPlayers instances)
    {
        if (Current < 0)
            return;
        players[_songs[Current]].VolumeDb = LevelAt(listener);
        if (instances.Of(_songs[Current]) is not { } music)
            return; // from its first frame on
        if (_muffleIndex < 0)
            _muffleIndex = music.GetParameterIndex(NeonMusic.MuffleParameter);
        if (_muffleIndex < 0)
            return;
        if (_snapped)
            music.SetParameter(_muffleIndex, Muffle);
        else
            music.SetParameterImmediate(_muffleIndex, Muffle);
        _snapped = true;
    }

    /// <summary>The level the distance from <paramref name="listener"/> gives (dB).</summary>
    public float LevelAt(Vector3 listener)
    {
        var d = Vector3.Distance(listener, Position);
        var unit = MathF.Max(UnitSize, 0.1f);
        var drop = d <= unit ? 0f : 20f * MathF.Log10(unit / d);
        return VolumeDb + MathF.Max(drop, -MaxDistanceDropDb);
    }

    private void Load(int index, ref MusicPlayer player)
    {
        if (_loaded[index])
            return;
        _loaded[index] = true;
        player.Music = ResourceHandle.Of(NeonMusic.CreateMusic(index, folder: StemFolder, inMemory: InMemory));
    }
}

/// <summary>Has the <see cref="NeonStereo"/> play what the <see cref="Stereo"/> says.</summary>
public static partial class NeonStereoSystems
{
    [System]
    [After(typeof(MediaSystems), "Use")]
    private static void Follow(in Stereo stereo, in Appliance power, in GlobalTransform place, ResMut<NeonStereo> music, LookupMut<MusicPlayer> players)
    {
        music.Value.Position = place.Translation;
        music.Value.Play(power.IsOn ? stereo.Track : -1, players);
    }

    [System]
    [After(typeof(NeonStereoSystems), nameof(Follow))]
    [After(typeof(NeonAudioSystems), "Rooms")]
    private static void Place(ResMut<NeonStereo> music, LookupMut<MusicPlayer> players, Res<MusicPlayers> instances, Res<SceneView> view) =>
        music.Value.Place(view.Value.HasCamera ? view.Value.Position : Vector3.Zero, players, instances.Value);
}
