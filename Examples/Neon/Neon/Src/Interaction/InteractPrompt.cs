using MainframeEngine;
using MainframeEngine.Ecs;

namespace Neon;

/// <summary>
/// Marks the entity with the interaction hint (<c>Assets/UI/prompt.rml</c>): the key and what it does to the <see cref="Interactor.Target"/> ("E  Open"), shown while there is one.
/// </summary>
public struct InteractPage : ITag;

/// <summary>Shows the hint.</summary>
public static partial class InteractPromptSystems
{
    /// <summary>Spawns the hint's page.</summary>
    public static Entity Spawn(World world) => world.Spawn(new UiPage("Assets/UI/prompt.rml") { Layer = 20, AutoFocus = false }, default(InteractPage));

    [System]
    [With(typeof(InteractPage))]
    [After(typeof(InteractorSystems), "Reach")]
    private static void Show(Entity page, Res<Interactor> interactor, Res<InputState> input, ResMut<UiPages> pages)
    {
        var values = pages.Value[page];
        var shown = !interactor.Value.Target.IsNull;
        values.Set("shown", shown);
        values.Set("verb", interactor.Value.Verb.Value);
        values.Set("key", shown ? KeyOf(input.Value) : values.Get("key", "E"));
    }

    /// <summary>The interact action's first keyboard key, as the player bound it.</summary>
    private static string KeyOf(InputState input)
    {
        if (input.Map.GetAction("interact") is { } action)
            foreach (var binding in action.Bindings)
                if (binding.Kind == InputBindingKind.Key)
                    return binding.DisplayName();
        return "E";
    }
}
