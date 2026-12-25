using System.Numerics;
using MainframeEngine;
using MainframeEngine.Ecs;

namespace Neon;

/// <summary>
/// The player's hand, a world resource: one ray per frame from the camera, <see cref="Reach"/> metres along the view, against <see cref="NeonLayers.World"/> (walls hide what is
/// behind them) and <see cref="NeonLayers.Interact"/>. The <see cref="Interactable"/> it finds is <see cref="Target"/>, and <c>interact</c> uses it.
/// </summary>
public struct Interactor()
{
    /// <summary>How far the player reaches from the eyes, metres.</summary>
    public float Reach = 2.2f;

    /// <summary>The layers the ray tests.</summary>
    public uint Mask = NeonLayers.World | NeonLayers.Interact;

    /// <summary>What the player is looking at within reach; null when nothing usable is.</summary>
    public Entity Target;

    /// <summary>What <c>interact</c> would do to it.</summary>
    public StringName Verb;

    /// <summary>How often the player used something.</summary>
    public int Uses;
}

/// <summary>Finds what the player looks at, and uses it.</summary>
public static partial class InteractorSystems
{
    [System]
    [After(typeof(FirstPersonControllerSystems), "Look")]
    private static void Reach(Entity player, in Walker walker, Lookup<GlobalTransform> places, Lookup<Parent> parents, Lookup<Interactable> usable, ResMut<PhysicsDirectSpaceState3D> space,
        ResMut<Interactor> interactor, Res<PlayerControl> control, Res<InputState> input, EventWriter<Used> used)
    {
        ref var hand = ref interactor.Value;
        hand.Target = default;
        if (!control.Value.Enabled || walker.Locked || !places.TryGet(walker.Camera, out var camera) || Places.Forward(camera) is var forward && forward == Vector3.Zero)
            return;
        if (!space.Value.RayCast(camera.Translation, camera.Translation + forward * hand.Reach, out var hit, hand.Mask, player))
            return;
        for (var entity = hit.Entity; !entity.IsNull; entity = parents.TryGet(entity, out var parent) ? parent.Value : default)
        {
            if (!usable.TryGet(entity, out var thing))
                continue;
            (hand.Target, hand.Verb) = (entity, thing.Verb);
            break;
        }

        if (hand.Target.IsNull || !input.Value.IsActionJustPressed("interact"))
            return;
        used.Send(new Used(hand.Target, player));
        hand.Uses++;
    }
}
