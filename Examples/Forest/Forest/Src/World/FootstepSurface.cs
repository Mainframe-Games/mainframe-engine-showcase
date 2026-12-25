using System.Numerics;
using MainframeEngine;
using MainframeEngine.Ecs;

namespace Forest;

/// <summary>
/// What footsteps sound like on a body (<c>"wood"</c> on logs, <c>"rock"</c> on rocks). Ground without one, the terrain, answers with the tag of its layer at that place
/// (<see cref="FirstPersonControllerSystems"/>).
/// </summary>
/// <param name="name">The name of the surface: a footstep set of <see cref="ForestSoundBank"/>.</param>
[Component]
public struct FootstepSurface(StringName name)
{
    /// <summary>The name of the surface.</summary>
    public StringName Name = name;

    /// <summary>The footstep set for a terrain layer's tag (needles sound like leaf litter).</summary>
    public static string? OfLayer(string? tag) => tag switch
    {
        null or "" => null,
        "needles" => "leaves",
        _ => tag,
    };

    /// <summary>A solid of one box for each of the <paramref name="parts"/> of a model, a little inside them.</summary>
    /// <param name="parts">The bounds of the parts, in the model's space.</param>
    /// <param name="scale">The model's scale: bodies have none.</param>
    /// <param name="thinnest">No box is thinner than this, metres.</param>
    internal static Shape3D Boxes(IReadOnlyList<Aabb> parts, Vector3 scale, float thinnest)
    {
        var shapes = new Shape3D[parts.Count];
        var places = new Transform3D[parts.Count];
        for (var i = 0; i < parts.Count; i++)
        {
            shapes[i] = new BoxShape3D { Size = Vector3.Max(parts[i].Size * scale * 0.9f, new Vector3(thinnest)) };
            places[i] = Transform3D.FromTrs(parts[i].Center * scale, Quaternion.Identity, Vector3.One);
        }

        return new CompoundShape3D(shapes, places);
    }
}
