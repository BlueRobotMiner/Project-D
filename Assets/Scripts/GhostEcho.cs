using UnityEngine;

// Replays a recorded take as the player's looping "past self".
// At the end of the path it parks far below the map, waits, then reappears
// at the anchor. We deliberately avoid disabling the renderer/collider,
// because re-enabling them caused a small hitch every loop.
[RequireComponent(typeof(Rigidbody))]
public class GhostEcho : MonoBehaviour
{
    [Header("Visuals")]
    [SerializeField] private Color activeColor = new Color(1f, 0.65f, 0.1f, 1f); // amber
    [SerializeField] private Color frozenColor = new Color(0.5f, 0.5f, 0.5f, 1f); // gray
    [SerializeField] private Color autoPausedColor = new Color(0.55f, 0.4f, 0.15f, 1f); // dim amber

    // Far below the map: outside the camera frustum and away from all triggers.
    private static readonly Vector3 ParkPosition = new Vector3(0f, -10000f, 0f);

    private TemporalRecorder.Frame[] frames;
    private Rigidbody rb;
    private Renderer ghostRenderer;

    private int index;
    private bool frozen;

    // A take with no real movement just holds its spot (no loop, no blink).
    // This is separate from the F freeze: F does not touch auto-paused echoes.
    private bool autoPaused;

    // Loop gap: park -> wait -> reappear at the anchor.
    private float loopDelay;
    private float waitTimer;
    private bool waiting;

    public bool IsFrozen => frozen;

    // Auto-paused echoes hold still from birth and ignore the F key.
    public bool IsAutoPaused => autoPaused;

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();

        // Kinematic: the ghost follows the recorded path exactly and is not
        // pushed by gravity, walls, or the live player.
        rb.isKinematic = true;
        rb.useGravity = false;
        rb.interpolation = RigidbodyInterpolation.Interpolate;

        ghostRenderer = GetComponent<Renderer>();

        // Trigger: it can activate plates/doors but never blocks the live player.
        Collider col = GetComponent<Collider>();
        if (col != null)
        {
            col.isTrigger = true;
        }

        TintGhost();
    }

    // Called immediately after the ghost is created.
    // autoPause: the take started and ended on the same spot, so the echo
    // spawns already held in place instead of looping.
    public void Initialize(TemporalRecorder.Frame[] recordedFrames, float delaySeconds, bool autoPause)
    {
        frames = recordedFrames;
        loopDelay = Mathf.Max(0f, delaySeconds);
        autoPaused = autoPause || frames == null || frames.Length <= 1;

        // Apply the auto-paused tint now that the state is known.
        TintGhost();

        index = 0;
        waiting = false;
        waitTimer = 0f;

        // Plant an auto-paused echo on the anchor right away.
        if (autoPaused && frames != null && frames.Length > 0)
        {
            TeleportBody(frames[0].position, frames[0].rotation);
        }
    }

    // F toggles this. Frozen echoes stay put and can hold a plate down.
    // Auto-paused echoes ignore F because they are already holding still.
    public void ToggleFreeze()
    {
        if (autoPaused)
        {
            return;
        }

        frozen = !frozen;
        TintGhost();
    }

    private void FixedUpdate()
    {
        // Frozen or auto-paused: hold position.
        // Also guard against missing data.
        if (frozen || autoPaused || frames == null || frames.Length == 0)
        {
            return;
        }

        // Parked between loops: count down, then reappear at the anchor.
        if (waiting)
        {
            waitTimer -= Time.fixedDeltaTime;

            if (waitTimer <= 0f)
            {
                waiting = false;

                // Renderer/collider were never disabled, so this is just a move.
                TeleportBody(frames[0].position, frames[0].rotation);
            }

            return;
        }

        // Apply this physics step's recorded transform.
        TemporalRecorder.Frame frame = frames[index];
        rb.MovePosition(frame.position);
        rb.MoveRotation(frame.rotation);
        index++;

        if (index < frames.Length)
        {
            return;
        }

        // Finished the path.
        if (loopDelay <= 0f)
        {
            // No gap requested: loop immediately.
            index = 0;
            return;
        }

        // Park out of sight instead of disabling components.
        index = 0;
        TeleportBody(ParkPosition, frames[0].rotation);

        waiting = true;
        waitTimer = loopDelay;
    }

    private void TeleportBody(Vector3 position, Quaternion rotation)
    {
        // Turn interpolation off for the teleport so the echo doesn't streak
        // from one spot to the other, then restore it for smooth playback.
        RigidbodyInterpolation previous = rb.interpolation;
        rb.interpolation = RigidbodyInterpolation.None;

        rb.position = position;
        rb.rotation = rotation;

        rb.interpolation = previous;
    }

    private void TintGhost()
    {
        // Color the primitive without creating a new material instance.
        // "_BaseColor" works with URP Lit; "_Color" covers the built-in shader.
        if (ghostRenderer == null)
        {
            return;
        }

        Color color;
        if (autoPaused)
        {
            color = autoPausedColor;
        }
        else if (frozen)
        {
            color = frozenColor;
        }
        else
        {
            color = activeColor;
        }

        MaterialPropertyBlock block = new MaterialPropertyBlock();
        block.SetColor("_BaseColor", color);
        block.SetColor("_Color", color);
        ghostRenderer.SetPropertyBlock(block);
    }
}
