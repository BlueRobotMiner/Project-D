using UnityEngine;

// Simple elevated third-person follow camera for the Temporal Echo graybox.
// It keeps a fixed world-space offset from the player and smoothly catches up,
// matching the GDD's "fixed angle" camera (no orbit / mouse look yet).
public class FollowCamera : MonoBehaviour
{
    [Header("Target")]
    [Tooltip("The player transform to follow. Leave empty to auto-find a PlayerController.")]
    [SerializeField] private Transform target;

    [Header("Framing")]
    [Tooltip("World-space offset from the player. (0, 6, -8) = 6m up, 8m behind.")]
    [SerializeField] private Vector3 offset = new Vector3(0f, 6f, -8f);

    [Tooltip("Height above the player's feet that the camera looks at.")]
    [SerializeField] private float lookHeight = 1f;

    [Header("Smoothing")]
    [Tooltip("Approximate seconds to catch up. 0 = rigid, higher = floatier.")]
    [SerializeField] private float smoothTime = 0.12f;

    // SmoothDamp needs a persistent velocity reference; we keep it between frames.
    private Vector3 followVelocity;

    private void Start()
    {
        // If no target was assigned in the Inspector, find the player automatically.
        if (target == null)
        {
            PlayerController player = FindObjectOfType<PlayerController>();
            if (player != null)
            {
                target = player.transform;
            }
        }

        // Snap to the correct spot on the first frame so the camera
        // doesn't visibly slide in from its old scene position.
        if (target != null)
        {
            transform.position = target.position + offset;
            transform.LookAt(target.position + Vector3.up * lookHeight);
        }
    }

    private void LateUpdate()
    {
        if (target == null)
        {
            return; // Nothing to follow (player missing or destroyed).
        }

        // Desired camera position = player position plus the fixed offset.
        Vector3 desiredPosition = target.position + offset;

        // SmoothDamp eases the camera toward the target without overshooting.
        transform.position = Vector3.SmoothDamp(
            transform.position,
            desiredPosition,
            ref followVelocity,
            smoothTime);

        // Always look at the player's upper body so they stay centered.
        transform.LookAt(target.position + Vector3.up * lookHeight);
    }
}
