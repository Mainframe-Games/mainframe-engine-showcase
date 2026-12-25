using System.Numerics;
using MainframeEngine;
using MainframeEngine.Ecs;

namespace Neon;

/// <summary>
/// Something a footstep can land on that names its surface (<c>"concrete"</c>, <c>"wood"</c>, <c>"metal"</c> for the
/// stairs and the mezzanine grate, <c>"tile"</c>, <c>"rug"</c>). <see cref="FirstPersonController"/> asks the floor
/// collider under the feet; a body that does not implement it falls back to
/// <see cref="FirstPersonController.SurfaceResolver"/> and then <see cref="FirstPersonController.DefaultSurface"/>.
/// </summary>
public interface IFootstepSurface
{
    /// <summary>The surface name at <paramref name="position"/> (world space, on the collider).</summary>
    string GetFootstepSurface(Vector3 position);
}

/// <summary>A static body with a footstep surface name: the apartment's shell is <c>concrete</c>, the doors <c>wood</c>.</summary>
[Component]
public struct SurfaceBody3D()
{
    /// <summary>The surface footsteps on this body use.</summary>
    public StringName Surface = "concrete";
}

// 1.x: what else SurfaceBody3D had. Port it, then delete this comment.
//
// public string GetFootstepSurface(Vector3 position) => Surface;
