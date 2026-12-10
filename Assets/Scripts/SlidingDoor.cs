using System.Collections.Generic;
using UnityEngine;

// Slides between a closed and an open position.
// Any pressed PressurePlate linked to it opens it. When all linked plates
// are released it slides back closed, unless closeWhenReleased is false.
public class SlidingDoor : MonoBehaviour
{
    [Header("Movement")]
    [Tooltip("World-space offset applied when open. (0,3,0) slides the door up.")]
    [SerializeField] private Vector3 openOffset = new Vector3(0f, 3f, 0f);

    [Tooltip("Units per second the door slides.")]
    [SerializeField] private float moveSpeed = 3f;

    [Tooltip("If false, the door stays open permanently once opened.")]
    [SerializeField] private bool closeWhenReleased = true;

    private Vector3 closedPosition;
    private Vector3 openPosition;
    private bool hasOpened;

    // Plates currently pressing this door. Any single one keeps it open.
    private readonly HashSet<PressurePlate> pressedPlates = new HashSet<PressurePlate>();

    // Buttons currently pressed. Any single one keeps it open.
    private readonly HashSet<HoldButton> pressedButtons = new HashSet<HoldButton>();

    public bool IsOpen => pressedPlates.Count > 0 || pressedButtons.Count > 0 || (!closeWhenReleased && hasOpened);

    private void Awake()
    {
        // Remember where the door starts and where it slides to.
        closedPosition = transform.position;
        openPosition = closedPosition + openOffset;
    }

    // Called by PressurePlate whenever its pressed state changes.
    public void SetPlatePressed(PressurePlate plate, bool pressed)
    {
        if (plate == null)
        {
            return;
        }

        if (pressed)
        {
            pressedPlates.Add(plate);
        }
        else
        {
            pressedPlates.Remove(plate);
        }
    }

    // Called by HoldButton whenever it is held or released.
    // A latched button stays "pressed" from the door's point of view.
    public void SetButtonHeld(HoldButton button, bool pressed)
    {
        if (button == null)
        {
            return;
        }

        if (pressed)
        {
            pressedButtons.Add(button);
        }
        else
        {
            pressedButtons.Remove(button);
        }
    }

    private void FixedUpdate()
    {
        bool shouldOpen = IsOpen;

        if (shouldOpen)
        {
            hasOpened = true;
        }

        // Slide toward the target at a constant speed.
        Vector3 target = shouldOpen ? openPosition : closedPosition;
        transform.position = Vector3.MoveTowards(
            transform.position,
            target,
            moveSpeed * Time.fixedDeltaTime);
    }

    private void OnDrawGizmosSelected()
    {
        // Show where the door ends up when open.
        Vector3 start = Application.isPlaying ? closedPosition : transform.position;
        Vector3 end = start + openOffset;

        Gizmos.color = Color.green;
        Gizmos.DrawWireSphere(end, 0.3f);
        Gizmos.DrawLine(start, end);
    }
}
