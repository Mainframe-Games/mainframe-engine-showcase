using System.Numerics;
using MainframeEngine;
using MainframeEngine.Ecs;

namespace Forest;

/// <summary>What of the land's water is heard: the nearest point of all its rivers, or the nearest shore.</summary>
public enum LandWater
{
    River,
    Lake,
    Sea,
}

/// <summary>
/// The sound of one kind of the land's water. It is always at the point of it that is nearest to the listener: a river from the curves of <see cref="LandGround.RiverPoints"/>, a
/// shore from a look at the map in circles around the listener. Both searches go on over a few frames, and the sound glides to what they find.
/// </summary>
public struct LandWaterSound
{
    /// <summary>Metres per second at which it moves to a nearer place.</summary>
    public const float Glide = 45f;

    /// <summary>Frames over which one search goes.</summary>
    public const int Slices = 8;

    private const int Directions = 24;

    public LandWater Water;

    internal int Slice;
    internal bool Placed;
    internal float Nearest;
    internal Vector3 Found, Target;

    /// <summary>One frame of the search. True when the last one is over and <see cref="Target"/> is new.</summary>
    internal bool Search(LandGround ground, Vector3 listener)
    {
        if (Slice == 0)
            (Nearest, Found) = (float.MaxValue, default);
        if (Water == LandWater.River)
            SearchRivers(ground.RiverPoints, listener);
        else
            SearchShore(ground, listener);
        if (++Slice < Slices)
            return false;
        Slice = 0;
        if (Nearest == float.MaxValue)
            return false;
        Target = Found;
        return true;
    }

    private void SearchRivers(Vector3[] points, Vector3 listener)
    {
        for (var i = points.Length * Slice / Slices; i < points.Length * (Slice + 1) / Slices; i++)
        {
            var distance = Vector3.DistanceSquared(points[i], listener);
            if (distance < Nearest)
                (Nearest, Found) = (distance, points[i]);
        }
    }

    private void SearchShore(LandGround ground, Vector3 listener)
    {
        for (var ray = Directions * Slice / Slices; ray < Directions * (Slice + 1) / Slices; ray++)
        {
            var (sin, cos) = MathF.SinCos(ray * MathF.Tau / Directions);
            for (var away = 0f; away < 130f; away += 3f + away * 0.15f)
            {
                var at = listener + new Vector3(cos, 0f, sin) * away;
                var level = Water == LandWater.Sea ? (ground.Land.HeightAt(at.X, at.Z) < 0f ? 0f : float.NaN) : ground.Land.WaterLevelAt(at.X, at.Z) ?? float.NaN;
                if (float.IsNaN(level))
                    continue;
                at.Y = level;
                var distance = Vector3.DistanceSquared(at, listener);
                if (distance < Nearest)
                    (Nearest, Found) = (distance, at);
                break;
            }
        }
    }
}

/// <summary>Moves the <see cref="LandWaterSound"/>s.</summary>
public static partial class LandWaterSoundSystems
{
    /// <summary>Spawns the rivers, the lakes, the sea and the fall.</summary>
    public static void Spawn(World world, LandGround ground)
    {
        var bank = ForestSoundBank.Shared;
        Add(LandWater.River, bank.Brook, unitSize: 3f, maxDistance: 60f, volumeDb: 0f);
        Add(LandWater.Lake, bank.Lapping, unitSize: 2.5f, maxDistance: 25f, volumeDb: 0f);
        Add(LandWater.Sea, bank.Surf, unitSize: 9f, maxDistance: 160f, volumeDb: 0f);
        var falls = Array.Find(LandPlaces.All, static place => place.Kind == PlaceKind.Waterfall)!.At;
        world.Spawn(new LocalTransform(new Vector3(falls.X, ground.HeightAt(falls.X, falls.Y) + 6f, falls.Y)), Emitter(bank.Falls, 12f, 220f, 0f), default(WithScene));

        void Add(LandWater water, AudioStream stream, float unitSize, float maxDistance, float volumeDb) =>
            world.Spawn(new LocalTransform(new Vector3(0f, -10_000f, 0f)), new LandWaterSound { Water = water }, Emitter(stream, unitSize, maxDistance, volumeDb), default(WithScene));
    }

    private static AudioEmitter3D Emitter(AudioStream stream, float unitSize, float maxDistance, float volumeDb) => new(ResourceHandle.Of(stream))
    {
        Bus = AudioBusName.Of(ForestAudio.WaterBus),
        Loop = true,
        UnitSize = unitSize,
        MaxDistance = maxDistance,
        VolumeDb = volumeDb,
        LowPassAtMaxDistance = 2500f, // far water is a muffled hush
    };

    [System]
    private static void Follow(ref LandWaterSound sound, ref LocalTransform place, Res<Valley> valley, Res<SceneView> view, Res<ScheduleTime> time)
    {
        if (!view.Value.HasCamera || valley.Value.Ground is not LandGround ground)
            return;
        var listener = view.Value.Position;
        if (sound.Search(ground, listener) && (!sound.Placed || Vector3.DistanceSquared(sound.Target, place.Translation) > 200f * 200f))
            (place.Translation, sound.Placed) = (sound.Target, true); // the listener travelled
        if (!sound.Placed)
            return;
        var way = sound.Target - place.Translation;
        var most = LandWaterSound.Glide * time.Value.Delta;
        place.Translation = way.Length() <= most ? sound.Target : place.Translation + Vector3.Normalize(way) * most;
    }
}
