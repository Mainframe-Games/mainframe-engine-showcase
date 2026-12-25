using MainframeEngine;
using MainframeEngine.Ecs;

namespace Neon;

/// <summary>
/// What footsteps sound like on a body: <c>"concrete"</c>, <c>"wood"</c>, <c>"metal"</c> for the stairs and the mezzanine grate, <c>"tile"</c>, <c>"rug"</c>. A floor without
/// one sounds like <see cref="FirstPersonController.DefaultSurface"/>.
/// </summary>
/// <param name="name">The name of the surface: a footstep set of <see cref="NeonSoundBank"/>.</param>
[Component]
public struct FootstepSurface(StringName name)
{
    /// <summary>The name of the surface.</summary>
    public StringName Name = name;
}
