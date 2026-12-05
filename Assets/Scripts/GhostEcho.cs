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

    // Far below the map: outside the camera frustum and away from all triggers.
    private static readonly Vector3 ParkPosition = new Vector3(0f, -10000f, 0f);

    private TemporalRecorder.Frame[] frames;
    private Rigidbody rb;
    private Renderer ghostRenderer;

    private int index;
    private bool frozen;

    // Loop gap: park -> wait -> reappear at the anchor.
    private float loopDelay;
    private float waitTimer;
    private bool waiting;

    public bool IsFrozen => frozen;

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
    public void Initialize(TemporalRecorder.Frame[] recordedFrames, float delaySeconds)
    {
        frames = recordedFrames;
        loopDelay = Mathf.Max(0f, delaySeconds);

        index = 0;
        waiting = false;
        waitTimer = 0f;
    }

    // F toggles this. Frozen echoes stay put and can hold a plate down.
    public void ToggleFreeze()
    {
        frozen = !frozen;
        TintGhost();
    }

    private void FixedUpdate()
    {
        // Frozen: hold position. Also guard against missing data.
        if (frozen || frames == null || frames.Length == 0)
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

        Color color = frozen ? frozenColor : activeColor;

        MaterialPropertyBlock block = new MaterialPropertyBlock();
        block.SetColor("_BaseColor", color);
        block.SetColor("_Color", color);
        ghostRenderer.SetPropertyBlock(block);
    }
}
