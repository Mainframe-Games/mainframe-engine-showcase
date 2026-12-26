using System.Numerics;
using MainframeEngine;
using DrawingColor = System.Drawing.Color;

namespace Forest;

/// <summary>
/// The 8 km of land that the Forest is in (docs/design/forest-world.md): what it is made with. <c>Tools/world/sketch.py</c> draws the large shapes, the engine's erosion and water make a
/// coarse map of them (<c>just forest-land</c>), and the tiles are made from that while the game runs.
/// </summary>
public static class ForestLand
{
    /// <summary>The land; its map is in the folder beside it.</summary>
    public const string LandPath = "Assets/Worlds/forest-land.mfres";

    /// <summary>The picture of the large shapes.</summary>
    public const string SketchPath = "Assets/Worlds/forest-sketch.png";

    public const int SizeMeters = 8192, TileMeters = 256;

    /// <summary>The corner of the land in the world, along X and Z.</summary>
    public const float Corner = -(SizeMeters / TileMeters / 2 + 0.5f) * TileMeters;

    private const float SketchLow = -80f, SketchHigh = 1000f; // as in sketch.py

    /// <summary>The ledge that holds the lake back, along X and Z.</summary>
    public const float FallX = 20f, FallZ = 432f;

    /// <summary>The splat layers after those of the valley (<see cref="ValleyGenerator"/>).</summary>
    public const int Snow = 9;

    /// <summary>The land, without its map.</summary>
    public static TerrainWorld Create() => new()
    {
        ResourceName = "Forest",
        SizeMeters = SizeMeters,
        TileMeters = TileMeters,
        MapSpacing = 4,
        FarSpacing = 8,
        Recipe = Recipe(),
        Holes = [.. LandPlaces.Holes()],
    };

    private static TerrainRecipe Recipe() => new()
    {
        ResourceName = "Forest",
        Seed = 4,
        Steps =
        [
            new HeightmapShape { File = SketchPath, SizeMeters = SizeMeters, HeightMeters = SketchHigh - SketchLow, BaseMeters = SketchLow },
            new GullyErosion { ResourceName = "ridges and gullies", WidthMeters = 230f, Strength = 0.42f, Octaves = 5, Slope = 0.6f },
            new HydraulicErosion { Strength = 0.1f, SteepestSlope = 52f, Softness = 0.12f, SeaMeters = 0f },
            // The rock that holds the lake back. The river falls over its western edge.
            new LevelGround { ResourceName = "the ledge under the lake", Center = Flat(FromCorner(FallX, 0f, FallZ)), RadiusMeters = 75f, FadeMeters = 24f, HeightMeters = 52f },
            new RiversAndLakes { Lakes = 0, LakesAt = [FromCorner(FallX + 215f, 4f, FallZ - 40f), FromCorner(3040f, 9f, -2330f)], LakeMeters = 9f, Rivers = 26, SourceArea = 260_000f, Width = 1.25f, SeaMeters = 0f },
            // From here on each tile by itself.
            new GullyErosion { ResourceName = "small gullies", WidthMeters = 34f, Strength = 0.35f, Octaves = 4, Slope = 0.45f },
            new HillShape { ResourceName = "bumps", WidthMeters = 22f, HeightMeters = 0.6f, BaseMeters = -0.3f, Octaves = 3 },
            new ShoreShape { ReachMeters = 5f, Flatness = 0.6f },
            .. LandPlaces.Pads(static (x, z) => new Vector2(x - Corner, z - Corner)),
        ],
        Surfaces =
        [
            Rule("forest floor", ValleyGenerator.Needles, Rgb(70, 78, 44)),
            Rule("leaves", ValleyGenerator.Leaves, Rgb(98, 88, 56), rule => (rule.Amount, rule.PatchMeters, rule.PatchShare, rule.HeightLimit) = (0.8f, 130f, 0.4f, new(260f, 170f))),
            Rule("moss", ValleyGenerator.Moss, Rgb(84, 100, 44), rule => (rule.Amount, rule.PatchMeters, rule.PatchShare) = (0.7f, 45f, 0.3f)),
            Rule("meadows", ValleyGenerator.Grass, Rgb(112, 128, 58), rule => (rule.PatchMeters, rule.PatchShare, rule.SlopeLimit) = (520f, 0.32f, new(26f, 17f))),
            Rule("behind the beach", ValleyGenerator.Grass, Rgb(112, 128, 58), rule => rule.HeightLimit = new(15f, 9f)),
            Rule("above the trees", ValleyGenerator.Grass, Rgb(112, 128, 58), rule => rule.Height = new(330f, 385f)),
            Rule("dirt on slopes", ValleyGenerator.Dirt, Rgb(120, 100, 72), rule => (rule.Amount, rule.Slope) = (0.7f, new(35f, 44f))),
            Rule("stones above the grass", ValleyGenerator.Gravel, Rgb(150, 145, 136), rule => (rule.Amount, rule.Height) = (0.85f, new(520f, 640f))),
            Rule("scree", ValleyGenerator.Gravel, Rgb(150, 145, 136), rule => (rule.Slope, rule.SlopeLimit, rule.BelowCliffs) = (new(20f, 30f), new(46f, 39f), 1f)),
            Rule("rock", ValleyGenerator.Rock, Rgb(118, 116, 110), rule => rule.Slope = new(41f, 50f)),
            Rule("beach", ValleyGenerator.Sand, Rgb(206, 188, 150), rule => (rule.HeightLimit, rule.SlopeLimit) = (new(5.5f, 3.2f), new(30f, 20f))),
            Rule("river banks", ValleyGenerator.Gravel, Rgb(150, 145, 136), rule => (rule.Amount, rule.Flow, rule.SlopeLimit, rule.Ragged) = (0.9f, new(60_000f, 240_000f), new(38f, 30f), 0.3f)),
            Rule("snow", Snow, Rgb(236, 240, 246), rule => (rule.Height, rule.SlopeLimit) = (new(560f, 660f), new(58f, 46f))),
        ],
        Ground = new GroundLook(),
    };

    private static Vector2 Flat(Vector3 at) => new(at.X, at.Z);

    // Steps know places from the corner of the land.
    private static Vector3 FromCorner(float x, float y, float z) => new(x - Corner, y, z - Corner);

    private static SurfaceRule Rule(string name, int layer, DrawingColor color, Action<SurfaceRule>? conditions = null)
    {
        var rule = new SurfaceRule { ResourceName = name, Layer = layer, PreviewColor = color };
        conditions?.Invoke(rule);
        return rule;
    }

    private static DrawingColor Rgb(int r, int g, int b) => DrawingColor.FromArgb(r, g, b);

    /// <summary>Makes the map and writes the land, its map and its cells: <c>Forest.Desktop --write-land</c>, run in the folder of the project.</summary>
    public static void Write()
    {
        ContentPaths.ProjectDirectory = Directory.GetCurrentDirectory();
        AssetDatabase.Current = new AssetDatabase(ContentPaths.ProjectDirectory);
        AssetDatabase.Current.Refresh(createMissingMeta: false);
        var land = Create();
        var watch = System.Diagnostics.Stopwatch.StartNew();
        land.MakeMap();
        ResourceSaver.Save(land, LandPath);
        land.SaveMap();
        Console.WriteLine($"The land has {land.Rivers.Count} rivers and goes from {land.HeightMin} to {land.HeightMax} m. Its map took {watch.Elapsed.TotalSeconds:0} s.");
    }
}
