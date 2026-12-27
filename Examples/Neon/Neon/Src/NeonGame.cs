using MainframeEngine;
using MainframeEngine.Ecs;

namespace Neon;

/// <summary>Neon: its systems and what they share. A world resource.</summary>
/// <param name="tree">The tree it runs in.</param>
/// <param name="args">The game's own arguments (<see cref="NeonDev"/>).</param>
public sealed class NeonGame(SceneTree tree, IReadOnlyList<string> args)
{
    /// <summary>The tree: the window, the recorder and the scenes.</summary>
    public SceneTree Tree { get; } = tree;

    /// <summary>The game's own arguments.</summary>
    public IReadOnlyList<string> Args { get; } = args;

    /// <summary>What is typed at the computer.</summary>
    public Keyboard Keyboard { get; } = new();

    /// <summary>What Neon.Desktop hands to <see cref="GameHost"/>.</summary>
    public static void Setup(GameSetup game)
    {
        AddTo(game.Tree, GameHost.UserArgs);
        if (GameHost.IsHeadless || game.Tree.Servers.Get<UiServer>() is null)
            return;
        InteractPromptSystems.Spawn(game.World);
        FpsHudSystems.Spawn(game.World, GameHost.UserArgs.Contains("--show-fps"));
    }

    /// <summary>The systems, and the resources they read.</summary>
    public static void AddTo(SceneTree tree, IReadOnlyList<string> args)
    {
        var world = tree.World;
        var game = new NeonGame(tree, args);
        tree.Servers.Register(game.Keyboard);
        world.SetResource(game);
        world.SetResource(new NeonDev(tree, args));
        world.SetResource(new PlayerControl { MayCapture = !args.Contains("--no-capture") });
        world.SetResource(new PlayerShapes());
        world.SetResource(new MouseLook());
        var motion = new MouseMotion();
        tree.Servers.Register(motion);
        world.SetResource(motion);
        world.SetResource(new Interactor());
        world.SetResource(new RainDensity());
        world.SetResource(new FootstepSounds());
        world.SetResource(new NeonStereo());

        // There once the scene is.
        world.SetResource<City>(null!);
        world.SetResource<CityTraffic>(null!);
        world.SetResource<Apartment>(null!);
        world.SetResource<TvFeed>(null!);
        world.SetResource<Computer>(null!);
        world.SetResource<Soundscape>(null!);
        world.SetResource<NeonMenu>(null!);

        var schedules = tree.Schedules;
        PathFollowers.AddSystems(schedules);
        MouseLookSystems.AddSystems(schedules);
        CitySystems.AddSystems(schedules);
        CityTrafficSystems.AddSystems(schedules);
        NeonRainSystems.AddSystems(schedules);
        ApartmentSystems.AddSystems(schedules);
        NeonDevSystems.AddSystems(schedules);
        FirstPersonControllerSystems.AddSystems(schedules);
        FallSafetySystems.AddSystems(schedules);
        InteractorSystems.AddSystems(schedules);
        InteractPromptSystems.AddSystems(schedules);
        DoorSystems.AddSystems(schedules);
        ApplianceSystems.AddSystems(schedules);
        LightSwitchSystems.AddSystems(schedules);
        ShowerSystems.AddSystems(schedules);
        MediaSystems.AddSystems(schedules);
        BlindsSystems.AddSystems(schedules);
        ChairSystems.AddSystems(schedules);
        TvFeedSystems.AddSystems(schedules);
        ComputerSystems.AddSystems(schedules);
        NeonAudioSystems.AddSystems(schedules);
        FootstepSoundsSystems.AddSystems(schedules);
        NeonStereoSystems.AddSystems(schedules);
        FpsHudSystems.AddSystems(schedules);
        NeonMenuSystems.AddSystems(schedules);
    }
}
