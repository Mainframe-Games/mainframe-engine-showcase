using System.Numerics;
using MainframeEngine;
using MainframeEngine.Ecs;
using DrawingColor = System.Drawing.Color;

namespace Forest;

/// <summary>
/// The log cabin at the glade's west edge (<see cref="ValleyLayout.CabinCentre"/>), standing on its levelled pad: the shell
/// modelled in Blender by a script (<c>Tools/cabin/build_cabin.py</c> → <see cref="ModelPath"/>) with its materials made
/// PBR, the Poly Haven furniture at the model's <c>Place_&lt;id&gt;</c> sockets, collision (the shell as triangles: wood
/// underfoot, the hearth and chimney rock; boxes round the larger furniture), the fire in the hearth
/// (<see cref="CabinFire"/>), smoke from the chimney, the hinged door (<see cref="CabinDoor"/>) and the
/// room's lighting zone (<see cref="CabinInterior"/>). The model's empties name the places: <c>Fire</c>, <c>ChimneyTop</c>,
/// <c>CandleFlame</c> (the mantel candle's wick), <c>Interior</c> (on the floor; its scale is the half width, the wall height
/// and the half depth), <c>R9</c> (the reference shot) and <c>Door</c> (the door's mesh, its origin on the hinge).
/// </summary>
public static class ForestCabin
{
    public const string ModelPath = ForestAssets.CabinModel;

    /// <summary>The names of the cabin's entities in the valley (<see cref="ValleyGround.Entities"/>).</summary>
    public const string Root = "Cabin", Door = "CabinDoor", Fire = "CabinFire", Interior = "CabinInterior";

    /// <summary>Furniture too small to stand in the way: no collision.</summary>
    private static readonly HashSet<string> Small = new(StringComparer.Ordinal)
    {
        "wooden_lantern_01", "wooden_candlestick", "wooden_bowl_01", "carved_wooden_plate", "pot_enamel_01", "wooden_axe",
        "book_encyclopedia_set_01", "throw_pillows_01", "wicker_basket_01", "wooden_bucket_01",
    };

    /// <summary>Spawns the cabin at its place in the valley: <paramref name="padLevel"/> is the pad's height (the model's y = 0).</summary>
    public static Entity Spawn(World world, Dictionary<string, Entity> names, float padLevel) =>
        Spawn(world, names, new Vector3(ValleyLayout.CabinCentre.X, padLevel, ValleyLayout.CabinCentre.Y), ValleyLayout.CabinYawDegrees);

    /// <summary>Spawns the cabin: <paramref name="at"/> is on its pad, under the middle of the room, and the door looks along +Z turned by <paramref name="yawDegrees"/>.</summary>
    public static Entity Spawn(World world, Dictionary<string, Entity> names, Vector3 at, float yawDegrees)
    {
        var yaw = Quaternion.CreateFromAxisAngle(Vector3.UnitY, float.DegreesToRadians(yawDegrees));
        var cabin = names[Root] = world.Spawn(new LocalTransform(at, yaw), default(GlobalTransform));
        var model = ResourceLoader.Load<EntityScene>(ModelPath).Spawn(world);
        var materials = new Dictionary<Material, Material>();
        var shell = new List<Vector3>();
        var stone = new List<Vector3>();
        var sockets = new List<(Entity Entity, string Name)>();
        Entity door = default, fire = default, chimney = default, interior = default, candle = default;
        foreach (var entity in model.All)
        {
            var path = model.NameOf(entity);
            var name = path[(path.LastIndexOf('/') + 1)..];
            if (!world.Has<GlobalTransform>(entity))
                world.Add(entity, default(GlobalTransform));
            if (name.StartsWith("Place_", StringComparison.Ordinal))
                sockets.Add((entity, name));
            else if (IsNamed(name, "Door"))
                door = entity;
            else if (IsNamed(name, "Fire"))
                fire = entity;
            else if (IsNamed(name, "ChimneyTop"))
                chimney = entity;
            else if (IsNamed(name, "Interior"))
                interior = entity;
            else if (IsNamed(name, "CandleFlame"))
                candle = entity;
        }

        foreach (var entity in model.All)
        {
            if (!world.TryGet<MeshInstance>(entity, out var instance) || instance.Mesh.Value is not ArrayMesh mesh)
                continue;
            var path = model.NameOf(entity);
            var name = path[(path.LastIndexOf('/') + 1)..];
            var glass = name.StartsWith("Glass", StringComparison.Ordinal);
            ConvertMaterials(mesh, materials, shell: true);
            if (glass)
                world.Get<MeshInstance>(entity).CastsShadows = false; // the sun comes in through the windows
            // Collision: everything solid but the door (it has its own box), the glass and the rugs.
            if (glass || IsUnder(world, entity, door) || name.StartsWith("Rug", StringComparison.Ordinal))
                continue;
            var rock = name.StartsWith("Fireplace", StringComparison.Ordinal) || name.StartsWith("Chimney", StringComparison.Ordinal) ||
                       name.StartsWith("Footing", StringComparison.Ordinal);
            AddTriangles(mesh, PlaceUnder(world, entity, default), rock ? stone : shell);
        }

        foreach (var entity in model.All) // the model's own root, or roots, stand in the cabin's space
            if (!world.Has<Parent>(entity))
                world.Add(entity, new Parent(cabin));

        SpawnBody(world, cabin, "wood", shell);
        SpawnBody(world, cabin, "rock", stone);
        foreach (var (socket, name) in sockets)
            PlaceFurniture(world, cabin, socket, name, materials);
        if (!fire.IsNull)
            names[Fire] = CabinFire.Spawn(world, fire);
        if (!candle.IsNull)
            CabinFire.SpawnCandle(world, candle);
        if (!chimney.IsNull)
        {
            // The breeze (the scene's wind, +X and a little +Z) in the cabin's space.
            var smoke = ForestParticles.ChimneySmoke(Vector3.Transform(new Vector3(1f, 0f, 0.3f), Quaternion.Conjugate(yaw)));
            world.Spawn(new LocalTransform(), default(GlobalTransform), new Parent(chimney), new ParticleEmitter3D(ResourceHandle.Of(smoke)));
        }

        if (!door.IsNull)
        {
            SpawnEntryRamp(world, cabin, PlaceUnder(world, door, cabin).Origin);
            HangDoor(world, door);
            names[Door] = door;
        }

        // The model's Interior empty stands on the floor; its scale is the half width, the wall height and the half depth.
        if (!interior.IsNull)
        {
            PlaceUnder(world, interior, cabin).Decompose(out var floor, out _, out var size);
            var extents = Vector3.Abs(size);
            names[Interior] = world.Spawn(new LocalTransform(floor + new Vector3(0f, extents.Y * 0.5f, 0f)), default(GlobalTransform), new Parent(cabin),
                new CabinInterior { HalfExtents = new Vector3(extents.X, extents.Y * 0.5f, extents.Z), Door = door });
        }

        return cabin;
    }

    /// <summary>A Blender name with or without its <c>.001</c>-style suffix.</summary>
    private static bool IsNamed(string name, string expected) =>
        name == expected || name.StartsWith(expected + ".", StringComparison.Ordinal) || name.StartsWith(expected + "_", StringComparison.Ordinal);

    private static bool IsUnder(World world, Entity entity, Entity ancestor)
    {
        if (ancestor.IsNull)
            return false;
        for (var e = entity; !e.IsNull; e = ParentOf(world, e))
            if (e == ancestor)
                return true;
        return false;
    }

    private static Entity ParentOf(World world, Entity entity) => world.TryGet<Parent>(entity, out var parent) ? parent.Value : default;

    /// <summary>Where <paramref name="entity"/> is in the space of <paramref name="ancestor"/>, or in that of its topmost parent.</summary>
    internal static Transform3D PlaceUnder(World world, Entity entity, Entity ancestor)
    {
        var place = Transform3D.Identity;
        for (var e = entity; !e.IsNull && e != ancestor; e = ParentOf(world, e))
        {
            var local = world.Get<LocalTransform>(e);
            place = Transform3D.FromTrs(local.Translation, local.Rotation, local.Scale) * place;
        }

        return place;
    }

    /// <summary>
    /// The importer reads only Blinn-Phong colour and normal maps: each surface's material becomes PBR with the texture
    /// set's packed ORM (the cabin's <c>*_Color.jpg</c> → <c>*_ORM.png</c>, Poly Haven's <c>*_diff_*</c> → <c>*_arm_*</c>);
    /// the glass becomes a clear, faintly green, two-sided pane. The cabin's own surfaces (<paramref name="shell"/>) are
    /// two-sided: its roof and floor are single sheets, and the shadow pass culls back faces, so a roof whose slopes both
    /// face away from the low sun would cast nothing into the room. Shared per source material.
    /// </summary>
    internal static void ConvertMaterials(ArrayMesh mesh, Dictionary<Material, Material> converted, bool shell = false)
    {
        for (var s = 0; s < mesh.SurfaceCount; s++)
        {
            var surface = mesh.GetSurface(s);
            if (surface.Material is not StandardMaterial3D source || source.ShadingMode == ShadingMode.Pbr)
                continue;
            if (!converted.TryGetValue(source, out var pbr))
            {
                converted[source] = pbr = ToPbr(source);
                if (shell && pbr is StandardMaterial3D standard)
                    standard.DoubleSided = true;
            }
            surface.Material = pbr;
        }
    }

    private static StandardMaterial3D ToPbr(StandardMaterial3D source)
    {
        if ((source.ResourceName ?? "").StartsWith("Glass", StringComparison.Ordinal))
            return new StandardMaterial3D
            {
                ResourceName = "Glass",
                ShadingMode = ShadingMode.Pbr,
                AlbedoColor = DrawingColor.FromArgb(46, 200, 214, 204),
                Roughness = 0.05f,
                Metallic = 0f,
                Transparency = AlphaMode.Blend,
                DoubleSided = true,
            };

        Texture2D? orm = null;
        if (source.AlbedoTexture?.ResourcePath is { } albedo)
        {
            var candidate = albedo.Contains("_Color.", StringComparison.Ordinal)
                ? albedo[..albedo.LastIndexOf("_Color.", StringComparison.Ordinal)] + "_ORM.png"
                : albedo.Replace("_diff_", "_arm_", StringComparison.Ordinal);
            candidate = Path.ChangeExtension(candidate, candidate.EndsWith("_ORM.png", StringComparison.Ordinal) ? ".png" : ".jpg");
            if (candidate != albedo && ResourceLoader.Exists(candidate))
                orm = ResourceLoader.Load<Texture2D>(candidate);
        }

        return new StandardMaterial3D
        {
            ResourceName = source.ResourceName ?? "",
            ShadingMode = ShadingMode.Pbr,
            AlbedoTexture = source.AlbedoTexture,
            AlbedoColor = source.AlbedoTexture is null ? source.AlbedoColor : DrawingColor.White,
            NormalTexture = source.NormalTexture,
            OrmTexture = orm,
            Metallic = 0f,
            Roughness = orm is null ? 0.8f : 1f,
            AmbientOcclusion = 1f,
            EmissionColor = source.EmissionColor,
            EmissionEnergy = source.EmissionEnergy,
            EmissionTexture = source.EmissionTexture,
            Transparency = source.Transparency,
            AlphaCutoff = source.AlphaCutoff,
            DoubleSided = source.Transparency == AlphaMode.Cutout,
        };
    }

    internal static void AddTriangles(ArrayMesh mesh, Transform3D transform, List<Vector3> faces)
    {
        var matrix = transform.ToMatrix4x4();
        for (var s = 0; s < mesh.SurfaceCount; s++)
        {
            var surface = mesh.GetSurface(s);
            var positions = surface.Positions;
            foreach (var index in surface.Indices)
                faces.Add(Vector3.Transform(positions[index], matrix));
        }
    }

    private static void SpawnBody(World world, Entity cabin, string surface, List<Vector3> faces)
    {
        if (faces.Count > 0)
            SpawnSolid(world, cabin, new LocalTransform(), new ConcavePolygonShape3D { Faces = [.. faces] }, surface);
    }

    internal static Entity SpawnSolid(World world, Entity parent, in LocalTransform place, Shape3D shape, string surface, Vector3 offset = default)
    {
        var body = world.Spawn(place, default(GlobalTransform), new Parent(parent), new Body3D(BodyMode.Static), new Collider3D(shape, offset));
        world.Add(body, new FootstepSurface(surface));
        return body;
    }

    /// <summary>
    /// A ramp over the stone steps up to the door (the model's steps: 0.15 m to z 3.59, 0.30 m to z 3.21, the 0.462 m
    /// threshold at z 2.86; the ramp clears each nosing, ≈ 23°, from the ground 1.13 m out): the player's capsule does not
    /// climb the steps' 15 cm risers. <paramref name="hinge"/> is the door's hinge (its width runs −x).
    /// </summary>
    private static void SpawnEntryRamp(World world, Entity cabin, Vector3 hinge)
    {
        const float wall = 2.86f, run = 1.13f, rise = 0.475f, thickness = 0.1f, width = 1.5f;
        var angle = MathF.Atan2(rise, run);
        var length = MathF.Sqrt(run * run + rise * rise);
        var normal = new Vector3(0f, MathF.Cos(angle), MathF.Sin(angle));
        var middle = new Vector3(hinge.X - 0.44f, rise * 0.5f, wall + run * 0.5f) - normal * (thickness * 0.5f);
        SpawnSolid(world, cabin, new LocalTransform(middle, Quaternion.CreateFromAxisAngle(Vector3.UnitX, angle)),
            new BoxShape3D { Size = new Vector3(width, thickness, length) }, "rock");
    }

    /// <summary>The Poly Haven model named by the socket (<c>Place_&lt;id&gt;[.001]</c>) at the socket, with collision boxes for the larger pieces.</summary>
    private static void PlaceFurniture(World world, Entity cabin, Entity socket, string name, Dictionary<Material, Material> materials)
    {
        var id = name["Place_".Length..];
        var dot = id.IndexOf('.');
        if (dot >= 0)
            id = id[..dot];
        if (ForestAssets.FindProp(id) is not { } prop)
        {
            Log.Warning($"[Forest] Cabin: no prop '{id}' for socket '{name}'.");
            return;
        }

        var meshes = ForestAssets.LoadPropMeshes(prop);
        foreach (var (mesh, _) in meshes)
            ConvertMaterials(mesh, materials);
        world.Add(ForestAssets.SpawnProp(world, meshes, new LocalTransform(), null), new Parent(socket));
        if (Small.Contains(id))
            return;

        // Boxes in the socket's space; the body in the cabin's space, never scaled (the scale goes into the boxes).
        PlaceUnder(world, socket, cabin).Decompose(out var translation, out var rotation, out var scale);
        var parts = meshes.Select(static part => part.Mesh.Bounds.Transform(part.Transform.ToMatrix4x4())).ToArray();
        SpawnSolid(world, cabin, new LocalTransform(translation, rotation), FootstepSurface.Boxes(parts, scale, 0.08f), "wood");
    }

    /// <summary>
    /// The door turns about its own origin, the hinge: a <see cref="CabinDoor"/> on the model's entity, and a box the size of the door that swings with it.
    /// </summary>
    private static void HangDoor(World world, Entity door)
    {
        var bounds = Aabb.Empty;
        var instances = new List<Entity>();
        foreach (var chunk in world.Query<MeshInstance>())
            instances.AddRange(chunk.Entities);
        foreach (var entity in instances)
            if (IsUnder(world, entity, door) && world.Get<MeshInstance>(entity).Mesh.Value is { } mesh)
                bounds = bounds.Merge(mesh.Bounds.Transform(PlaceUnder(world, entity, door).ToMatrix4x4()));
        // The model's door opens inwards with a negative turn about its hinge.
        var hinge = new CabinDoor { OpenDegrees = -100f, Shut = world.Get<LocalTransform>(door).Rotation };
        if (bounds.Size.LengthSquared() > 0f)
        {
            hinge.Middle = bounds.Center;
            SpawnSolid(world, door, new LocalTransform(), new BoxShape3D { Size = Vector3.Max(bounds.Size, new Vector3(0.06f)) }, "wood", bounds.Center);
        }

        world.Add(door, hinge);
    }
}
