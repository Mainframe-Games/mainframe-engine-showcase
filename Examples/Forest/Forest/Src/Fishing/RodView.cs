using System.Numerics;
using MainframeEngine;
using MainframeEngine.Ecs;
using DrawingColor = System.Drawing.Color;

namespace Forest;

/// <summary>What is seen and heard of <see cref="Fishing"/>: the rod that bends, the line, the float, the fish in the hand, splashes. Everything is spawned once and moved.</summary>
internal sealed class RodView
{
    private const int RodParts = 14, LineParts = 18;
    private const float Foot = -0.42f, Length = 2.4f, Grip = 0.34f; // along the haft: where the rod ends and how long it and its cork are

    private readonly Entity[] _rod = new Entity[RodParts], _line = new Entity[LineParts];
    private readonly Entity[] _drops = new Entity[3], _sounds = new Entity[4], _fish = new Entity[FishKind.All.Length];
    private readonly Vector3[] _bent = new Vector3[RodParts + 1];
    private Entity _head, _reel, _handle, _float, _reelSound;
    private int _nextDrops, _nextSound;
    private float _turn, _clock;

    /// <summary>The rod carried before the body, its tip up ahead.</summary>
    public static readonly Grasp Rest = Of(new Vector3(0.14f, -0.40f, -0.44f), new Vector3(-0.10f, 0.52f, -0.85f));

    private static readonly Grasp s_drawn = Of(new Vector3(0.24f, -0.30f, -0.34f), new Vector3(0.22f, 0.93f, 0.30f));
    private static readonly Grasp s_cast = Of(new Vector3(0.08f, -0.36f, -0.60f), new Vector3(-0.04f, 0.16f, -0.98f));
    private static readonly Grasp s_waiting = Of(new Vector3(0.14f, -0.42f, -0.46f), new Vector3(-0.08f, 0.34f, -0.94f));
    private static readonly Grasp s_fighting = Of(new Vector3(0.10f, -0.38f, -0.42f), new Vector3(-0.05f, 0.70f, -0.71f));
    private static readonly Grasp s_giving = Of(new Vector3(0.10f, -0.40f, -0.52f), new Vector3(-0.05f, 0.42f, -0.90f));
    private static readonly Grasp s_caught = Of(new Vector3(0.26f, -0.42f, -0.40f), new Vector3(0.30f, 0.85f, -0.42f));

    public bool IsThere { get; private set; }

    /// <summary>The end of the rod in the world, as it was last shown.</summary>
    public Vector3 Tip { get; private set; }

    /// <summary>How the rod is held for what the angler does.</summary>
    public static Grasp Pose(FishingState state, float drawn, float time, in FishFight fight, bool holds) => state switch
    {
        FishingState.Drawn => Grasp.Lerp(Rest, s_drawn, 0.35f + 0.65f * drawn),
        FishingState.Flying => time < 0.7f ? s_cast : s_waiting,
        FishingState.Waiting or FishingState.Bite => s_waiting,
        FishingState.Fighting => holds && !fight.IsRunning ? s_fighting : s_giving,
        FishingState.Caught => s_caught,
        _ => Rest,
    };

    private static Grasp Of(Vector3 hand, Vector3 haft) => Grasp.Of(hand, haft, new Vector3(0f, -haft.Z, haft.Y) * -1f, 0.06f, 0f);

    public void Spawn(World world, Entity head)
    {
        if (IsThere && world.IsAlive(_float) && _head == head)
            return;
        (IsThere, _head) = (true, head);
        var cork = Plain("Cork", 176, 134, 88, 0.85f);
        var blank = Plain("Rod", 34, 40, 36, 0.35f);
        var metal = Plain("Reel", 150, 152, 156, 0.3f, metallic: 0.9f);
        for (var i = 0; i < RodParts; i++)
        {
            var at = i * Length / RodParts;
            var (from, to) = (Thickness(at), Thickness(at + Length / RodParts));
            _rod[i] = Held(new CylinderMesh { BottomRadius = from, TopRadius = to, Height = 1f, RadialSegments = 12, Rings = 1, Material = at < Grip * 1.5f ? cork : blank });
        }

        _reel = Held(new CylinderMesh { BottomRadius = 0.034f, TopRadius = 0.034f, Height = 0.052f, RadialSegments = 24, Rings = 1, Material = metal });
        _handle = Held(new BoxMesh { Size = new Vector3(0.075f, 0.010f, 0.012f), Material = metal });
        var line = Plain("Line", 206, 212, 206, 0.4f);
        var thread = new CylinderMesh { BottomRadius = 0.5f, TopRadius = 0.5f, Height = 1f, RadialSegments = 5, Rings = 1, CapTop = false, CapBottom = false, Material = line };
        for (var i = 0; i < LineParts; i++)
            _line[i] = Held(thread);
        _float = Loose(FloatMesh());
        for (var i = 0; i < _fish.Length; i++)
            _fish[i] = Held(FishMesh(FishKind.All[i]));
        var drops = Drops();
        for (var i = 0; i < _drops.Length; i++)
            _drops[i] = world.Spawn(new LocalTransform(), default(GlobalTransform), new ParticleEmitter3D(ResourceHandle.Of(drops)) { Emitting = false, Seed = (uint)(i + 90) }, default(WithScene));
        for (var i = 0; i < _sounds.Length; i++)
            _sounds[i] = world.Spawn(new LocalTransform(), default(GlobalTransform), new AudioEmitter3D { Bus = AudioBusName.Of(ForestAudio.FoleyBus), Playing = false, UnitSize = 5f, MaxDistance = 90f }, default(WithScene));
        _reelSound = world.Spawn(new LocalTransform(new Vector3(0f, -0.4f, -0.4f)), default(GlobalTransform), new Parent(head),
            new AudioEmitter3D(ResourceHandle.Of(ForestSoundBank.Shared.Reel)) { Bus = AudioBusName.Of(ForestAudio.FoleyBus), Loop = true, Playing = false, UnitSize = 1.5f, MaxDistance = 12f });

        Entity Held(Mesh mesh) => world.Spawn(new LocalTransform(), default(GlobalTransform), new Parent(head), new MeshInstance(ResourceHandle.Of(mesh)) { CastsShadows = false, GIMode = GIMode.Dynamic, Visible = false });
        Entity Loose(Mesh mesh) => world.Spawn(new LocalTransform(), default(GlobalTransform), new MeshInstance(ResourceHandle.Of(mesh)) { GIMode = GIMode.Dynamic, Visible = false }, default(WithScene));
    }

    // From the cork, through the blank, to the tip.
    private static float Thickness(float at) => at < Grip * 1.5f ? 0.0125f : float.Lerp(0.0058f, 0.0012f, Math.Clamp((at - Grip * 1.5f) / (Length - Grip * 1.5f), 0f, 1f));

    /// <summary>Puts everything where it is in this frame. The rod and the line are in the head's space, so that they stay in the hands however fast the view turns.</summary>
    public void Show(World world, Fishing fishing, in Grasp held, in Walker walker, in Transform3D head, float bend, bool shown, float delta)
    {
        var upright = Quaternion.CreateFromAxisAngle(Vector3.UnitY, walker.Yaw); // the body
        var toHead = Quaternion.Conjugate(Quaternion.CreateFromAxisAngle(Vector3.UnitX, walker.Pitch)); // from the body
        var toBody = Quaternion.Conjugate(upright);
        var eye = head.Origin;

        // The rod gives way to the pull of the line, the thin end first.
        var haft = Vector3.Transform(Vector3.UnitY, held.Turn);
        var foot = held.At(Foot);
        var end = Vector3.Transform(fishing.Float - eye, toBody);
        var pull = Vector3.Normalize(end - (foot + haft * Length));
        pull -= haft * Vector3.Dot(pull, haft);
        for (var i = 0; i <= RodParts; i++)
        {
            var t = i / (float)RodParts;
            _bent[i] = foot + haft * (Length * t * (1f - 0.16f * bend * t * t)) + pull * (Length * 0.62f * bend * t * t * t);
        }

        for (var i = 0; i < RodParts; i++)
            Between(world, _rod[i], _bent[i], _bent[i + 1], 1f, toHead, shown);
        var tip = _bent[RodParts];
        Tip = eye + Vector3.Transform(tip, upright);

        var under = Vector3.Normalize(Vector3.Transform(Vector3.UnitZ, held.Turn));
        var across = Vector3.Normalize(Vector3.Cross(haft, under));
        var reel = held.At(-0.02f) + under * 0.075f;
        Put(world, _reel, new LocalTransform(reel, TreeCutaway.Turn(Vector3.UnitY, across)), toHead, shown);
        var crank = Quaternion.CreateFromAxisAngle(Vector3.UnitY, _turn);
        Put(world, _handle, new LocalTransform(reel + across * 0.034f, TreeCutaway.Turn(Vector3.UnitY, across) * crank), toHead, shown);

        // The line hangs through where nothing pulls it, and goes to the float, or to the mouth of the fish in the hand.
        var caught = fishing.State == FishingState.Caught;
        var length = caught ? fishing.Catch.Length : 0f;
        var mouth = new Vector3(0.02f, -0.02f, -0.62f - 0.35f * length);
        if (caught)
            end = mouth;
        var sag = fishing.State is FishingState.Waiting or FishingState.Bite or FishingState.Flying ? 0.10f * Vector3.Distance(tip, end) : 0f;
        var last = tip;
        for (var i = 0; i < LineParts; i++)
        {
            var t = (i + 1f) / LineParts;
            var next = Vector3.Lerp(tip, end, t) - Vector3.UnitY * (sag * 4f * t * (1f - t));
            if (fishing.State is FishingState.Waiting or FishingState.Bite)
                next.Y = MathF.Max(next.Y, end.Y); // it lies on the water
            var thick = MathF.Max(0.0007f, (next.Length() + last.Length()) * 0.5f * 0.00075f); // about a pixel
            Between(world, _line[i], last, next, thick, toHead, shown);
            last = next;
        }

        for (var i = 0; i < _fish.Length; i++)
        {
            var mine = caught && FishKind.All[i] == fishing.Catch.Kind;
            // It hangs a little from the line and flaps: side on, so that the player sees it.
            var flap = MathF.Sin(_turn * 3f);
            var place = new LocalTransform(mouth + new Vector3(-0.45f, -0.16f, 0f) * length, Quaternion.CreateFromYawPitchRoll(-MathF.PI * 0.5f + 0.18f * flap, 0.35f, 0f), new Vector3(length));
            Put(world, _fish[i], place, toHead, shown && mine);
        }

        _clock += delta;
        _turn += delta * (caught ? 4f : 0f);
        ref var body = ref world.Get<LocalTransform>(_float);
        var hangs = fishing.State is FishingState.Ready or FishingState.Drawn or FishingState.Flying or FishingState.Reeling;
        var bob = hangs ? 0f : 0.012f * MathF.Sin(_clock * 2.3f);
        body.Translation = fishing.Float - Vector3.UnitY * (fishing.Dip - bob);
        SetVisible(world, _float, shown && !caught);
    }

    /// <summary>Turns the reel and lets it click, <paramref name="speed"/> times as fast as it is wound; 0: it stands still.</summary>
    public void Reel(World world, float speed)
    {
        _turn += speed * world.Resource<ScheduleTime>().Delta * 11f;
        ref var sound = ref world.Get<AudioEmitter3D>(_reelSound);
        if (speed > 0f)
        {
            sound.PitchScale = speed;
            if (!sound.Playing)
                sound.Play();
        }
        else if (sound.Playing)
        {
            sound.Playing = false;
        }
    }

    public void Play(World world, FishingSound sound, Vector3 at, float unitSize, ref ForestRandom random, float volumeDb = 0f)
    {
        var set = ForestSoundBank.Shared.Fishing(sound);
        var entity = _sounds[_nextSound];
        _nextSound = (_nextSound + 1) % _sounds.Length;
        world.Get<LocalTransform>(entity).Translation = at;
        ref var emitter = ref world.Get<AudioEmitter3D>(entity);
        emitter.Stream = ResourceHandle.Of(set[random.Range(0, set.Length)]);
        emitter.VolumeDb = volumeDb + random.Range(-1f, 1f);
        emitter.UnitSize = unitSize;
        emitter.Play();
    }

    /// <summary>Drops that fly up from the water.</summary>
    public void Splash(World world, Vector3 at, bool small)
    {
        var emitter = _drops[_nextDrops];
        _nextDrops = (_nextDrops + 1) % _drops.Length;
        ref var place = ref world.Get<LocalTransform>(emitter);
        (place.Translation, place.Scale) = (at, new Vector3(small ? 0.45f : 1f));
        world.Get<ParticleEmitter3D>(emitter).Restart();
    }

    // A part that is a metre long along its Y, between two points of the body's space.
    private static void Between(World world, Entity part, Vector3 from, Vector3 to, float thick, Quaternion toHead, bool shown)
    {
        var way = to - from;
        var length = MathF.Max(way.Length(), 1e-4f);
        Put(world, part, new LocalTransform((from + to) * 0.5f, TreeCutaway.Turn(Vector3.UnitY, way / length), new Vector3(thick, length, thick)), toHead, shown);
    }

    private static void Put(World world, Entity part, in LocalTransform place, Quaternion toHead, bool shown)
    {
        SetVisible(world, part, shown);
        ref var transform = ref world.Get<LocalTransform>(part);
        (transform.Translation, transform.Rotation, transform.Scale) = (Vector3.Transform(place.Translation, toHead), toHead * place.Rotation, place.Scale);
    }

    private static void SetVisible(World world, Entity part, bool shown)
    {
        ref var look = ref world.Get<MeshInstance>(part);
        if (look.Visible != shown)
            look.Visible = shown;
    }

    private static StandardMaterial3D Plain(string name, int r, int g, int b, float roughness, float metallic = 0f) => new()
    {
        ResourceName = name,
        ShadingMode = ShadingMode.Pbr,
        AlbedoColor = DrawingColor.FromArgb(255, r, g, b),
        Roughness = roughness,
        Metallic = metallic,
    };

    // A float turned from cork: red above, white below, a thin stem.
    private static ArrayMesh FloatMesh()
    {
        const int around = 16;
        (float Y, float R)[] shape = [(-0.075f, 0.0015f), (-0.035f, 0.003f), (-0.028f, 0.012f), (-0.012f, 0.021f), (0f, 0.0235f), (0.014f, 0.021f), (0.030f, 0.010f), (0.036f, 0.0035f), (0.085f, 0.0025f), (0.087f, 0f)];
        var mesh = new ArrayMesh();
        Turn(4, 0, Plain("Float white", 236, 234, 226, 0.35f));
        Turn(shape.Length - 1, 4, Plain("Float red", 214, 38, 24, 0.35f));
        return mesh;

        void Turn(int last, int first, Material material)
        {
            var rows = last - first + 1;
            var (positions, normals, uvs, indices) = (new Vector3[rows * (around + 1)], new Vector3[rows * (around + 1)], new Vector2[rows * (around + 1)], new List<int>());
            for (var row = 0; row < rows; row++)
            {
                var (y, r) = shape[first + row];
                var (below, above) = (shape[Math.Max(first + row - 1, 0)], shape[Math.Min(first + row + 1, shape.Length - 1)]);
                var slope = Vector2.Normalize(new Vector2(above.Y - below.Y, below.R - above.R));
                for (var i = 0; i <= around; i++)
                {
                    var (sin, cos) = MathF.SinCos(i * MathF.Tau / around);
                    var at = row * (around + 1) + i;
                    (positions[at], normals[at], uvs[at]) = (new Vector3(cos * r, y, sin * r), new Vector3(cos * slope.X, slope.Y, sin * slope.X), new Vector2(i / (float)around, y));
                    if (row + 1 < rows && i < around)
                        indices.AddRange([at, at + around + 1, at + 1, at + 1, at + around + 1, at + around + 2]);
                }
            }

            mesh.AddSurface(new MeshSurface(positions, normals, uvs, [.. indices], material));
        }
    }

    private static Mesh FishMesh(FishKind kind)
    {
        const string folder = ForestAssets.ArtFolder + "/Fish/";
        using var world = new World();
        var model = ResourceLoader.Load<EntityScene>($"{folder}{kind.Model}.gltf").Spawn(world);
        foreach (var entity in model.All)
            if (world.TryGet<MeshInstance>(entity, out var instance) && instance.Mesh.Value is ArrayMesh mesh)
            {
                for (var s = 0; s < mesh.SurfaceCount; s++)
                    mesh.GetSurface(s).Material = new StandardMaterial3D
                    {
                        ResourceName = kind.Name,
                        ShadingMode = ShadingMode.Pbr,
                        AlbedoTexture = ResourceLoader.Load<Texture2D>($"{folder}{kind.Model}_Color.jpg"),
                        Roughness = 0.28f, // wet
                        DoubleSided = true,
                    };
                return mesh;
            }

        throw new InvalidOperationException($"{kind.Model}.gltf has no mesh.");
    }

    private static ParticleEffect3D Drops() => new()
    {
        Amount = 60,
        Lifetime = 0.9f,
        OneShot = true,
        Explosiveness = 0.95f,
        Randomness = 0.5f,
        VisibilityAabb = new Aabb(new Vector3(-2f), new Vector3(2f)),
        DrawPass1 = new QuadMesh { Size = new Vector2(0.05f, 0.05f) },
        MaterialOverride = new StandardMaterial3D
        {
            ResourceName = "Drops",
            ShadingMode = ShadingMode.BlinnPhong,
            Transparency = AlphaMode.Blend,
            VertexColorUseAsAlbedo = true,
            BillboardMode = BillboardMode.Particles,
            AlbedoTexture = ForestParticles.SoftSprite(),
        },
        ProcessMaterial = new ParticleProcessMaterial
        {
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box,
            EmissionBoxExtents = new Vector3(0.12f, 0.02f, 0.12f),
            Direction = Vector3.UnitY,
            Spread = 38f,
            InitialVelocityMin = 0.8f,
            InitialVelocityMax = 3.4f,
            Gravity = new Vector3(0f, -9.81f, 0f),
            ScaleMin = 0.4f,
            ScaleMax = 1.6f,
            Color = new Vector4(0.86f, 0.93f, 0.97f, 0.75f),
            ColorRamp = new Gradient { Offsets = [0f, 0.6f, 1f], Colors = [new Vector4(1f), new Vector4(1f, 1f, 1f, 0.8f), new Vector4(1f, 1f, 1f, 0f)] },
        },
    };
}
