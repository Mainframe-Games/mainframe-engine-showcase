using System.Numerics;
using MainframeEngine;
using MainframeEngine.Ecs;

namespace Forest;

/// <summary>
/// A babbling-brook loop (<see cref="ForestSoundBank.Brook"/>) that follows the listener along a river. Each frame it goes to the river's point closest to the listener,
/// pushed towards them by up to half the river's width, so beside the stream the near bank is heard. A second one sits <see cref="Spread"/> metres further along (towards the longer
/// side), quieter and started at another point of the loop, so the stream sounds like a line rather than a point. Its loudness follows the flow:
/// <c>VolumeDb + clamp(20·log10(speed / 1 m/s), −6, +6)</c> dB.
/// </summary>
public struct BrookSound() : IEntityReferences
{
    /// <summary>Fastest it moves along the river (m/s): where two bends are equally near, the sound glides instead of jumping.</summary>
    public const float MaxSpeed = 30f;

    /// <summary>The entity with the <see cref="MainframeEngine.Ecs.River"/>.</summary>
    public Entity River;

    /// <summary>How far along the river it is from the point nearest to the listener (m).</summary>
    public float Spread;

    /// <summary>The level at 1 m/s of flow (dB, on top of the Water bus).</summary>
    public float VolumeDb;

    /// <summary>Where it is, metres along the river, and the flow's speed there (m/s).</summary>
    public float Offset, FlowSpeed;

    /// <summary>Whether it has been put anywhere yet.</summary>
    public bool Placed;

    /// <summary>Moves it for a listener at <paramref name="listener"/> (world space) after <paramref name="deltaSeconds"/> and sets its level.</summary>
    public void Follow(ref LocalTransform place, ref AudioEmitter3D sound, RiverWater river, Vector3 listener, float deltaSeconds)
    {
        if (river.Curve is not { } curve || river.Length is not (> 0f and var length))
            return;
        var toWorld = river.Place;
        var nearest = curve.GetClosestOffset(toWorld.AffineInverse().TransformPoint(listener));
        Offset = Math.Clamp(nearest + (nearest < length * 0.5f ? Spread : -Spread), 0f, length);

        var target = toWorld.TransformPoint(curve.SampleBaked(Offset)) with { Y = river.SurfaceHeightAtOffset(Offset) };
        var across = new Vector3(listener.X - target.X, 0f, listener.Z - target.Z);
        var distance = across.Length();
        if (distance > 1e-4f)
            target += across * (MathF.Min(distance, curve.SampleBakedWidth(Offset) * 0.5f) / distance);

        var step = target - place.Translation;
        var most = MaxSpeed * deltaSeconds;
        place.Translation = !Placed || step.Length() <= most ? target : place.Translation + Vector3.Normalize(step) * most;
        Placed = true;

        FlowSpeed = river.FlowSpeedAt(nearest);
        sound.VolumeDb = VolumeDb + Math.Clamp(20f * MathF.Log10(MathF.Max(FlowSpeed, 1e-3f)), -6f, 6f);
    }

    public void VisitEntities(EntityVisitor visitor) => visitor.Visit(ref River);
}

/// <summary>Moves the <see cref="BrookSound"/>s.</summary>
public static partial class BrookSoundSystems
{
    /// <summary>Spawns a river's two brook sounds, and a louder rushing loop (<see cref="ForestSoundBank.Falls"/>) at each of <paramref name="falls"/>.</summary>
    public static (Entity Near, Entity Far) Spawn(World world, Entity river, ReadOnlySpan<Vector3> falls)
    {
        var bank = ForestSoundBank.Shared;
        for (var i = 0; i < falls.Length; i++)
            world.Spawn(new LocalTransform(falls[i]), Water(bank.Falls, unitSize: 6f, maxDistance: 80f, from: i * 2.7f % ForestSynth.FallsSeconds), default(WithScene));
        if (!world.IsAlive(river))
            return default;
        return (
            world.Spawn(new LocalTransform(), new BrookSound { River = river }, Water(bank.Brook, 3f, 30f, 0f), default(WithScene)),
            world.Spawn(new LocalTransform(), new BrookSound { River = river, Spread = 12f, VolumeDb = -5f }, Water(bank.Brook, 3f, 30f, ForestSynth.BrookSeconds * 0.5f), default(WithScene)));
    }

    private static AudioEmitter3D Water(AudioStream stream, float unitSize, float maxDistance, float from) => new(ResourceHandle.Of(stream))
    {
        Bus = AudioBusName.Of(ForestAudio.WaterBus),
        Loop = true,
        From = from,
        UnitSize = unitSize,
        MaxDistance = maxDistance,
        LowPassAtMaxDistance = 2500f, // far water is a muffled hush
    };

    [System]
    private static void Follow(ref BrookSound brook, ref LocalTransform place, ref AudioEmitter3D sound, Res<Rivers> rivers, Res<SceneView> view, Res<ScheduleTime> time)
    {
        if (view.Value.HasCamera && rivers.Value.Of(brook.River) is { } river)
            brook.Follow(ref place, ref sound, river, view.Value.Position, time.Value.Delta);
    }
}
