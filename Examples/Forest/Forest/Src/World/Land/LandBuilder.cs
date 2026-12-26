using System.Numerics;
using MainframeEngine;
using MainframeEngine.Ecs;
using DrawingColor = System.Drawing.Color;

namespace Forest;

/// <summary>What the tiles come and go around: it is where the view is, whoever has it.</summary>
internal struct LandEye : ITag;

/// <summary>Moves the <see cref="LandEye"/>.</summary>
public static partial class LandSystems
{
    [System]
    private static void Follow(World world)
    {
        if (world.Resource<Valley>() is { IsThere: false })
            return; // it loads where the player will be, who is not there yet
        Entity eye = default, camera = default;
        foreach (var chunk in world.Query<LandEye>())
            eye = chunk.Entities[0];
        if (eye.IsNull)
            return;
        var most = int.MinValue;
        foreach (var chunk in world.Query<CameraView, LocalTransform>())
        {
            var views = chunk.ReadColumn<CameraView>();
            for (var i = 0; i < chunk.Count; i++)
                if (views[i].Enabled && views[i].Priority > most)
                    (most, camera) = (views[i].Priority, chunk.Entities[i]);
        }

        if (camera.IsNull)
            return;
        while (world.TryGet<Parent>(camera, out var parent)) // the player's hangs on their head
            camera = parent.Value;
        world.Get<LocalTransform>(eye).Translation = world.Read<LocalTransform>(camera).Translation;
    }
}

/// <summary>Loads the land of a <see cref="ForestLandscape"/>, dresses it, and makes what is always there: the sea, the cabin. It runs on a worker behind the loading screen.</summary>
internal static class LandBuilder
{
    public static (EntityScene Scene, ForestGround Ground) Build(ForestLandscape look, Func<Terrains?> terrains, Vector2 eye, SceneBuildProgress progress)
    {
        progress.Report(0f, "Unrolling the map");
        using var world = new World();
        var names = new Dictionary<string, Entity>(StringComparer.Ordinal);
        var land = ResourceLoader.Load<TerrainWorld>(ForestLand.LandPath);
        land.Material = look.Art ? CreateGround() : PlainGround(land.Recipe!);
        if (look.GroundCover)
        {
            land.FoliageTypes = ValleyBuilder.CreateGroundCover(new ForestValley { Art = look.Art, GroundCoverDensity = look.GroundCoverDensity }, world);
            // The beach is bare up to where the storms reach, and there its grass is dense.
            foreach (var type in land.FoliageTypes.Where(static it => it.LayerMask == 1u << ValleyGenerator.Sand))
                (type.HeightMin, type.Density) = (3.6f, type.Density * 5f);
        }

        progress.Report(0.4f, "Growing trees");
        if (look.Trees)
            land.Populate = new LandTrees(look, land).Plant;
        var detail = new LandDetail();
        detail.Trees.MaxDistance = look.TreeDistance;
        world.Spawn(detail);
        names["Land"] = world.Spawn(new StreamedWorld(ResourceHandle.Of(new StreamedCells { Land = land })));
        if (look.Sea)
        {
            names["Sea"] = world.Spawn(new LocalTransform(), new Ocean(ResourceHandle.Of(CreateSea())));
            names["Surf"] = world.Spawn(new LocalTransform(), new Surf { Size = 96f, Cells = 512, StepsPerTick = 3, FollowCamera = true });
        }

        progress.Report(0.6f, "Building the cabin");
        if (look.Art && look.Places)
        {
            var cabin = LandPlaces.All[0];
            ForestCabin.Spawn(world, names, new Vector3(cabin.At.X, cabin.Level, cabin.At.Y), cabin.YawDegrees);
            PlaceModels.Spawn(world, names);
        }

        names["Eye"] = world.Spawn(new LocalTransform(new Vector3(eye.X, 0f, eye.Y)), new StreamingSource { Radius = look.Radius, Ahead = 128f, Far = 5200f }, default(LandEye));
        progress.Report(1f);
        return (EntityScene.FromWorld(world, names), new LandGround(land, terrains));
    }

    // The valley's layers, the snow of the mountains, and sand that gets wet.
    private static TerrainSplatMaterial3D CreateGround()
    {
        var material = ValleyBuilder.CreateTerrainMaterial();
        var layers = material.Layers.ToList();
        layers[ValleyGenerator.Sand].Porosity = 1f;
        // In this light their red and brown would be too strong.
        layers[ValleyGenerator.Needles].Tint = DrawingColor.FromArgb(255, 146, 170, 160);
        layers[ValleyGenerator.Leaves].Tint = DrawingColor.FromArgb(255, 158, 172, 150);
        layers[ValleyGenerator.Dirt].Tint = DrawingColor.FromArgb(255, 148, 158, 150);
        // From afar the woods are their crowns, not their floor.
        foreach (var wood in (int[])[ValleyGenerator.Needles, ValleyGenerator.Leaves, ValleyGenerator.Moss])
            layers[wood].FarColor = DrawingColor.FromArgb(255, 44, 56, 30);
        layers[ValleyGenerator.Grass].FarColor = DrawingColor.FromArgb(255, 84, 98, 46);
        layers.Add(new TerrainLayer { Name = "Snow", Tag = "snow", Tint = DrawingColor.FromArgb(255, 232, 238, 246), TilingMeters = 6f, ColorMap = 0f });
        material.Layers = [.. layers];
        return material;
    }

    private static TerrainSplatMaterial3D PlainGround(TerrainRecipe recipe)
    {
        var tints = new DrawingColor[recipe.Surfaces.Max(static rule => rule.Layer) + 1];
        Array.Fill(tints, DrawingColor.Gray);
        foreach (var rule in recipe.Surfaces)
            tints[rule.Layer] = rule.PreviewColor;
        return new TerrainSplatMaterial3D { Layers = [.. tints.Select(static tint => new TerrainLayer { Tint = tint })] };
    }

    private static WaterMaterial3D CreateSea() => new()
    {
        ResourceName = "Sea",
        RefractionEnabled = true,
        WaveHeight = 0.95f,
        WaveLength = 38f,
        WaveSpread = 45f,
        WaveDisplacement = true,
        AntiTiling = true,
        MacroVariation = 0.35f,
        SurfFoamDepth = 0.8f,
        RibbonEdgeFoam = false,
        Absorption = new Vector3(0.6f, 0.17f, 0.13f),
        ScatterColor = DrawingColor.FromArgb(255, 10, 74, 92),
        ScatterStrength = 1.1f,
    };
}
