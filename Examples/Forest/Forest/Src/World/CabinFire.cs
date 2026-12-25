using System.Numerics;
using MainframeEngine;
using MainframeEngine.Ecs;
using DrawingColor = System.Drawing.Color;

namespace Forest;

/// <summary>
/// The flicker of a fire's light: layered value noise on its energy and a few centimetres of drift, so the room's shadows breathe. On an entity with an
/// <see cref="OmniLightSource"/> (<see cref="CabinFire"/>).
/// </summary>
[Component]
public struct FireFlicker()
{
    /// <summary>The light's mean energy.</summary>
    public float Energy = 1.2f;

    /// <summary>How deep the flicker dips below the mean (0: steady).</summary>
    public float Depth = 0.28f;

    /// <summary>Where the light is when it does not drift, in its parent's space.</summary>
    public Vector3 Rest = new(0f, 0.38f, 0.12f);

    /// <summary>How far it drifts, metres.</summary>
    public float Drift = 0.06f;

    /// <summary>The seconds it has burnt.</summary>
    public double Time;
}

/// <summary>
/// The fire in the cabin's hearth and the candle on its mantel: a warm light with cube shadows that flickers (<see cref="FireFlicker"/>), additive HDR flames and rising
/// embers (after the Demo's campfire, scaled to the firebox) and a glowing bed of embers under them.
/// </summary>
public static partial class CabinFire
{
    /// <summary>Spawns the hearth's fire: light, flames, embers and the ember bed. <paramref name="floor"/> stands on the firebox's floor.</summary>
    public static Entity Spawn(World world, Entity floor)
    {
        var flicker = new FireFlicker();
        var light = world.Spawn(new LocalTransform(flicker.Rest), default(GlobalTransform), new Parent(floor), flicker, new OmniLightSource
        {
            Color = new Vector3(1f, 0.52f, 0.22f),
            Energy = flicker.Energy,
            Range = 7f,
            Shadow = new LightShadow { Casts = true },
        });
        world.Spawn(new LocalTransform(new Vector3(0f, 0.02f, 0f), Quaternion.Identity, new Vector3(1f, 0.25f, 0.8f)), default(GlobalTransform), new Parent(floor), EmberBed());
        world.Spawn(new LocalTransform(new Vector3(0f, 0.06f, 0f)), default(GlobalTransform), new Parent(floor), new ParticleEmitter3D(ResourceHandle.Of(Flames(ForestParticles.SoftSprite()))));
        world.Spawn(new LocalTransform(new Vector3(0f, 0.1f, 0f)), default(GlobalTransform), new Parent(floor), new ParticleEmitter3D(ResourceHandle.Of(Embers())));
        return light;
    }

    /// <summary>Spawns a candle's flame at its <paramref name="wick"/>: a small warm light without shadows that trembles with the fire's noise, and one tiny additive flame.</summary>
    public static Entity SpawnCandle(World world, Entity wick)
    {
        var flicker = new FireFlicker { Energy = 0.35f, Depth = 0.12f, Rest = new Vector3(0f, 0.03f, 0f), Drift = 0.006f };
        world.Spawn(new LocalTransform(), default(GlobalTransform), new Parent(wick), new ParticleEmitter3D(ResourceHandle.Of(CandleFlame())));
        return world.Spawn(new LocalTransform(flicker.Rest), default(GlobalTransform), new Parent(wick), flicker,
            new OmniLightSource { Color = new Vector3(1f, 0.62f, 0.3f), Energy = flicker.Energy, Range = 3.2f });
    }

    [System]
    private static void Flicker(ref FireFlicker fire, ref OmniLightSource light, ref LocalTransform place, Res<ScheduleTime> time)
    {
        fire.Time += time.Value.Delta;
        var t = (float)(fire.Time % 10000.0);
        // Three octaves of value noise: a slow swell, the flames' flutter and quick crackle dips.
        var n = 0.5f * ValleyNoise.Value(t * 1.3f, 0.5f, 901) + 0.3f * ValleyNoise.Value(t * 5.1f, 3.5f, 902) + 0.2f * ValleyNoise.Value(t * 13.7f, 7.5f, 903);
        light.Energy = fire.Energy * (1f - fire.Depth + fire.Depth * 2f * n * n);
        place.Translation = fire.Rest + new Vector3(ValleyNoise.Value(t * 2.3f, 11.5f, 904) - 0.5f, ValleyNoise.Value(t * 3.1f, 13.5f, 905) - 0.5f, 0f) * fire.Drift;
    }

    /// <summary>A low, flattened dome of glowing coals (emissive, unshaded orange) on the firebox floor.</summary>
    private static MeshInstance EmberBed() => new(
        ResourceHandle.Of<Mesh>(new SphereMesh { Radius = 0.26f, Height = 0.52f, RadialSegments = 12, Rings = 6 }),
        ResourceHandle.Of<Material>(new StandardMaterial3D
        {
            ResourceName = "Embers",
            ShadingMode = ShadingMode.Pbr,
            AlbedoColor = DrawingColor.FromArgb(255, 30, 18, 12),
            Roughness = 0.9f,
            EmissionColor = DrawingColor.FromArgb(255, 255, 92, 24),
            EmissionEnergy = 2.5f,
        }))
    {
        CastsShadows = false,
    };

    private static ParticleEffect3D CandleFlame() => new()
    {
        Amount = 6,
        Lifetime = 0.35f,
        Preprocess = 1f,
        DrawPass1 = new QuadMesh { Size = new Vector2(0.03f, 0.06f) },
        MaterialOverride = ForestParticles.Additive(ForestParticles.SoftSprite()),
        ProcessMaterial = new ParticleProcessMaterial
        {
            Direction = Vector3.UnitY,
            Spread = 3f,
            InitialVelocityMin = 0.03f,
            InitialVelocityMax = 0.06f,
            ScaleCurve = new Curve { Offsets = [0f, 1f], Values = [1f, 0.4f] },
            Color = new Vector4(2.2f, 1.5f, 0.8f, 1f),
        },
    };

    private static ParticleEffect3D Flames(Texture2D sprite) => new()
    {
        Amount = 36,
        Lifetime = 0.75f,
        Preprocess = 2f,
        DrawPass1 = new QuadMesh { Size = new Vector2(0.55f, 0.75f) },
        MaterialOverride = ForestParticles.Additive(sprite),
        ProcessMaterial = new ParticleProcessMaterial
        {
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box,
            EmissionBoxExtents = new Vector3(0.2f, 0.03f, 0.1f),
            Direction = Vector3.UnitY,
            Spread = 10f,
            InitialVelocityMin = 0.35f,
            InitialVelocityMax = 0.65f,
            Gravity = new Vector3(0f, 0.8f, 0f), // hot air rises
            AngleMin = -25f,
            AngleMax = 25f,
            AngularVelocityMin = -50f,
            AngularVelocityMax = 50f,
            ScaleMin = 0.3f,
            ScaleMax = 0.45f,
            ScaleCurve = new Curve { Offsets = [0f, 0.25f, 1f], Values = [0.6f, 1f, 0.15f] },
            Color = new Vector4(1.6f, 1.3f, 1.1f, 1f), // above 1: HDR, for the glow
            ColorRamp = new Gradient
            {
                Offsets = [0f, 0.45f, 1f],
                Colors = [new Vector4(1f, 0.85f, 0.5f, 0.9f), new Vector4(1f, 0.45f, 0.1f, 0.7f), new Vector4(0.6f, 0.1f, 0.02f, 0f)],
            },
            HueVariationMin = -0.02f,
            HueVariationMax = 0.02f,
        },
    };

    private static ParticleEffect3D Embers() => new()
    {
        Amount = 14,
        Lifetime = 1.2f,
        Preprocess = 2f,
        DrawPass1 = new QuadMesh { Size = new Vector2(0.015f, 0.05f) },
        MaterialOverride = ForestParticles.Additive(null),
        ProcessMaterial = new ParticleProcessMaterial
        {
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Sphere,
            EmissionSphereRadius = 0.12f,
            Direction = Vector3.UnitY,
            Spread = 20f,
            InitialVelocityMin = 0.6f,
            InitialVelocityMax = 1.1f,
            Gravity = new Vector3(0f, 0.2f, 0f),
            DampingMin = 0.3f,
            DampingMax = 0.6f,
            TurbulenceEnabled = true,
            TurbulenceNoiseScale = 0.6f,
            TurbulenceInfluenceMin = 0.03f,
            TurbulenceInfluenceMax = 0.08f,
            Color = new Vector4(3f, 1.4f, 0.5f, 1f),
            ColorRamp = new Gradient
            {
                Offsets = [0f, 0.7f, 1f],
                Colors = [Vector4.One, new Vector4(1f, 0.6f, 0.4f, 1f), new Vector4(1f, 0.3f, 0.2f, 0f)],
            },
            ParticleFlagAlignY = true, // streaks along their velocity
        },
    };
}
