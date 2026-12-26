using System.Numerics;

namespace Forest;

/// <summary>What is heard while fishing (<see cref="ForestSoundBank.Fishing"/>).</summary>
public enum FishingSound
{
    /// <summary>The rod goes through the air.</summary>
    Cast,

    /// <summary>The float lands, or is pulled under.</summary>
    Plop,

    /// <summary>A fish thrashes at the surface.</summary>
    Splash,

    /// <summary>The line breaks.</summary>
    Snap,
}

/// <summary>A kind of fish.</summary>
/// <param name="Name">Its name.</param>
/// <param name="Model">Its model in <c>Assets/Art/Fish</c>, one metre long.</param>
/// <param name="LightKg">What the lightest weighs.</param>
/// <param name="HeavyKg">What the heaviest weighs.</param>
/// <param name="CmAt1Kg">How long one of a kilogram is, in centimetres.</param>
/// <param name="Fight">How hard it pulls, 1 for a trout.</param>
public sealed record FishKind(string Name, string Model, float LightKg, float HeavyKg, float CmAt1Kg, float Fight)
{
    public static readonly FishKind Trout = new("Brown trout", "trout", 0.3f, 4.5f, 44f, 1f);
    public static readonly FishKind Perch = new("Perch", "perch", 0.15f, 1.6f, 39f, 0.8f);
    public static readonly FishKind Pike = new("Pike", "pike", 1.2f, 11f, 53f, 1.15f);
    public static readonly FishKind Bass = new("Sea bass", "bass", 0.5f, 6f, 45f, 1.1f);

    public static readonly FishKind[] All = [Trout, Perch, Pike, Bass];

    /// <summary>The length of one that weighs so much, metres: fish of a kind have the same shape.</summary>
    public float LengthOf(float kg) => CmAt1Kg * 0.01f * MathF.Cbrt(kg);
}

/// <summary>Where the float is.</summary>
public enum FishingWater
{
    River,
    Lake,
    Sea,
}

/// <summary>One fish.</summary>
/// <param name="Kind">What it is.</param>
/// <param name="Kg">What it weighs.</param>
public readonly record struct Fish(FishKind Kind, float Kg)
{
    public float Length => Kind.LengthOf(Kg);

    /// <summary>The fish that bites in a water. Most are small.</summary>
    public static Fish Bite(FishingWater water, ref ForestRandom random)
    {
        var chance = random.NextFloat();
        var kind = water switch
        {
            FishingWater.Sea => FishKind.Bass,
            FishingWater.River => chance < 0.85f ? FishKind.Trout : FishKind.Perch,
            _ => chance < 0.45f ? FishKind.Perch : chance < 0.8f ? FishKind.Trout : FishKind.Pike,
        };
        var size = random.NextFloat();
        return new Fish(kind, float.Lerp(kind.LightKg, kind.HeavyKg, size * size * size));
    }
}

/// <summary>What became of a <see cref="FishFight"/>.</summary>
public enum FightEnd
{
    None,
    Landed,

    /// <summary>The line was too tight.</summary>
    Snapped,

    /// <summary>It was slack for too long.</summary>
    Lost,
}

/// <summary>
/// A hooked fish at the end of a line: it runs and rests in turn and tires. Reeling brings it closer and tightens the line, much more so while it runs; without reeling a run takes
/// line, and a line that stays slack lets it go.
/// </summary>
public struct FishFight
{
    /// <summary>Metres from the angler at which it is landed.</summary>
    public const float Near = 2.6f;

    /// <summary>Metres of line on the reel.</summary>
    public const float LineLength = 60f;

    /// <summary>Seconds of slack line until the fish is off.</summary>
    public const float SlackSeconds = 2.5f;

    private const float Slack = 0.06f;

    private readonly float _strength;
    private float _turn, _slack;

    public FishFight(Fish fish, float distance)
    {
        Fish = fish;
        Distance = distance;
        Tension = 0.35f;
        Stamina = 1f;
        _strength = fish.Kind.Fight * (0.55f + 0.45f * MathF.Cbrt(fish.Kg));
        _turn = 0.8f;
        IsRunning = true;
    }

    public Fish Fish { get; }

    /// <summary>Metres of line that are out.</summary>
    public float Distance { get; private set; }

    /// <summary>How tight the line is: it snaps at 1.</summary>
    public float Tension { get; private set; }

    /// <summary>What the fish has left, 1 to 0.</summary>
    public float Stamina { get; private set; }

    public bool IsRunning { get; private set; }

    /// <summary>To which side it swims, −1 to 1.</summary>
    public float Side { get; private set; }

    /// <summary>One frame.</summary>
    public FightEnd Update(bool reels, float delta, ref ForestRandom random)
    {
        _turn -= delta;
        if (_turn <= 0f)
        {
            IsRunning = !IsRunning && Stamina > 0.05f;
            _turn = IsRunning ? random.Range(0.7f, 1.3f + Stamina) : random.Range(1.2f, 2.4f) + (1f - Stamina);
            if (IsRunning)
                Side = random.NextSigned();
        }

        var pull = IsRunning ? _strength * (0.35f + 0.65f * Stamina) : 0.12f * _strength;
        if (reels)
        {
            Tension += (IsRunning ? 0.28f + 0.34f * pull : 0.42f * (0.45f + 0.15f * pull - Tension)) * delta;
            Distance -= (IsRunning ? 0.25f : 2.3f / (1f + 0.35f * pull)) * delta;
            Stamina -= (IsRunning ? 0.13f : 0.06f) / MathF.Max(_strength, 0.4f) * delta;
        }
        else
        {
            var rest = IsRunning ? 0.3f : 0f; // the reel gives line, with a little brake
            Tension += (rest - Tension) * (1f - MathF.Exp(-1.6f * delta));
            Distance += IsRunning ? 1.6f * pull * delta : 0f;
            Stamina -= (IsRunning ? 0.09f : 0f) / MathF.Max(_strength, 0.4f) * delta;
        }

        Stamina = MathF.Max(Stamina, 0f);
        _slack = Tension < Slack ? _slack + delta : 0f;
        if (Tension >= 1f || Distance >= LineLength)
            return FightEnd.Snapped;
        if (_slack >= SlackSeconds)
            return FightEnd.Lost;
        return Distance <= Near ? FightEnd.Landed : FightEnd.None;
    }
}
