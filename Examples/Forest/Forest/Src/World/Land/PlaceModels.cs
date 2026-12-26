using System.Numerics;
using MainframeEngine;
using MainframeEngine.Ecs;
using DrawingColor = System.Drawing.Color;

namespace Forest;

/// <summary>
/// Puts the models of the <see cref="LandPlaces"/> into the land: those of <c>Tools/places/build_places.py</c>, with the textures of the cabin and of the ground. Names in a model say what
/// its parts are for: <c>Col_*</c> is solid and not drawn, <c>Vis_*</c> is drawn and not solid, and an <c>At_*</c> is a light or a place to stand.
/// </summary>
internal static class PlaceModels
{
    private const string Folder = ForestAssets.ArtFolder + "/Places";
    private const string Wood = ForestAssets.CabinFolder + "/Textures/";

    /// <summary>Spawns every model.</summary>
    public static void Spawn(World world, Dictionary<string, Entity> names)
    {
        var materials = new Dictionary<string, Material>(StringComparer.Ordinal);
        foreach (var place in LandPlaces.All)
            if (place.Model is { } model)
                names[place.Name] = Spawn(world, place, model, materials);
    }

    private static Entity Spawn(World world, LandPlace place, string name, Dictionary<string, Material> materials)
    {
        var root = world.Spawn(new LocalTransform(new Vector3(place.At.X, place.Level, place.At.Y), Quaternion.CreateFromAxisAngle(Vector3.UnitY, float.DegreesToRadians(place.YawDegrees))),
            default(GlobalTransform));
        var model = ResourceLoader.Load<EntityScene>($"{Folder}/{name}.gltf").Spawn(world);
        var (wood, rock) = (new List<Vector3>(), new List<Vector3>());
        var depth = 0f;
        foreach (var entity in model.All)
        {
            var path = model.NameOf(entity);
            var part = path[(path.LastIndexOf('/') + 1)..];
            if (!world.Has<GlobalTransform>(entity))
                world.Add(entity, default(GlobalTransform));
            if (part.StartsWith("At_", StringComparison.Ordinal))
                Light(world, entity, part["At_".Length..]);
            if (!world.TryGet<MeshInstance>(entity, out var instance) || instance.Mesh.Value is not ArrayMesh mesh)
                continue;

            var isRock = false;
            for (var s = 0; s < mesh.SurfaceCount; s++)
            {
                var surface = mesh.GetSurface(s);
                var kind = surface.Material?.ResourceName is { Length: > 0 } named ? named : "rock";
                isRock = kind is "rock" or "stone";
                if (!materials.TryGetValue(kind, out var material))
                    materials[kind] = material = CreateMaterial(kind);
                surface.Material = material;
                if (kind == "rock" && place.Mouth > 0f)
                    surface.Custom0 = Inside(surface.Positions, world.TryGet<LocalTransform>(entity, out var at) ? at : LocalTransform.Identity);
                if (MeshSimplifier.IsAvailable && !part.StartsWith("Col_", StringComparison.Ordinal))
                    surface.Lods = MeshSimplifier.GenerateLods(surface);
            }

            if (!part.StartsWith("Vis_", StringComparison.Ordinal))
                ForestCabin.AddTriangles(mesh, ForestCabin.PlaceUnder(world, entity, default), isRock ? rock : wood);
            if (part == "Rock")
                depth = -mesh.Bounds.Min.Z;
            if (part.StartsWith("Col_", StringComparison.Ordinal))
                world.Get<MeshInstance>(entity).Visible = false;
        }

        foreach (var entity in model.All)
            if (!world.Has<Parent>(entity))
                world.Add(entity, new Parent(root));
        if (wood.Count > 0)
            ForestCabin.SpawnSolid(world, root, new LocalTransform(), new ConcavePolygonShape3D { Faces = [.. wood] }, "wood");
        if (rock.Count > 0)
            ForestCabin.SpawnSolid(world, root, new LocalTransform(), new ConcavePolygonShape3D { Faces = [.. rock] }, "rock");
        if (depth > 0f)
            world.Add(root, new Underground { Depth = depth });
        return root;
    }

    // How many metres into the hill each vertex is, for the shader.
    private static Vector4[] Inside(Vector3[] positions, LocalTransform at) =>
        [.. positions.Select(position => new Vector4(-(at.Translation + Vector3.Transform(position * at.Scale, at.Rotation)).Z, 0f, 0f, 0f))];

    // What an At_* of a model is.
    private static void Light(World world, Entity at, string name)
    {
        if (name == "Fire")
            CabinFire.Spawn(world, at);
        else if (name.StartsWith("Lantern", StringComparison.Ordinal))
            Spawn(new Vector3(1f, 0.62f, 0.3f), 0.9f, 9f, 0.14f);
        else if (name.StartsWith("Light", StringComparison.Ordinal)) // the crystals'
            Spawn(new Vector3(0.35f, 0.8f, 1f), 1.1f, 13f, 0.05f);

        void Spawn(Vector3 color, float energy, float range, float depth) => world.Spawn(new LocalTransform(), default(GlobalTransform), new Parent(at),
            new FireFlicker { Energy = energy, Depth = depth, Rest = default, Drift = 0.01f }, new OmniLightSource { Color = color, Energy = energy, Range = range });
    }

    private static Material CreateMaterial(string kind) => kind switch
    {
        "wood" => Textured(kind, Wood + "rough_wood", 230, 215, 200),
        "planks" => Textured(kind, Wood + "weathered_planks", 235, 230, 225),
        "stone" => Textured(kind, Wood + "stone_wall", 220, 220, 215),
        "canvas" => Textured(kind, Wood + "Fabric045", 196, 186, 140, twoSided: true),
        "rock" => Rock(kind),
        "crystal" => Glowing(kind, DrawingColor.FromArgb(255, 110, 190, 220), DrawingColor.FromArgb(255, 40, 150, 230), 0.35f),
        "metal" => new StandardMaterial3D { ResourceName = kind, ShadingMode = ShadingMode.Pbr, AlbedoColor = DrawingColor.FromArgb(255, 92, 66, 50), Metallic = 0.6f, Roughness = 0.75f },
        _ => new StandardMaterial3D { ResourceName = kind, ShadingMode = ShadingMode.Pbr, AlbedoColor = DrawingColor.Gray, Roughness = 0.9f },
    };

    private static StandardMaterial3D Textured(string kind, string set, int r, int g, int b, bool twoSided = false) => new()
    {
        ResourceName = kind,
        ShadingMode = ShadingMode.Pbr,
        AlbedoTexture = ResourceLoader.Load<Texture2D>(set + "_Color.jpg"),
        AlbedoColor = DrawingColor.FromArgb(255, r, g, b),
        NormalTexture = ResourceLoader.Load<Texture2D>(set + "_NormalGL.jpg"),
        OrmTexture = ResourceLoader.Load<Texture2D>(set + "_ORM.png"),
        Metallic = 0f,
        Roughness = 1f,
        AmbientOcclusion = 1f,
        DoubleSided = twoSided,
    };

    private static ShaderMaterial Rock(string kind)
    {
        var material = new ShaderMaterial { ResourceName = kind, Shader = ResourceLoader.Load<Shader>("Assets/Shaders/cave_rock.slang") };
        material.SetShaderParameter("albedo_map", ResourceLoader.Load<Texture2D>(Folder + "/Textures/CaveRock_Color.jpg"));
        material.SetShaderParameter("normal_map", ResourceLoader.Load<Texture2D>(ForestAssets.TerrainFolder + "/Rock/Rock063_NormalGL.jpg"));
        return material;
    }

    private static StandardMaterial3D Glowing(string kind, DrawingColor color, DrawingColor glow, float energy) => new()
    {
        ResourceName = kind,
        ShadingMode = ShadingMode.Pbr,
        AlbedoColor = color,
        Roughness = 0.12f,
        EmissionColor = glow,
        EmissionEnergy = energy,
    };
}
