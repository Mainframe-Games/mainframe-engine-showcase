using MainframeEngine;
using MainframeEngine.Ecs;

namespace Forest;

/// <summary>
/// Every Forest sound: CC0 recordings (<c>Assets/Audio</c>, cut by <c>Tools/build_audio.py</c>, sources in <c>NOTICE.md</c>) decoded into memory. Each group is loaded
/// on first use; <see cref="Shared"/> is the process-wide bank the systems use, so a scene reload costs nothing.
/// </summary>
public sealed class ForestSoundBank
{
    /// <summary>Where the recordings are.</summary>
    public const string Folder = "Assets/Audio";

    /// <summary>Footstep variations per surface.</summary>
    public const int FootstepVariants = 6;

    /// <summary>Per-play pitch variation of a footstep (as a share of it).</summary>
    public const float FootstepPitchRandomness = 0.08f;

    public const float BirdPitchRandomness = 0.04f;

    /// <summary>The surfaces that have steps of their own.</summary>
    public static readonly string[] FootstepSurfaces =
        ["grass", "leaves", "moss", "rock", "dirt", "gravel", "mud", "water", "wood", "default", "sand"];

    /// <summary>Every <see cref="BirdSpecies"/>.</summary>
    public static readonly BirdSpecies[] AllSpecies = Enum.GetValues<BirdSpecies>();

    private static readonly Lazy<ForestSoundBank> s_shared = new(static () => new ForestSoundBank());

    private readonly Lazy<(AudioStream Roar, AudioStream Rustle)> _wind = new(static () => (Loop("ambience/wind"), Loop("ambience/leaves")));

    private readonly Lazy<(AudioStream Brook, AudioStream Falls, AudioStream Lapping)> _water =
        new(static () => (Loop("water/brook"), Loop("water/falls"), Loop("water/lapping")));

    private readonly Lazy<AudioStream> _surf = new(static () => Loop("water/surf"));

    private readonly Lazy<AudioStream[][]> _fishing = new(static () => Array.ConvertAll(Enum.GetValues<FishingSound>(), static it => it switch
    {
        FishingSound.Cast => Set("wood/swish", 3, FootstepPitchRandomness),
        FishingSound.Plop => Set("fishing/plop", 3, FootstepPitchRandomness),
        FishingSound.Splash => Set("fishing/splash", 3, FootstepPitchRandomness),
        _ => Set("fishing/snap", 1, FootstepPitchRandomness),
    }));

    private readonly Lazy<AudioStream> _reel = new(static () => Loop("fishing/reel"));

    private readonly Lazy<AudioStream> _fire = new(static () => Loop("fire/hearth"));

    private readonly Lazy<Dictionary<string, AudioStream[]>> _footsteps = new(static () =>
        FootstepSurfaces.ToDictionary(static it => it, static it => Set($"footsteps/{it}", FootstepVariants, FootstepPitchRandomness), StringComparer.Ordinal));

    private readonly Lazy<AudioStream[][]> _birds = new(static () => Array.ConvertAll(AllSpecies, static it => it switch
    {
        BirdSpecies.Wren => Set("birds/wren", 5, BirdPitchRandomness),
        BirdSpecies.CanyonWren => Set("birds/canyon-wren", 2, BirdPitchRandomness),
        BirdSpecies.Meadowlark => Set("birds/meadowlark", 4, BirdPitchRandomness),
        BirdSpecies.Songbird => Set("birds/songbird", 4, BirdPitchRandomness),
        BirdSpecies.Trill => Set("birds/trill", 4, BirdPitchRandomness),
        _ => Set("birds/jay", 5, BirdPitchRandomness),
    }));

    private readonly Lazy<AudioStream[][]> _woodcutting = new(static () => Array.ConvertAll(Enum.GetValues<WoodSound>(), static it => it switch
    {
        WoodSound.Chop => Set("wood/chop", 6, FootstepPitchRandomness),
        WoodSound.Swish => Set("wood/swish", 3, FootstepPitchRandomness),
        WoodSound.Thud => Set("wood/thud", 3, FootstepPitchRandomness),
        WoodSound.Creak => Set("wood/creak", 3, FootstepPitchRandomness),
        WoodSound.Break => Set("wood/break", 2, FootstepPitchRandomness),
        WoodSound.Fall => Set("wood/fall", 2, FootstepPitchRandomness),
        WoodSound.Splash => Set("fishing/splash", 3, FootstepPitchRandomness),
        _ => Set("wood/crash", 2, FootstepPitchRandomness),
    }));

    /// <summary>The bank the Forest's sounds come from.</summary>
    public static ForestSoundBank Shared => s_shared.Value;

    /// <summary>Wind in the trees: a stereo 31 s loop (the Ambience bed's low layer).</summary>
    public AudioStream WindRoar => _wind.Value.Roar;

    /// <summary>Leaves in the gusts: a stereo 23 s loop (the bed's high layer).</summary>
    public AudioStream LeafRustle => _wind.Value.Rustle;

    /// <summary>A mountain stream: a mono 27 s loop.</summary>
    public AudioStream Brook => _water.Value.Brook;

    /// <summary>Rushing falls: a mono 17 s loop.</summary>
    public AudioStream Falls => _water.Value.Falls;

    /// <summary>Still water that laps at a shore: a mono 25 s loop.</summary>
    public AudioStream Lapping => _water.Value.Lapping;

    /// <summary>Waves that roll in on a flat beach: a mono loop.</summary>
    public AudioStream Surf => _surf.Value;

    /// <summary>The clicks of a fishing reel: a mono loop.</summary>
    public AudioStream Reel => _reel.Value;

    /// <summary>The cabin's hearth fire: a mono 26 s loop that crackles.</summary>
    public AudioStream Fire => _fire.Value;

    /// <summary>
    /// The <see cref="FootstepVariants"/> variations for <paramref name="surface"/>; unknown surfaces (and a terrain
    /// layer named <c>leaf_litter</c> or <c>path</c>) map to their nearest set, else <c>default</c>.
    /// </summary>
    public AudioStream[] Footsteps(string? surface)
    {
        var sets = _footsteps.Value;
        return sets.TryGetValue(surface ?? "default", out var set) ? set : sets[MapSurface(surface)];
    }

    /// <summary>The songs and calls of <paramref name="species"/>.</summary>
    public AudioStream[] Birds(BirdSpecies species) => _birds.Value[(int)species];

    /// <summary>The variations of what an axe and a falling tree sound like.</summary>
    public AudioStream[] Woodcutting(WoodSound sound) => _woodcutting.Value[(int)sound];

    /// <summary>The variations of what is heard while fishing.</summary>
    public AudioStream[] Fishing(FishingSound sound) => _fishing.Value[(int)sound];

    /// <summary>Loads every group now, side by side (a loading screen, or before an allocation window).</summary>
    public void Preload() => Parallel.Invoke(
        () => _ = _wind.Value,
        () => _ = _water.Value,
        () => _ = _surf.Value,
        () => _ = _fishing.Value,
        () => _ = _reel.Value,
        () => _ = _fire.Value,
        () => _ = _footsteps.Value,
        () => _ = _birds.Value,
        () => _ = _woodcutting.Value);

    /// <summary>The set an unknown surface name uses.</summary>
    public static string MapSurface(string? surface) => surface switch
    {
        "leaf_litter" or "litter" or "forest_floor" => "leaves",
        "path" or "soil" or "earth" => "dirt",
        "stone" or "cliff" or "boulder" => "rock",
        "pebbles" or "shingle" => "gravel",
        "planks" or "bridge" or "log" => "wood",
        "shallow" or "stream" => "water",
        _ => "default",
    };

    private static AudioStream[] Set(string name, int count, float pitchRandomness)
    {
        var set = new AudioStream[count];
        for (var i = 0; i < count; i++)
        {
            set[i] = Load($"{name}-{i + 1}");
            set[i].PitchRandomness = pitchRandomness;
        }

        return set;
    }

    private static AudioStream Loop(string name)
    {
        var stream = Load(name);
        stream.Loop = true;
        return stream;
    }

    private static AudioStream Load(string name)
    {
        var stream = AudioStream.Load($"{Folder}/{name}.ogg");
        stream.Preload(); // decoded here, not when it is first played
        ResourceHandle.Of(stream); // made here: the first handle of a resource allocates, and playing must not
        return stream;
    }
}
