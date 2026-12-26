using System.Numerics;
using MainframeEngine;
using MainframeEngine.Ecs;
using static Forest.ForestVegetation;
using static Forest.ValleyNoise;
using Trees = MainframeEngine.Ecs.Forest;

namespace Forest;

/// <summary>
/// The trees and bushes of the land, placed on each tile as it is made (<see cref="TerrainWorld.Populate"/>). Where one stands depends only on its place in the world, so a tile that comes
/// back has the same trees, and a stand-in has a share of the tile's own. It runs on several workers at once.
/// </summary>
internal sealed class LandTrees(ForestLandscape look, TerrainWorld land)
{
    private const float Cell = 4.5f, BushCell = 5f;
    private const float WaterCell = 4f; // of the map of the rivers

    /// <summary>The share of the trees that a stand-in draws: over a few hundred metres nobody counts them.</summary>
    private const float FarShare = 0.42f;

    private static readonly int s_waterSide = (int)(ForestLand.SizeMeters / WaterCell);

    private readonly TreeSpecies[] _trees = CreateTreeSpecies(clusters: true);
    private readonly TreeSpecies[] _bushes = CreateBushSpecies();
    private readonly System.Collections.BitArray _rivers = MapRivers(land);

    /// <summary>How the trees of a near tile are drawn, before the options change it.</summary>
    public static Trees TreeDetail => new()
    {
        ChunkSize = 64f,
        Lod1Distance = 50f,
        Lod2Distance = 55f,
        VoxelDistance = 50f,
        ImpostorDistance = 85f,
        MaxDistance = new ForestLandscape().TreeDistance,
        ImpostorShadowDensity = 0.8f,
        LodSelection = TreeLodSelection.PerInstance,
        LodFadeMargin = 4f,
        ShadowMaxLod = 1,
        ShadowLod1Distance = 22f,
        ShadowCoarseLod = 3,
        CastsShadows = true,
        Collision = true,
        ValueJitter = 0.12f,
        HueJitter = 0.04f,
    };

    /// <summary>How the bushes are drawn, before the options change it.</summary>
    public static Trees BushDetail => new()
    {
        Lod1Distance = 18f,
        Lod2Distance = 40f,
        MaxDistance = 75f,
        ShadowMaxLod = 0,
        Collision = false,
        ValueJitter = 0.12f,
        HueJitter = 0.04f,
    };

    /// <summary>The share of conifers, 0 to 1: more of them higher up, in patches.</summary>
    public static float ConiferShare(float x, float z, float height) =>
        SmoothStep(0.36f, 0.6f, Fbm(x + 9000f, z + 9000f, 520f, 3, 71) + (height - 95f) * 0.0022f);

    /// <summary>Puts the trees on a tile.</summary>
    public void Plant(TerrainTile tile)
    {
        var places = PlaceTrees(tile);
        if (places.Count > 0)
            Add(tile, _trees, places, TreeDetail with
            {
                ChunkSize = tile.IsFar ? 512f : 64f, // each group of a species is a draw
                ImpostorDistance = tile.IsFar ? 1f : TreeDetail.ImpostorDistance,
                MaxDistance = tile.IsFar ? look.FarTreeDistance : look.TreeDistance,
                LodSelection = tile.IsFar ? TreeLodSelection.PerChunk : TreeLodSelection.PerInstance,
                CastsShadows = !tile.IsFar,
                Collision = !tile.IsFar,
            }, bushes: false);
        if (tile.IsFar)
            return;
        places = PlaceBushes(tile);
        if (places.Count > 0)
            Add(tile, _bushes, places, BushDetail, bushes: true);
    }

    private static void Add(TerrainTile tile, TreeSpecies[] species, List<TreePlacement> places, Trees plants, bool bushes)
    {
        plants.Trees = ResourceHandle.Of(tile.Own(new TreePlacements(species, places.ToArray())));
        var entity = tile.Spawn(LocalTransform.Identity);
        tile.World.Add(entity, plants);
        if (!tile.IsFar)
            tile.World.Add(entity, new LandPlants { Bushes = bushes });
    }

    private List<TreePlacement> PlaceTrees(TerrainTile tile)
    {
        var places = new List<TreePlacement>(2048);
        var (originX, originZ) = ((float)tile.X, (float)tile.Z);
        var (fromX, fromZ) = ((int)MathF.Floor(originX / Cell), (int)MathF.Floor(originZ / Cell));
        var cells = (int)MathF.Ceiling(tile.SizeMeters / Cell) + 1;
        for (var cz = fromZ; cz <= fromZ + cells; cz++)
        {
            tile.Cancel.ThrowIfCancellationRequested();
            for (var cx = fromX; cx <= fromX + cells; cx++)
            {
                if (tile.IsFar && Hash01(cx, cz, 9) >= FarShare)
                    continue;
                var (worldX, worldZ) = ((cx + 0.1f + 0.8f * Hash01(cx, cz, 1)) * Cell, (cz + 0.1f + 0.8f * Hash01(cx, cz, 2)) * Cell);
                var (x, z) = (worldX - originX, worldZ - originZ);
                if (x < 0f || z < 0f || x >= tile.SizeMeters || z >= tile.SizeMeters || !Grows(tile, x, z, worldX, worldZ, 5f, out var height))
                    continue;

                var share = Density(tile, x, z, worldX, worldZ, height);
                if (Hash01(cx, cz, 3) >= share)
                    continue;
                var (pick, kind) = (Hash01(cx, cz, 4), Hash01(cx, cz, 5));
                var conifer = Hash01(cx, cz, 6) < ConiferShare(worldX, worldZ, height);
                var species = conifer
                    ? kind < 0.45f ? pick < 0.4f ? SpruceLarge : SpruceMedium : kind < 0.75f ? pick < 0.4f ? PineLarge : pick < 0.85f ? PineMedium : PineSmall : pick < 0.4f ? FirLarge : FirMedium
                    : NearWater(worldX, worldZ, 3) || height < 9f
                        ? kind < 0.5f ? pick < 0.4f ? BirchLarge : BirchMedium : pick < 0.35f ? AspenLarge : pick < 0.8f ? AspenMedium : AspenSmall
                        : kind < 0.36f ? pick < 0.45f ? BeechLarge : BeechMedium : kind < 0.6f ? pick < 0.45f ? AshLarge : AshMedium
                        : kind < 0.8f ? pick < 0.5f ? OakLarge : OakMedium : pick < 0.5f ? BirchLarge : BirchMedium;
                // Low and bent towards the tree line, and one in nine a young tree.
                var scale = (0.8f + 0.42f * Hash01(cx, cz, 7)) * (1f - 0.5f * SmoothStep(300f, 440f, height));
                if (!tile.IsFar && Hash01(cx, cz, 8) < 0.11f)
                    scale *= 0.35f;
                places.Add(new TreePlacement(new Vector3(x, height - 0.15f, z), Hash01(cx, cz, 10) * MathF.Tau, scale, species));
            }
        }

        return places;
    }

    private List<TreePlacement> PlaceBushes(TerrainTile tile)
    {
        var places = new List<TreePlacement>(512);
        var (originX, originZ) = ((float)tile.X, (float)tile.Z);
        var (fromX, fromZ) = ((int)MathF.Floor(originX / BushCell), (int)MathF.Floor(originZ / BushCell));
        var cells = (int)MathF.Ceiling(tile.SizeMeters / BushCell) + 1;
        for (var cz = fromZ; cz <= fromZ + cells; cz++)
            for (var cx = fromX; cx <= fromX + cells; cx++)
            {
                if (Hash01(cx, cz, 23) >= 0.2f)
                    continue;
                var (worldX, worldZ) = ((cx + 0.1f + 0.8f * Hash01(cx, cz, 21)) * BushCell, (cz + 0.1f + 0.8f * Hash01(cx, cz, 22)) * BushCell);
                var (x, z) = (worldX - originX, worldZ - originZ);
                if (x < 0f || z < 0f || x >= tile.SizeMeters || z >= tile.SizeMeters || !Grows(tile, x, z, worldX, worldZ, 2.5f, out var height) || height > 420f)
                    continue;
                // Most at the edges of the woods.
                var density = Density(tile, x, z, worldX, worldZ, height);
                if (Hash01(cx, cz, 24) >= 0.25f + 0.75f * SmoothStep(0f, 0.2f, density) * SmoothStep(0.6f, 0.3f, density))
                    continue;
                places.Add(new TreePlacement(new Vector3(x, height - 0.1f, z), Hash01(cx, cz, 25) * MathF.Tau, 0.7f + 0.6f * Hash01(cx, cz, 26), Math.Min((int)(Hash01(cx, cz, 27) * 3f), 2)));
            }

        return places;
    }

    // The share of the cells with a tree: woods, thinner at the edges of the meadows, none above the tree line.
    private static float Density(TerrainTile tile, float x, float z, float worldX, float worldZ, float height)
    {
        var meadow = tile.LayerAt(ValleyGenerator.Grass, x, z);
        var woods = 0.42f + 0.34f * Fbm(worldX, worldZ, 140f, 3, 72);
        return woods * (1f - 0.965f * SmoothStep(0.25f, 0.75f, meadow)) * SmoothStep(455f, 330f, height + 45f * Value(worldX / 60f, worldZ / 60f, 73)) *
               SmoothStep(3.5f, 9f, height);
    }

    private bool Grows(TerrainTile tile, float x, float z, float worldX, float worldZ, float clearance, out float height)
    {
        height = tile.HeightAt(x, z);
        if (height is < 3f or > 470f || tile.WaterDepthAt(x, z) > 0f || tile.NormalAt(x, z).Y < 0.79f)
            return false;
        if (tile.LayerAt(ValleyGenerator.Rock, x, z) > 0.35f || tile.LayerAt(ValleyGenerator.Sand, x, z) > 0.25f)
            return false;
        return !NearWater(worldX, worldZ, clearance > 3f ? 1 : 0) && LandPlaces.IsClear(worldX, worldZ, clearance);
    }

    // Whether a river is within so many cells.
    private bool NearWater(float worldX, float worldZ, int cells)
    {
        var (cx, cz) = ((int)((worldX - ForestLand.Corner) / WaterCell), (int)((worldZ - ForestLand.Corner) / WaterCell));
        for (var z = Math.Max(cz - cells, 0); z <= Math.Min(cz + cells, s_waterSide - 1); z++)
            for (var x = Math.Max(cx - cells, 0); x <= Math.Min(cx + cells, s_waterSide - 1); x++)
                if (_rivers[z * s_waterSide + x])
                    return true;
        return false;
    }

    private static System.Collections.BitArray MapRivers(TerrainWorld land)
    {
        var map = new System.Collections.BitArray(s_waterSide * s_waterSide);
        foreach (var river in land.Rivers)
            for (var along = 0f; along < river.GetBakedLength(); along += WaterCell)
            {
                var at = river.SampleBaked(along);
                var half = 0.5f * river.SampleBakedWidth(along) + 1f;
                for (var z = (int)((at.Z - half) / WaterCell); z <= (int)((at.Z + half) / WaterCell); z++)
                    for (var x = (int)((at.X - half) / WaterCell); x <= (int)((at.X + half) / WaterCell); x++)
                        if ((uint)x < (uint)s_waterSide && (uint)z < (uint)s_waterSide)
                            map[z * s_waterSide + x] = true;
            }

        return map;
    }
}
