using System.Diagnostics;
using System.Numerics;
using MainframeEngine;
using MainframeEngine.Ecs;
using MainframeEngine.Trees;
using DrawingColor = System.Drawing.Color;
using Trees = MainframeEngine.Ecs.Forest;

namespace Forest;

/// <summary>
/// Makes the valley from the knobs of a <see cref="ForestValley"/>: the terrain of <see cref="ValleyGenerator"/> with the nine ambientCG layers, the stream (carved),
/// the pond and the lake, the distant mountains (<see cref="ForestMountains"/>), the ground cover (grass, reeds, ferns, stones), trees and bushes, the Poly Haven props
/// with their collision (the log bridge among them), the cabin and invisible walls at the map's edge. It runs on a worker behind the loading screen
/// (<see cref="SceneTree.AddToSceneAsync"/>), in a world of its own.
/// </summary>
public sealed class ValleyBuilder
{
    /// <summary>The share of the stages in the loading bar: measured times (trees dominate).</summary>
    private const float CarvedAt = 0.35f, TreesAt = 0.6f, PropsAt = 0.75f;

    private readonly ForestValley _look;
    private readonly World _world;
    private readonly Dictionary<string, Entity> _names = new(StringComparer.Ordinal);

    private ValleyBuilder(in ForestValley look, World world)
    {
        _look = look;
        _world = world;
    }

    /// <summary>The valley as a scene, and what the game asks about it.</summary>
    /// <param name="look">The knobs.</param>
    /// <param name="progress">Where to tell how far it is; null outside a loading screen.</param>
    public static (EntityScene Scene, ValleyGround Ground) Build(in ForestValley look, SceneBuildProgress? progress = null)
    {
        using var world = new World();
        var builder = new ValleyBuilder(look, world);
        var ground = builder.Build(progress);
        return (EntityScene.FromWorld(world, builder._names), ground);
    }

    private ValleyGround Build(SceneBuildProgress? progress)
    {
        var watch = Stopwatch.StartNew();
        progress?.Report(0f, "Generating the valley");
        var valley = ValleyGenerator.Generate(_look.Seed);
        var generated = watch.Elapsed.TotalMilliseconds;
        progress?.Report(0.15f, "Carving the stream");

        var data = valley.CreateTerrainData();
        Material material = _look.Art
            ? CreateTerrainMaterial()
            : new StandardMaterial3D { ShadingMode = ShadingMode.Pbr, AlbedoColor = DrawingColor.FromArgb(255, 92, 96, 62), Roughness = 0.95f };
        var pond = CreatePondMaterial();
        var stream = new River(ResourceHandle.Of(valley.StreamCurve), ResourceHandle.Of<Material>(CreateStreamMaterial()))
        {
            CarveId = "stream",
            BankWidth = 2.2f,
            ShoreLift = 0.06f,
            SectionLength = 0.75f,
            CrossSegments = 6,
        };
        Carve(data, stream);
        ValleyGenerator.ApplyPond(data);
        ValleyGenerator.ApplyLake(data);
        valley.PaintWeights(data);
        var carved = watch.Elapsed.TotalMilliseconds;

        var bed = data.BedHeights.ToArray();
        var grid = data.Grid;
        float Height(float x, float z) => grid.HeightAt(bed, x, z);
        float Slope(float x, float z) => float.RadiansToDegrees(MathF.Acos(Math.Clamp(grid.SmoothNormalAt(bed, x, z).Y, -1f, 1f)));

        if (_look.GroundCover)
            data.FoliageTypes = CreateGroundCover();
        _names["Terrain"] = _world.Spawn(new LocalTransform(), new Terrain(ResourceHandle.Of(data), ResourceHandle.Of(material))
        {
            WaterMaterial = ResourceHandle.Of<Material>(pond),
            MacroTexture = _look.Art && _look.PropTerrainBlend > 0f,
            FoliageDistance = Valley.WarmUpFoliageDistance, // until the loading screen's frames are drawn
        });
        _names["Stream"] = _world.Spawn(new LocalTransform(), stream);
        TerrainData? mountains = null;
        if (_look.Mountains)
        {
            // The far lake shares the terrain's water material: the two meet at the map's south edge without a seam.
            var far = ForestMountains.Spawn(_world, valley, data, material is TerrainSplatMaterial3D splat ? CreateMountainMaterial(splat) : null, pond);
            _names["Mountains"] = far;
            mountains = _world.Get<Terrain>(far).Data.Value;
        }

        progress?.Report(CarvedAt, "Growing trees");
        var planted = _look.Trees ? SpawnTrees(valley, Height, Slope, mountains, progress) : "no trees";
        var trees = watch.Elapsed.TotalMilliseconds;

        progress?.Report(PropsAt, "Placing props");
        SpawnProps(valley, Height, Slope);
        SpawnFernDell(Height);
        if (_look is { Cabin: true, Art: true, PropModels: true } && ResourceLoader.Exists(ForestCabin.ModelPath))
            ForestCabin.Spawn(_world, _names, valley.CabinPadLevel);
        if (_look.Dust)
            ForestDust.Spawn(_world, Height);
        SpawnWalls();
        var props = watch.Elapsed.TotalMilliseconds;
        progress?.Report(1f);
        Log.Info($"[Forest] Valley: generated {generated:0} ms, carved and painted {carved - generated:0} ms, trees {trees - carved:0} ms ({planted}), props {props - trees:0} ms.");
        return new ValleyGround(valley, data);
    }

    /// <summary>Digs the stream's bed into <paramref name="data"/>: rivers carve through a world's terrains, so both stand in a small one for as long as it takes.</summary>
    private static void Carve(TerrainData data, in River stream)
    {
        var tree = new SceneTree();
        try
        {
            var terrain = tree.World.Spawn(new LocalTransform(), new Terrain(ResourceHandle.Of(data)));
            var river = tree.World.Spawn(new LocalTransform(), stream);
            tree.World.Resource<Rivers>().Carve(river, terrain);
        }
        finally
        {
            tree.Shutdown();
        }
    }

    private string SpawnTrees(ValleyGenerator valley, Func<float, float, float> height, Func<float, float, float> slope, TerrainData? mountains, SceneBuildProgress? progress)
    {
        var species = ForestVegetation.CreateTreeSpecies(_look.TreeClusters, _look.TreeClusterShadowDensity);
        var trees = ForestVegetation.PlaceTrees(valley, height, slope, _look.TreeNewSpeciesShare, _look.TreeUnderstorey);
        _names["Trees"] = _world.Spawn(new LocalTransform(), new Trees(ResourceHandle.Of(new TreePlacements(species, trees)))
        {
            Lod1Distance = _look.TreeLod1Distance,
            Lod2Distance = _look.TreeLod2Distance,
            MaxDistance = _look.TreeMaxDistance,
            VoxelDistance = _look.TreeVoxelDistance,
            ImpostorDistance = _look.TreeImpostorDistance,
            ImpostorShadowDensity = _look.TreeImpostorShadowDensity,
            LodSelection = _look.TreeLodFadeMargin > 0f ? TreeLodSelection.PerInstance : TreeLodSelection.PerChunk,
            LodFadeMargin = _look.TreeLodFadeMargin,
            ShadowMaxLod = _look.TreeShadowMaxLod,
            ShadowLod1Distance = _look.TreeShadowLod1Distance,
            ValueJitter = _look.TreeValueJitter,
            HueJitter = _look.TreeHueJitter,
            // The impostor level is 3: without impostors, fall back to level 1.
            ShadowCoarseLod = _look.TreeImpostorDistance > 0f || _look.TreeShadowCoarseLod < 3 ? _look.TreeShadowCoarseLod : 1,
        });
        progress?.Report(TreesAt, "Growing bushes");
        var bushes = ForestVegetation.PlaceBushes(valley, height, slope);
        _names["Bushes"] = _world.Spawn(new LocalTransform(), new Trees(ResourceHandle.Of(new TreePlacements(ForestVegetation.CreateBushSpecies(), bushes)))
        {
            ChunkSize = 32f,
            Lod1Distance = 18f,
            Lod2Distance = 40f,
            MaxDistance = 75f,
            ShadowMaxLod = 0,
            Collision = false,
            ValueJitter = _look.TreeValueJitter,
            HueJitter = _look.TreeHueJitter,
        });
        if (mountains is null || !_look.MountainTrees)
            return $"{trees.Length} trees, {bushes.Length} bushes";
        var far = ForestMountains.CreateTrees(mountains, species, valley.Seed);
        far.ValueJitter = _look.TreeValueJitter;
        far.HueJitter = _look.TreeHueJitter;
        _names["FarTrees"] = _world.Spawn(new LocalTransform(), far);
        return $"{trees.Length} trees, {bushes.Length} bushes, {far.Trees.Value?.Count ?? 0} far";
    }

    // ── Materials ───────────────────────────────────────────────────────────

    /// <summary>
    /// The terrain's look: <see cref="ForestAssets.CreateTerrainMaterial"/> with every layer's roughness lifted
    /// (<see cref="RoughenOrm"/>) and the grass and leaf photos tinted for a shaded morning forest.
    /// </summary>
    internal static TerrainSplatMaterial3D CreateTerrainMaterial()
    {
        var material = CreateLayeredMaterial();
        material.DetailDistance = 45f;
        material.FarDistance = 110f;
        material.AntiTiling = false; // hex-tiling costs ≈ 3.5 ms at 1080p on an M5; the macro variation breaks the repeats instead
        material.MacroStrength = 0.22f;
        return material;
    }

    /// <summary>
    /// The far mountains' material: the valley's layers packed at 512² (they are never near), only the far band (two
    /// layers, planar) from the start, with wide tiling and broad macro variation.
    /// </summary>
    private static TerrainSplatMaterial3D CreateMountainMaterial(TerrainSplatMaterial3D valley) => new()
    {
        ResourceName = "Mountains",
        Layers = [.. valley.Layers.Select(MountainLayer)],
        LayerTextureSize = 512,
        DetailDistance = 0f,
        FarDistance = 1f,
        FarTilingScale = 12f,
        AntiTiling = false,
        MacroStrength = 0.35f,
        MacroScaleMeters = 300f,
    };

    /// <summary>
    /// A valley layer recoloured for the far slopes, which are seen only through the haze: the forest (needles) a dark
    /// conifer green, the grassy shoulders a muted green, the rock a cool grey instead of the cliff scan's sandstone.
    /// </summary>
    private static TerrainLayer MountainLayer(TerrainLayer layer)
    {
        var copy = (TerrainLayer)layer.Duplicate();
        copy.Tint = layer.Tag switch
        {
            "needles" => DrawingColor.FromArgb(255, 70, 92, 58),
            "grass" => DrawingColor.FromArgb(255, 92, 104, 66),
            "rock" => DrawingColor.FromArgb(255, 118, 128, 146),
            _ => layer.Tint,
        };
        return copy;
    }

    private static TerrainSplatMaterial3D CreateLayeredMaterial()
    {
        var material = ForestAssets.CreateTerrainMaterial();
        foreach (var layer in material.Layers)
            if (layer.Orm is { } orm)
                layer.Orm = RoughenOrm(orm);
        // The meadow photo is bright yellow-green: deeper and cooler under the morning sun.
        // ADR 0175: darker and greener again, so the meadow between the grass clumps reads as turf, not a pale tan floor.
        material.Layers[ValleyGenerator.Grass].Tint = DrawingColor.FromArgb(255, 78, 88, 52);
        // Pale, dry leaf litter: browner and darker, so sunlit patches do not read white.
        material.Layers[ValleyGenerator.Leaves].Tint = DrawingColor.FromArgb(255, 124, 112, 92);
        // ADR 0178: the moss scan is a vivid emerald: towards the references' olive and sage.
        material.Layers[ValleyGenerator.Moss].Tint = DrawingColor.FromArgb(255, 190, 172, 120);
        // The cliff scan is a pale sandstone: the path's cut banks and steep slopes read as bare sand facing the sun.
        // ADR 0209's look pass: darker and cooler again (132/130/116 before), a weathered grey granite.
        material.Layers[ValleyGenerator.Rock].Tint = DrawingColor.FromArgb(255, 104, 106, 100);
        return material;
    }

    /// <summary>
    /// A copy of an ORM map with roughness r → 0.8 + 0.2 r: ambientCG's ground scans measure 0.45–0.6, which under a low
    /// back-light gives dry soil and grass a wet sheen (a white glare where the ground faces the sun). Forest floor,
    /// grass and bark scatter far more; mid-tone detail stays. ADR 0178: 0.6 + 0.4 r before; with the sun ahead of most
    /// views the far ground still glared white at grazing angles.
    /// </summary>
    public static Texture2D RoughenOrm(Texture2D orm)
    {
        var (rgba, width, height) = orm.DecodePixels();
        for (var i = 1; i < rgba.Length; i += 4)
            rgba[i] = (byte)Math.Min(255, 204 + rgba[i] * 51 / 255);
        return Texture2D.FromPixels(width, height, rgba, orm.ImportSettings with { ColorSpace = TextureImportColorSpace.Linear });
    }

    // G8e.6 (ADR 0173): both refract the scene behind them (the bed, with caustics) and reflect the banks and trees
    // through screen-space reflections; where a reflected ray leaves the screen they fall back to the sky.
    private static WaterMaterial3D CreateStreamMaterial() => new()
    {
        ResourceName = "Stream water",
        RefractionEnabled = true,
        RefractionRoughness = 0.1f,
        Absorption = new Vector3(0.42f, 0.13f, 0.1f), // clear: the gravel bed shows, browning with depth
        ScatterColor = DrawingColor.FromArgb(255, 30, 52, 40),
        ScatterStrength = 0.35f,
        NormalScaleNear = 1.2f,
        NormalScaleFar = 5f,
        NormalStrength = 0.6f,
        Roughness = 0.05f, // a narrow glitter path towards the low sun rather than a broad glare
        ReflectionStrength = 0.7f, // the off-screen sky stays dimmer than the canopy hides it
        CausticsStrength = 0.9f,
        CausticsScale = 1.6f,
        CausticsMaxDepth = 1.2f,
        ShoreFoamDistance = 0.08f,
        FoamStrength = 1f,
    };

    private static WaterMaterial3D CreatePondMaterial() => new()
    {
        ResourceName = "Pond water",
        RefractionEnabled = true,
        RefractionRoughness = 0.2f,
        Absorption = new Vector3(2.4f, 1.4f, 1.2f), // peaty: the shallows show the bed, the deep middle goes dark and mirrors the trees
        ScatterColor = DrawingColor.FromArgb(255, 20, 38, 28),
        ScatterStrength = 0.35f,
        NormalScaleNear = 3f,
        NormalScaleFar = 12f,
        NormalStrength = 0.3f,
        Roughness = 0.04f,
        ReflectionStrength = 1f, // still water: the trees and banks mirror in it
        CausticsStrength = 0.6f,
        CausticsScale = 2.5f,
        CausticsMaxDepth = 1.5f,
        WindDrift = 0.08f,
        FoamStrength = 0.4f,
    };

    /// <summary>The valley's ground cover, for the tiles of the land.</summary>
    internal static FoliageType[] CreateGroundCover(in ForestValley look, World world) => new ValleyBuilder(look, world).CreateGroundCover();

    // ── Ground cover ────────────────────────────────────────────────────────

    private FoliageType[] CreateGroundCover()
    {
        var grassMaterial = GrassMesh.CreateMaterial();
        grassMaterial.WindStrength = 0.45f;
        grassMaterial.InstanceValueJitter = 0.15f; // ADR 0175: no two clumps alike
        grassMaterial.InstanceHueJitter = 0.06f; // ADR 0178: 0.12 turned some tufts yellow
        // ADR 0178: blades lit from behind glow yellow-green (the references' back-lit meadow).
        // ADR 0209's look pass: 0.75 through a pale 235/240/165 made the meadow a white-yellow glare against the sun.
        grassMaterial.Translucency = 0.5f;
        grassMaterial.TranslucencyColor = DrawingColor.FromArgb(255, 190, 215, 120);
        var density = _look.GroundCoverDensity;
        const uint grass = 1u << ValleyGenerator.Grass, leaves = 1u << ValleyGenerator.Leaves, moss = 1u << ValleyGenerator.Moss,
            needles = 1u << ValleyGenerator.Needles, mud = 1u << ValleyGenerator.Mud, gravel = 1u << ValleyGenerator.Gravel,
            sand = 1u << ValleyGenerator.Sand;

        var types = new List<FoliageType>
        {
            new()
            {
                ResourceName = "Meadow grass",
                // ADR 0178: wide tufts (the same blades over more ground: a sward, not tufts on bare soil), olive green
                // with a few straw blades, glowing yellow-green against the sun.
                Mesh = ForestFlowers.MeadowTuft(30, 0.3f, (0.22f, 0.6f), new Vector4(0.06f, 0.09f, 0.035f, 1f), new Vector4(0.44f, 0.5f, 0.21f, 1f), seed: 1),
                Material = grassMaterial,
                Density = 4.8f * density,
                LayerMask = grass,
                ScaleMin = 0.7f,
                ScaleMax = 1.35f,
                AlignToNormal = 0.4f,
                CullDistance = _look.GrassDistance,
                ThinBand = 12f,
                Subdivisions = 2,
            },
            new()
            {
                ResourceName = "Tall grass",
                Mesh = ForestFlowers.MeadowTuft(16, 0.22f, (0.55f, 1f), new Vector4(0.07f, 0.09f, 0.04f, 1f), new Vector4(0.52f, 0.54f, 0.25f, 1f), seed: 7),
                Material = grassMaterial,
                Density = 1.2f * density,
                LayerMask = grass,
                ScaleMin = 0.8f,
                ScaleMax = 1.3f,
                AlignToNormal = 0.2f,
                CullDistance = _look.GrassDistance,
                ThinBand = 12f,
                Subdivisions = 2,
                Seed = 3,
            },
            new()
            {
                ResourceName = "Woodland grass",
                Mesh = GrassMesh.Clump(blades: 9, height: 0.32f, width: 0.03f, bend: 0.45f, seed: 2,
                    rootColor: new Vector4(0.08f, 0.09f, 0.04f, 1f), tipColor: new Vector4(0.35f, 0.37f, 0.2f, 1f)),
                Material = grassMaterial,
                Density = 2.2f * density, // ADR 0209: 1.8 → 2.2, and on the needles too: the floor read bare between ferns
                LayerMask = leaves | moss | needles,
                ScaleMin = 0.7f,
                ScaleMax = 1.2f,
                SlopeMaxDegrees = 50f,
                CullDistance = _look.GrassDistance,
                ThinBand = 18f,
                Seed = 4,
            },
            new()
            {
                ResourceName = "Reeds",
                Mesh = GrassMesh.Clump(blades: 12, height: 1.15f, width: 0.022f, bend: 0.18f, seed: 5,
                    rootColor: new Vector4(0.12f, 0.16f, 0.06f, 1f), tipColor: new Vector4(0.45f, 0.48f, 0.22f, 1f)),
                Material = grassMaterial,
                Density = 1.6f * density,
                LayerMask = mud,
                HeightMax = ValleyLayout.PondLevel + 1.2f, // the pond's shore only
                ScaleMin = 0.75f,
                ScaleMax = 1.3f,
                AlignToNormal = 0.1f,
                SlopeMaxDegrees = 30f,
                CullDistance = _look.GrassDistance + 8f,
                ThinBand = 12f,
                Seed = 5,
            },
            new()
            {
                // Tufts of pale, wiry marram-like grass on the dry sand above the waterline.
                ResourceName = "Dune grass",
                Mesh = GrassMesh.Clump(blades: 14, height: 0.62f, width: 0.012f, bend: 0.35f, seed: 9,
                    rootColor: new Vector4(0.16f, 0.17f, 0.08f, 1f), tipColor: new Vector4(0.58f, 0.55f, 0.32f, 1f)),
                Material = grassMaterial,
                Density = 0.35f * density,
                LayerMask = sand,
                HeightMin = ValleyLayout.LakeLevel + 0.8f,
                ScaleMin = 0.7f,
                ScaleMax = 1.4f,
                AlignToNormal = 0.2f,
                CullDistance = _look.GrassDistance + 8f,
                ThinBand = 12f,
                Seed = 9,
            },
        };

        types.Add(_look.Art ? FernFromArt(density, needles | leaves | moss) : new FoliageType
        {
            ResourceName = "Ferns",
            Mesh = GrassMesh.Fern(seed: 2),
            Material = grassMaterial,
            Density = 0.2f * density,
            LayerMask = needles | leaves | moss,
            CullDistance = 50f,
            ThinBand = 15f,
            Seed = 6,
        });
        types.Add(new FoliageType
        {
            ResourceName = "Stones",
            Mesh = _look.Art ? Recentre(ForestAssets.Rock07, withWind: false) : GrassMesh.Rock(radius: 0.2f, seed: 3),
            Material = _look.Art ? ForestAssets.CreatePropMaterial(ForestAssets.Rock07) : new StandardMaterial3D { ShadingMode = ShadingMode.Pbr, Roughness = 0.85f },
            Density = 0.06f * density,
            LayerMask = gravel | moss,
            ScaleMin = _look.Art ? 1f : 0.6f,
            ScaleMax = _look.Art ? 2.6f : 1.6f,
            AlignToNormal = 0.8f,
            SinkMeters = 0.05f,
            SlopeMaxDegrees = 35f,
            CullDistance = 45f,
            ThinBand = 15f,
            Seed = 7,
        });
        if (_look.Art && _look.Clutter)
        {
            types.AddRange(ForestClutter.ScannedGrass(density, _look.GrassDistance * 0.85f));
            types.AddRange(ForestClutter.Create(density));
        }

        if (_look.Flowers)
            types.AddRange(CreateFlowers(grassMaterial, density));
        return [.. types];
    }

    /// <summary>
    /// ADR 0178: drifts of wild flowers (<see cref="ForestFlowers"/>): buttercups and daisies through the meadow, heather on
    /// the moss and the forest edges. Each instance is a whole patch, so they come in drifts.
    /// </summary>
    private static IEnumerable<FoliageType> CreateFlowers(FoliageMaterial3D material, float density)
    {
        const uint grass = 1u << ValleyGenerator.Grass, leaves = 1u << ValleyGenerator.Leaves, moss = 1u << ValleyGenerator.Moss;
        (string Name, ArrayMesh Mesh, float Density, uint Mask, float Distance, int Seed)[] kinds =
        [
            ("Buttercups", ForestFlowers.Buttercups(), 0.05f, grass, 34f, 41),
            ("Daisies", ForestFlowers.Daisies(), 0.035f, grass | leaves, 30f, 42),
            ("Heather", ForestFlowers.Heather(), 0.03f, moss | leaves, 38f, 43),
        ];
        foreach (var (name, mesh, d, mask, distance, seed) in kinds)
            yield return new FoliageType
            {
                ResourceName = name,
                Mesh = mesh,
                Material = material,
                Density = d * density,
                LayerMask = mask,
                ScaleMin = 0.75f,
                ScaleMax = 1.4f,
                AlignToNormal = 0.3f,
                SinkMeters = 0.02f,
                SlopeMaxDegrees = 32f,
                CullDistance = distance,
                ThinBand = 10f,
                Subdivisions = 2,
                Seed = seed,
            };
    }

    private FoliageMaterial3D? _fernMaterial;
    private ArrayMesh? _fernMesh;

    /// <summary>The Poly Haven fern as foliage: cut-out, dithered, translucent (ADR 0178: 0.5 → 0.7, the back-lit fronds glow).</summary>
    private FoliageMaterial3D FernMaterial()
    {
        if (_fernMaterial is not null)
            return _fernMaterial;
        var source = ForestAssets.CreatePropMaterial(ForestAssets.Fern);
        return _fernMaterial = new FoliageMaterial3D
        {
            ResourceName = "Fern",
            AlbedoTexture = source.AlbedoTexture,
            NormalTexture = source.NormalTexture,
            OrmTexture = source.OrmTexture,
            AlphaCutout = true,
            AlphaCutoff = 0.45f,
            AlphaDither = true, // fronds resolve smoothly under TAA (ADR 0166)
            BackFace = FoliageBackFace.Flip,
            Translucency = 0.7f,
            ShadingMode = ShadingMode.Pbr,
            Roughness = 1f,
            WindStrength = 0.5f,
            WindBranchBend = 0.3f,
            InstanceValueJitter = 0.14f,
            InstanceHueJitter = 0.05f,
        };
    }

    private ArrayMesh FernMesh() => _fernMesh ??= Recentre(ForestAssets.Fern, withWind: true);

    /// <summary>
    /// ADR 0178: R5's fern dell (<see cref="ValleyLayout.FernDell"/>): ferns crowding round the mossy log, larger than the
    /// ground cover's, in one multimesh (the ground cover's density would never make a dell).
    /// </summary>
    private void SpawnFernDell(Func<float, float, float> height)
    {
        if (!_look.Art || !_look.GroundCover)
            return;
        var dell = ValleyLayout.FernDell;
        var random = new Random(178);
        var yaw = float.DegreesToRadians(dell.YawDegrees);
        var along = new Vector2(MathF.Cos(yaw), -MathF.Sin(yaw));
        var transforms = new List<Transform3D>(dell.Ferns);
        while (transforms.Count < dell.Ferns)
        {
            var angle = (float)random.NextDouble() * MathF.Tau;
            var r = dell.FernRadius * MathF.Sqrt(0.08f + 0.92f * (float)random.NextDouble());
            var x = dell.Centre.X + MathF.Cos(angle) * r;
            var z = dell.Centre.Y + MathF.Sin(angle) * r;
            // Not on the log: keep a band along its axis clear (the fronds still lean over it).
            var offset = new Vector2(x, z) - dell.Centre;
            var t = Vector2.Dot(offset, along);
            if (MathF.Abs(t) < 3.2f && (offset - along * t).Length() < 0.75f)
                continue;
            var scale = 0.8f + 0.6f * (float)random.NextDouble();
            transforms.Add(Transform3D.FromTrs(new Vector3(x, height(x, z) - 0.05f, z),
                Quaternion.CreateFromAxisAngle(Vector3.UnitY, (float)random.NextDouble() * MathF.Tau), new Vector3(scale)));
        }

        var multimesh = new MultiMesh { Mesh = FernMesh(), InstanceCount = transforms.Count };
        multimesh.SetTransforms(transforms.ToArray());
        _names["FernDell"] = _world.Spawn(new LocalTransform(), new MultiMeshInstance(ResourceHandle.Of(multimesh), ResourceHandle.Of<Material>(FernMaterial())));
    }

    private FoliageType FernFromArt(float density, uint mask)
    {
        return new FoliageType
        {
            ResourceName = "Ferns",
            Mesh = FernMesh(),
            Material = FernMaterial(),
            Density = 0.42f * density, // ADR 0209: 0.28 → 0.42: a fuller fern floor
            LayerMask = mask,
            ScaleMin = 0.55f,
            ScaleMax = 1.05f,
            AlignToNormal = 0.3f,
            SinkMeters = 0.05f,
            SlopeMaxDegrees = 50f,
            CullDistance = 60f, // 55 before
            ThinBand = 20f,
            Subdivisions = 4, // small tiles: each has the level of detail of its nearest fern
            Seed = 6,
        };
    }

    /// <summary>
    /// A prop's meshes merged into one surface standing on the origin (base at y = 0, centred in XZ), with the foliage
    /// stream (<c>Custom0</c>: wind weight by height, flutter, phase by position, AO) when <paramref name="withWind"/>.
    /// </summary>
    internal static ArrayMesh Recentre(ForestPropAsset prop, bool withWind, string? node = null)
    {
        var parts = ForestAssets.LoadPropMeshes(prop, node);
        var positions = new List<Vector3>();
        var normals = new List<Vector3>();
        var uvs = new List<Vector2>();
        var indices = new List<int>();
        foreach (var (mesh, transform) in parts)
        {
            var matrix = transform.ToMatrix4x4();
            for (var s = 0; s < mesh.SurfaceCount; s++)
            {
                var surface = mesh.GetSurface(s);
                var start = positions.Count;
                foreach (var p in surface.Positions)
                    positions.Add(Vector3.Transform(p, matrix));
                foreach (var n in surface.Normals)
                    normals.Add(Vector3.Normalize(Vector3.TransformNormal(n, matrix)));
                uvs.AddRange(surface.UVs);
                foreach (var i in surface.Indices)
                    indices.Add(start + i);
            }
        }

        var bounds = Aabb.FromPoints(positions.ToArray());
        var offset = new Vector3(bounds.Center.X, bounds.Min.Y, bounds.Center.Z);
        var height = MathF.Max(bounds.Size.Y, 1e-3f);
        var custom = new Vector4[positions.Count];
        for (var i = 0; i < positions.Count; i++)
        {
            positions[i] -= offset;
            var h = Math.Clamp(positions[i].Y / height, 0f, 1f);
            var phase = ValleyNoise.Hash01((int)(positions[i].X * 4f), (int)(positions[i].Z * 4f), 17);
            custom[i] = new Vector4(MathF.Pow(h, 1.4f), 1f, phase, 0.55f + 0.45f * h);
        }

        var result = new ArrayMesh { ResourceName = node ?? prop.AssetId };
        var merged = new MeshSurface([.. positions], [.. normals], [.. uvs], [.. indices]);
        if (withWind)
            merged.Custom0 = custom;
        if (MeshSimplifier.IsAvailable)
            merged.Lods = MeshSimplifier.GenerateLods(merged, normalWeight: 0f); // the scans have thousands of triangles: a fern far away needs a few hundred
        result.AddSurface(merged);
        return result;
    }

    // ── Props ───────────────────────────────────────────────────────────────

    private void SpawnProps(ValleyGenerator valley, Func<float, float, float> height, Func<float, float, float> slope)
    {
        var placements = ForestVegetation.PlaceProps(valley, slope);
        if (!_look.Art || !_look.PropModels)
        {
            // Without the art only the bridge's walkway (collision) is built.
            SpawnBridge(valley, placements[0], new Aabb(new Vector3(-2f, 0f, -0.5f), new Vector3(2f, 1.06f, 0.5f)));
            return;
        }

        var models = new Dictionary<ForestPropAsset, (StandardMaterial3D Material, List<(ArrayMesh Mesh, Transform3D Transform)> Meshes, List<Aabb> Parts)>();
        for (var i = 0; i < placements.Count; i++)
        {
            var placement = placements[i];
            var prop = placement.Prop;
            if (!models.TryGetValue(prop, out var model))
            {
                var meshes = ForestAssets.LoadPropMeshes(prop);
                models[prop] = model = (ForestAssets.CreatePropMaterial(prop), meshes, [.. meshes.Select(static part => part.Mesh.Bounds.Transform(part.Transform.ToMatrix4x4()))]);
                ApplyTerrainBlend(model.Material, prop);
            }

            var whole = Aabb.Empty;
            foreach (var part in model.Parts)
                whole = whole.Merge(part);
            // The bridge: the log's top just above the raised banks.
            var y = i == 0
                ? valley.BridgeBankHeight + 0.14f - whole.Max.Y * placement.Scale.Y
                : height(placement.Position.X, placement.Position.Y) - placement.Sink;
            var place = new LocalTransform(new Vector3(placement.Position.X, y, placement.Position.Y), Turn(placement.YawDegrees), placement.Scale);
            _names[$"{prop.AssetId}_{i}"] = ForestAssets.SpawnProp(_world, model.Meshes, place, model.Material);
            if (i == 0)
                SpawnBridge(valley, placement, whole);
            else if (placement.Collision)
                SpawnCollider(placement, place, model.Parts);
        }
    }

    private static Quaternion Turn(float yawDegrees) => Quaternion.CreateFromAxisAngle(Vector3.UnitY, float.DegreesToRadians(yawDegrees));

    /// <summary>Rocks, logs, stumps and debris blend into the terrain below them (ADR 0175); plants do not.</summary>
    private void ApplyTerrainBlend(StandardMaterial3D material, ForestPropAsset prop)
    {
        if (_look.PropTerrainBlend <= 0f || prop.Kind == ForestPropKind.Plant)
            return;
        material.TerrainBlend = _look.PropTerrainBlend;
        material.TerrainBlendHeight = _look.PropTerrainBlendHeight * (prop.Kind == ForestPropKind.Rock ? 1.2f : 1f);
    }

    private void SpawnCollider(PropPlacement placement, in LocalTransform place, List<Aabb> parts)
    {
        // Bodies are never scaled: the scale goes into the boxes. They are slightly inside the visual (rough scans), at least 10 cm thick.
        var shape = FootstepSurface.Boxes(parts, placement.Scale, 0.1f);
        _world.Spawn(new LocalTransform(place.Translation, place.Rotation), new Body3D(BodyMode.Static), new Collider3D(shape), new FootstepSurface(placement.Surface));
    }

    /// <summary>The log bridge's walkable body.</summary>
    private void SpawnBridge(ValleyGenerator valley, PropPlacement log, Aabb whole)
    {
        var length = whole.Size.X * log.Scale.X;
        var top = valley.BridgeBankHeight + 0.05f;
        _names["BridgeWalkway"] = _world.Spawn(new LocalTransform(new Vector3(log.Position.X, top - 0.15f, log.Position.Y), Turn(log.YawDegrees)),
            new Body3D(BodyMode.Static), new Collider3D(new BoxShape3D { Size = new Vector3(length + 1.5f, 0.3f, 0.9f) }), new FootstepSurface("wood"));
    }

    private void SpawnWalls()
    {
        var size = ValleyLayout.SizeMeters;
        (Vector3 Centre, Vector3 Size)[] boxes =
        [
            (new Vector3(-1f, 50f, size / 2f), new Vector3(2f, 200f, size + 4f)),
            (new Vector3(size + 1f, 50f, size / 2f), new Vector3(2f, 200f, size + 4f)),
            (new Vector3(size / 2f, 50f, -1f), new Vector3(size + 4f, 200f, 2f)),
            (new Vector3(size / 2f, 50f, size + 1f), new Vector3(size + 4f, 200f, 2f)),
        ];
        foreach (var (centre, extent) in boxes)
            _world.Spawn(new LocalTransform(centre), new Body3D(BodyMode.Static), new Collider3D(new BoxShape3D { Size = extent }));
    }
}
