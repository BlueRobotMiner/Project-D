using UnityEngine;

// Anything the player can HOLD E on (buttons, levers, bridges).
// Kept separate from IInteractable so an object can support one or both:
//   IInteractable     -> a single press ("tap")
//   IHoldInteractable -> held for as long as E is down
// Ghost Echoes will replay this later, exactly like a live player.
public interface IHoldInteractable
{
    // interactor = the player GameObject.
    // held = true on E down, false on E up (or when the player loses control).
    void SetHeld(GameObject interactor, bool held);
}
