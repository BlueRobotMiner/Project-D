using UnityEngine;

// Anything the player can press E on should implement this interface.
// Examples later: pressure plates, door buttons, levers, the exit portal.
public interface IInteractable
{
    // 'interactor' is the player GameObject, so objects can tell
    // who triggered them (useful once Ghost Echoes can interact too).
    void Interact(GameObject interactor);
}
