using System.Numerics;
using MainframeEngine;
using MainframeEngine.Ecs;
using MainframeEngine.Trees;
using DrawingColor = System.Drawing.Color;

namespace Forest;

/// <summary>
/// The Forest's valley: the scene file holds this and its knobs only. When it is there, <see cref="ForestValleySystems"/> has <see cref="ValleyBuilder"/> make the valley on
/// a worker behind the loading screen, stands the player on its ground, points the light probes at its terrain and keeps what others ask about it in <see cref="Valley"/>.
/// </summary>
[Component]
public struct ForestValley()
{
    /// <summary>Seed of the noise, trees and props (the layout is fixed).</summary>
    public int Seed = 1;

    /// <summary>Load the CC0 art (terrain layers, props, fern). Off: plain materials and procedural stand-ins (tests, CI without LFS).</summary>
    public bool Art = true;

    /// <summary>Build trees and bushes.</summary>
    public bool Trees = true;

    /// <summary>Build the ground cover (grass, reeds, ferns, stones).</summary>
    public bool GroundCover = true;

    /// <summary>Build the Poly Haven props (the bridge's walkway is always built).</summary>
    public bool PropModels = true;

    /// <summary>Multiplies every ground-cover density (a quality knob).</summary>
    public float GroundCoverDensity = 0.8f;

    /// <summary>
    /// The near forest-floor clutter (ADR 0175, <see cref="ForestClutter"/>): leaf-litter cards, twigs, pine cones,
    /// pebbles, moss tufts, nettles and the glade's scanned grass clumps (art only).
    /// </summary>
    public bool Clutter = true;

    /// <summary>Wild flowers (ADR 0178, <see cref="ForestFlowers"/>): buttercups, daisies and heather in drifts.</summary>
    public bool Flowers = true;

    /// <summary>The log cabin at the glade's edge (<see cref="ForestCabin"/>; needs the art).</summary>
    public bool Cabin = true;

    /// <summary>The distant mountains and the far lake beyond the map's edge (<see cref="ForestMountains"/>).</summary>
    public bool Mountains = true;

    /// <summary>Conifers on the mountains' foothills, drawn as impostors only (<see cref="ForestMountains.CreateTrees"/>).</summary>
    public bool MountainTrees = true;

    /// <summary>Dust motes in the sunlit air at the walk's and the shots' places (ADR 0178, <see cref="ForestDust"/>).</summary>
    public bool Dust = true;

    /// <summary>Distance at which grass is gone (it thins over the last 12 m).</summary>
    public float GrassDistance = 46f;

    /// <summary>
    /// Tree levels: level 1 from, level 2 from, and the distance at which trees end. Level 0 is drawn up to the cubes: level 1 is fuller than it, and some pines' leaf cards
    /// reach far beyond their crowns, pale and see-through in the fade.
    /// </summary>
    public float TreeLod1Distance = 50f;

    public float TreeLod2Distance = 55f;

    public float TreeMaxDistance = 400f;

    /// <summary>The finest-to-coarsest tree level that still casts sun shadows (<see cref="MainframeEngine.Ecs.Forest.ShadowMaxLod"/>).</summary>
    public int TreeShadowMaxLod = 1;

    /// <summary>From where level 1 casts the sun's shadows, much nearer than it is drawn (<see cref="MainframeEngine.Ecs.Forest.ShadowLod1Distance"/>).</summary>
    public float TreeShadowLod1Distance = 22f;

    /// <summary>
    /// The tree level the sun's coarse cascades and far shadow draw for every tree, from any distance
    /// (<see cref="MainframeEngine.Ecs.Forest.ShadowCoarseLod"/>, ADR 0167); −1: none. 3 (default) is the impostor (ADR 0172): one quad per
    /// tree facing the sun; without impostors, level 1 (Ez Tree's level 2 casts nearly opaque canopy shadows, the forest
    /// floor goes black under a low sun; level 1 keeps the sunflecks).
    /// </summary>
    public int TreeShadowCoarseLod = 3;

    /// <summary>Leaf-cluster cards (ADR 0172): twig atlases baked from each species instead of Ez Tree's single leaf cards.</summary>
    public bool TreeClusters = true;

    /// <summary>Distance from which trees are octahedral impostors (ADR 0172); 0: none (level 2 runs to <see cref="TreeMaxDistance"/>).</summary>
    public float TreeImpostorDistance = 85f;

    /// <summary>
    /// Distance from which trees are drawn as cubes of about two pixels (<see cref="MainframeEngine.Ecs.Forest.VoxelDistance"/>), up to
    /// <see cref="TreeImpostorDistance"/>; 0: never. Where level 0 ends: the cubes are baked from it. Nearer than 50 m
    /// they look like cubes against the sky at 1440p.
    /// </summary>
    public float TreeVoxelDistance = 50f;

    /// <summary>
    /// The share of the cluster cards' cutout that casts into the sun's shadow maps (<see cref="TreeOptions.ClusterShadowDensity"/>,
    /// ADR 0172). 1 (default): all of it. Less reopens the canopy's sunflecks (0.6 brings back the fall's glade in R2), but
    /// every layer it opens is drawn: about 2 ms of the sun's shadow pass at 1080p on an M5.
    /// </summary>
    public float TreeClusterShadowDensity = 1f;

    /// <summary>
    /// The share of a far tree's impostor silhouette that casts into the coarse cascades and the far shadow
    /// (<see cref="MainframeEngine.Ecs.Forest.ImpostorShadowDensity"/>, ADR 0172): a whole tree in one view casts far denser than its
    /// canopy does, and a low sun crosses many of them, so the glades and the floor keep their sunflecks. ADR 0209: 0.5 →
    /// 0.8; at half density the distant crowns barely shaded each other (past 55 m every canopy read evenly sunlit and
    /// pale) and the floor beyond the hand-off read lighter than the near one. The pause menu's "Distant tree shadows".
    /// </summary>
    public float TreeImpostorShadowDensity = 0.8f;

    /// <summary>
    /// The share of each zone's trees that are G8e.5's species (<see cref="ForestVegetation.NewSpeciesShare"/>, ADR 0172):
    /// spruces and firs among the pines, birches among the aspens, beeches among the oaks and ashes; 0: Ez Tree's only.
    /// </summary>
    public float TreeNewSpeciesShare = ForestVegetation.NewSpeciesShare;

    /// <summary>
    /// Per-tree brightness and hue variation (ADR 0175, <see cref="MainframeEngine.Ecs.Forest.ValueJitter"/>): no two trees of a
    /// species share their exact colour.
    /// </summary>
    public float TreeValueJitter = 0.12f;

    /// <summary>Per-tree hue variation; ADR 0178: 0.1 → 0.04 (a tenth of the hue circle turned some crowns autumn yellow).</summary>
    public float TreeHueJitter = 0.04f;

    /// <summary>
    /// G8e.7's understorey (ADR 0175, <see cref="ForestVegetation.SaplingShare"/>): saplings in the forest's gaps and a denser
    /// pine slope; off: G8e.5's stands.
    /// </summary>
    public bool TreeUnderstorey = true;

    /// <summary>
    /// Each tree picks its own level and cross-fades over ±this many metres (ADR 0172, <see cref="TreeLodSelection.PerInstance"/>);
    /// 0: whole chunks switch level.
    /// </summary>
    public float TreeLodFadeMargin = 4f;

    /// <summary>
    /// The terrain's macro texture (ADR 0175, <see cref="Terrain.MacroTexture"/>) and how strongly rocks, logs
    /// and stumps take on the ground below them (<see cref="StandardMaterial3D.TerrainBlend"/>; 0: off): they sink into
    /// moss and dirt instead of standing on it.
    /// </summary>
    public float PropTerrainBlend = 1f;

    /// <summary>The height (m) above the ground over which <see cref="PropTerrainBlend"/> fades out.</summary>
    public float PropTerrainBlendHeight = 0.35f;
}

/// <summary>The ground of what the player is in, for what stands on it.</summary>
public abstract record ForestGround
{
    /// <summary>The ground's height at world (x, z).</summary>
    public abstract float HeightAt(float x, float z);

    /// <summary>How dense the pines are at a place (0–1).</summary>
    public virtual float PinesAt(float x, float z) => 0f;

    /// <summary>The trail that a scripted walk follows; empty without one.</summary>
    public virtual ReadOnlySpan<Vector2> Trail => default;
}

/// <summary>The valley's shape.</summary>
/// <param name="Generator">What it was generated from.</param>
/// <param name="Data">The terrain, carved and painted.</param>
public sealed record ValleyGround(ValleyGenerator Generator, TerrainData Data) : ForestGround
{
    /// <inheritdoc/>
    public override float HeightAt(float x, float z) => Data.Grid.HeightAt(Data.BedHeights, x, z);

    /// <inheritdoc/>
    public override float PinesAt(float x, float z) => Generator.PineMask(x, z);

    /// <inheritdoc/>
    public override ReadOnlySpan<Vector2> Trail => Generator.PathPolyline;

    /// <summary>The fall's position (the middle of the drop) for the audio.</summary>
    public static Vector3 FallPosition => (ValleyLayout.StreamPoints[2].Position + ValleyLayout.StreamPoints[3].Position) * 0.5f;
}

/// <summary>The valley the player is in: a world resource.</summary>
/// <param name="tree">The tree it is added to.</param>
/// <param name="args">The game's arguments: <c>--set Valley.*</c> (<see cref="ForestDev.ApplyTo"/>).</param>
public sealed class Valley(SceneTree tree, IReadOnlyList<string> args)
{
    /// <summary>Frames drawn behind the loading screen, so that every batch has its GPU resources and pipelines.</summary>
    public const int WarmUpFrames = 8;

    /// <summary>
    /// How much farther plants are drawn in those frames: a tile of them gets its instance buffer when it first comes into its distance, so all of the 320 m valley's
    /// tiles have theirs before the player walks (none is made, and nothing allocated, on the way).
    /// </summary>
    public const float WarmUpFoliageDistance = 50f;

    /// <summary>The component it was made from; none before there is one.</summary>
    public Entity Source { get; internal set; }

    /// <summary>The build, while it goes on and after it.</summary>
    public SceneLoad? Load { get; internal set; }

    /// <summary>Its ground, once it is there.</summary>
    public ForestGround? Ground { get; internal set; }

    /// <summary>Its entities by name (<c>Terrain</c>, <c>Stream</c>, <c>Trees</c>, <see cref="ForestCabin.Door"/>, …), once they are there.</summary>
    public SceneEntities? Entities { get; internal set; }

    /// <summary>True once its entities are in the world.</summary>
    public bool IsThere => Entities is not null;

    /// <summary>The entity with that name, or none.</summary>
    public Entity Find(string name) => Entities is { } entities ? entities.Find(name) : default;

    /// <summary>
    /// <c>--bake-probes &lt;file.mfres&gt;</c>: bakes the light probes again when they are not of this valley, and saves them there. Never without it: the valley is made of
    /// floating-point maths that differs in the last digits between machines, so a committed bake would count as stale on most of them, and each start would bake for minutes.
    /// </summary>
    internal bool BakesProbes => ProbesPath is not null;

    private const int LeastFrames = 6; // the streaming needs a few to see where the view is, and a new body its first step

    private LandPlace? _start;
    private int _settled;

    /// <summary>
    /// Whether the player has the ground of the land under their feet. Until then they are held at its height (<see cref="ForestValleySystems"/>): where a tile is still to come
    /// they would fall, and the ground come over them.
    /// </summary>
    public bool HasLanded => _settled >= LeastFrames;

    /// <summary>One more frame in which all tiles around are there, or not.</summary>
    internal void Settle(bool settled) => _settled = settled ? _settled + 1 : 0;

    /// <summary>Where the player goes once the land is there (<c>--at</c>); none: where the scene has them.</summary>
    internal LandPlace? StartsAt => _start;

    internal string? ProbesPath { get; } = ForestDev.Argument(args, "--bake-probes");

    /// <summary>The tag of the terrain's layer at a place, or null outside.</summary>
    public string? LayerAt(Vector3 place) => tree.World.Resource<Terrains>().At(place.X, place.Z)?.SurfaceTagAt(place.X, place.Z);

    /// <summary>How dense the pines are at a place (0–1).</summary>
    public float PinesAt(Vector3 place) => Ground?.PinesAt(place.X, place.Z) ?? 0f;

    /// <summary>Starts to build it, behind a loading screen when there is a UI.</summary>
    internal void Start(Entity source, ForestValley look)
    {
        look = ForestDev.ApplyTo(look, args);
        Start(source, "valley", progress =>
        {
            var (scene, ground) = ValleyBuilder.Build(look, progress);
            return (scene, ground);
        });
    }

    /// <summary>Starts to load the 8 km land.</summary>
    internal void Start(Entity source, ForestLandscape look)
    {
        var player = tree.World.Resource<SceneEntities>().Find("Player");
        var at = player.IsNull ? default : tree.World.Read<LocalTransform>(player).Translation;
        _start = ForestDev.StartPlace(args);
        var eye = ForestDev.ViewPlace(args) ?? _start?.ToWorld(_start.Arrival) ?? new Vector2(at.X, at.Z);
        look = ForestDev.ApplyTo(look, args);
        Start(source, "land", progress => LandBuilder.Build(look, () => tree.World.Resource<Terrains>(), eye, progress));
    }

    private void Start(Entity source, string name, Func<SceneBuildProgress, (EntityScene Scene, ForestGround Ground)> build)
    {
        Source = source;
        Ground = null;
        Entities = null;
        _settled = 0;
        Load = tree.AddToSceneAsync(name, progress =>
        {
            var (scene, ground) = build(progress);
            ForestSoundBank.Shared.Preload(); // decoded here, not when the first of them plays
            Ground = ground; // before the entities: they are what tells that it is there
            return scene;
        }, new SceneLoadOptions { WarmUpFrames = WarmUpFrames });
        if (!GameHost.IsHeadless && tree.Servers.Get<UiServer>() is not null)
            LoadingScreen.Show(tree, Load, GameHost.Project?.Loading.Screen, GameHost.Project?.Name);
    }
}

/// <summary>Builds the <see cref="Valley"/> and connects the scene to it.</summary>
public static partial class ForestValleySystems
{
    [System]
    private static void Build(Entity entity, in ForestValley look, ResMut<Valley> valley)
    {
        if (valley.Value.Source != entity)
            valley.Value.Start(entity, look);
    }

    [System]
    private static void BuildLand(Entity entity, in ForestLandscape look, ResMut<Valley> valley)
    {
        if (valley.Value.Source != entity)
            valley.Value.Start(entity, look);
    }

    /// <summary>Once its entities are there: the player stands on the ground, and the light probes follow its terrain.</summary>
    [System]
    [After(typeof(ForestValleySystems), nameof(Build))]
    [After(typeof(ForestValleySystems), nameof(BuildLand))]
    private static void Connect(World world)
    {
        var valley = world.Resource<Valley>();
        if (valley is not { IsThere: false, Load: { IsDone: true, Added: { } added }, Ground: { } ground })
            return;
        valley.Entities = added;
        var terrain = added.Find("Terrain");
        if (!terrain.IsNull)
            world.Get<Terrain>(terrain).FoliageDistance = 1f; // every plant had its frame behind the loading screen
        foreach (var chunk in world.Query<LightProbeBake>())
            foreach (ref var bake in chunk.Column<LightProbeBake>())
            {
                bake.Terrain = terrain;
                bake.WhenStale = valley.BakesProbes;
            }

        foreach (var chunk in world.Query<LocalTransform, FirstPersonController>())
            foreach (ref var place in chunk.Column<LocalTransform>())
                place.Translation.Y = ground.HeightAt(place.Translation.X, place.Translation.Z) + 0.02f;
        if (valley.StartsAt is { } start)
            WorldMap.Stand(world, start);
        Log.Info($"[Forest] The valley is there after {valley.Load.Elapsed.TotalSeconds:0.0} s.");
    }

    /// <summary>Keeps the player on the ground until it carries them (<see cref="Valley.HasLanded"/>).</summary>
    [System]
    [After(typeof(ForestValleySystems), nameof(Connect))]
    private static void Hold(World world)
    {
        var valley = world.Resource<Valley>();
        if (valley is not { IsThere: true, HasLanded: false, Ground: { } ground })
            return;
        foreach (var chunk in world.Query<LocalTransform, FirstPersonController, BodyVelocity3D>())
        {
            var places = chunk.Column<LocalTransform>();
            for (var i = 0; i < chunk.Count; i++)
                places[i].Translation.Y = ground.HeightAt(places[i].Translation.X, places[i].Translation.Z) + 0.02f;
            chunk.Column<BodyVelocity3D>().Clear();
        }

        valley.Settle(world.Resource<WorldStreaming>().IsSettled);
    }

    [System]
    private static void SaveProbes(EventReader<LightProbesBaked> baked, Lookup<LightProbes> probes, Res<Valley> valley)
    {
        foreach (ref readonly var it in baked)
            if (valley.Value.ProbesPath is { } path && probes[it.Volume].Data.Value is { } data)
                Log.Info($"[Forest] The baked light probes are saved in {ResourceSaver.Save(data, path)}.");
    }
}
