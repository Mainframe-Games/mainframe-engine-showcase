using MainframeEngine;
using MainframeEngine.Ecs;
using Trees = MainframeEngine.Ecs.Forest;

namespace Forest;

/// <summary>
/// How far and how dense the land's plants and ground are drawn. The tiles come and go, so the graphics options (<see cref="ForestWorld"/>) write here, and <see cref="LandDetailSystems"/> gives it to
/// every tile that is there.
/// </summary>
[Component]
public struct LandDetail()
{
    /// <summary>The distances of the trees; the rest of it is not read.</summary>
    public Trees Trees = LandTrees.TreeDetail;

    /// <summary>The distances of the bushes; the rest of it is not read.</summary>
    public Trees Bushes = LandTrees.BushDetail;

    /// <summary>The density and distance of the ground cover and the detail of the ground; the rest of it is not read.</summary>
    public Terrain Ground = new();
}

/// <summary>On the trees or the bushes of a near tile.</summary>
[Component]
public struct LandPlants
{
    public bool Bushes;
}

/// <summary>Has the tiles follow the <see cref="LandDetail"/>.</summary>
public static partial class LandDetailSystems
{
    [System]
    internal static void Follow(World world)
    {
        LandDetail detail = default;
        var found = false;
        foreach (var chunk in world.Query<LandDetail>())
            (detail, found) = (chunk.ReadColumn<LandDetail>()[0], true);
        if (!found)
            return;

        foreach (var chunk in world.Query<Trees, LandPlants>())
        {
            var kinds = chunk.ReadColumn<LandPlants>();
            var now = chunk.ReadColumn<Trees>();
            for (var i = 0; i < chunk.Count; i++)
            {
                ref readonly var want = ref kinds[i].Bushes ? ref detail.Bushes : ref detail.Trees;
                if (!Same(now[i], want))
                    Give(ref chunk.Column<Trees>()[i], want);
            }
        }

        foreach (var chunk in world.Query<Terrain>())
        {
            var now = chunk.ReadColumn<Terrain>();
            for (var i = 0; i < chunk.Count; i++)
                if (now[i].FoliageDensity != detail.Ground.FoliageDensity || now[i].FoliageDistance != detail.Ground.FoliageDistance || now[i].LodBias != detail.Ground.LodBias)
                {
                    ref var ground = ref chunk.Column<Terrain>()[i];
                    (ground.FoliageDensity, ground.FoliageDistance, ground.LodBias) = (detail.Ground.FoliageDensity, detail.Ground.FoliageDistance, detail.Ground.LodBias);
                }
        }
    }

    private static bool Same(in Trees a, in Trees b) => a.Lod1Distance == b.Lod1Distance && a.Lod2Distance == b.Lod2Distance && a.VoxelDistance == b.VoxelDistance &&
        a.ImpostorDistance == b.ImpostorDistance && a.MaxDistance == b.MaxDistance && a.ShadowLod1Distance == b.ShadowLod1Distance;

    private static void Give(ref Trees to, in Trees from)
    {
        (to.Lod1Distance, to.Lod2Distance, to.VoxelDistance) = (from.Lod1Distance, from.Lod2Distance, from.VoxelDistance);
        (to.ImpostorDistance, to.MaxDistance, to.ShadowLod1Distance) = (from.ImpostorDistance, from.MaxDistance, from.ShadowLod1Distance);
    }
}
