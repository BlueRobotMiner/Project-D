using UnityEngine;

// A graybox button / lever the player uses with E.
// Two modes, chosen in the inspector:
//   Stays Open Once Pressed = ON  -> a normal button: one press latches it open.
//   Stays Open Once Pressed = OFF -> a hold button: open only while E is held
//                                    (e.g. keeping a bridge extended).
// Linked SlidingDoors open while the button counts as pressed.
// Needs a Collider on this object (the E raycast has to hit it).
public class HoldButton : MonoBehaviour, IInteractable, IHoldInteractable
{
    [Header("Behaviour")]
    [Tooltip("ON: stays open after the first press (normal button). " +
             "OFF: open only while E is held (hold button / bridge).")]
    [SerializeField] private bool staysOpenOncePressed = false;

    [Header("Linked")]
    [Tooltip("Doors that open while this button is pressed.")]
    [SerializeField] private SlidingDoor[] doors;

    [Header("Feedback")]
    [SerializeField] private Color idleColor = new Color(0.75f, 0.2f, 0.2f);
    [SerializeField] private Color pressedColor = new Color(0.2f, 1f, 0.4f);

    private Renderer buttonRenderer;

    private bool held;    // E is currently down on this button
    private bool latched; // normal-button mode: pressed once, stays on

    // Read by doors and (later) by echoed presses.
    public bool IsPressed => latched || held;

    private void Awake()
    {
        // The E raycast needs something to hit, so make sure there's a collider.
        if (GetComponent<Collider>() == null)
        {
            gameObject.AddComponent<BoxCollider>();
            Debug.LogWarning("HoldButton had no Collider; added a BoxCollider automatically.");
        }

        buttonRenderer = GetComponent<Renderer>();
        Tint(idleColor);
    }

    // --- IInteractable: the one-frame press when E goes down ---
    public void Interact(GameObject interactor)
    {
        // Hold-mode buttons ignore the tap; their state comes from SetHeld.
        if (!staysOpenOncePressed)
        {
            return;
        }

        latched = true;
        Apply();
    }

    // --- IHoldInteractable: true while E is held, false on release ---
    public void SetHeld(GameObject interactor, bool value)
    {
        held = value;
        Apply();
    }

    // Push the current state to the renderer and the doors.
    private void Apply()
    {
        bool open = IsPressed;

        Tint(open ? pressedColor : idleColor);

        if (doors == null)
        {
            return;
        }

        foreach (SlidingDoor door in doors)
        {
            if (door != null)
            {
                door.SetButtonHeld(this, open);
            }
        }
    }

    private void Tint(Color color)
    {
        if (buttonRenderer == null)
        {
            return;
        }

        // Same trick as the pressure plate: no new material instance.
        MaterialPropertyBlock block = new MaterialPropertyBlock();
        block.SetColor("_BaseColor", color);
        block.SetColor("_Color", color);
        buttonRenderer.SetPropertyBlock(block);
    }

    // If the button is disabled mid-hold (scene unload, disabled object),
    // let go so a door can never stay stuck open because of it.
    private void OnDisable()
    {
        if (!held)
        {
            return;
        }

        held = false;
        Apply();
    }
}
