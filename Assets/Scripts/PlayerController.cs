using UnityEngine;

// Third-person player controller for the Temporal Echo graybox.
// Uses Rigidbody physics so jump, collisions, and (later) Ghost Echo
// interactions all run through the same physics engine.
[RequireComponent(typeof(Rigidbody))]
public class PlayerController : MonoBehaviour
{
    [Header("Movement")]
    [Tooltip("Horizontal run speed in meters per second.")]
    [SerializeField] private float moveSpeed = 6f;

    [Tooltip("Upward speed applied when jumping. Higher = taller jump.")]
    [SerializeField] private float jumpSpeed = 6f;

    [Tooltip("Extra distance below the capsule used to detect the ground.")]
    [SerializeField] private float groundCheckBuffer = 0.15f;

    [Tooltip("If true, WASD is relative to the camera. If false, relative to world axes.")]
    [SerializeField] private bool cameraRelative = true;

    private Rigidbody rb;
    private CapsuleCollider capsule;

    // True when a downward ray from the capsule center hits something solid.
    private bool isGrounded;

    private void Awake()
    {
        // Cache components once instead of calling GetComponent every frame.
        rb = GetComponent<Rigidbody>();
        capsule = GetComponent<CapsuleCollider>();

        // Keep the capsule upright: the player should never tip over from physics.
        rb.freezeRotation = true;
    }

    private void Update()
    {
        // Ground check and jump read input per frame (Update),
        // but we apply the actual force in FixedUpdate for stable physics.
        isGrounded = CheckGrounded();

        if (isGrounded && Input.GetKeyDown(KeyCode.Space))
        {
            // VelocityChange ignores mass, so jump height stays consistent.
            rb.AddForce(Vector3.up * jumpSpeed, ForceMode.VelocityChange);
        }
    }

    private void FixedUpdate()
    {
        // Read raw input so movement stops immediately when keys are released.
        float h = Input.GetAxisRaw("Horizontal"); // A/D or Left/Right
        float v = Input.GetAxisRaw("Vertical");   // W/S or Up/Down

        // Build a movement direction in the horizontal plane.
        Vector3 moveDir;
        if (cameraRelative && Camera.main != null)
        {
            // Flatten the camera's axes so looking down doesn't slow movement.
            Vector3 camForward = Camera.main.transform.forward;
            Vector3 camRight = Camera.main.transform.right;
            camForward.y = 0f;
            camRight.y = 0f;
            camForward.Normalize();
            camRight.Normalize();

            moveDir = camForward * v + camRight * h;
        }
        else
        {
            // Fallback / debug mode: world axes.
            moveDir = new Vector3(h, 0f, v);
        }

        // Clamp diagonal movement so W+D isn't faster than W alone.
        if (moveDir.sqrMagnitude > 1f)
        {
            moveDir.Normalize();
        }

        // Preserve the current vertical velocity (gravity / jump),
        // and replace only the horizontal part with our input.
        rb.velocity = new Vector3(
            moveDir.x * moveSpeed,
            rb.velocity.y,
            moveDir.z * moveSpeed);
    }

    private bool CheckGrounded()
    {
        // Ray from the capsule center straight down. Because the origin is
        // inside the player's own collider, Unity ignores that collider.
        float halfHeight = capsule != null ? capsule.height * 0.5f : 1f;
        float distance = halfHeight + groundCheckBuffer;

        // queryTriggerInteraction: ignore trigger volumes (pressure plates etc.)
        return Physics.Raycast(
            transform.position,
            Vector3.down,
            distance,
            ~0,                     // all layers
            QueryTriggerInteraction.Ignore);
    }
}
