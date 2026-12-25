using System.Numerics;
using MainframeEngine;
using MainframeEngine.Ecs;

namespace Forest;

/// <summary>
/// The cabin's room as a lighting zone. The valley's probe volume bakes at 2 m and keeps 85 % of the sky
/// light under any roof (ADR 0170's <c>SkyOcclusion</c> 0.15), so a sealed room would still read as daylit; while the
/// active camera is inside (the player's, a shot's or the free camera), this eases the <see cref="SceneEnvironment"/>'s
/// sky ambient and volumetric haze down over <see cref="BlendSeconds"/>, so the fire is the room's light and the windows
/// glow, and eases them back on the way out. The zone is a box over the room (the entity's space, ± <see cref="HalfExtents"/>);
/// the environment's values are captured when the camera steps in, so the pause menu's settings stay theirs.
/// <see cref="ForestAudio"/> muffles the outdoors by <see cref="Enclosure"/>, the same blend.
/// </summary>
[Component]
public struct CabinInterior() : IEntityReferences
{
    /// <summary>The sky ambient's share inside.</summary>
    public float AmbientInside = 0.22f;

    /// <summary>The volumetric fog's share inside (the room's air is clear; the beams through the windows stay faint).</summary>
    public float FogInside = 0.3f;

    /// <summary>How long the change takes.</summary>
    public float BlendSeconds = 0.6f;

    /// <summary>How much of the room's seal a wide-open door gives up (0: none, 1: as if outside).</summary>
    public float OpenDoorLeak = 0.3f;

    /// <summary>The room's half extents (the zone's box, centred on the entity), metres.</summary>
    public Vector3 HalfExtents = new(3f, 1.4f, 2.5f);

    /// <summary>The room's door; while it stands open, <see cref="Enclosure"/> eases off by <see cref="OpenDoorLeak"/>.</summary>
    public Entity Door;

    /// <summary>How far inside the camera is, 0 (out) to 1 (in), eased.</summary>
    public float Blend;

    /// <summary>How shut in the camera is, 0 (outside) to 1 (in the room, the door shut): <see cref="Blend"/> smoothed, less what an open door lets in.</summary>
    public float Enclosure;

    /// <summary>True while the active camera is in the room.</summary>
    public bool CameraInside;

    /// <summary>The environment's ambient energy and fog density outside, noted when the camera stepped in.</summary>
    public float AmbientOutside, FogOutside;

    /// <summary>Whether world point <paramref name="point"/> lies in the room's box.</summary>
    public readonly bool Contains(in GlobalTransform place, Vector3 point)
    {
        if (place == default)
            return false; // spawned in this frame: it has no place yet
        var local = place.ToTransform3D().AffineInverse().TransformPoint(point);
        return MathF.Abs(local.X) <= HalfExtents.X && MathF.Abs(local.Y) <= HalfExtents.Y && MathF.Abs(local.Z) <= HalfExtents.Z;
    }

    public void VisitEntities(EntityVisitor visitor) => visitor.Visit(ref Door);
}

/// <summary>Dims the sky's light while the camera is in a <see cref="CabinInterior"/>.</summary>
public static partial class CabinInteriorSystems
{
    [System]
    private static void Dim(ref CabinInterior room, in GlobalTransform place, Lookup<CabinDoor> doors, Res<SceneView> view, ResMut<SceneEnvironment> environment, Res<ScheduleTime> time)
    {
        var inside = view.Value.HasCamera && room.Contains(place, view.Value.Position);
        if (inside && !room.CameraInside && room.Blend <= 0f && environment.Value is not null)
        {
            room.AmbientOutside = environment.Value.AmbientEnergy;
            room.FogOutside = environment.Value.VolumetricFogDensity;
        }

        room.CameraInside = inside;
        var target = inside ? 1f : 0f;
        var changes = room.Blend != target;
        if (changes)
        {
            var step = time.Value.Delta / MathF.Max(room.BlendSeconds, 1e-3f);
            room.Blend = target > room.Blend ? MathF.Min(room.Blend + step, 1f) : MathF.Max(room.Blend - step, 0f);
        }

        var t = ValleyNoise.SmoothStep(0f, 1f, room.Blend);
        room.Enclosure = t * (1f - room.OpenDoorLeak * (doors.TryGet(room.Door, out var door) ? door.Openness : 0f));
        if (!changes || environment.Value is null)
            return;
        environment.Value.AmbientEnergy = room.AmbientOutside * float.Lerp(1f, room.AmbientInside, t);
        environment.Value.VolumetricFogDensity = room.FogOutside * float.Lerp(1f, room.FogInside, t);
    }
}
