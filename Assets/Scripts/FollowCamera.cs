using UnityEngine;

// Elevated third-person follow camera for the Temporal Echo graybox.
// It orbits behind the player's current facing (driven by mouse look) at a
// fixed distance/height and smoothly catches up, like a natural TPS camera.
public class FollowCamera : MonoBehaviour
{
    [Header("Target")]
    [Tooltip("The player transform to follow. Leave empty to auto-find a PlayerController.")]
    [SerializeField] private Transform target;

    [Header("Framing")]
    [Tooltip("How far behind the player the camera sits (meters).")]
    [SerializeField] private float distance = 8f;

    [Tooltip("How high above the player the camera sits (meters).")]
    [SerializeField] private float height = 6f;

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
            transform.position = GetDesiredPosition();
            transform.LookAt(target.position + Vector3.up * lookHeight);
        }
    }

    private void LateUpdate()
    {
        if (target == null)
        {
            return; // Nothing to follow (player missing or destroyed).
        }

        // Desired spot rotates with the player, so the camera always
        // orbits around to stay behind their current facing direction.
        Vector3 desiredPosition = GetDesiredPosition();

        // SmoothDamp eases the camera toward the target without overshooting.
        transform.position = Vector3.SmoothDamp(
            transform.position,
            desiredPosition,
            ref followVelocity,
            smoothTime);

        // Always look at the player's upper body so they stay centered.
        transform.LookAt(target.position + Vector3.up * lookHeight);
    }

    // Player-relative position: behind and above, using the player's rotation.
    private Vector3 GetDesiredPosition()
    {
        // Local offset is (0, height, -distance): up and behind.
        Vector3 localOffset = new Vector3(0f, height, -distance);
        return target.position + target.rotation * localOffset;
    }

    // Used during a rewind so the camera stays glued to the reversing player.
    public void SnapToTarget()
    {
        if (target == null)
        {
            return;
        }

        transform.position = GetDesiredPosition();
        transform.LookAt(target.position + Vector3.up * lookHeight);

        // Kill leftover smoothing so the next frame doesn't drift.
        followVelocity = Vector3.zero;
    }
}
