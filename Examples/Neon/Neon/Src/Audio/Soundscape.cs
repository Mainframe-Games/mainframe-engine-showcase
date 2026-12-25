using System.Numerics;
using MainframeEngine;
using MainframeEngine.Ecs;

namespace Neon;

/// <summary>An event: plays a short sound once (a random variation, never the same twice running).</summary>
/// <param name="Sound">The sound; its bus and its falloff are <see cref="NeonSoundBank"/>'s.</param>
/// <param name="At">Where, in the world.</param>
/// <param name="VolumeDb">How loud.</param>
public readonly record struct PlaySound(NeonSound Sound, Vector3 At, float VolumeDb = 0f);

/// <summary>One of the four loops of the weather outside.</summary>
[Component]
public struct WeatherBed
{
    /// <summary>Whether it is the rain; the city otherwise.</summary>
    public bool Rain;

    /// <summary>Whether it is what is heard outdoors; the muffled one otherwise.</summary>
    public bool Outdoor;
}

/// <summary>An <see cref="AudioEmitter3D"/> of the world outside, muffled while the listener is inside.</summary>
[Component]
public struct OutdoorSound
{
    /// <summary>It is something indoors just now (the shared emitters of <see cref="PlaySound"/>).</summary>
    public bool Off;

    internal Vector3 Last;
    internal bool Placed;
}

/// <summary>A hover car's pass-by: when the car comes within <see cref="Near"/> metres of the listener it plays its whoosh once, and it is ready again past <see cref="Far"/>.</summary>
[Component]
public struct FlyBy()
{
    public float Near = 70f;

    public float Far = 110f;

    /// <summary>How many times it played.</summary>
    public int Passes;

    private bool _heard;

    /// <summary>Whether the car starts to pass a listener <paramref name="distance"/> metres away.</summary>
    public bool Pass(float distance)
    {
        if (_heard)
        {
            _heard = distance <= Far;
            return false;
        }

        if (distance >= Near)
            return false;
        _heard = true;
        Passes++;
        return true;
    }
}

/// <summary>What an <see cref="Appliance"/> sounds like when it is switched, whoever does it.</summary>
/// <param name="on">Switched on.</param>
/// <param name="off">Switched off.</param>
[Component]
public struct SwitchSound(NeonSound on, NeonSound off)
{
    public NeonSound On = on, Off = off;

    public float VolumeDb;

    internal bool WasOn;
}

/// <summary>The sounds of the <see cref="Tv"/>'s channels.</summary>
[Component]
public struct TvSound() : IEntityReferences
{
    /// <summary>The static of the news, and the tune of the others.</summary>
    public Entity News, Jingle;

    /// <summary>The channel that sounds; −1 for none.</summary>
    public int Channel = -1;

    public void VisitEntities(EntityVisitor visitor)
    {
        visitor.Visit(ref News);
        visitor.Visit(ref Jingle);
    }
}

/// <summary>
/// The sounds of <see cref="NeonAudio"/> and how they are heard from where the listener is: a world resource, null until they are spawned.
/// </summary>
public sealed class Soundscape
{
    /// <summary>The apartment's interior (apartment space): inside it the world outside is muffled.</summary>
    public static readonly Vector3 InsideMin = new(-7f, 0f, -5.5f), InsideMax = new(7f, 6f, 5.5f);

    /// <summary>The balcony (apartment space): fully open.</summary>
    public static readonly Vector3 BalconyMin = new(-7f, -1f, 5.5f), BalconyMax = new(7f, 6f, 8f);

    /// <summary>Emitters that take turns playing the <see cref="PlaySound"/> events.</summary>
    public const int PoolSize = 10;

    private const int CityPoolSize = 3;
    private const float IndoorCutoff = 800f;
    private const float OpenAirCutoff = 9000f;

    private readonly World _world;
    private readonly Entity[] _pool = new Entity[PoolSize];
    private readonly Entity[] _cityPool = new Entity[CityPoolSize];
    private readonly AudioStream?[] _lastVariant = new AudioStream?[NeonSoundBank.All.Count];
    private readonly List<(string Room, Vector3 Min, Vector3 Max)> _zones = [];
    private readonly Transform3D _place = Transform3D.Identity;
    private readonly Transform3D _toApartment = Transform3D.Identity;
    private readonly Vector3 _slider;
    private NeonRandom _rng;
    private int _nextPool;
    private float _cityTimer, _flyByTimer, _flyBySpeed;
    private float _openness = -1f;

    /// <summary>Spawns the sounds.</summary>
    /// <param name="world">The world.</param>
    /// <param name="knobs">The scene's knobs.</param>
    /// <param name="apartment">The apartment, or null: only the weather, the city and the player's steps then.</param>
    public Soundscape(World world, NeonAudio knobs, Apartment? apartment)
    {
        _world = world;
        Knobs = knobs;
        _rng = new NeonRandom((ulong)knobs.Seed);
        RainOutdoor = Bed(NeonSound.RainOutdoor, NeonAudio.RainBus, new WeatherBed { Rain = true, Outdoor = true }, 0f);
        RainIndoor = Bed(NeonSound.RainIndoor, NeonAudio.RainBus, new WeatherBed { Rain = true }, 3.1f);
        CityOutdoor = Bed(NeonSound.CityDrone, NeonAudio.AmbienceBus, new WeatherBed { Outdoor = true }, 7.3f);
        CityIndoor = Bed(NeonSound.CityDroneIndoor, NeonAudio.AmbienceBus, default, 1.7f);

        for (var i = 0; i < _pool.Length; i++)
            _pool[i] = world.Spawn(new LocalTransform(), default(GlobalTransform), new AudioEmitter3D { Playing = false }, new OutdoorSound { Off = true });
        for (var i = 0; i < _cityPool.Length; i++)
            _cityPool[i] = world.Spawn(new LocalTransform(), default(GlobalTransform), new AudioEmitter3D { Playing = false, Bus = AudioBusName.Of(NeonAudio.AmbienceBus), UnitSize = 30f }, new OutdoorSound());
        FlyingCar = world.Spawn(new LocalTransform(), default(GlobalTransform), new AudioEmitter3D(Stream(NeonSound.FlyingCar))
        {
            Playing = false,
            Bus = AudioBusName.Of(NeonAudio.AmbienceBus),
            UnitSize = 6f,
            DopplerTracking = true,
        }, new OutdoorSound());

        foreach (var chunk in world.Query<Walker>())
            Walker = chunk.Entities[0];
        if (!Walker.IsNull)
            world.Resource<FootstepSounds>().Spawn(world, Walker);
        world.Resource<NeonStereo>().Spawn(world, knobs.PreloadMusic);

        _cityTimer = knobs.CityEventInterval > 0f ? _rng.Exponential(knobs.CityEventInterval) : 0f;
        _flyByTimer = knobs.FlyByInterval > 0f ? MathF.Max(_rng.Exponential(knobs.FlyByInterval), 6f) : 0f;
        if (world.Resource<CityTraffic>() is { } traffic)
            Hear(traffic);
        if (apartment is not null)
        {
            (_place, _toApartment) = (apartment.Place, apartment.Place.AffineInverse());
            if (apartment.Doors.TryGetValue("Door_Balcony", out var slider))
                _slider = Places.Under(world, slider, apartment.Root).Origin;
            Hear(apartment);
        }

        Log.Info($"[Neon] Audio: {(Walker.IsNull ? "no player" : "player")}, {(apartment is null ? "no apartment" : $"{_zones.Count} rooms")}.");
    }

    /// <summary>The scene's knobs.</summary>
    public NeonAudio Knobs { get; set; }

    /// <summary>Where the listener was this frame (world space).</summary>
    public Vector3 Listener { get; private set; }

    /// <summary>0 (inside, muffled) to 1 (the open air), eased.</summary>
    public float Openness => MathF.Max(_openness, 0f);

    /// <summary>The room the listener is in (<c>Living</c>, <c>Bath</c>, ...; the apartment's <c>Zone_*</c> names), null outside them.</summary>
    public string? Room { get; private set; }

    /// <summary>The player whose steps are heard, or null.</summary>
    public Entity Walker { get; }

    public Entity RainOutdoor { get; }

    public Entity RainIndoor { get; }

    public Entity CityOutdoor { get; }

    public Entity CityIndoor { get; }

    /// <summary>The flying car that passes the balcony now and then (its sound only).</summary>
    public Entity FlyingCar { get; }

    public Entity Fridge { get; private set; }

    public List<Entity> PcFans { get; } = [];

    /// <summary>The emitters that take turns playing the <see cref="PlaySound"/> events.</summary>
    public IReadOnlyList<Entity> Pool => _pool;

    /// <summary>Distant city events so far.</summary>
    public int CityEvents { get; private set; }

    /// <summary>Flying cars that have passed so far.</summary>
    public int FlyBys { get; private set; }

    /// <summary>The last sound played (tests, dev tools), and how many so far.</summary>
    public (PlaySound Sound, Entity Emitter) LastPlayed { get; private set; }

    public int Played { get; private set; }

    /// <summary>The computer's keys that have clicked.</summary>
    internal int KeysHeard { get; set; }

    // ── Where the listener is ─────────────────────────────────────────────────────────────────────

    /// <summary>
    /// The listener is at <paramref name="position"/> (world space): the room, and how open it sounds there, eased over <paramref name="deltaSeconds"/> (0 snaps).
    /// <paramref name="balconyDoor"/> is how far the balcony's door is open.
    /// </summary>
    public void Listen(Vector3 position, float balconyDoor, float deltaSeconds)
    {
        Listener = position;
        var local = _toApartment.TransformPoint(position);
        Room = RoomAt(local);
        var target = OpennessAt(local, balconyDoor);
        _openness = _openness < 0f || deltaSeconds <= 0f || Knobs.Response <= 0f
            ? target
            : _openness + (target - _openness) * (1f - MathF.Exp(-deltaSeconds / Knobs.Response));
    }

    /// <summary>How open it sounds at <paramref name="local"/> (apartment space), before easing.</summary>
    public float OpennessAt(Vector3 local, float balconyDoor)
    {
        if (!Inside(local, InsideMin, InsideMax))
            return 1f;
        var near = Math.Clamp(1f - Vector3.Distance(local, _slider) / 8f, 0f, 1f);
        return Knobs.SliderLeak * balconyDoor * near;
    }

    /// <summary>The level of a <see cref="WeatherBed"/>: equal power, as uncorrelated beds keep their loudness through the crossfade.</summary>
    public float BedDb(bool outdoor)
    {
        var gain = outdoor ? MathF.Sin(Openness * MathF.PI / 2f) : MathF.Cos(Openness * MathF.PI / 2f);
        return gain <= 1e-4f ? -80f : 20f * MathF.Log10(gain);
    }

    private string? RoomAt(Vector3 local)
    {
        foreach (var (room, min, max) in _zones)
            if (Inside(local, min, max))
                return room;
        return null;
    }

    private static bool Inside(Vector3 p, Vector3 min, Vector3 max) =>
        p.X >= min.X && p.X <= max.X && p.Y >= min.Y && p.Y <= max.Y && p.Z >= min.Z && p.Z <= max.Z;

    // ── The world outside ─────────────────────────────────────────────────────────────────────────

    /// <summary>The cutoff <see cref="OutdoorSound"/>s get for the current <see cref="Openness"/>: ≈ 800 Hz inside, 9 kHz in the open.</summary>
    public float OutdoorCutoff => IndoorCutoff * MathF.Pow(OpenAirCutoff / IndoorCutoff, Openness);

    /// <summary>
    /// The low-pass the engine gives an <see cref="AudioEmitter3D"/> at <paramref name="distance"/>: 20 kHz at its
    /// unit size, falling linearly to <see cref="AudioEmitter3D.LowPassAtMaxDistance"/> at its max distance (0: none).
    /// </summary>
    public static float EffectiveCutoff(in AudioEmitter3D emitter, float distance)
    {
        if (emitter.LowPassAtMaxDistance <= 0f)
            return 20000f;
        var unit = MathF.Max(emitter.UnitSize, 1e-3f);
        var range = emitter.MaxDistance > unit ? emitter.MaxDistance : 100f * unit;
        var t = Math.Clamp((distance - unit) / (range - unit), 0f, 1f);
        return 20000f + (MathF.Min(emitter.LowPassAtMaxDistance, 20000f) - 20000f) * t;
    }

    /// <summary>
    /// Muffles an emitter <paramref name="distance"/> metres away to <paramref name="cutoff"/> with its distance low-pass (the only filter that moves live): its max distance is
    /// set just beyond where it is, and the cutoff at the max aimed so that at the emitter's distance the engine's linear
    /// interpolation lands on the cutoff. The margin (4 % of the way past the unit size, plus twice the
    /// emitter's last frame of travel, <paramref name="movement"/>) keeps the emitter inside its max distance, where it is never cut off; it also
    /// limits how low the cutoff can go (≈ 800 Hz).
    /// </summary>
    public static void Muffle(ref AudioEmitter3D emitter, float distance, float cutoff, float movement = 0f)
    {
        var unit = MathF.Max(emitter.UnitSize, 1e-3f);
        var max = MathF.Max(distance, unit) + MathF.Max(0.04f * (distance - unit), 0.3f) + 2f * movement;
        emitter.MaxDistance = max;
        var t = Math.Clamp((distance - unit) / (max - unit), 0f, 1f);
        emitter.LowPassAtMaxDistance = t > 0.01f ? MathF.Max(20000f - (20000f - cutoff) / t, 20f) : cutoff;
    }

    internal void AdvanceCity(LookupMut<AudioEmitter3D> emitters, LookupMut<LocalTransform> places, float dt)
    {
        if (Knobs.CityEventInterval > 0f && (_cityTimer -= dt) <= 0f)
        {
            _cityTimer = MathF.Max(_rng.Exponential(Knobs.CityEventInterval), 1.5f);
            TriggerCityEvent(emitters, places);
        }

        if (!emitters.Has(FlyingCar))
            return;
        if (emitters[FlyingCar].Playing)
        {
            ref var place = ref places[FlyingCar];
            var local = _toApartment.TransformPoint(place.Translation);
            local.X += _flyBySpeed * dt;
            place.Translation = _place.TransformPoint(local);
        }
        else if (Knobs.FlyByInterval > 0f && (_flyByTimer -= dt) <= 0f)
        {
            _flyByTimer = MathF.Max(_rng.Exponential(Knobs.FlyByInterval), 8f);
            StartFlyBy(emitters, places);
        }
    }

    /// <summary>Plays a horn (most often), a siren or a PA chime somewhere down in the streets.</summary>
    private void TriggerCityEvent(LookupMut<AudioEmitter3D> emitters, LookupMut<LocalTransform> places)
    {
        foreach (var entity in _cityPool)
        {
            ref var emitter = ref emitters[entity];
            if (emitter.Playing)
                continue;
            var roll = _rng.NextFloat();
            var sound = roll < 0.6f ? NeonSound.Horn : roll < 0.88f ? NeonSound.Siren : NeonSound.PaChime;
            // In front of the window wall (+Z), twenty storeys down: the streets and the towers across.
            var local = new Vector3(_rng.Range(-160f, 160f), _rng.Range(-70f, -15f), _rng.Range(30f, 220f));
            emitter.Stream = ResourceHandle.Of(PickVariant(sound));
            emitter.VolumeDb = sound == NeonSound.Siren ? 2f : 4f;
            places[entity].Translation = _place.TransformPoint(local);
            Muffle(ref emitter, Vector3.Distance(places[entity].Translation, Listener), OutdoorCutoff);
            emitter.Play();
            CityEvents++;
            return;
        }
    }

    /// <summary>
    /// Sends a flying car past the balcony: 270 m across in front of the window wall at 45 m/s (the sound's length), 15–30
    /// m out and level with the apartment or a little above, either way.
    /// </summary>
    private void StartFlyBy(LookupMut<AudioEmitter3D> emitters, LookupMut<LocalTransform> places)
    {
        var direction = _rng.NextFloat() < 0.5f ? 1f : -1f;
        _flyBySpeed = 270f / NeonSynth.FlyingCarSeconds * direction;
        places[FlyingCar].Translation = _place.TransformPoint(new Vector3(-135f * direction, _rng.Range(1f, 10f), _rng.Range(23f, 38f)));
        ref var car = ref emitters[FlyingCar];
        car.VolumeDb = _rng.Range(-3f, 0f);
        Muffle(ref car, Vector3.Distance(places[FlyingCar].Translation, Listener), OutdoorCutoff);
        car.Play();
        FlyBys++;
    }

    // ── Short sounds ──────────────────────────────────────────────────────────────────────────────

    internal void Play(in PlaySound play, LookupMut<AudioEmitter3D> emitters, LookupMut<LocalTransform> places, LookupMut<OutdoorSound> outdoor)
    {
        var slot = _nextPool; // all busy: the one started longest ago
        for (var k = 0; k < _pool.Length; k++)
            if (!emitters[_pool[(_nextPool + k) % _pool.Length]].Playing)
            {
                slot = (_nextPool + k) % _pool.Length;
                break;
            }

        _nextPool = (slot + 1) % _pool.Length;
        var entity = _pool[slot];
        ref var emitter = ref emitters[entity];
        emitter.Stream = ResourceHandle.Of(PickVariant(play.Sound));
        emitter.Bus = AudioBusName.Of(NeonSoundBank.DefaultBus(play.Sound));
        emitter.VolumeDb = play.VolumeDb;
        (emitter.UnitSize, emitter.MaxDistance) = NeonSoundBank.Emitter(play.Sound);
        emitter.LowPassAtMaxDistance = 0f;
        places[entity].Translation = play.At;
        outdoor[entity] = new OutdoorSound { Off = !NeonSoundBank.IsOutdoor(play.Sound) };
        emitter.Play();
        LastPlayed = (play, entity);
        Played++;
    }

    private AudioStream PickVariant(NeonSound sound)
    {
        var set = NeonSoundBank.Shared.Variants(sound);
        var pick = set[_rng.Range(0, set.Length)];
        if (set.Length > 1 && ReferenceEquals(pick, _lastVariant[(int)sound]))
            pick = set[(Array.IndexOf(set, pick) + 1 + _rng.Range(0, set.Length - 1)) % set.Length];
        _lastVariant[(int)sound] = pick;
        return pick;
    }

    // ── What sounds ───────────────────────────────────────────────────────────────────────────────

    /// <summary>An emitter of <paramref name="sound"/> attached to <paramref name="parent"/>, with the sound's bus and falloff. An outdoor sound is an <see cref="OutdoorSound"/>.</summary>
    public static Entity Spawn(World world, NeonSound sound, Entity parent, Vector3 place = default, string? bus = null, bool loop = true, bool playing = true, float from = 0f, float volumeDb = 0f)
    {
        var (unit, max) = NeonSoundBank.Emitter(sound);
        var entity = world.Spawn(new LocalTransform(place), default(GlobalTransform), new Parent(parent), new AudioEmitter3D(Stream(sound))
        {
            Bus = AudioBusName.Of(bus ?? NeonSoundBank.DefaultBus(sound)),
            Loop = loop,
            Playing = playing,
            From = from,
            VolumeDb = volumeDb,
            UnitSize = unit,
            MaxDistance = max,
        });
        if (NeonSoundBank.IsOutdoor(sound))
            world.Add(entity, new OutdoorSound());
        return entity;
    }

    private static ResourceHandle<AudioStream> Stream(NeonSound sound) => ResourceHandle.Of(NeonSoundBank.Shared[sound]);

    private Entity Bed(NeonSound sound, string bus, WeatherBed bed, float from) =>
        _world.Spawn(new AudioEmitter(Stream(sound)) { Bus = AudioBusName.Of(bus), Loop = true, From = from, VolumeDb = -80f }, bed);

    /// <summary>The train's rumble, the airships' drone and the hover cars' whoosh.</summary>
    private void Hear(CityTraffic traffic)
    {
        foreach (var vehicle in traffic.Followers)
            switch (_world.Read<Vehicle>(vehicle).Kind)
            {
                case VehicleKind.TrainHead:
                    Spawn(_world, NeonSound.TrainRumble, vehicle);
                    break;
                case VehicleKind.Airship:
                    Spawn(_world, NeonSound.AirshipDrone, vehicle, from: _rng.Range(0f, 4f));
                    break;
                case VehicleKind.HoverCar:
                    var whoosh = Spawn(_world, NeonSound.FlyingCar, vehicle, loop: false, playing: false);
                    _world.Get<AudioEmitter3D>(whoosh).DopplerTracking = true;
                    _world.Add(whoosh, new FlyBy());
                    break;
            }
    }

    /// <summary>The apartment's rooms, machines and what can be switched on in it.</summary>
    private void Hear(Apartment apartment)
    {
        foreach (var (name, socket) in apartment.Sockets)
        {
            if (!name.StartsWith("Zone_", StringComparison.Ordinal))
                continue;
            socket.Decompose(out var centre, out _, out var scale);
            var half = Vector3.Abs(scale);
            _zones.Add((name["Zone_".Length..], new Vector3(centre.X - half.X, centre.Y, centre.Z - half.Z), centre + half));
        }

        // Small rooms first, the big living room (which overlaps the kitchen and entry) last.
        _zones.Sort((a, b) => Volume(a.Min, a.Max).CompareTo(Volume(b.Min, b.Max)));

        foreach (var lightSwitch in apartment.Switches.Values)
            Clicks(lightSwitch, new SwitchSound(NeonSound.SwitchClick, NeonSound.SwitchClick));
        foreach (var panel in apartment.BlindsPanels.Values)
            Clicks(panel, new SwitchSound(NeonSound.SliderOpen, NeonSound.SliderClose) { VolumeDb = -8f });

        if (apartment.Furniture.TryGetValue("Furn_Fridge", out var fridge))
            Fridge = Spawn(_world, NeonSound.FridgeHum, apartment.Root, fridge.Center, NeonAudio.FoleyBus, from: 2.3f);
        foreach (var rack in (ReadOnlySpan<string>)["Furn_Rack1", "Furn_Rack2"])
            if (apartment.Furniture.TryGetValue(rack, out var bounds))
                PcFans.Add(Spawn(_world, NeonSound.PcFans, apartment.Root, bounds.Center, NeonAudio.FoleyBus, from: PcFans.Count * 4.1f, volumeDb: -2f));

        if (!apartment.Shower.IsNull)
            Water(apartment.Shower, NeonSound.Shower, NeonAudio.BathroomBus, new Vector3(0f, -1.2f, 0f));
        foreach (var (room, tap) in apartment.Taps)
            Water(tap, NeonSound.Tap, room == "Bath" ? NeonAudio.BathroomBus : NeonAudio.FoleyBus, new Vector3(0f, -0.2f, 0f));
        if (!apartment.Tv.IsNull)
            _world.Add(apartment.Tv, new TvSound
            {
                News = Spawn(_world, NeonSound.TvStatic, apartment.Tv, bus: NeonAudio.TvBus, playing: false, volumeDb: -14f),
                Jingle = Spawn(_world, NeonSound.TvJingle, apartment.Tv, bus: NeonAudio.TvBus, playing: false),
            });
    }

    private void Clicks(Entity appliance, SwitchSound sound)
    {
        sound.WasOn = _world.Read<Appliance>(appliance).IsOn;
        _world.Add(appliance, sound);
    }

    private void Water(Entity appliance, NeonSound sound, string bus, Vector3 place) => _world.Add(Spawn(_world, sound, appliance, place, bus, playing: false), new RunsWith(appliance));

    private static float Volume(Vector3 min, Vector3 max) => (max.X - min.X) * (max.Y - min.Y) * (max.Z - min.Z);
}
