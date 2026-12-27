using System.Numerics;
using MainframeEngine;
using MainframeEngine.Ecs;

namespace Forest;

/// <summary>
/// The Forest's land of 8 × 8 km (docs/design/forest-world.md): the scene file holds this and its knobs only. <see cref="Valley"/> has <see cref="LandBuilder"/> load it behind the loading
/// screen; its tiles then come and go around the camera.
/// </summary>
[Component]
public struct ForestLandscape()
{
    /// <summary>Load the CC0 art. Off: plain colours (tests, CI without LFS).</summary>
    public bool Art = true;

    /// <summary>Trees and bushes.</summary>
    public bool Trees = true;

    /// <summary>Grass, ferns, stones, flowers and what lies on the forest floor.</summary>
    public bool GroundCover = true;

    /// <summary>Multiplies every ground-cover density (a quality knob).</summary>
    public float GroundCoverDensity = 0.8f;

    /// <summary>The cabin, the caves and the other places (<see cref="LandPlaces"/>; they need the art).</summary>
    public bool Places = true;

    /// <summary>The sea, with its simulated surf.</summary>
    public bool Sea = true;

    /// <summary>Metres around the view in which the ground is there in full, with its trees and plants.</summary>
    public float Radius = 300f;

    /// <summary>Up to where the tiles' own trees are drawn, metres. Farther ones are those of the stand-ins.</summary>
    public float TreeDistance = 900f;

    /// <summary>Up to where the trees of the stand-ins are drawn.</summary>
    public float FarTreeDistance = 4200f;
}

/// <summary>The land, for what stands on it.</summary>
/// <param name="Land">The tiles.</param>
/// <param name="Terrains">Those that are there, which know the ground better than the coarse map.</param>
public sealed record LandGround(TerrainWorld Land, Func<Terrains?> Terrains) : ForestGround
{
    /// <summary>The surface of all rivers, a point every few metres, for their sound.</summary>
    public Vector3[] RiverPoints { get; } =
    [
        .. Land.Rivers.SelectMany(static river => Enumerable.Range(0, river.PointCount).Select(river.GetPointPosition))
            .Select(static at => at + new Vector3(ForestLand.Corner, 0f, ForestLand.Corner)),
    ];

    /// <inheritdoc/>
    public override float HeightAt(float x, float z) => Terrains() is { } near && near.TryGetHeight(x, z, out var height) ? height : Land.HeightAt(x, z);

    /// <inheritdoc/>
    public override float PinesAt(float x, float z) => LandTrees.ConiferShare(x, z, HeightAt(x, z));

    /// <inheritdoc/>
    public override ReadOnlySpan<Vector2> Trail => LandPlaces.Walk;
}
