using System.Numerics;
using MainframeEngine;
using MainframeEngine.Ecs;

namespace Neon;

/// <summary>Which of the <see cref="NeonRain"/>'s emitters an entity is.</summary>
public enum RainPart : byte
{
    Near,
    Far,
    Drips,
}

/// <summary>
/// The rain: three emitters of streaks. The near one follows the camera along X in
/// a box that starts at the balcony's edge (the ceiling's overhang covers the balcony up to z = 8.1), so it is dense just
/// past the railing and seen through the window wall but never falls indoors; a breeze pushes the drops away from the
/// building. The far one fills the view over the boulevard with longer streaks, and drips run off the overhang's edge.
/// </summary>
[Component]
public struct NeonRain
{
    /// <summary>Where the rain may start: past the overhang over the balcony (scene z).</summary>
    public const float StartZ = 8.3f;

    /// <summary>Past this (scene z) the eye is out on the balcony, right under the drips: they stop rather than fall through the view.</summary>
    public const float DripsEndZ = 6.2f;

    /// <summary>The default <see cref="RainDensity"/>: 1 is a downpour.</summary>
    public const float DefaultDensity = 0.3f;

    /// <summary>Which emitter this is.</summary>
    public RainPart Part;

    /// <summary>Spawns the three emitters under <paramref name="parent"/>.</summary>
    public static void Spawn(World world, Entity parent)
    {
        Add(RainPart.Near, default, Streaks(5000, 1.5f, new Vector3(14f, 0.5f, 9f), new Vector2(0.008f, 0.42f), 11f, 0.2f));
        Add(RainPart.Far, default, Streaks(9000, 2.4f, new Vector3(70f, 1f, 60f), new Vector2(0.012f, 0.62f), 13f, 0.1f));
        var drips = Streaks(160, 0.9f, new Vector3(7f, 0.02f, 0.03f), new Vector2(0.006f, 0.1f), 2f, 0.3f);
        drips.ProcessMaterial!.Gravity = ParticleProcessMaterial.DefaultGravity3D;
        drips.ProcessMaterial.Direction = -Vector3.UnitY;
        Add(RainPart.Drips, new Vector3(0f, 6.0f, 8.08f), drips);

        void Add(RainPart part, Vector3 place, ParticleEffect3D effect) =>
            world.Spawn(new LocalTransform(place), default(GlobalTransform), new Parent(parent), new NeonRain { Part = part }, new ParticleEmitter3D(ResourceHandle.Of(effect)));
    }

    private static ParticleEffect3D Streaks(int amount, float lifetime, Vector3 box, Vector2 size, float speed, float alpha)
    {
        return new ParticleEffect3D
        {
            Amount = amount,
            Lifetime = lifetime,
            Preprocess = lifetime,
            DrawOrder = ParticleDrawOrder.Index,
            VisibilityAabb = new Aabb(new Vector3(-box.X - 4f, -speed * lifetime - 4f, -box.Z - 4f), new Vector3(box.X + 4f, 4f, box.Z + 8f)),
            DrawPass1 = new QuadMesh { Size = size },
            MaterialOverride = new StandardMaterial3D
            {
                ShadingMode = ShadingMode.Unshaded,
                Transparency = AlphaMode.Blend,
                VertexColorUseAsAlbedo = true,
                BillboardMode = BillboardMode.Particles,
            },
            ProcessMaterial = new ParticleProcessMaterial
            {
                EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box,
                EmissionBoxExtents = box,
                Direction = Vector3.Normalize(new Vector3(0.05f, -1f, 0.1f)),
                Spread = 1.5f,
                InitialVelocityMin = speed * 0.9f,
                InitialVelocityMax = speed * 1.1f,
                Gravity = new Vector3(0f, -2f, 0.4f),
                Color = new Vector4(0.62f, 0.66f, 0.85f, alpha),
                ParticleFlagAlignY = true,
            },
        };
    }
}

/// <summary>The share of the rain's drops that fall, 0 (dry) to 1 (a downpour); a light rain by default, so the city reads through it. A world resource (the menu's Rain slider).</summary>
public struct RainDensity()
{
    /// <summary>The share.</summary>
    public float Value { readonly get; set => field = Math.Clamp(value, 0f, 1f); } = NeonRain.DefaultDensity;
}

/// <summary>Has the <see cref="NeonRain"/> follow the camera. Allocation-free.</summary>
public static partial class NeonRainSystems
{
    [System]
    private static void Follow(in NeonRain rain, ref LocalTransform place, ref ParticleEmitter3D drops, Res<SceneView> view, Res<RainDensity> density)
    {
        var eye = view.Value.HasCamera ? view.Value.Position : Vector3.Zero;
        var share = density.Value.Value;
        switch (rain.Part)
        {
            case RainPart.Near:
                place.Translation = new Vector3(eye.X, eye.Y + 8f, NeonRain.StartZ + 9f);
                break;
            case RainPart.Far:
                place.Translation = new Vector3(eye.X, eye.Y + 18f, NeonRain.StartZ + 25f + 60f);
                break;
            default:
                drops.AmountRatio = MathF.Min(share * 2f, 1f);
                drops.Emitting = share > 0f && eye.Z < NeonRain.DripsEndZ;
                return;
        }

        drops.AmountRatio = share;
        drops.Emitting = share > 0f;
    }
}
