using MainframeEngine;
using MainframeEngine.Ecs;

namespace Neon;

/// <summary>Where the game starts: GameHost calls <see cref="Setup"/> once, when the first scene is there. <c>mfe upgrade --to 2.0</c> made it.</summary>
public static class UpgradedGame
{
    public static void Setup(GameSetup game)
    {
        ApplianceSystems.AddSystems(game.Schedules);
        BlindsSystems.AddSystems(game.Schedules);
        ChairSystems.AddSystems(game.Schedules);
        CityTrafficSystems.AddSystems(game.Schedules);
        ComputerRigSystems.AddSystems(game.Schedules);
        DoorBaseSystems.AddSystems(game.Schedules);
        FallSafetySystems.AddSystems(game.Schedules);
        FirstPersonControllerSystems.AddSystems(game.Schedules);
        GraphPanelSystems.AddSystems(game.Schedules);
        HexPanelSystems.AddSystems(game.Schedules);
        InteractPromptSystems.AddSystems(game.Schedules);
        InteractorSystems.AddSystems(game.Schedules);
        LightSwitchSystems.AddSystems(game.Schedules);
        MapPanelSystems.AddSystems(game.Schedules);
        NeonApartmentSystems.AddSystems(game.Schedules);
        NeonAudioSystems.AddSystems(game.Schedules);
        NeonCitySystems.AddSystems(game.Schedules);
        NeonFootstepAudioSystems.AddSystems(game.Schedules);
        NeonFpsSystems.AddSystems(game.Schedules);
        NeonMenuSystems.AddSystems(game.Schedules);
        NeonMusicPlayerSystems.AddSystems(game.Schedules);
        NeonPauseSystems.AddSystems(game.Schedules);
        NeonRainSystems.AddSystems(game.Schedules);
        NeonResidentSystems.AddSystems(game.Schedules);
        ShowerSystems.AddSystems(game.Schedules);
        StatusPanelSystems.AddSystems(game.Schedules);
        TapSystems.AddSystems(game.Schedules);
        TerminalPanelSystems.AddSystems(game.Schedules);
        TvFeedSystems.AddSystems(game.Schedules);
    }
}
