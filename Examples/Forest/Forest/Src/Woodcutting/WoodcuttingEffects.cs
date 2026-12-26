using System.Numerics;
using MainframeEngine;
using MainframeEngine.Ecs;

namespace Forest;

/// <summary>Splinters, dust, leaves and sounds of woodcutting: a few emitters of each that take turns, spawned once.</summary>
internal sealed class WoodcuttingEffects
{
    private readonly Entity[] _splinters = new Entity[3], _dust = new Entity[6], _leaves = new Entity[4], _sounds = new Entity[6];
    private readonly Entity[] _drops = new Entity[8], _mist = new Entity[8], _rings = new Entity[8];
    private int _nextDrops, _nextMist, _nextRings, _nextSplinter, _nextDust, _nextLeaves, _nextSound;
    private ForestRandom _random = new(0xA8E5UL);

    /// <summary>The sounds played so far.</summary>
    public int Played { get; private set; }

    public WoodSound LastSound { get; private set; }

    public void Spawn(World world)
    {
        ParticleEffect3D splinters = Splinters(), dust = Dust(), leaves = Leaves();
        Emitters(_splinters, splinters);
        Emitters(_dust, dust);
        Emitters(_leaves, leaves);
        Emitters(_drops, Drops());
        Emitters(_mist, Mist());
        Emitters(_rings, Rings());
        for (var i = 0; i < _sounds.Length; i++)
            _sounds[i] = world.Spawn(new LocalTransform(), default(GlobalTransform), new AudioEmitter3D { Bus = AudioBusName.Of(ForestAudio.FoleyBus), Playing = false, UnitSize = 5f, MaxDistance = 250f });

        void Emitters(Entity[] into, ParticleEffect3D effect)
        {
            for (var i = 0; i < into.Length; i++)
                into[i] = world.Spawn(new LocalTransform(), default(GlobalTransform), new ParticleEmitter3D(ResourceHandle.Of(effect)) { Emitting = false, Seed = (uint)(i + 1) });
        }
    }

    /// <summary>Splinters out of a cut.</summary>
    public void Splinter(World world, Vector3 at, Vector3 back) => Burst(world, _splinters, ref _nextSplinter, at, back);

    /// <summary>Dust and litter that a blow throws up from the ground.</summary>
    public void Puff(World world, Vector3 at) => Burst(world, _dust, ref _nextDust, at, Vector3.UnitY);

    /// <summary>Leaves that come off a crown.</summary>
    public void Shed(World world, Vector3 at) => Burst(world, _leaves, ref _nextLeaves, at, Vector3.UnitY);

    /// <summary>Water thrown up by a part of a trunk that falls in, and rings that run away from it.</summary>
    /// <param name="world">The world.</param>
    /// <param name="at">On the surface.</param>
    /// <param name="along">The trunk's way, level.</param>
    /// <param name="size">From 0 to 1.</param>
    public void Splash(World world, Vector3 at, Vector3 along, float size)
    {
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.Atan2(along.X, along.Z));
        Throw(_drops, ref _nextDrops, at, size);
        Throw(_mist, ref _nextMist, at, size);
        Throw(_rings, ref _nextRings, at + Vector3.UnitY * 0.03f, 1f);

        void Throw(Entity[] emitters, ref int next, Vector3 from, float ratio)
        {
            var emitter = emitters[next];
            next = (next + 1) % emitters.Length;
            ref var place = ref world.Get<LocalTransform>(emitter);
            (place.Translation, place.Rotation) = (from, turn);
            ref var burst = ref world.Get<ParticleEmitter3D>(emitter);
            burst.AmountRatio = ratio;
            burst.Restart();
        }
    }

    public void Play(World world, WoodSound sound, Vector3 at, float volumeDb = 0f)
    {
        var set = ForestSoundBank.Shared.Woodcutting(sound);
        ref var emitter = ref world.Get<AudioEmitter3D>(_sounds[_nextSound]);
        world.Get<LocalTransform>(_sounds[_nextSound]).Translation = at;
        _nextSound = (_nextSound + 1) % _sounds.Length;
        emitter.Stream = ResourceHandle.Of(set[_random.Range(0, set.Length)]);
        emitter.VolumeDb = volumeDb + _random.Range(-1f, 1f);
        emitter.UnitSize = sound is WoodSound.Crash or WoodSound.Break or WoodSound.Fall or WoodSound.Splash ? 14f : 4f;
        emitter.PitchScale = sound is WoodSound.Splash ? 0.62f : 1f; // recorded with something small
        emitter.Play();
        (LastSound, Played) = (sound, Played + 1);
    }

    private static void Burst(World world, Entity[] emitters, ref int next, Vector3 at, Vector3 up)
    {
        var emitter = emitters[next];
        next = (next + 1) % emitters.Length;
        ref var place = ref world.Get<LocalTransform>(emitter);
        (place.Translation, place.Rotation) = (at, TreeCutaway.Turn(Vector3.UnitY, up));
        world.Get<ParticleEmitter3D>(emitter).Restart();
    }

    private static ParticleEffect3D Splinters() => new()
    {
        Amount = 46,
        Lifetime = 1.1f,
        OneShot = true,
        Explosiveness = 0.97f,
        Randomness = 0.4f,
        FixedFps = 0,
        DrawPass1 = new BoxMesh { Size = new Vector3(0.0035f, 0.026f, 0.0022f) },
        MaterialOverride = new StandardMaterial3D { ResourceName = "Splinters", AlbedoColor = System.Drawing.Color.FromArgb(226, 196, 146), Roughness = 0.85f, VertexColorUseAsAlbedo = true },
        ProcessMaterial = new ParticleProcessMaterial
        {
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box,
            EmissionBoxExtents = new Vector3(0.07f, 0.01f, 0.03f),
            Direction = Vector3.UnitY,
            Spread = 42f,
            InitialVelocityMin = 1.2f,
            InitialVelocityMax = 5.2f,
            Gravity = new Vector3(0f, -9.81f, 0f),
            DampingMin = 0.6f,
            DampingMax = 1.8f,
            AngleMax = 360f,
            AngularVelocityMin = -700f,
            AngularVelocityMax = 700f,
            ScaleMin = 0.35f,
            ScaleMax = 1.5f,
            ColorInitialRamp = new Gradient { Offsets = [0f, 1f], Colors = [new Vector4(0.72f, 0.62f, 0.5f, 1f), new Vector4(1f, 1f, 1f, 1f)] },
        },
    };

    private static ParticleEffect3D Dust() => new()
    {
        Amount = 22,
        Lifetime = 3.2f,
        OneShot = true,
        Explosiveness = 0.92f,
        DrawOrder = ParticleDrawOrder.ViewDepth,
        VisibilityAabb = new Aabb(new Vector3(-6f), new Vector3(6f)),
        DrawPass1 = new QuadMesh { Size = new Vector2(1f, 1f) },
        MaterialOverride = new StandardMaterial3D
        {
            ResourceName = "Forest dust",
            ShadingMode = ShadingMode.BlinnPhong,
            Transparency = AlphaMode.Blend,
            VertexColorUseAsAlbedo = true,
            BillboardMode = BillboardMode.Particles,
            AlbedoTexture = ForestParticles.SoftSprite(),
        },
        ProcessMaterial = new ParticleProcessMaterial
        {
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box,
            EmissionBoxExtents = new Vector3(0.9f, 0.1f, 0.9f),
            Direction = Vector3.UnitY,
            Spread = 70f,
            InitialVelocityMin = 0.7f,
            InitialVelocityMax = 2.6f,
            Gravity = new Vector3(0f, -0.15f, 0f),
            DampingMin = 1.4f,
            DampingMax = 2.2f,
            AngleMax = 360f,
            AngularVelocityMin = -25f,
            AngularVelocityMax = 25f,
            ScaleMin = 0.7f,
            ScaleMax = 1.4f,
            ScaleCurve = new Curve { Offsets = [0f, 1f], Values = [0.5f, 2.2f] },
            Color = new Vector4(0.42f, 0.36f, 0.27f, 1f),
            ColorRamp = new Gradient
            {
                Offsets = [0f, 0.06f, 1f],
                Colors = [new Vector4(1f, 1f, 1f, 0f), new Vector4(1f, 1f, 1f, 0.3f), new Vector4(1f, 1f, 1f, 0f)],
            },
        },
    };

    private static ParticleEffect3D Drops() => new()
    {
        Amount = 700,
        Lifetime = 1.4f,
        OneShot = true,
        Explosiveness = 0.86f,
        FixedFps = 0,
        VisibilityAabb = new Aabb(new Vector3(-7f), new Vector3(7f)),
        DrawPass1 = new QuadMesh { Size = new Vector2(0.035f, 0.13f) },
        MaterialOverride = Water("Water drops", ShadingMode.Unshaded, 0.55f, 0.45f),
        ProcessMaterial = new ParticleProcessMaterial
        {
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box,
            EmissionBoxExtents = new Vector3(0.35f, 0.03f, 1.1f),
            Direction = Vector3.UnitY,
            Spread = 34f,
            InitialVelocityMin = 1.2f,
            InitialVelocityMax = 6.8f,
            Gravity = new Vector3(0f, -9.81f, 0f),
            DampingMin = 0.2f,
            DampingMax = 0.8f,
            ScaleMin = 0.3f,
            ScaleMax = 1f,
            LifetimeRandomness = 0.4f,
            ParticleFlagAlignY = true,
        },
    };

    private static ParticleEffect3D Mist() => new()
    {
        Amount = 70,
        Lifetime = 1f,
        OneShot = true,
        Explosiveness = 0.85f,
        FixedFps = 0,
        VisibilityAabb = new Aabb(new Vector3(-7f), new Vector3(7f)),
        DrawPass1 = new QuadMesh { Size = new Vector2(0.55f, 0.8f) },
        MaterialOverride = Water("Spray", ShadingMode.BlinnPhong, 0.17f, 0.1f),
        ProcessMaterial = new ParticleProcessMaterial
        {
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box,
            EmissionBoxExtents = new Vector3(0.4f, 0.08f, 1.1f),
            Direction = Vector3.UnitY,
            Spread = 30f,
            InitialVelocityMin = 0.8f,
            InitialVelocityMax = 5.6f,
            Gravity = new Vector3(0f, -6f, 0f),
            DampingMin = 0.5f,
            DampingMax = 1.5f,
            AngleMax = 360f,
            ScaleMin = 0.4f,
            ScaleMax = 1.3f,
            ScaleCurve = new Curve { Offsets = [0f, 1f], Values = [0.5f, 1.6f] },
            LifetimeRandomness = 0.4f,
            ColorRamp = new Gradient { Offsets = [0f, 0.1f, 1f], Colors = [new Vector4(1f, 1f, 1f, 0f), Vector4.One, new Vector4(1f, 1f, 1f, 0f)] },
        },
    };

    // Rings of foam that grow on the surface.
    private static ParticleEffect3D Rings() => new()
    {
        Amount = 4,
        Lifetime = 3.4f,
        OneShot = true,
        Explosiveness = 0.62f,
        FixedFps = 0,
        VisibilityAabb = new Aabb(new Vector3(-7f), new Vector3(7f)),
        DrawPass1 = new PlaneMesh { Size = new Vector2(1f, 1f) },
        MaterialOverride = new StandardMaterial3D
        {
            ResourceName = "Rings on water",
            ShadingMode = ShadingMode.BlinnPhong,
            AlbedoColor = System.Drawing.Color.FromArgb(90, 225, 235, 235),
            AlbedoTexture = Spot(0.78f, 0.9f),
            VertexColorUseAsAlbedo = true,
            Transparency = AlphaMode.Blend,
            CullMode = CullMode.Disabled,
        },
        ProcessMaterial = new ParticleProcessMaterial
        {
            Gravity = Vector3.Zero,
            InitialVelocityMin = 0f,
            InitialVelocityMax = 0f,
            ScaleMin = 7f,
            ScaleMax = 9f,
            ScaleCurve = new Curve { Offsets = [0f, 0.3f, 1f], Values = [0.08f, 0.5f, 1f] },
            ColorRamp = new Gradient { Offsets = [0f, 0.1f, 1f], Colors = [new Vector4(1f, 1f, 1f, 0f), Vector4.One, new Vector4(1f, 1f, 1f, 0f)] },
        },
    };

    private static StandardMaterial3D Water(string name, ShadingMode shading, float opacity, float solid) => new()
    {
        ResourceName = name,
        ShadingMode = shading, // the sun shines through drops: lit as a surface they are black against it
        AlbedoColor = System.Drawing.Color.FromArgb((int)(opacity * 255f), 150, 164, 168),
        AlbedoTexture = Spot(0f, solid),
        VertexColorUseAsAlbedo = true,
        Transparency = AlphaMode.Blend,
        BillboardMode = BillboardMode.Particles,
    };

    // A round spot with a soft edge, or a ring: clear up to `hole`, brightest at `full`.
    private static GradientTexture2D Spot(float hole, float full) => new()
    {
        Width = 128,
        Height = 128,
        Fill = GradientTexture2D.FillEnum.Radial,
        FillFrom = new Vector2(0.5f, 0.5f),
        FillTo = new Vector2(1f, 0.5f),
        Gradient = hole > 0f
            ? new Gradient { Offsets = [0f, hole, full, 1f], Colors = [new Vector4(1f, 1f, 1f, 0f), new Vector4(1f, 1f, 1f, 0f), Vector4.One, new Vector4(1f, 1f, 1f, 0f)] }
            : new Gradient { Offsets = [0f, full, 1f], Colors = [Vector4.One, new Vector4(1f, 1f, 1f, 0.6f), new Vector4(1f, 1f, 1f, 0f)] },
    };

    private static ParticleEffect3D Leaves() => new()
    {
        Amount = 170,
        Lifetime = 7f,
        OneShot = true,
        Explosiveness = 0.55f,
        Randomness = 0.6f,
        VisibilityAabb = new Aabb(new Vector3(-14f), new Vector3(14f)),
        DrawPass1 = new QuadMesh { Size = new Vector2(0.034f, 0.052f) },
        MaterialOverride = new StandardMaterial3D { ResourceName = "Falling leaves", Roughness = 0.7f, VertexColorUseAsAlbedo = true, CullMode = CullMode.Disabled },
        ProcessMaterial = new ParticleProcessMaterial
        {
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box,
            EmissionBoxExtents = new Vector3(3f, 1.6f, 3f),
            Direction = Vector3.UnitY,
            Spread = 85f,
            InitialVelocityMin = 0.4f,
            InitialVelocityMax = 2.4f,
            Gravity = new Vector3(-0.25f, -1.1f, 0.06f),
            DampingMin = 0.5f,
            DampingMax = 1f,
            AngleMax = 360f,
            AngularVelocityMin = -260f,
            AngularVelocityMax = 260f,
            ScaleMin = 0.6f,
            ScaleMax = 1.4f,
            TurbulenceEnabled = true,
            TurbulenceNoiseSpeed = new Vector3(0.4f, 0.1f, 0.3f),
            ColorInitialRamp = new Gradient { Offsets = [0f, 0.8f, 1f], Colors = [new Vector4(0.1f, 0.17f, 0.045f, 1f), new Vector4(0.24f, 0.32f, 0.09f, 1f), new Vector4(0.42f, 0.36f, 0.1f, 1f)] },
        },
    };
}
