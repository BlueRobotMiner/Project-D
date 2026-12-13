using System.Collections.Generic;
using UnityEngine;

// Slides between a closed and an open position.
// Any pressed PressurePlate linked to it opens it. When all linked plates
// are released it slides back closed, unless closeWhenReleased is false.
// Require Multiple Plates turns it into a two-body puzzle: the door only
// opens while Plates Required plates are held at once.
//
// Double door: assign Second Panel and give it the mirrored offset. Both
// halves then slide on the same schedule, one left and one right.
public class SlidingDoor : MonoBehaviour
{
    [Header("Movement")]
    [Tooltip("World-space offset applied when open. (0,3,0) slides the door up.")]
    [SerializeField] private Vector3 openOffset = new Vector3(0f, 3f, 0f);

    [Tooltip("Units per second the door slides.")]
    [SerializeField] private float moveSpeed = 3f;

    [Tooltip("If false, the door stays open permanently once opened.")]
    [SerializeField] private bool closeWhenReleased = true;

    [Header("Double Door")]
    [Tooltip("Optional second half. Leave empty for a single door. " +
             "Put this component on one panel and drag the other one here.")]
    [SerializeField] private Transform secondPanel;

    [Tooltip("World-space offset for the second panel. Mirror the first one, " +
             "e.g. Open Offset (-2,0,0) and this (2,0,0), so both halves move " +
             "the same distance and stay in sync.")]
    [SerializeField] private Vector3 secondOpenOffset = new Vector3(0f, 3f, 0f);

    [Header("Unlock Requirement")]
    [Tooltip("OFF: any linked plate or button opens the door. " +
             "ON: the door only opens once Plates Required plates are held at the same time.")]
    [SerializeField] private bool requireMultiplePlates = false;

    [Tooltip("How many linked plates must be pressed together. Two plates means two " +
             "separate occupants, one of them usually an echo.")]
    [SerializeField] private int platesRequired = 2;

    private Vector3 closedPosition;
    private Vector3 openPosition;
    private Vector3 secondClosedPosition;
    private Vector3 secondOpenPosition;
    private bool hasOpened;

    // Plates currently pressing this door. Any single one keeps it open.
    private readonly HashSet<PressurePlate> pressedPlates = new HashSet<PressurePlate>();

    // Buttons currently pressed. Any single one keeps it open.
    private readonly HashSet<HoldButton> pressedButtons = new HashSet<HoldButton>();

    // Plates pressing this door right now.
    public int PressedPlateCount => pressedPlates.Count;

    // One plate (the old behaviour), the two-plate requirement, or a latched open.
    public bool IsOpen
    {
        get
        {
            // Already unlocked and not allowed to close again.
            if (!closeWhenReleased && hasOpened)
            {
                return true;
            }

            if (requireMultiplePlates)
            {
                // Every required plate must be held at the same time, so the
                // player needs a second body - normally a frozen echo.
                return pressedPlates.Count >= Mathf.Max(1, platesRequired);
            }

            return pressedPlates.Count > 0 || pressedButtons.Count > 0;
        }
    }

    private void Awake()
    {
        // Remember where the door starts and where it slides to.
        closedPosition = transform.position;
        openPosition = closedPosition + openOffset;

        // Second half of a double door, if one was assigned.
        if (secondPanel != null)
        {
            secondClosedPosition = secondPanel.position;
            secondOpenPosition = secondClosedPosition + secondOpenOffset;

            // A child would be moved by BOTH the door and its own offset,
            // which makes the halves drift apart.
            if (secondPanel.IsChildOf(transform))
            {
                Debug.LogWarning("SlidingDoor: Second Panel is a child of this object. " +
                                 "Make it a sibling so both halves slide their own way.");
            }
        }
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

        // Second half slides out of the way at the same speed.
        if (secondPanel != null)
        {
            Vector3 secondTarget = shouldOpen ? secondOpenPosition : secondClosedPosition;
            secondPanel.position = Vector3.MoveTowards(
                secondPanel.position,
                secondTarget,
                moveSpeed * Time.fixedDeltaTime);
        }
    }

    private void OnDrawGizmosSelected()
    {
        // Show where the door ends up when open.
        Vector3 start = Application.isPlaying ? closedPosition : transform.position;
        Vector3 end = start + openOffset;

        Gizmos.color = Color.green;
        Gizmos.DrawWireSphere(end, 0.3f);
        Gizmos.DrawLine(start, end);

        // Second half, so a mirrored pair is easy to line up.
        if (secondPanel != null)
        {
            Vector3 secondStart = Application.isPlaying ? secondClosedPosition : secondPanel.position;
            Vector3 secondEnd = secondStart + secondOpenOffset;

            Gizmos.color = Color.cyan;
            Gizmos.DrawWireSphere(secondEnd, 0.3f);
            Gizmos.DrawLine(secondStart, secondEnd);
        }
    }
}
