using System.Numerics;
using MainframeEngine;

namespace Forest;

/// <summary>What a place of the land is: its icon on the map.</summary>
public enum PlaceKind
{
    Cabin,
    Beach,
    Cave,
    Waterfall,
    Lake,
    Tower,
    Mine,
    Fishing,
    Camp,
    Shack,
    Stones,
    Summit,
}

/// <summary>A place worth walking to.</summary>
/// <param name="Name">Its name, for <c>Tr</c>.</param>
/// <param name="Kind">What it is.</param>
/// <param name="At">Where, along X and Z.</param>
public sealed record LandPlace(string Name, PlaceKind Kind, Vector2 At)
{
    /// <summary>Metres around it without trees.</summary>
    public float Clearing { get; init; }

    /// <summary>The model that stands there (<c>Assets/Art/Places</c>); none for the cabin and what the land itself makes.</summary>
    public string? Model { get; init; }

    /// <summary>The height of the model's floor.</summary>
    public float Level { get; init; }

    /// <summary>How the model is turned: its front looks along +Z at 0, along +X at 90.</summary>
    public float YawDegrees { get; init; }

    /// <summary>Metres of level ground under it; 0: the ground stays as it is.</summary>
    public float Pad { get; init; }

    /// <summary>The width of the slope around the level ground.</summary>
    public float PadFade { get; init; } = 10f;

    /// <summary>Metres across of the way into the hill, for a cave or a mine: the ground has a hole there, and the level ground is before it.</summary>
    public float Mouth { get; init; }

    /// <summary>Metres from the mouth to where there is ground over the way in.</summary>
    public float MouthDepth { get; init; } = 5.5f;

    /// <summary>Where the travelling player arrives, from the model along its own X and Z.</summary>
    public Vector2 Arrival { get; init; } = new(0f, 8f);

    /// <summary>Where they look then, turned as the model is; none: at the place.</summary>
    public float? ArrivalYawDegrees { get; init; }

    /// <summary>Its icon on the map (<c>Assets/UI/map</c>, drawn by <c>Tools/world/map_picture.py</c>).</summary>
    public string Icon { get; } = $"/Assets/UI/map/{Kind.ToString().ToLowerInvariant()}.png";

    /// <summary>The way the front looks.</summary>
    public Vector2 Front => new(MathF.Sin(float.DegreesToRadians(YawDegrees)), MathF.Cos(float.DegreesToRadians(YawDegrees)));

    /// <summary>A place in the world from one in the model, along X and Z.</summary>
    public Vector2 ToWorld(Vector2 own) => At + new Vector2(Front.Y, -Front.X) * own.X + Front * own.Y;
}

/// <summary>The places of the land (docs/design/forest-world.md). Their ground is part of the recipe (<see cref="ForestLand"/>): run <c>just forest-land</c> after moving one.</summary>
public static class LandPlaces
{
    // A view without trees, from the cabin's door down to the bay.
    private const float ViewHalfWidth = 9f, ViewSpread = 0.07f, ViewLength = 900f;

    /// <summary>All of them, the cabin first.</summary>
    public static readonly LandPlace[] All =
    [
        new("Cabin", PlaceKind.Cabin, new(-1130f, -60f)) { Clearing = 17f, Level = 34.3f, YawDegrees = 290f, Pad = 9f, PadFade = 14f, Arrival = new(1f, 9f) },
        new("The bay", PlaceKind.Beach, new(-2066f, 420f)) { Arrival = default, ArrivalYawDegrees = 235f },
        new("Mirror Lake", PlaceKind.Lake, new(420f, 380f)) { Arrival = new(-318f, 60f) },
        new("Ledge Falls", PlaceKind.Waterfall, new(-28f, 499f)) { YawDegrees = 270f, Arrival = new(-14f, 62f) },
        new("Sea Cave", PlaceKind.Cave, new(-2764f, -1232f)) { Model = "cave_sea", Level = 2f, YawDegrees = 281f, Pad = 6f, PadFade = 3f, Mouth = 6.6f, MouthDepth = 4.6f, Clearing = 12f },
        new("Falls Cave", PlaceKind.Cave, new(-68.7f, 466f)) { Model = "cave_fall", Level = 11.2f, YawDegrees = 304f, Pad = 5f, PadFade = 3f, Mouth = 5.6f, MouthDepth = 4.2f, Clearing = 9f },
        new("Crystal Cave", PlaceKind.Cave, new(1340f, -636f)) { Model = "cave_deep", Level = 215.7f, Pad = 6f, PadFade = 3f, Mouth = 5f, MouthDepth = 5f, Clearing = 11f },
        new("Old Mine", PlaceKind.Mine, new(284f, -668f)) { Model = "mine", Level = 146.9f, Pad = 6f, PadFade = 3f, Mouth = 5.2f, MouthDepth = 5f, Clearing = 12f },
        new("Lookout Tower", PlaceKind.Tower, new(-298f, -1102f)) { Model = "tower", Level = 354.4f, Pad = 6f, PadFade = 12f, Clearing = 90f, Arrival = new(-6f, 6f) },
        new("Jetty", PlaceKind.Fishing, new(588f, 116f)) { Model = "jetty", Level = 52f, Clearing = 9f, Arrival = new(0f, -4.5f) },
        new("Campsite", PlaceKind.Camp, new(40f, 385f)) { Model = "camp", Level = 52f, YawDegrees = 90f, Pad = 6f, Clearing = 9f, Arrival = new(1f, 5f) },
        new("Ruined Shack", PlaceKind.Shack, new(-836f, 104f)) { Model = "shack", Level = 78.5f, YawDegrees = 35f, Pad = 5f, Clearing = 7f },
        new("Standing Stones", PlaceKind.Stones, new(-428f, 1840f)) { Model = "stones", Level = 124.6f, Pad = 11f, PadFade = 20f, Clearing = 40f, Arrival = new(0f, 14f) },
        new("Summit", PlaceKind.Summit, new(2200f, -3568f)) { Arrival = default, ArrivalYawDegrees = 270f },
    ];

    /// <summary>The menu's fly-over, a loop: X and Z in the world, and Y above the trees' ground or the water. From the cabin down to the bay, along the coast to the sea cave, over the hills to the tower, the lake and the falls, and back by the standing stones.</summary>
    public static readonly Vector3[] Flight =
    [
        new(-1185f, 30f, -40f), new(-1620f, 28f, 130f), new(-2060f, 24f, 380f), new(-2260f, 24f, -160f), new(-2690f, 26f, -760f), new(-2890f, 24f, -1240f), new(-2380f, 60f, -1720f),
        new(-1450f, 60f, -1560f), new(-420f, 55f, -1240f), new(190f, 60f, -860f), new(860f, 60f, -420f), new(780f, 26f, 180f), new(330f, 24f, 420f), new(-130f, 45f, 560f),
        new(-520f, 40f, 1150f), new(-520f, 40f, 1740f), new(-1150f, 60f, 1500f), new(-1900f, 32f, 860f), new(-1560f, 40f, 330f),
    ];

    /// <summary>A loop to walk: from the cabin down the view towards the bay and back, a point about every metre; the last repeats the first.</summary>
    public static readonly Vector2[] Walk = ValleyGenerator.Resample([.. new Vector2[] { new(-4f, 14f), new(-4f, 200f), new(4f, 200f), new(4f, 14f), new(-4f, 14f) }.Select(All[0].ToWorld)], 1f);

    /// <summary>Whether nothing of a place is there.</summary>
    /// <param name="x">Along X in the world.</param>
    /// <param name="z">Along Z in the world.</param>
    /// <param name="more">Metres to keep from its clearing.</param>
    public static bool IsClear(float x, float z, float more)
    {
        var at = new Vector2(x, z);
        foreach (var place in All)
            if (place.Clearing > 0f && Vector2.DistanceSquared(place.At, at) < (place.Clearing + more) * (place.Clearing + more))
                return false;
        var cabin = All[0];
        var from = at - cabin.At;
        var along = Vector2.Dot(from, cabin.Front);
        return along is < 0f or > ViewLength || MathF.Abs(from.X * cabin.Front.Y - from.Y * cabin.Front.X) > ViewHalfWidth + ViewSpread * along + more;
    }

    /// <summary>The level ground of the places, as the last steps of the recipe.</summary>
    internal static IEnumerable<TerrainStep> Pads(Func<float, float, Vector2> fromCorner)
    {
        foreach (var place in All)
        {
            if (place.Pad <= 0f)
                continue;
            var center = place.Mouth > 0f ? place.ToWorld(new Vector2(0f, place.Pad * 0.5f)) : place.At;
            yield return new LevelGround { ResourceName = place.Name, Center = fromCorner(center.X, center.Y), RadiusMeters = place.Pad, FadeMeters = place.PadFade, HeightMeters = place.Level };
        }
    }

    /// <summary>The holes in the ground behind the mouths of the caves.</summary>
    internal static IEnumerable<TerrainHole> Holes()
    {
        foreach (var place in All)
            if (place.Mouth > 0f)
                yield return new TerrainHole { ResourceName = place.Name, Position = place.ToWorld(new Vector2(0f, -0.5f - place.MouthDepth * 0.5f)), Size = new Vector2(place.Mouth, place.MouthDepth), YawDegrees = place.YawDegrees };
    }
}
