using System.Numerics;
using MainframeEngine;
using MainframeEngine.Ecs;

namespace Forest;

/// <summary>Which water a <see cref="ShoreSound"/> laps at.</summary>
public enum Shore
{
    Pond,
    Lake,
}

/// <summary>
/// Still water that laps at its shore (<see cref="ForestSoundBank.Lapping"/>): each frame it goes to the point of the pond's or the lake's shoreline that is closest to the listener.
/// </summary>
public struct ShoreSound
{
    public Shore Shore;

    /// <summary>The point of the lake's shoreline straight across from <paramref name="listener"/>, on the water's surface.</summary>
    public static Vector3 OnLake(Vector3 listener, ValleyGenerator ground)
    {
        var x = Math.Clamp(listener.X, 0f, ValleyLayout.SizeMeters);
        return new Vector3(x, ValleyLayout.LakeLevel, ground.LakeShoreAt(x));
    }

    /// <summary>The point of the pond's shoreline closest to <paramref name="listener"/>, on the water's surface.</summary>
    public static Vector3 OnPond(Vector3 listener)
    {
        // An ellipse: from the angle of the listener, a few steps along the evolute reach the closest point.
        var (radii, centre) = (ValleyLayout.PondRadii, ValleyLayout.PondCentre);
        var from = new Vector2(listener.X, listener.Z) - centre;
        var p = Vector2.Abs(from);
        var t = new Vector2(MathF.Sqrt(0.5f));
        for (var i = 0; i < 4; i++)
        {
            var focus = new Vector2((radii.X * radii.X - radii.Y * radii.Y) * t.X * t.X * t.X / radii.X, (radii.Y * radii.Y - radii.X * radii.X) * t.Y * t.Y * t.Y / radii.Y);
            var reach = Vector2.Distance(radii * t, focus) / MathF.Max(Vector2.Distance(p, focus), 1e-4f);
            t = Vector2.Clamp(((p - focus) * reach + focus) / radii, Vector2.Zero, Vector2.One);
            t /= MathF.Max(t.Length(), 1e-4f);
        }

        var shoreline = centre + new Vector2(MathF.CopySign(t.X, from.X), MathF.CopySign(t.Y, from.Y)) * radii;
        return new Vector3(shoreline.X, ValleyLayout.PondLevel, shoreline.Y);
    }
}

/// <summary>Moves the <see cref="ShoreSound"/>s.</summary>
public static partial class ShoreSoundSystems
{
    /// <summary>Spawns the water that laps at the pond and at the lake.</summary>
    public static void Spawn(World world)
    {
        var stream = ForestSoundBank.Shared.Lapping;
        foreach (var shore in (ReadOnlySpan<Shore>)[Shore.Pond, Shore.Lake])
            world.Spawn(new LocalTransform(), new ShoreSound { Shore = shore }, new AudioEmitter3D(ResourceHandle.Of(stream))
            {
                Bus = AudioBusName.Of(ForestAudio.WaterBus),
                Loop = true,
                From = (float)stream.Length * 0.5f * (int)shore,
                UnitSize = 2.5f,
                MaxDistance = 25f,
                LowPassAtMaxDistance = 2500f,
            }, default(WithScene));
    }

    [System]
    private static void Follow(in ShoreSound sound, ref LocalTransform place, Res<Valley> valley, Res<SceneView> view)
    {
        if (view.Value.HasCamera && valley.Value.Ground is ValleyGround ground)
            place.Translation = sound.Shore == Shore.Pond ? ShoreSound.OnPond(view.Value.Position) : ShoreSound.OnLake(view.Value.Position, ground.Generator);
    }
}
