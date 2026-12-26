using System.Numerics;
using MainframeEngine;
using MainframeEngine.Ecs;

namespace Forest;

/// <summary>
/// A cave or a mine: the light of the sky does not reach far into it. On the entity of its model, whose way in is at Z = 0 and goes along −Z. While the camera is inside, the ambient light
/// and the haze of the <see cref="SceneEnvironment"/> sink with the metres from the mouth.
/// </summary>
[Component]
public struct Underground()
{
    /// <summary>Metres from the mouth to the farthest end.</summary>
    public float Depth = 30f;

    /// <summary>Metres from the mouth where it is as dark as it gets.</summary>
    public float DarkAfter = 24f;

    /// <summary>The share of the sky's light that is left there, on top of what the rock's own shader takes away.</summary>
    public float AmbientLeft = 0.2f;

    /// <summary>How far the camera is in the dark, 0 to 1.</summary>
    public float Darkness;

    /// <summary>The environment's values outside, noted when the camera came in.</summary>
    public float AmbientOutside, FogOutside;

    /// <summary>What the bounced light is multiplied with now.</summary>
    public float Bounced = 1f;
}

/// <summary>The torch that the player carries: on the entity of its light, which is attached to the camera.</summary>
public struct Torch : ITag;

/// <summary>Makes it dark in the <see cref="Underground"/>, and switches the <see cref="Torch"/>.</summary>
public static partial class UndergroundSystems
{
    private const float TorchEnergy = 5f;

    [System]
    private static void Darken(ref Underground cave, in GlobalTransform place, Res<SceneView> view, Res<Terrains> ground, ResMut<SceneEnvironment> environment)
    {
        if (!view.Value.HasCamera || environment.Value is null || place == default)
            return;
        var eye = view.Value.Position;
        var own = place.ToTransform3D().AffineInverse().TransformPoint(eye);
        var inside = own.Z < 0f && own.Z > -cave.Depth - 5f && MathF.Abs(own.X) < 60f && ground.Value.TryGetHeight(eye.X, eye.Z, out var height) && height > eye.Y + 0.5f;
        var darkness = inside ? ValleyNoise.SmoothStep(1f, cave.DarkAfter, -own.Z) : 0f;
        if (darkness == cave.Darkness)
            return;
        if (cave.Darkness == 0f)
            (cave.AmbientOutside, cave.FogOutside) = (environment.Value.AmbientEnergy, environment.Value.VolumetricFogDensity);
        cave.Darkness = darkness;
        environment.Value.AmbientEnergy = cave.AmbientOutside * float.Lerp(1f, cave.AmbientLeft, darkness);
        environment.Value.VolumetricFogDensity = cave.FogOutside * float.Lerp(1f, 0.1f, darkness);
    }

    /// <summary>The bounced light takes some of the sky's through the hill.</summary>
    [System]
    [After(typeof(UndergroundSystems), nameof(Darken))]
    private static void DarkenBounced(World world)
    {
        foreach (var chunk in world.Query<Underground>())
            foreach (ref var cave in chunk.Column<Underground>())
            {
                var share = float.Lerp(1f, 0.1f, cave.Darkness);
                if (share == cave.Bounced)
                    continue;
                foreach (var lights in world.Query<VoxelGi>())
                    foreach (ref var light in lights.Column<VoxelGi>())
                        light.Energy *= share / cave.Bounced;
                cave.Bounced = share;
            }
    }

    /// <summary>Gives the player a torch, once there is a player.</summary>
    [System]
    private static void Give(World world)
    {
        foreach (var chunk in world.Query<Torch>())
            return;
        Entity camera = default;
        foreach (var chunk in world.Query<Walker>())
            camera = chunk.ReadColumn<Walker>()[0].Camera;
        if (!camera.IsNull)
            world.Spawn(new LocalTransform(new Vector3(0.22f, -0.2f, 0.05f)), default(GlobalTransform), new Parent(camera), default(Torch),
                new SpotLightSource { Color = new Vector3(1f, 0.93f, 0.8f), Energy = 0f, Range = 38f, InnerConeAngle = 12f, OuterConeAngle = 30f, Shadow = new LightShadow { Casts = true } });
    }

    [System]
    [With(typeof(Torch))]
    private static void Switch(ref SpotLightSource light, Res<InputState> input, Res<PlayerControl> control)
    {
        if (control.Value.Enabled && input.Value.IsActionJustPressed("torch"))
            light.Energy = light.Energy > 0f ? 0f : TorchEnergy;
    }
}
