using MainframeEngine;
using MainframeEngine.Ecs;

namespace Forest;

/// <summary>Where the game starts: GameHost calls <see cref="Setup"/> once, when the first scene is there. <c>mfe upgrade --to 2.0</c> made it.</summary>
public static class UpgradedGame
{
    public static void Setup(GameSetup game)
    {
        AmbienceAudioSystems.AddSystems(game.Schedules);
        BirdSongsSystems.AddSystems(game.Schedules);
        CabinDoorSystems.AddSystems(game.Schedules);
        CabinFireSystems.AddSystems(game.Schedules);
        CabinInteriorSystems.AddSystems(game.Schedules);
        FirstPersonControllerSystems.AddSystems(game.Schedules);
        FootstepAudioSystems.AddSystems(game.Schedules);
        ForestAssetGallerySystems.AddSystems(game.Schedules);
        ForestAudioSystems.AddSystems(game.Schedules);
        ForestCamerasSystems.AddSystems(game.Schedules);
        ForestDevSystems.AddSystems(game.Schedules);
        ForestValleySystems.AddSystems(game.Schedules);
        FpsHudSystems.AddSystems(game.Schedules);
        FreeFlyCameraSystems.AddSystems(game.Schedules);
        InteractPromptSystems.AddSystems(game.Schedules);
        PauseMenuSystems.AddSystems(game.Schedules);
        StreamAudioSystems.AddSystems(game.Schedules);
        game.World.Spawn(new ForestDev()); // the autoload Dev
    }
}
