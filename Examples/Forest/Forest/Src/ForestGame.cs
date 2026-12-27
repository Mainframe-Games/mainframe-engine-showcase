using MainframeEngine;
using MainframeEngine.Ecs;

namespace Forest;

/// <summary>The Forest: its systems and what they share. A world resource.</summary>
/// <param name="tree">The tree it runs in.</param>
/// <param name="args">The game's own arguments (<see cref="ForestDev"/>).</param>
public sealed class ForestGame(SceneTree tree, IReadOnlyList<string> args)
{
    /// <summary>The tree: the window, the recorder and the scenes.</summary>
    public SceneTree Tree { get; } = tree;

    /// <summary>The game's own arguments.</summary>
    public IReadOnlyList<string> Args { get; } = args;

    /// <summary>What Forest.Desktop hands to <see cref="GameHost"/>.</summary>
    public static void Setup(GameSetup game)
    {
        AddTo(game.Tree, GameHost.UserArgs);
        if (GameHost.IsHeadless || game.Tree.Servers.Get<UiServer>() is null)
            return;
        InteractPromptSystems.Spawn(game.World);
        if (ForestDev.ShowsFps(GameHost.UserArgs))
            FpsHudSystems.Spawn(game.World);
    }

    /// <summary>The systems, and the resources they read.</summary>
    public static void AddTo(SceneTree tree, IReadOnlyList<string> args)
    {
        var world = tree.World;
        world.SetResource(new ForestGame(tree, args));
        world.SetResource(new Valley(tree, args));
        world.SetResource(new ForestDev(tree, args));
        world.SetResource(new ForestCameras(tree));
        world.SetResource(new PlayerControl { MayCapture = !args.Contains("--no-capture") });
        world.SetResource(new PlayerShapes());
        world.SetResource(new InteractPrompt());
        world.SetResource(new MouseLook());
        var motion = new MouseMotion();
        tree.Servers.Register(motion);
        world.SetResource(motion);
        world.SetResource<PauseMenu>(null!); // ForestDev adds it once the valley is there
        world.SetResource<WorldMap>(null!); // WorldMapSystems adds it in a land
        world.SetResource(new ForestMix(tree.Servers));
        world.SetResource(new BirdSongs());
        world.SetResource(new FootstepSounds());
        world.SetResource(new Woodcutting());
        world.SetResource(new Fishing());

        var schedules = tree.Schedules;
        MouseLookSystems.AddSystems(schedules);
        ForestValleySystems.AddSystems(schedules);
        LandSystems.AddSystems(schedules);
        UndergroundSystems.AddSystems(schedules);
        ForestAssetGallerySystems.AddSystems(schedules);
        ForestDevSystems.AddSystems(schedules);
        FirstPersonControllerSystems.AddSystems(schedules);
        CabinDoorSystems.AddSystems(schedules);
        CabinFire.AddSystems(schedules);
        CabinInteriorSystems.AddSystems(schedules);
        InteractPromptSystems.AddSystems(schedules);
        ForestCamerasSystems.AddSystems(schedules);
        FreeFlyCameraSystems.AddSystems(schedules);
        FpsHudSystems.AddSystems(schedules);
        PauseMenuSystems.AddSystems(schedules);
        WorldMapSystems.AddSystems(schedules);
        ForestAudioSystems.AddSystems(schedules);
        WindSoundSystems.AddSystems(schedules);
        BrookSoundSystems.AddSystems(schedules);
        ShoreSoundSystems.AddSystems(schedules);
        LandWaterSoundSystems.AddSystems(schedules);
        BirdSongsSystems.AddSystems(schedules);
        FootstepSoundsSystems.AddSystems(schedules);
        WoodcuttingSystems.AddSystems(schedules);
        FishingSystems.AddSystems(schedules);
    }
}
