using MainframeEngine;
using MainframeEngine.Ecs;

namespace Forest;

/// <summary>
/// The interaction hint under the crosshair's place (<c>Assets/UI/prompt.rml</c>): the key and what it does ("E  Open"), shown while something usable is in reach.
/// A world resource; <see cref="InteractPromptSystems"/> writes it to the entity that has <see cref="InteractPage"/>.
/// </summary>
public struct InteractPrompt()
{
    public static readonly StringName Open = "Open";
    public static readonly StringName Close = "Close";

    /// <summary>Whether the prompt is up.</summary>
    public bool Shown;

    /// <summary>The verb shown next to the key.</summary>
    public StringName Verb = Open;
}

/// <summary>Marks the entity with the prompt's <see cref="UiPage"/>.</summary>
public struct InteractPage : ITag;

/// <summary>Shows the <see cref="InteractPrompt"/>.</summary>
public static partial class InteractPromptSystems
{
    /// <summary>Spawns the prompt's page.</summary>
    public static Entity Spawn(World world) =>
        world.Spawn(new UiPage("Assets/UI/prompt.rml") { Layer = 20, AutoFocus = false }, default(InteractPage));

    [System]
    [With(typeof(InteractPage))]
    [After(typeof(CabinDoorSystems), "Use")]
    private static void Show(Entity page, Res<InteractPrompt> prompt, Res<InputState> input, ResMut<UiPages> pages)
    {
        var values = pages.Value[page];
        values.Set("shown", prompt.Value.Shown);
        values.Set("verb", prompt.Value.Verb.Value);
        values.Set("key", prompt.Value.Shown ? KeyOf(input.Value) : values.Get("key", "E"));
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
