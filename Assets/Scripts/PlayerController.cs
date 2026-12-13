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

    [Tooltip("Downward speed applied while grounded and not jumping, so the capsule " +
             "follows slopes instead of skipping off them downhill.")]
    [SerializeField] private float groundStickSpeed = 2f;

    [Tooltip("If true, WASD is relative to the camera. If false, relative to world axes.")]
    [SerializeField] private bool cameraRelative = true;

    [Header("Mouse Look")]
    [Tooltip("How fast the mouse turns the player. Higher = faster turning.")]
    [SerializeField] private float mouseSensitivity = 2f;

    [Tooltip("Locks the cursor while playing so mouse movement turns the player.")]
    [SerializeField] private bool lockCursor = true;

    [Header("Interaction")]
    [Tooltip("How far ahead the player can reach to interact (meters).")]
    [SerializeField] private float interactDistance = 3f;

    [Tooltip("Which layers can be interacted with. Default = everything.")]
    [SerializeField] private LayerMask interactMask = ~0;

    [Header("Audio")]
    [Tooltip("Seconds between footsteps while running at full speed.")]
    [SerializeField] private float stepInterval = 0.4f;

    [Tooltip("Horizontal speed below this counts as standing still, so no steps.")]
    [SerializeField] private float minStepSpeed = 0.5f;

    private Rigidbody rb;
    private CapsuleCollider capsule;

    // Counts down to the next footstep. Only ticks while grounded and moving.
    private float stepTimer;

    // True when a downward ray from the capsule center hits something solid.
    private bool isGrounded;

    // Short grace window after a jump where upward velocity must not be stripped,
    // including when FixedUpdate runs more than once in a frame.
    private float jumpProtectTimer;

    // Current left/right facing angle, driven by the mouse.
    private float yaw;

    // False while a rewind is driving the player; input is ignored.
    private bool controlEnabled = true;

    // The hold-object we grabbed with E, so releasing E can let go of it.
    private IHoldInteractable heldInteractable;

    // Other systems (checkpoints) use this to ignore the player mid-rewind/recall.
    public bool IsInControl => controlEnabled;

    private void Awake()
    {
        // Cache components once instead of calling GetComponent every frame.
        rb = GetComponent<Rigidbody>();
        capsule = GetComponent<CapsuleCollider>();

        // Keep the capsule upright: the player should never tip over from physics.
        rb.freezeRotation = true;

        // Start facing whatever direction the player was placed in the scene.
        yaw = transform.eulerAngles.y;
    }

    private void Start()
    {
        // Lock the mouse to the game window so mouse movement becomes look input.
        if (lockCursor)
        {
            Cursor.lockState = CursorLockMode.Locked;
        }
    }

    private void Update()
    {
        // Input is locked during a rewind; TemporalRecorder moves the player.
        if (!controlEnabled)
        {
            return;
        }

        // Mouse look runs every frame so turning feels responsive.
        HandleLook();

        // Ground check and jump read input per frame (Update),
        // but we apply the actual force in FixedUpdate for stable physics.
        isGrounded = CheckGrounded();

        if (isGrounded && Input.GetKeyDown(KeyCode.Space))
        {
            // VelocityChange ignores mass, so jump height stays consistent.
            rb.AddForce(Vector3.up * jumpSpeed, ForceMode.VelocityChange);

            // Don't let the slope-stick clamp below eat the jump next step.
            jumpProtectTimer = 0.15f;
        }

        // E is the interact key from the GDD.
        // Down presses and grabs; up releases whatever was being held.
        if (Input.GetKeyDown(KeyCode.E))
        {
            BeginInteract();
        }

        if (Input.GetKeyUp(KeyCode.E))
        {
            ReleaseHeld();
        }
    }

    private void FixedUpdate()
    {
        // During a rewind the recorder owns the transform; don't fight it.
        if (!controlEnabled)
        {
            return;
        }

        // Apply mouse yaw during the physics step so the Rigidbody turns cleanly.
        rb.MoveRotation(Quaternion.Euler(0f, yaw, 0f));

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

        // Slopes: the solver pushes the capsule up along the surface normal.
        // We keep that upward velocity, so stopping on a ramp made the player
        // hop once and fall back. If we're grounded and didn't just jump,
        // strip that upward push.
        if (jumpProtectTimer > 0f)
        {
            jumpProtectTimer -= Time.fixedDeltaTime;
        }
        else if (isGrounded && rb.velocity.y > -Mathf.Abs(groundStickSpeed))
        {
            // Press into the surface while walking. Zeroing only the upward
            // part fixed the uphill hop, but downhill the capsule still
            // skipped off the ramp; the downward stick keeps it glued.
            rb.velocity = new Vector3(
                rb.velocity.x,
                -Mathf.Abs(groundStickSpeed),
                rb.velocity.z);
        }

        // Play a step every time the timer runs out while walking/running.
        UpdateFootsteps();
    }

    // Footsteps are distance-based in feel: running makes more steps per second
    // than walking, and standing still makes none.
    private void UpdateFootsteps()
    {
        // Only the horizontal part counts; falling must not trigger steps.
        float horizontalSpeed = new Vector2(rb.velocity.x, rb.velocity.z).magnitude;

        if (!isGrounded || horizontalSpeed < minStepSpeed)
        {
            // Half a cycle, so the first step when moving starts comes quickly.
            stepTimer = stepInterval * 0.5f;
            return;
        }

        // 1.0 at full run speed, slower when walking.
        float speedFactor = Mathf.Clamp(
            horizontalSpeed / Mathf.Max(0.01f, moveSpeed),
            0.25f,
            1.5f);

        stepTimer -= Time.fixedDeltaTime * speedFactor;

        if (stepTimer <= 0f)
        {
            stepTimer = stepInterval;

            // 3D one-shot at the player's feet; does nothing if no clip is set.
            AudioManager.Footstep(transform.position);
        }
    }

    // Called by TemporalRecorder when a rewind snaps the player to the anchor.
    public void Teleport(Vector3 position, Quaternion rotation)
    {
        // A teleport (checkpoint recall) breaks the look contact, so let go.
        ReleaseHeld();

        // Kill leftover movement so the player doesn't keep sliding after the snap.
        rb.velocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;

        // Move the physics body and the visual transform together.
        rb.position = position;
        rb.rotation = rotation;
        transform.SetPositionAndRotation(position, rotation);

        // Keep mouse look aligned with the new facing, otherwise the next
        // FixedUpdate would rotate the player back to the old yaw.
        yaw = rotation.eulerAngles.y;

        // Make raycasts / triggers see the new position immediately.
        Physics.SyncTransforms();
    }

    // --- Reverse-scrub support (driven by TemporalRecorder) ---

    public void BeginRewind()
    {
        // Never leave a button held down while the recorder drives the body.
        ReleaseHeld();

        // Lock input and switch to kinematic so gravity/collisions
        // don't fight the scripted backward path.
        controlEnabled = false;
        rb.velocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;
        rb.isKinematic = true;
    }

    public void RewindTo(Vector3 position, Quaternion rotation)
    {
        // Drive the body and transform together so the camera sees it this step.
        rb.position = position;
        rb.rotation = rotation;
        transform.SetPositionAndRotation(position, rotation);

        // Keep facing aligned so control resumes in the right direction.
        yaw = rotation.eulerAngles.y;
    }

    public void EndRewind(Vector3 position, Quaternion rotation)
    {
        // Land exactly on the anchor, then hand control back.
        rb.position = position;
        rb.rotation = rotation;
        transform.SetPositionAndRotation(position, rotation);
        yaw = rotation.eulerAngles.y;

        rb.isKinematic = false;
        rb.velocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;
        controlEnabled = true;

        Physics.SyncTransforms();
    }

    // Used by PlayerRespawn during the brief disintegration blink.
    public void SetControlEnabled(bool enabled)
    {
        controlEnabled = enabled;

        if (!enabled)
        {
            // Losing control (rewind, recall, level intro) must drop any hold.
            ReleaseHeld();
            rb.velocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
        }
    }

    private void HandleLook()
    {
        // Don't turn while the cursor is free (e.g. after pressing Esc).
        if (Cursor.lockState != CursorLockMode.Locked)
        {
            return;
        }

        // "Mouse X" is the horizontal mouse delta, already frame-independent.
        float mouseX = Input.GetAxis("Mouse X") * mouseSensitivity;
        yaw += mouseX;
        // The actual rotation is applied in FixedUpdate with rb.MoveRotation,
        // which is the physics-safe way to turn a Rigidbody.
    }

    // E down: press what we're looking at, and grab it if it supports holding.
    private void BeginInteract()
    {
        if (!TryFindInteractable(out IInteractable interactable, out IHoldInteractable holdable))
        {
            return;
        }

        // One-frame press (normal buttons, levers).
        if (interactable != null)
        {
            interactable.Interact(gameObject);
        }

        // Continuous hold (bridges, doors held open).
        if (holdable != null)
        {
            ReleaseHeld();   // never hold two things at once
            heldInteractable = holdable;
            heldInteractable.SetHeld(gameObject, true);
        }
    }

    // E up, rewind, recall, or losing control: let go of whatever we held.
    private void ReleaseHeld()
    {
        if (heldInteractable == null)
        {
            return;
        }

        // A destroyed object fakes null only through Unity's == operator,
        // so check it as a Component before calling the interface method.
        if (heldInteractable is MonoBehaviour mb && mb == null)
        {
            heldInteractable = null;
            return;
        }

        heldInteractable.SetHeld(gameObject, false);
        heldInteractable = null;
    }

    // Casts from the camera and returns the first interactable in reach.
    private bool TryFindInteractable(out IInteractable interactable, out IHoldInteractable holdable)
    {
        interactable = null;
        holdable = null;

        Camera cam = Camera.main;
        if (cam == null)
        {
            return false; // No camera means no aim direction.
        }

        // Aim from the camera through the screen center (third-person style).
        Ray ray = new Ray(cam.transform.position, cam.transform.forward);

        // The camera sits ~8m behind the player, so reach = camera-to-player
        // distance + the intended arm's length. Otherwise nothing is in range.
        float maxDistance = Vector3.Distance(cam.transform.position, transform.position) + interactDistance;

        // RaycastAll lets us skip the player's own capsule and still hit
        // whatever is behind it. Only runs on E press, so allocation is fine.
        RaycastHit[] hits = Physics.RaycastAll(
            ray,
            maxDistance,
            interactMask,
            QueryTriggerInteraction.Collide);

        // Nearest object first.
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

        foreach (RaycastHit hit in hits)
        {
            // Skip the player and any Ghost Echo so they don't block the ray.
            if (hit.collider.transform.IsChildOf(transform) ||
                hit.collider.GetComponentInParent<GhostEcho>() != null)
            {
                continue;
            }

            // Interfaces work with GetComponentInParent, so the script may sit
            // on a parent object (e.g. a pivot above the button visual).
            interactable = hit.collider.GetComponentInParent<IInteractable>();
            holdable = hit.collider.GetComponentInParent<IHoldInteractable>();

            if (interactable != null || holdable != null)
            {
                return true;
            }

            // First solid, non-interactable thing blocks the ray.
            Debug.Log($"Hit '{hit.collider.name}', but it is not interactable.");
            return false;
        }

        return false;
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
