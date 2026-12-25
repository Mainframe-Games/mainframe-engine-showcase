
namespace Forest;

/// <summary>
/// The Forest's main scene, <c>Assets/Scenes/forest.mfscene</c>: the morning sun, the environment (physical sky, sky lighting, valley fog, wind), the
/// <see cref="ForestValley"/> (made when it is opened), its light probes, the <see cref="FirstPersonController"/> at the trailhead and <see cref="ForestAudio"/>. The file is
/// the source: edit it, by hand or in edit mode. Why its numbers are what they are is in docs/design/forest.md.
/// </summary>
public static class ForestScene
{
    public const string Id = "forest";

    /// <summary>The scene file, relative to the project folder.</summary>
    public const string Path = "Assets/Scenes/forest.mfscene";

    /// <summary>
    /// The valley's baked light probes (ADR 0170), relative to the project folder: a <see cref="LightProbeData"/> and its
    /// <c>.mfprobes</c> file (LFS), written by <c>--bake-lighting</c> (or the editor's Bake Lighting) next to the scene.
    /// </summary>
    public const string ProbesPath = "Assets/Scenes/forest-lighting.mfres";
}
