using MainframeEngine;
using MainframeEngine.Ecs;

namespace Neon;

/// <summary>
/// The woman on the loft's bed (<c>Tools/apartment/build_resident.py</c>): a skinned model that loops its idle (she breathes, turns her head, shifts her raised knee, flexes a
/// foot). The model is imported with its skeleton, textures and clip; this gives its surfaces PBR shading by material name and starts the clip. She is not part of the probe bake and
/// has no collision: the bed's box covers her.
/// </summary>
public static class NeonResident
{
    public const string ModelPath = "Assets/Art/Apartment/resident.gltf";

    /// <summary>The binary buffer (LFS): she is skipped when it is a pointer.</summary>
    public const string BufferPath = "Assets/Art/Apartment/resident.bin";

    /// <summary>The name <see cref="ModelPath"/>'s clip imports under (the <c>-loop</c> suffix sets its loop mode).</summary>
    public const string IdleClip = "idle";

    /// <summary>Spawns her at <paramref name="place"/> under <paramref name="parent"/>, or nothing when the art is not checked out.</summary>
    public static SceneEntities? Spawn(World world, Entity parent, in LocalTransform place)
    {
        if (!ArtIsHere())
            return null;
        var bed = world.Spawn(place, default(GlobalTransform), new Parent(parent));
        var model = ResourceLoader.Load<EntityScene>(ModelPath).Spawn(world);
        foreach (var entity in model.All)
        {
            if (!world.Has<Parent>(entity))
                world.Add(entity, new Parent(bed));
            if (world.Has<Animator>(entity))
                world.Get<Animator>(entity).Clip = IdleClip;
            if (!world.Has<MeshInstance>(entity))
                continue;
            ref var instance = ref world.Get<MeshInstance>(entity);
            instance.GIMode = GIMode.Disabled; // she moves: not part of the bake
            if (instance.Mesh.Value is { } mesh)
                for (var s = 0; s < mesh.SurfaceCount; s++)
                    if (mesh.GetSurface(s) is { Material: { } material } surface)
                        surface.Material = ToPbr(material);
        }

        return model;
    }

    private static bool ArtIsHere()
    {
        var path = ContentPaths.Resolve(BufferPath);
        if (!ContentFiles.Exists(path))
            return false;
        using var file = ContentFiles.OpenRead(path);
        Span<byte> head = stackalloc byte[7];
        return file.Read(head) < 7 || !head.SequenceEqual("version"u8);
    }

    private static Material ToPbr(Material source)
    {
        if (source is not StandardMaterial3D imported)
            return source;
        return new StandardMaterial3D
        {
            ResourceName = imported.ResourceName,
            ShadingMode = ShadingMode.Pbr,
            AlbedoColor = imported.AlbedoColor,
            AlbedoTexture = imported.AlbedoTexture,
            NormalTexture = imported.NormalTexture,
            Transparency = imported.Transparency,
            AlphaCutoff = imported.AlphaCutoff,
            DoubleSided = imported.DoubleSided,
            Metallic = 0f,
            Roughness = imported.ResourceName switch
            {
                "Skin" => 0.52f,
                "Lingerie" => 0.52f,
                "Stocking" => 0.6f,
                "Hair" => 0.62f,
                "Eye" => 0.1f,
                _ => 0.6f,
            },
            EmissionColor = imported.EmissionColor,
            EmissionEnergy = imported.EmissionEnergy,
        };
    }
}
