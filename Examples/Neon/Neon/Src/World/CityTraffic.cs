using System.Numerics;
using MainframeEngine;
using MainframeEngine.Ecs;
using DrawingColor = System.Drawing.Color;

namespace Neon;

/// <summary>What a <see cref="Vehicle"/> is.</summary>
public enum VehicleKind : byte
{
    HoverCar,
    TrainCar,
    TrainHead,
    Airship,
}

/// <summary>A vehicle of the <see cref="CityTraffic"/> that is an entity of its own, on a <see cref="PathFollower3D"/>.</summary>
[Component]
public struct Vehicle
{
    /// <summary>What it is.</summary>
    public VehicleKind Kind;
}

/// <summary>
/// The traffic over <see cref="CityLayout"/>'s loops, in two kinds:
/// <list type="bullet">
/// <item>the crowd: cars both ways on every street loop and hover cars on the far sky lanes, one <see cref="MultiMesh"/>
/// instance per vehicle whose transform is sampled from its loop's baked <see cref="Curve3D"/> each frame (no entity per
/// vehicle; positions are a pure function of the time since the city was built);</item>
/// <item>the close ones, <see cref="Vehicle"/> entities on <see cref="PathFollower3D"/>s: the four-car train (oriented on the rail), the two airships and the hover
/// cars of the lane that passes the balcony, each carrying its sound (the train's rumble, the airships' drone, a
/// Doppler whoosh as a car passes the listener, <see cref="FlyBy"/>).</item>
/// </list>
/// A world resource, null without traffic. Nothing allocates per frame. <see cref="MapPositions"/> feeds the computer's traffic map.
/// </summary>
public sealed class CityTraffic
{
    public const string BeamShader = "Assets/Shaders/beam.slang";

    /// <summary>The loop whose hover cars are path followers (it passes the balcony).</summary>
    public const string BalconyLane = "Sky_Boulevard";

    private readonly World _world;
    private readonly Entity _root;
    private readonly List<Lane> _lanes = [];
    private readonly List<Fleet> _fleets = [];
    private readonly List<Entity> _followers = [];
    private readonly HashSet<ArrayMesh> _meshes = [];
    private readonly List<Entity> _crowds = [], _models = [];
    private double _time;

    /// <summary>Builds the fleets under <paramref name="root"/>.</summary>
    /// <param name="world">The world.</param>
    /// <param name="root">The entity they are attached to.</param>
    /// <param name="layout">The city whose loops they follow.</param>
    public CityTraffic(World world, Entity root, CityLayout layout)
    {
        (_world, _root) = (world, root);
        Build(layout);
    }

    /// <summary>How many vehicles move (all kinds).</summary>
    public int VehicleCount { get; private set; }

    /// <summary>The vehicles that are entities (train cars, airships, the balcony lane's hover cars).</summary>
    public IReadOnlyList<Entity> Followers => _followers;

    /// <summary>Whether the vehicles are drawn (the menu).</summary>
    public bool Visible
    {
        get;
        set
        {
            field = value;
            foreach (var crowd in _crowds)
                _world.Get<MultiMeshInstance>(crowd).Visible = value;
            foreach (var model in _models)
                _world.Get<MeshInstance>(model).Visible = value;
        }
    } = true;

    private void Build(CityLayout layout)
    {
        var vehicles = CityKit.Load(CityKit.VehiclesPath);
        var rail = CityKit.Load(CityKit.RailPath);
        var rng = new Random(layout.Seed + 7);

        // Ground cars: one lane each way per street loop, a car every 22–40 m.
        var cars = AddFleet("Cars", vehicles.GetValueOrDefault("Car_Ground"));
        foreach (var loop in layout.StreetLoops)
        {
            var curve = loop.CreateCurve();
            var length = curve.GetBakedLength();
            var lane = loop.Width * 0.25f;
            foreach (var direction in (ReadOnlySpan<float>)[1f, -1f])
                for (var at = Range(rng, 0f, 20f); at < length - 20f; at += Range(rng, 22f, 40f))
                    AddVehicle(cars, curve, at, direction * Range(rng, 0.85f, 1.15f) * loop.Speed, lane, 0f, 1f);
        }

        // Hover cars on the sky lanes, a few metres apart in height.
        var hover = AddFleet("HoverCars", vehicles.GetValueOrDefault("Car_Hover"));
        foreach (var loop in layout.SkyLanes)
        {
            if (loop.Name == BalconyLane)
            {
                AddBalconyLane(loop, vehicles.GetValueOrDefault("Car_Hover"), rng);
                continue;
            }

            var curve = loop.CreateCurve();
            var length = curve.GetBakedLength();
            foreach (var direction in (ReadOnlySpan<float>)[1f, -1f])
                for (var at = Range(rng, 0f, 60f); at < length - 60f; at += Range(rng, 70f, 140f))
                    AddVehicle(hover, curve, at, direction * Range(rng, 0.8f, 1.2f) * loop.Speed, 3.5f, Range(rng, -3f, 3f), 1f);
        }

        // The train: four cars nose to tail on the rail's path, the lead car first.
        if (layout.RailLoop.Points.Count > 2 && rail.GetValueOrDefault("Train_Car") is { } trainCar)
        {
            var curve = ResourceHandle.Of(layout.RailLoop.CreateCurve(upVectors: true));
            for (var car = 3; car >= 0; car--)
            {
                var follower = Spawn(curve, trainCar, 40f + car * 20.5f, layout.RailLoop.Speed, PathRotationMode.Oriented, new Vector2(0f, 0.2f));
                _world.Get<Vehicle>(follower).Kind = car == 3 ? VehicleKind.TrainHead : VehicleKind.TrainCar;
            }
        }

        // The airships, slow, their screens playing adverts.
        if (vehicles.GetValueOrDefault("Airship") is { } airship)
            for (var i = 0; i < layout.AirshipLoops.Count; i++)
            {
                var loop = layout.AirshipLoops[i];
                var curve = loop.CreateCurve();
                var follower = Spawn(ResourceHandle.Of(curve), airship, Range(rng, 0f, curve.GetBakedLength()), loop.Speed, PathRotationMode.Y);
                _world.Get<Vehicle>(follower).Kind = VehicleKind.Airship;
            }

        foreach (var fleet in _fleets)
        {
            if (fleet.Mesh is null || fleet.Lanes.Count == 0)
                continue;
            _meshes.Add(fleet.Mesh);
            fleet.MultiMesh = new MultiMesh { Mesh = fleet.Mesh, InstanceCount = fleet.Lanes.Count };
            // Moving: not part of the baked lighting (it would make every bake stale).
            _crowds.Add(_world.Spawn(new LocalTransform(), default(GlobalTransform), new Parent(_root), new MultiMeshInstance(ResourceHandle.Of(fleet.MultiMesh)) { CastsShadows = false, GIMode = GIMode.Disabled }));
            VehicleCount += fleet.Lanes.Count;
        }

        VehicleCount += _followers.Count;
        ConvertMaterials(_meshes);
        Place();
    }

    /// <summary>
    /// Writes up to <c>into.Length</c> vehicles' positions on the computer's map (0..1 across the city, x east, y south):
    /// the street cars first. Returns how many it wrote. Allocation-free.
    /// </summary>
    public int MapPositions(Span<Vector2> into)
    {
        var count = 0;
        foreach (var fleet in _fleets)
        {
            if (fleet.MultiMesh is not { } multimesh)
                continue;
            for (var i = 0; i < fleet.Lanes.Count && count < into.Length; i++)
                into[count++] = ToMap(multimesh.GetInstanceTransform(i).Origin);
        }

        foreach (var follower in _followers)
            if (count < into.Length)
                into[count++] = ToMap(_world.Read<GlobalTransform>(follower).Translation);
        return count;
    }

    private static Vector2 ToMap(Vector3 position) =>
        new((position.X + CityLayout.GridExtent) / (2f * CityLayout.GridExtent), (position.Z + CityLayout.GridExtent) / (2f * CityLayout.GridExtent));

    // The hover cars that pass the balcony: both ways, a few metres apart in height, each with a whoosh.
    private void AddBalconyLane(CityLoop loop, ArrayMesh? mesh, Random rng)
    {
        if (mesh is null)
            return;
        var curve = loop.CreateCurve();
        var length = curve.GetBakedLength();
        var path = ResourceHandle.Of(curve);
        foreach (var direction in (ReadOnlySpan<float>)[1f, -1f])
            for (var at = Range(rng, 0f, 60f); at < length - 60f; at += Range(rng, 80f, 150f))
                // Keep right of the direction of travel.
                Spawn(path, mesh, at, direction * Range(rng, 0.8f, 1.2f) * loop.Speed, PathRotationMode.Y, new Vector2(3.5f * direction, Range(rng, -3f, 3f)), turned: direction < 0f);
    }

    private Entity Spawn(ResourceHandle<Curve3D> curve, ArrayMesh mesh, float progress, float speed, PathRotationMode mode, Vector2 offset = default, bool turned = false)
    {
        _meshes.Add(mesh);
        var place = new LocalTransform();
        var follower = new PathFollower3D(curve, speed) { Progress = progress, Offset = offset, RotationMode = mode };
        PathFollowers.Advance(ref place, ref follower, 0f);
        var vehicle = _world.Spawn(place, default(GlobalTransform), new Parent(_root), follower, default(Vehicle));
        _models.Add(_world.Spawn(new LocalTransform(Vector3.Zero, Quaternion.CreateFromAxisAngle(Vector3.UnitY, turned ? MathF.PI : 0f)), default(GlobalTransform), new Parent(vehicle),
            new MeshInstance(ResourceHandle.Of<Mesh>(mesh)) { CastsShadows = false, GIMode = GIMode.Disabled }));
        _followers.Add(vehicle);
        return vehicle;
    }

    /// <summary>Moves the crowd on by <paramref name="seconds"/> (allocation-free).</summary>
    public void Advance(float seconds)
    {
        _time += seconds;
        Place();
    }

    private void Place()
    {
        foreach (var fleet in _fleets)
        {
            if (fleet.MultiMesh is not { } multimesh)
                continue;
            for (var i = 0; i < fleet.Lanes.Count; i++)
            {
                var lane = _lanes[fleet.Lanes[i]];
                var offset = lane.Curve.WrapOffset(lane.Start + (float)(_time * lane.Speed));
                var position = lane.Curve.SampleBaked(offset, cubic: true);
                var tangent = lane.Curve.SampleBakedTangent(offset);
                var forward = Vector3.Normalize(new Vector3(tangent.X, 0f, tangent.Z)) * MathF.Sign(lane.Speed);
                var right = Vector3.Cross(forward, Vector3.UnitY);
                // Right-hand traffic: keep right of the direction of travel.
                position += right * lane.Side + new Vector3(0f, lane.Height, 0f);
                var basis = new Basis(right * lane.Scale, Vector3.UnitY * lane.Scale, -forward * lane.Scale);
                multimesh.SetInstanceTransform(i, new Transform3D(basis, position));
            }
        }
    }

    private Fleet AddFleet(string name, ArrayMesh? mesh)
    {
        var fleet = new Fleet(name, mesh);
        _fleets.Add(fleet);
        return fleet;
    }

    private void AddVehicle(Fleet fleet, Curve3D curve, float start, float speed, float side, float height, float scale)
    {
        fleet.Lanes.Add(_lanes.Count);
        _lanes.Add(new Lane(curve, start, speed, side, height, scale));
    }

    /// <summary>The kit's lamps glow (the importer reads emission colours, not their strength); the screens play adverts.</summary>
    private static void ConvertMaterials(IEnumerable<ArrayMesh> meshes)
    {
        var converted = new Dictionary<string, Material>(StringComparer.Ordinal);
        foreach (var mesh in meshes)
            for (var s = 0; s < mesh.SurfaceCount; s++)
            {
                var surface = mesh.GetSurface(s);
                var name = surface.Material?.ResourceName ?? "";
                if (!converted.TryGetValue(name, out var material))
                    converted[name] = material = Convert(name, surface.Material);
                surface.Material = material;
            }

        static Material Convert(string name, Material? source)
        {
            if (name is "Beam_Head" or "Beam_Tail")
            {
                var beam = new ShaderMaterial { ResourceName = name, Shader = ResourceLoader.Load<Shader>(BeamShader) };
                beam.SetShaderParameter("color", name == "Beam_Head" ? new Vector4(1f, 0.88f, 0.7f, 1f) : new Vector4(1f, 0.06f, 0.04f, 1f));
                beam.SetShaderParameter("energy", name == "Beam_Head" ? 1.4f : 1.1f);
                return beam;
            }

            if (name == "Screen")
            {
                var screen = new ShaderMaterial { ResourceName = "AirshipScreen", Shader = ResourceLoader.Load<Shader>(City.ScreenShader) };
                screen.SetShaderParameter("words", ResourceLoader.Load<Texture2D>(CityKit.WordsPath));
                screen.SetShaderParameter("seed", 0.61f);
                screen.SetShaderParameter("aspect", 30f / 9f);
                screen.SetShaderParameter("energy", 3f);
                return screen;
            }

            (DrawingColor Colour, float Energy)? glow = name switch
            {
                "Lamp_Head" => (DrawingColor.FromArgb(255, 255, 245, 225), 14f),
                "Lamp_Tail" => (DrawingColor.FromArgb(255, 255, 20, 16), 10f),
                "Lamp" => (DrawingColor.FromArgb(255, 255, 240, 220), 10f),
                "Glow" => (DrawingColor.FromArgb(255, 40, 210, 255), 8f),
                "Windows" => (DrawingColor.FromArgb(255, 255, 196, 130), 3f),
                _ => null,
            };
            if (glow is { } g)
                return new StandardMaterial3D { ResourceName = name, ShadingMode = ShadingMode.Pbr, AlbedoColor = DrawingColor.FromArgb(255, 10, 10, 10), EmissionColor = g.Colour, EmissionEnergy = g.Energy, Roughness = 0.4f };
            return new StandardMaterial3D
            {
                ResourceName = name,
                ShadingMode = ShadingMode.Pbr,
                AlbedoColor = (source as StandardMaterial3D)?.AlbedoColor ?? DrawingColor.FromArgb(255, 30, 30, 34),
                Metallic = name is "Body" or "Steel" ? 0.7f : 0f,
                Roughness = name == "Glass" ? 0.05f : 0.3f,
            };
        }
    }

    private static float Range(Random rng, float min, float max) => min + (float)rng.NextDouble() * (max - min);

    private readonly record struct Lane(Curve3D Curve, float Start, float Speed, float Side, float Height, float Scale);

    private sealed class Fleet(string name, ArrayMesh? mesh)
    {
        public string Name { get; } = name;

        public ArrayMesh? Mesh { get; } = mesh;

        public List<int> Lanes { get; } = [];

        public MultiMesh? MultiMesh { get; set; }
    }
}

/// <summary>Moves the <see cref="CityTraffic"/>.</summary>
public static partial class CityTrafficSystems
{
    [System]
    [After(typeof(CitySystems), "Raise")]
    private static void Drive(ResMut<CityTraffic> traffic, Res<ScheduleTime> time) => traffic.Value?.Advance(time.Value.Delta);
}
