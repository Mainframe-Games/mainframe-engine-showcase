using MainframeEngine;
using MainframeEngine.Ecs;

namespace Neon;

/// <summary>
/// The apartment's front door. It never opens: the prompt always says "Locked" and <c>interact</c> only counts the try
/// and raises <see cref="Rattled"/> (a buzz and a panel message come with the apartment's art and audio). Its body is on
/// the world and interact layers.
/// </summary>
[Component]
public struct FrontDoor : ITag;

/// <summary>What was the signal Rattled: send it with an <see cref="EventWriter{T}"/>, read it with an <see cref="EventReader{T}"/>.</summary>
public readonly record struct FrontDoorRattled(Entity Source);

// 1.x: what else FrontDoor had. Port it, then delete this comment.
//
// /// <summary>How many times the player tried the door.</summary>
// public int Attempts { get; private set; }
//
// public string Verb => Verbs.Locked;
//
// public bool CanInteract => true;
//
// public void Interact()
// {
//     Attempts++;
//     Rattled?.Invoke();
// }
