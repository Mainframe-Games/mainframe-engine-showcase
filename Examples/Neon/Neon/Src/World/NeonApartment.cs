using System.Numerics;
using MainframeEngine;
using MainframeEngine.Ecs;
using DrawingColor = System.Drawing.Color;

namespace Neon;

/// <summary>The loft apartment: the scene file holds this, and <see cref="ApartmentSystems"/> builds the <see cref="Apartment"/> under it.</summary>
[Component]
public struct NeonApartment
{
    /// <summary>Whether the woman on the bed (<see cref="NeonResident"/>) is there. Off for now: her model and code are kept, and her test turns this on.</summary>
    public bool ShowResident;
}

/// <summary>
/// The loft apartment, modelled in Blender by a script (<c>Tools/apartment/build_apartment.py</c> → <see cref="ModelPath"/>): the model with its materials made PBR, its
/// collision, and what can be used in it:
/// <list type="bullet">
/// <item>the shell as triangles per footstep surface (metal for the railings, else concrete; the glass is solid), a box
/// per <c>Furn_*</c> mesh, a box per <c>Collider_*</c> empty: the walkable slabs (a capsule sliding over triangles
/// catches on their internal edges), the stairs' ramp and the balcony's invisible 3 m walls;</item>
/// <item><c>Door_*</c> meshes are <see cref="Door"/>s, the balcony's a sliding one, and the locked <see cref="FrontDoor"/>;</item>
/// <item><c>Light_&lt;Room&gt;_&lt;n&gt;</c> empties are lights (the empty's scale is the range) and <c>Switch_&lt;Room&gt;</c> empties <see cref="LightSwitch"/>es over those
/// lights and the <c>LED_&lt;Room&gt;</c> fixture material (this apartment's copy, as the switches change it);</item>
/// <item>the other empties (<c>Zone_*</c>, <c>Spawn</c>, <c>Seat</c>, <c>Shower</c>, <c>Tap_*</c>, <c>Tv</c>, <c>Monitor_*</c>, ...) are in <see cref="Sockets"/> by name.</item>
/// </list>
/// A world resource: what the game asks about the apartment. Null until it is built.
/// </summary>
public sealed class Apartment
{
    public const string ModelPath = "Assets/Art/Apartment/apartment.gltf";

    /// <summary>The model's binary buffer (LFS): tests that need the model skip when it is a pointer.</summary>
    public const string BufferPath = "Assets/Art/Apartment/apartment.bin";

    /// <summary>The server racks' lights: one mesh of small quads, each blinking by itself in <see cref="RackShader"/>.</summary>
    public const string RackLeds = "Decor_RackLeds";

    public const string RackShader = "Assets/Shaders/rack.slang";

    /// <summary>Seated on the balcony the view settles a little below level, on the streets.</summary>
    private const float BalconyLookPitch = -5f;

    private static readonly Dictionary<string, Vector3> LightColors = new(StringComparer.Ordinal)
    {
        ["Living"] = new(1f, 0.72f, 0.5f),
        ["Bath"] = new(0.85f, 0.92f, 1f),
        ["Computer"] = new(0.62f, 0.3f, 1f),
        ["Loft"] = new(1f, 0.4f, 0.7f),
        ["Bed2"] = new(0.35f, 0.85f, 1f),
        ["Balcony"] = new(1f, 0.55f, 0.25f),
    };

    // The four point lights with cube shadows (the engine's limit): one per main room.
    private static readonly HashSet<string> ShadowedLights =
        new(StringComparer.Ordinal) { "Light_Living_1", "Light_Computer_1", "Light_Bath_1", "Light_Loft_1" };

    // Small accent lights: their own colour (null = the room's) and energy.
    private static readonly Dictionary<string, (Vector3?, float)> AccentLights = new(StringComparer.Ordinal)
    {
        ["Light_Living_3"] = (null, 2.5f),
        ["Light_Living_5"] = (new Vector3(1f, 0.55f, 0.3f), 2f),
        ["Light_Bath_2"] = (null, 2f),
        ["Light_Computer_2"] = (new Vector3(0.2f, 1f, 0.6f), 1.8f),
        ["Light_Computer_3"] = (new Vector3(0.7f, 0.25f, 1f), 2.2f),
        ["Light_Loft_2"] = (new Vector3(1f, 0.45f, 0.6f), 2.2f),
        ["Light_Bed2_2"] = (new Vector3(1f, 0.15f, 0.6f), 3f),
    };

    private readonly World _world;

    /// <summary>Builds the apartment under <paramref name="root"/>.</summary>
    /// <param name="world">The world.</param>
    /// <param name="root">The entity its things are attached to.</param>
    /// <param name="showResident">See <see cref="NeonApartment.ShowResident"/>.</param>
    public Apartment(World world, Entity root, bool showResident = false)
    {
        _world = world;
        Root = root;
        var place = world.Get<LocalTransform>(root);
        Place = Transform3D.FromTrs(place.Translation, place.Rotation, place.Scale);
        Build(showResident);
    }

    /// <summary>The entity everything of it is attached to.</summary>
    public Entity Root { get; }

    /// <summary>Where it stands.</summary>
    public Transform3D Place { get; }

    /// <summary>The model's empties by name, in the apartment's space (places for interactables, zones, the spawn point).</summary>
    public Dictionary<string, Transform3D> Sockets { get; } = new(StringComparer.Ordinal);

    /// <summary>The meshes of the model by name.</summary>
    public Dictionary<string, Entity> Meshes { get; } = new(StringComparer.Ordinal);

    /// <summary>The bounds of the furniture by its mesh's name, in the apartment's space.</summary>
    public Dictionary<string, Aabb> Furniture { get; } = new(StringComparer.Ordinal);

    /// <summary>The doors by their model name (<c>Door_Bath</c>, <c>Door_Balcony</c>, ...), the <see cref="FrontDoor"/> too.</summary>
    public Dictionary<string, Entity> Doors { get; } = new(StringComparer.Ordinal);

    /// <summary>The light switches by room (<c>Living</c>, <c>Bath</c>, ...).</summary>
    public Dictionary<string, Entity> Switches { get; } = new(StringComparer.Ordinal);

    /// <summary>The lights by their socket's name.</summary>
    public Dictionary<string, Entity> Lights { get; } = new(StringComparer.Ordinal);

    public Entity Shower { get; private set; }

    /// <summary>The taps by room (<c>Kitchen</c>, <c>Bath</c>).</summary>
    public Dictionary<string, Entity> Taps { get; } = new(StringComparer.Ordinal);

    public Entity Tv { get; private set; }

    public Entity Stereo { get; private set; }

    /// <summary>The chair at the computer.</summary>
    public Entity Seat { get; private set; }

    /// <summary>Where the computer's keyboard is, in the world.</summary>
    public Vector3 Keyboard => Place.TransformPoint(At("Seat") + new Vector3(-0.95f, 0.78f, 0f));

    /// <summary>The balcony's chairs, facing the city.</summary>
    public List<Entity> BalconyChairs { get; } = [];

    /// <summary>The blinds by socket name (<c>Blinds_Living_1</c>, ...).</summary>
    public Dictionary<string, Entity> Blinds { get; } = new(StringComparer.Ordinal);

    /// <summary>The blinds' wall panels by room.</summary>
    public Dictionary<string, Entity> BlindsPanels { get; } = new(StringComparer.Ordinal);

    /// <summary>The monitors' screens (own materials: the computer's pictures go on them), in order.</summary>
    public List<StandardMaterial3D> MonitorScreens { get; } = [];

    /// <summary>The woman on the bed, or null.</summary>
    public SceneEntities? Resident { get; private set; }

    /// <summary>Where the player starts (feet) in the world, and the yaw in degrees.</summary>
    public (Vector3 Position, float YawDegrees) Spawn
    {
        get
        {
            var spawn = Place * Sockets.GetValueOrDefault("Spawn", Transform3D.Identity);
            var forward = Vector3.TransformNormal(-Vector3.UnitZ, spawn.ToMatrix4x4());
            return (spawn.Origin, float.RadiansToDegrees(MathF.Atan2(-forward.X, -forward.Z)));
        }
    }

    private void Build(bool showResident)
    {
        var model = ResourceLoader.Load<EntityScene>(ModelPath).Spawn(_world);
        var materials = new Dictionary<Material, Material>();
        var fixtures = new Dictionary<string, StandardMaterial3D>(StringComparer.Ordinal); // by name: one per room
        var shell = new List<(string Name, ArrayMesh Mesh, Transform3D Transform)>();
        var doors = new List<(string Name, Entity Entity)>();
        var parents = new HashSet<Entity>();
        foreach (var entity in model.All)
        {
            if (!_world.Has<GlobalTransform>(entity))
                _world.Add(entity, default(GlobalTransform));
            if (_world.TryGet<Parent>(entity, out var parent))
                parents.Add(parent.Value);
            if (NameOf(entity).StartsWith("Door_", StringComparison.Ordinal))
                doors.Add((NameOf(entity), entity));
        }

        foreach (var entity in model.All)
        {
            var name = NameOf(entity);
            var place = Places.Under(_world, entity, default);
            if (!_world.TryGet<MeshInstance>(entity, out var instance) || instance.Mesh.Value is not ArrayMesh mesh)
            {
                if (!parents.Contains(entity))
                    Sockets[name] = place;
                continue;
            }

            ConvertMaterials(mesh, materials);
            Meshes.TryAdd(name, entity);
            if (name == RackLeds)
                _world.Get<MeshInstance>(entity).Material = ResourceHandle.Of<Material>(new ShaderMaterial { ResourceName = "RackLeds", Shader = ResourceLoader.Load<Shader>(RackShader) });
            // The fixtures' glow is this apartment's own (the switches change it; the imported meshes are shared).
            if (name.StartsWith("LED_", StringComparison.Ordinal) && mesh.SurfaceCount > 0 && mesh.GetSurface(0).Material is StandardMaterial3D led)
            {
                if (!fixtures.TryGetValue(led.ResourceName ?? "", out var own))
                    fixtures[led.ResourceName ?? ""] = own = (StandardMaterial3D)led.Duplicate();
                _world.Get<MeshInstance>(entity).Material = ResourceHandle.Of<Material>(own);
            }

            if (name.StartsWith("Furn_", StringComparison.Ordinal))
                Furniture[name] = mesh.Bounds.Transform(place.ToMatrix4x4());
            else if (Collides(name) && !doors.Exists(d => Places.IsUnder(_world, entity, d.Entity)))
                shell.Add((name, mesh, place));
        }

        foreach (var entity in model.All) // the model's own roots stand in the apartment's space
            if (!_world.Has<Parent>(entity))
                _world.Add(entity, new Parent(Root));

        // The shell's triangles by footstep surface, but for the meshes whose collision is boxes (Collider_<mesh>_<n>).
        var boxed = new HashSet<string>(StringComparer.Ordinal);
        foreach (var name in Sockets.Keys)
            if (name.StartsWith("Collider_", StringComparison.Ordinal))
                boxed.Add(ColliderTarget(name));
        var faces = new Dictionary<string, List<Vector3>>(StringComparer.Ordinal);
        foreach (var (name, mesh, transform) in shell)
        {
            if (boxed.Contains(name))
                continue;
            var surface = SurfaceOf(name);
            if (!faces.TryGetValue(surface, out var list))
                faces[surface] = list = [];
            AddTriangles(mesh, transform, list);
        }

        foreach (var (surface, list) in faces)
            if (list.Count > 0)
                SpawnSolid(Root, new LocalTransform(), new ConcavePolygonShape3D { Faces = [.. list] }, surface);
        foreach (var bounds in Furniture.Values)
            SpawnSolid(Root, new LocalTransform(bounds.Center), Box(bounds.Size * 0.98f), "wood");
        foreach (var (name, socket) in Sockets)
            if (name.StartsWith("Collider_", StringComparison.Ordinal))
            {
                socket.Decompose(out var position, out var rotation, out var scale);
                SpawnSolid(Root, new LocalTransform(position, rotation), Box(Vector3.Abs(scale) * 2f), SurfaceOf(ColliderTarget(name)));
            }

        foreach (var (name, entity) in doors)
            HangDoor(name, entity, model);
        SpawnLights(fixtures);
        SpawnInteractables();
        if (showResident && Sockets.TryGetValue("Resident", out var bed))
            Resident = NeonResident.Spawn(_world, Root, Local(bed));

        string NameOf(Entity entity)
        {
            var path = model.NameOf(entity);
            return path[(path.LastIndexOf('/') + 1)..];
        }
    }

    // ── Collision ─────────────────────────────────────────────────────────────────────────────────

    /// <summary>Whether a mesh is part of the shell's triangle collision (furniture and decoration are not, nor are the doors).</summary>
    private static bool Collides(string name) =>
        !(name.StartsWith("Stairs", StringComparison.Ordinal) || name.StartsWith("Rug_", StringComparison.Ordinal) ||
          name.StartsWith("LED_", StringComparison.Ordinal) || name.StartsWith("Plate_", StringComparison.Ordinal) ||
          name.StartsWith("Screen_", StringComparison.Ordinal) || name.StartsWith("Decor_", StringComparison.Ordinal) ||
          name.StartsWith("Glow_", StringComparison.Ordinal));

    /// <summary>The footstep surface of a shell mesh (or a collider named after one).</summary>
    internal static string SurfaceOf(string name) =>
        name.StartsWith("Tile_", StringComparison.Ordinal) ? "tile"
        : name.StartsWith("Planks_", StringComparison.Ordinal) ? "wood"
        : name.StartsWith("Mezzanine", StringComparison.Ordinal) || name.StartsWith("Stairs", StringComparison.Ordinal) ||
          name.StartsWith("Railing_", StringComparison.Ordinal) ? "metal"
        : "concrete";

    /// <summary>What a <c>Collider_&lt;name&gt;[_&lt;n&gt;]</c> box is for: <c>&lt;name&gt;</c> (a mesh it replaces, or a name).</summary>
    internal static string ColliderTarget(string collider)
    {
        var name = collider["Collider_".Length..];
        var last = name.LastIndexOf('_');
        return last > 0 && last < name.Length - 1 && name[(last + 1)..].All(char.IsAsciiDigit) ? name[..last] : name;
    }

    private static void AddTriangles(ArrayMesh mesh, Transform3D transform, List<Vector3> faces)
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

    private static BoxShape3D Box(Vector3 size) => new() { Size = Vector3.Max(size, new Vector3(0.02f)) };

    private Entity SpawnSolid(Entity parent, in LocalTransform place, Shape3D shape, string surface, Vector3 offset = default, uint layers = NeonLayers.World)
    {
        var body = _world.Spawn(place, default(GlobalTransform), new Parent(parent), new Body3D(BodyMode.Static) { Layer = layers }, new Collider3D(shape, offset));
        _world.Add(body, new FootstepSurface(surface));
        return body;
    }

    /// <summary>Something to use: a box on the interact layer only, <paramref name="size"/> metres, centred at <paramref name="offset"/>.</summary>
    private Entity SpawnUsable(in LocalTransform place, StringName verb, Vector3 size, Vector3 offset = default)
    {
        var entity = _world.Spawn(place, default(GlobalTransform), new Parent(Root), new Body3D(BodyMode.Static) { Layer = NeonLayers.Interact, Mask = 0 }, new Collider3D(Box(size), offset));
        _world.Add(entity, new Interactable(verb));
        return entity;
    }

    // ── Doors, lights, switches ───────────────────────────────────────────────────────────────────

    /// <summary>The door mesh's origin is on the hinge: a <see cref="Door"/> on the model's entity, and a box the size of the door that moves with it. The front door only gets the box.</summary>
    private void HangDoor(string name, Entity door, SceneEntities model)
    {
        var bounds = Aabb.Empty;
        foreach (var entity in model.All)
            if (Places.IsUnder(_world, entity, door) && _world.TryGet<MeshInstance>(entity, out var instance) && instance.Mesh.Value is { } mesh)
                bounds = bounds.Merge(mesh.Bounds.Transform(Places.Under(_world, entity, door).ToMatrix4x4()));
        var slides = name == "Door_Balcony";
        SpawnSolid(door, new LocalTransform(), Box(Vector3.Max(bounds.Size, new Vector3(0.05f))), slides ? "metal" : "wood", bounds.Center, NeonLayers.World | NeonLayers.Interact);
        if (name == "Door_Front")
        {
            _world.Add(door, new Interactable(Verbs.Locked));
            _world.Add(door, default(FrontDoor));
        }
        else
        {
            _world.Add(door, new Interactable(Verbs.Open));
            var hinge = new Door(_world.Get<LocalTransform>(door));
            if (slides)
                (hinge.SlideDistance, hinge.Seconds) = (-1.4f, 0.9f);
            _world.Add(door, hinge);
        }

        Doors[name] = door;
    }

    private void SpawnLights(Dictionary<string, StandardMaterial3D> fixtures)
    {
        foreach (var (name, socket) in Sockets)
        {
            if (!name.StartsWith("Switch_", StringComparison.Ordinal))
                continue;
            var room = RoomOf(name);
            var lightSwitch = SpawnUsable(Local(socket), Verbs.TurnOff, new Vector3(0.16f, 0.2f, 0.16f));
            _world.Add(lightSwitch, new Appliance { IsOn = true });
            var strips = default(LightSwitch);
            if (fixtures.TryGetValue("LED_" + room, out var fixture))
                (strips.Strips, strips.StripEnergy) = (ResourceHandle.Of<Material>(fixture), fixture.EmissionEnergy);
            _world.Add(lightSwitch, strips);
            Switches[room] = lightSwitch;
        }

        foreach (var (name, socket) in Sockets)
        {
            if (!name.StartsWith("Light_", StringComparison.Ordinal))
                continue;
            socket.Decompose(out var position, out _, out var scale);
            var accent = AccentLights.TryGetValue(name, out var a) ? a : ((Vector3?)null, 0f);
            var energy = accent.Item2 > 0 ? accent.Item2 : 4f;
            Lights[name] = _world.Spawn(new LocalTransform(position), default(GlobalTransform), new Parent(Root), new OmniLightSource
            {
                Color = accent.Item1 ?? LightColors.GetValueOrDefault(RoomOf(name), Vector3.One),
                Energy = energy,
                Range = MathF.Abs(scale.X), // the empty's scale
                Shadow = new LightShadow { Casts = ShadowedLights.Contains(name) },
            }, new RoomLight(Switches.GetValueOrDefault(RoomOf(name)), energy));
        }
    }

    /// <summary>
    /// The shower (head and valve), the taps, the TV and stereo, the computer's seat and screens, and the blinds with
    /// their wall panels, at the model's sockets. Screens, the stereo's display and the shower's glass get their own
    /// materials (they change at run time).
    /// </summary>
    private void SpawnInteractables()
    {
        if (Sockets.ContainsKey("Shower"))
        {
            var head = At("Shower");
            var drop = head.Y - 0.01f; // down to the tray
            Shower = SpawnUsable(new LocalTransform(head), Verbs.TurnOn, new Vector3(0.22f, 0.3f, 0.2f), At("Valve_Shower") - head);
            _world.Add(Shower, new Appliance());
            _world.Add(Shower, new Shower(ResourceHandle.Of<Material>(Own("Glass_Shower") ?? new StandardMaterial3D())));
            SpawnParticles(Shower, NeonParticles.Water("Shower", drop, 0.12f, 900, 1.6f), default);
            SpawnParticles(Shower, NeonParticles.Steam(new Vector3(0.6f, 0.05f, 0.6f)), new Vector3(0f, -drop, 0f));
        }

        foreach (var (room, drop) in new[] { ("Kitchen", 0.27f), ("Bath", 0.2f) })
        {
            if (!Sockets.ContainsKey("Tap_" + room))
                continue;
            var tap = Taps[room] = SpawnUsable(new LocalTransform(At("Tap_" + room)), Verbs.TurnOn, new Vector3(0.3f, 0.32f, 0.36f), new Vector3(0f, 0.02f, -0.06f));
            _world.Add(tap, new Appliance());
            SpawnParticles(tap, NeonParticles.Water("Tap", drop, 0.008f, 220, 0.6f), default);
        }

        if (Sockets.TryGetValue("Tv", out var tvSocket))
        {
            Tv = SpawnUsable(Local(tvSocket), Verbs.TurnOn, new Vector3(2.4f, 1.3f, 0.12f));
            _world.Add(Tv, new Appliance());
            _world.Add(Tv, new Tv { Screen = OwnHandle("Screen_Tv") });
        }

        if (Sockets.ContainsKey("Stereo"))
        {
            Stereo = SpawnUsable(new LocalTransform(At("Stereo")), Verbs.PlayMusic, new Vector3(0.45f, 0.22f, 0.6f), new Vector3(-0.02f, 0f, -0.02f));
            _world.Add(Stereo, new Appliance());
            _world.Add(Stereo, new Stereo { Display = OwnHandle("Decor_StereoDisplay"), TrackCount = NeonMusic.Songs.Count });
        }

        for (var i = 1; Meshes.ContainsKey($"Screen_Monitor_{i}"); i++)
            if (Own($"Screen_Monitor_{i}") is { } screen)
                MonitorScreens.Add(screen);

        if (Sockets.TryGetValue("Seat", out var seat))
        {
            Seat = SpawnUsable(Local(seat), Verbs.Sit, new Vector3(0.8f, 1.3f, 0.8f), new Vector3(0f, 0.65f, 0f));
            _world.Add(Seat, new Chair { KeyboardCaptured = MonitorScreens.Count > 0 });
        }

        for (var i = 1; Sockets.TryGetValue($"Seat_Balcony_{i}", out var socket); i++)
        {
            var chair = SpawnUsable(Local(socket), Verbs.Sit, new Vector3(0.7f, 1f, 0.7f), new Vector3(0f, 0.5f, 0f));
            _world.Add(chair, new Chair { LookPitch = BalconyLookPitch });
            BalconyChairs.Add(chair);
        }

        foreach (var (name, socket) in Sockets)
        {
            if (!name.StartsWith("Panel_Blinds_", StringComparison.Ordinal))
                continue;
            var panel = SpawnUsable(Local(socket), Verbs.CloseBlinds, new Vector3(0.18f, 0.24f, 0.18f));
            _world.Add(panel, new Appliance { IsOn = true, WhenOn = Verbs.CloseBlinds, WhenOff = Verbs.OpenBlinds });
            BlindsPanels[name["Panel_Blinds_".Length..]] = panel;
        }

        var slats = new StandardMaterial3D
        {
            ResourceName = "Blind slats",
            ShadingMode = ShadingMode.Pbr,
            AlbedoColor = DrawingColor.FromArgb(255, 34, 34, 40),
            Metallic = 0.6f,
            Roughness = 0.45f,
            DoubleSided = true,
        };
        foreach (var (name, socket) in Sockets)
        {
            if (!name.StartsWith("Blinds_", StringComparison.Ordinal))
                continue;
            socket.Decompose(out var top, out _, out var scale);
            Blinds[name] = BlindsSystems.Spawn(_world, Root, top, MathF.Abs(scale.X) * 2f, MathF.Abs(scale.Y), BlindsPanels.GetValueOrDefault(RoomOf(name)), slats);
        }
    }

    private void SpawnParticles(Entity appliance, ParticleEffect3D effect, Vector3 place) =>
        _world.Spawn(new LocalTransform(place), default(GlobalTransform), new Parent(appliance), new ParticleEmitter3D(ResourceHandle.Of(effect)) { Emitting = false }, new RunsWith(appliance));

    /// <summary>A copy of a mesh's material that is this apartment's own, put on the mesh.</summary>
    private StandardMaterial3D? Own(string mesh)
    {
        if (!Meshes.TryGetValue(mesh, out var entity))
            return null;
        ref var instance = ref _world.Get<MeshInstance>(entity);
        if (instance.Mesh.Value is not ArrayMesh { SurfaceCount: > 0 } m || m.GetSurface(0).Material is not StandardMaterial3D shared)
            return null;
        var own = (StandardMaterial3D)shared.Duplicate();
        instance.Material = ResourceHandle.Of<Material>(own);
        return own;
    }

    private ResourceHandle<Material> OwnHandle(string mesh) => Own(mesh) is { } own ? ResourceHandle.Of<Material>(own) : default;

    private Vector3 At(string socket) => Sockets.TryGetValue(socket, out var place) ? place.Origin : Vector3.Zero;

    /// <summary>A socket's place without its scale, which says something else.</summary>
    private static LocalTransform Local(in Transform3D socket)
    {
        socket.Decompose(out var position, out var rotation, out _);
        return new LocalTransform(position, rotation);
    }

    /// <summary>The room in a <c>Prefix_Room[_n]</c> name.</summary>
    internal static string RoomOf(string name)
    {
        var start = name.IndexOf('_') + 1;
        var end = name.IndexOf('_', start);
        return end < 0 ? name[start..] : name[start..end];
    }

    // ── Materials ─────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// The importer reads colours, emission and alpha only: each surface's material becomes PBR, with a roughness by
    /// material name (the graybox's materials are flat colours) and the glass a clear, two-sided pane. Shared per
    /// source material.
    /// </summary>
    internal static void ConvertMaterials(ArrayMesh mesh, Dictionary<Material, Material> converted)
    {
        // The imported meshes are cached and shared by every apartment (tests build several at once): convert once.
        lock (ConversionLock)
            ConvertSurfaces(mesh, converted);
    }

    private static readonly Lock ConversionLock = new();

    private static void ConvertSurfaces(ArrayMesh mesh, Dictionary<Material, Material> converted)
    {
        for (var s = 0; s < mesh.SurfaceCount; s++)
        {
            var surface = mesh.GetSurface(s);
            if (surface.Material is not StandardMaterial3D source || source.ShadingMode == ShadingMode.Pbr)
                continue;
            if (!converted.TryGetValue(source, out var pbr))
                converted[source] = pbr = ToPbr(source);
            surface.Material = pbr;
        }
    }

    /// <summary>
    /// The importer reads colour, normal maps, emission and alpha: each surface's material becomes PBR. A textured set
    /// gets its packed ORM by name (<c>*_Color.jpg</c> → <c>*_ORM.png</c>: AO, roughness, metallic) and keeps its
    /// colour as a tint; flat materials get a roughness and metalness by name; the glass becomes a clear, two-sided pane.
    /// </summary>
    private static StandardMaterial3D ToPbr(StandardMaterial3D source)
    {
        var name = source.ResourceName ?? "";
        if (name.StartsWith("Glass", StringComparison.Ordinal))
            return new StandardMaterial3D
            {
                ResourceName = name,
                ShadingMode = ShadingMode.Pbr,
                AlbedoColor = DrawingColor.FromArgb(34, 170, 190, 205),
                Roughness = 0.04f,
                Metallic = 0f,
                Transparency = AlphaMode.Blend,
                DoubleSided = true,
            };

        Texture2D? orm = null;
        if (source.AlbedoTexture?.ResourcePath is { } albedo && albedo.Contains("_Color.", StringComparison.Ordinal))
        {
            var candidate = albedo[..albedo.LastIndexOf("_Color.", StringComparison.Ordinal)] + "_ORM.png";
            if (ResourceLoader.Exists(candidate))
                orm = ResourceLoader.Load<Texture2D>(candidate);
        }

        return new StandardMaterial3D
        {
            ResourceName = name,
            ShadingMode = ShadingMode.Pbr,
            AlbedoTexture = source.AlbedoTexture,
            AlbedoColor = source.AlbedoColor,
            NormalTexture = source.NormalTexture,
            OrmTexture = orm,
            AmbientOcclusion = 1f,
            Metallic = orm is not null ? 1f : name is "Chrome" or "Mirror" ? 1f : 0f,
            Roughness = orm is not null ? 1f : name switch
            {
                "Chrome" => 0.15f,
                "Mirror" => 0.04f,
                "Screen" => 0.12f,
                "Porcelain" => 0.2f,
                "Black" or "Door" => 0.45f,
                _ when name.StartsWith("Poster_", StringComparison.Ordinal) => 0.6f,
                _ when name.StartsWith("LED_", StringComparison.Ordinal) || name.StartsWith("Glow_", StringComparison.Ordinal) => 0.4f,
                _ => 0.8f,
            },
            EmissionColor = source.EmissionColor,
            EmissionEnergy = source.EmissionEnergy,
            EmissionTexture = source.EmissionTexture,
            // The shell's slabs and walls are seen from both sides; textured sets are lit from the front only.
            DoubleSided = source.AlbedoTexture is null,
        };
    }
}

/// <summary>The terminal's commands on an <see cref="Apartment"/>.</summary>
/// <param name="world">The world it is in.</param>
/// <param name="apartment">The apartment.</param>
internal sealed class ApartmentHost(World world, Apartment apartment) : ITerminalHost
{
    private readonly string[] _rooms = [.. apartment.Switches.Keys.Select(r => r.ToLowerInvariant()).Order()];

    public IReadOnlyList<string> Rooms => _rooms;

    public int TrafficCount => world.Resource<CityTraffic>()?.VehicleCount ?? 0;

    public bool SetLights(string room, bool on)
    {
        foreach (var (name, lightSwitch) in apartment.Switches)
            if (string.Equals(name, room, StringComparison.OrdinalIgnoreCase))
            {
                world.Get<Appliance>(lightSwitch).IsOn = on;
                return true;
            }

        return false;
    }

    public void SetBlinds(bool open)
    {
        foreach (var panel in apartment.BlindsPanels.Values)
            world.Get<Appliance>(panel).IsOn = open;
    }

    public int Music(int track)
    {
        if (apartment.Stereo.IsNull)
            return -1;
        ref var stereo = ref world.Get<Stereo>(apartment.Stereo);
        ref var power = ref world.Get<Appliance>(apartment.Stereo);
        if (track == -2)
            track = power.IsOn ? (stereo.Track + 1) % stereo.TrackCount : 0;
        stereo.Play(ref power, track);
        return power.IsOn ? stereo.Track : -1;
    }

    public void SetTv(bool on)
    {
        if (apartment.Tv.IsNull)
            return;
        ref var power = ref world.Get<Appliance>(apartment.Tv);
        if (on && !power.IsOn)
            world.Get<Tv>(apartment.Tv).Channel = 0;
        power.IsOn = on;
    }
}

/// <summary>Where the entities of a model are.</summary>
internal static class Places
{
    /// <summary>Where <paramref name="entity"/> is in the space of <paramref name="ancestor"/>, or in that of its topmost parent.</summary>
    public static Transform3D Under(World world, Entity entity, Entity ancestor)
    {
        var place = Transform3D.Identity;
        for (var e = entity; !e.IsNull && e != ancestor; e = ParentOf(world, e))
        {
            var local = world.Get<LocalTransform>(e);
            place = Transform3D.FromTrs(local.Translation, local.Rotation, local.Scale) * place;
        }

        return place;
    }

    /// <summary>The way it faces (its −Z), or zero for an entity whose place is not known yet.</summary>
    public static Vector3 Forward(in GlobalTransform place)
    {
        var z = new Vector3(place.Row0.Z, place.Row1.Z, place.Row2.Z);
        return z == Vector3.Zero ? z : -Vector3.Normalize(z);
    }

    /// <summary>Whether <paramref name="entity"/> is <paramref name="ancestor"/> or attached to it.</summary>
    public static bool IsUnder(World world, Entity entity, Entity ancestor)
    {
        for (var e = entity; !e.IsNull; e = ParentOf(world, e))
            if (e == ancestor)
                return true;
        return false;
    }

    private static Entity ParentOf(World world, Entity entity) => world.TryGet<Parent>(entity, out var parent) ? parent.Value : default;
}

/// <summary>Builds the <see cref="Apartment"/> when its <see cref="NeonApartment"/> is there.</summary>
public static partial class ApartmentSystems
{
    [System]
    [After(typeof(CitySystems), "Raise")]
    private static void Raise(World world)
    {
        if (world.Resource<Apartment>() is not null)
            return;
        Entity root = default;
        foreach (var chunk in world.Query<NeonApartment>())
            root = chunk.Entities[0];
        if (root.IsNull)
            return;
        var apartment = new Apartment(world, root, world.Read<NeonApartment>(root).ShowResident);
        world.SetResource(apartment);
        if (!apartment.Tv.IsNull)
            world.SetResource(TvFeed.Attach(world, apartment.Tv));
        if (apartment.MonitorScreens.Count == 0)
            return;
        var computer = new Computer(world, root, apartment.MonitorScreens, apartment.Seat, new ApartmentHost(world, apartment));
        if (world.Resource<CityTraffic>() is { } traffic)
            computer.Map.Positions = traffic.MapPositions;
        world.SetResource(computer);
    }
}
