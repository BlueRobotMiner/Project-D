using UnityEngine;

// Over-the-shoulder third-person camera.
// - Mouse X (handled by PlayerController) turns the player and camera.
// - Mouse Y pitches the camera up/down for FPS-style aiming.
// - V swaps the camera between the right and left shoulder.
public class FollowCamera : MonoBehaviour
{
    [Header("Target")]
    [Tooltip("The player transform. Leave empty to auto-find a PlayerController.")]
    [SerializeField] private Transform target;

    [Header("Framing")]
    [Tooltip("How far behind the player the camera sits (meters).")]
    [SerializeField] private float distance = 4f;

    [Tooltip("Camera height above the player's feet.")]
    [SerializeField] private float pivotHeight = 1.6f;

    [Tooltip("How far right of the player's centerline the camera sits.")]
    [SerializeField] private float shoulderOffset = 0.8f;

    [Tooltip("How fast the camera slides between shoulders (units/sec).")]
    [SerializeField] private float shoulderSwapSpeed = 8f;

    [Header("Look")]
    [Tooltip("Mouse Y sensitivity for aiming up/down. Match PlayerController's mouse sensitivity for a natural feel.")]
    [SerializeField] private float pitchSensitivity = 2f;

    [Tooltip("Starting pitch. Positive looks slightly down.")]
    [SerializeField] private float startPitch = 10f;

    [Tooltip("Lowest pitch (looking up). Unity negative X = up.")]
    [SerializeField] private float minPitch = -75f;

    [Tooltip("Highest pitch (looking down).")]
    [SerializeField] private float maxPitch = 75f;

    [Tooltip("Key that swaps the camera between the right and left shoulder.")]
    [SerializeField] private KeyCode shoulderSwapKey = KeyCode.V;

    private float pitch;
    private bool rightShoulder = true;
    private float currentShoulderOffset;

    private void Start()
    {
        // Auto-find the player if the field was left empty.
        if (target == null)
        {
            PlayerController player = FindObjectOfType<PlayerController>();
            if (player != null)
            {
                target = player.transform;
            }
        }

        pitch = startPitch;
        currentShoulderOffset = shoulderOffset;

        // Place the camera correctly on the first frame.
        SnapToTarget();
    }

    private void Update()
    {
        if (target == null)
        {
            return;
        }

        // V swaps shoulders.
        if (Input.GetKeyDown(shoulderSwapKey))
        {
            rightShoulder = !rightShoulder;
        }

        // Mouse Y aims up/down, but only while the cursor is locked.
        if (Cursor.lockState == CursorLockMode.Locked)
        {
            pitch -= Input.GetAxis("Mouse Y") * pitchSensitivity;
            pitch = Mathf.Clamp(pitch, minPitch, maxPitch);
        }

        // Smoothly slide the camera between the right and left shoulder.
        float targetOffset = rightShoulder ? shoulderOffset : -shoulderOffset;
        currentShoulderOffset = Mathf.MoveTowards(
            currentShoulderOffset,
            targetOffset,
            shoulderSwapSpeed * Time.deltaTime);
    }

    private void LateUpdate()
    {
        if (target == null)
        {
            return;
        }

        UpdateCameraTransform();
    }

    private void UpdateCameraTransform()
    {
        // Yaw comes from the player (PlayerController turns the body).
        float yaw = target.eulerAngles.y;

        // Yaw-only rotation for placing the pivot around the player's body.
        Quaternion yawRotation = Quaternion.Euler(0f, yaw, 0f);

        // The actual aim direction: yaw plus mouse pitch.
        Quaternion aimRotation = Quaternion.Euler(pitch, yaw, 0f);

        // Pivot sits at shoulder height, shifted to the chosen shoulder.
        // The camera orbits THIS point, so aiming up/down keeps the player framed.
        Vector3 pivot = target.position
            + Vector3.up * pivotHeight
            + yawRotation * new Vector3(currentShoulderOffset, 0f, 0f);

        // Pull the camera straight back along the aim direction.
        transform.position = pivot - aimRotation * Vector3.forward * distance;

        // Look exactly where the pivot is aiming.
        transform.rotation = aimRotation;
    }

    // Used by rewind/recall so the camera snaps with the player.
    public void SnapToTarget()
    {
        if (target == null)
        {
            return;
        }

        UpdateCameraTransform();
    }
}
