using MainframeEngine;

namespace Forest;

/// <summary>
/// The Forest's post-processing look as resource files (ADR 0169), referenced by the scene's environment and tuned in
/// edit mode: <see cref="ProfilePath"/> (a <see cref="PostProcessProfile"/>: tonemap, eye adaptation, glow, light shafts,
/// SSAO and the colour grade with <see cref="ForestGrade.LutPath"/>) and <see cref="LensPath"/> (a
/// <see cref="CameraAttributesPractical"/>: vignette and grain). The files are the source of truth, tuned in edit mode;
/// why their values are what they are is in docs/design/forest.md.
/// </summary>
public static class ForestLook
{
    /// <summary>The post-processing profile, relative to the project folder.</summary>
    public const string ProfilePath = "Assets/PostProcess/forest.mfres";

    /// <summary>The world's lens, relative to the project folder.</summary>
    public const string LensPath = "Assets/PostProcess/forest-lens.mfres";
}
