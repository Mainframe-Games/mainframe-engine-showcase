using System.Numerics;
using MainframeEngine;
using MainframeEngine.Ecs;

namespace Neon;

/// <summary>
/// The safety net: a wide <see cref="Trigger3D"/> below the apartment. A player that ever gets out (through a gap in the collision, a physics glitch) and falls into it is put back
/// at <see cref="RespawnPosition"/>, still, facing where it was.
/// </summary>
[Component]
public struct FallSafety
{
    /// <summary>Where a falling player is put back (feet, world space).</summary>
    public Vector3 RespawnPosition;

    /// <summary>How many times a player was put back.</summary>
    public int Respawns;
}

/// <summary>Puts back who falls into a <see cref="FallSafety"/>.</summary>
public static partial class FallSafetySystems
{
    [System]
    private static void Catch(EventReader<TriggerEntered> entered, LookupMut<FallSafety> nets, Lookup<Walker> walkers, LookupMut<LocalTransform> places, LookupMut<BodyVelocity3D> velocities)
    {
        foreach (ref readonly var fall in entered)
        {
            if (!nets.Has(fall.Trigger) || !walkers.Has(fall.Other))
                continue;
            ref var net = ref nets[fall.Trigger];
            net.Respawns++;
            Log.Info($"[Neon] The player fell out at {places[fall.Other].Translation}: back to the spawn point.");
            velocities[fall.Other].Linear = default;
            places[fall.Other].Translation = net.RespawnPosition + new Vector3(0f, 0.02f, 0f);
        }
    }
}
