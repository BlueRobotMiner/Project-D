using System.Collections.Generic;
using UnityEngine;

// Records the player's transform into a fixed-size ring buffer.
// On rewind it scrubs the player backward along that path, then spawns a
// looping Ghost Echo at the anchor. Echoes are capped and can be frozen.
// Attach this to the same Player GameObject as PlayerController.
public class TemporalRecorder : MonoBehaviour
{
    [Header("Recording")]
    [Tooltip("Maximum recording length in seconds (GDD: 8-10s).")]
    [SerializeField] private float maxDuration = 8f;

    [Tooltip("Starts a take; pressing again stops and rewinds. Temporary key: GDD uses E/Left Click, but E is Interact.")]
    [SerializeField] private KeyCode recordKey = KeyCode.Q;

    [Header("Rewind")]
    [Tooltip("How many times faster than real time the player scrubs backward.")]
    [SerializeField] private float scrubSpeed = 4f;

    [Header("Echoes")]
    [Tooltip("Maximum looping echoes alive at once. Spawning another replaces the oldest.")]
    [SerializeField] private int maxActiveEchoes = 2;

    [Tooltip("Seconds an echo stays hidden between loops (hides the snap back to the anchor).")]
    [SerializeField] private float echoLoopDelay = 1f;

    [Tooltip("If a take's START and END anchors are within this distance (meters), the player counts as not having moved. The echo spawns auto-paused instead of looping.")]
    [SerializeField] private float stationaryTolerance = 0.05f;

    [Tooltip("Freezes/unfreezes the newest echo in place so it can hold a plate.")]
    [SerializeField] private KeyCode toggleEchoKey = KeyCode.F;

    // One physics sample: where the player was and which way they faced.
    public struct Frame
    {
        public Vector3 position;
        public Quaternion rotation;

        public Frame(Vector3 position, Quaternion rotation)
        {
            this.position = position;
            this.rotation = rotation;
        }
    }

    // Ring buffer: a fixed array reused for every take, so recording allocates nothing.
    private Frame[] buffer;
    private int head;   // index where the NEXT frame will be written
    private int count;  // number of valid frames currently stored

    private PlayerController player;
    private FollowCamera followCamera;
    private ChamberTimer chamberTimer;

    // Rewind state.
    private bool isRewinding;
    private Frame[] rewindFrames;
    private float rewindCursor;
    private float rewindTotalFrames;     // frames.Length - 1 for the current scrub
    private float rewindTakeDuration;    // length of the take being scrubbed back

    // Active echoes in spawn order (last = newest).
    private readonly List<GhostEcho> activeEchoes = new List<GhostEcho>();

    public bool IsRecording { get; private set; }
    public bool IsRewinding => isRewinding;
    public bool HasRecording => count > 0;

    // Echoes spawned this run. Shown as "LOOPS" on the pause / game over screens.
    public int LoopsUsed { get; private set; }

    // Anchor = where the player stood the moment recording started.
    public Vector3 AnchorPosition { get; private set; }
    public Quaternion AnchorRotation { get; private set; }

    // One frame per physics step, so playback can run at the same rate.
    public float SampleRate => 1f / Time.fixedDeltaTime;

    public float RecordedDuration => count > 1 ? (count - 1) / SampleRate : 0f;

    // ---- read by the HUD ----

    // How long a take is allowed to run (the 8s window).
    public float MaxDuration => maxDuration;

    // Seconds recorded in the take that is running right now. 0 when idle.
    public float RecordingTime => IsRecording ? RecordedDuration : 0f;

    // 0 = just pressed Q, 1 = the 8s window is full.
    public float RecordingProgress =>
        maxDuration > 0f ? Mathf.Clamp01(RecordingTime / maxDuration) : 0f;

    // 0 = the scrub just started, 1 = the player is back at the anchor.
    // Stays 0 when not rewinding.
    public float RewindProgress =>
        isRewinding && rewindTotalFrames > 0f
            ? Mathf.Clamp01(1f - (rewindCursor / rewindTotalFrames))
            : 0f;

    // Length of the take currently being scrubbed back, so the HUD can count
    // down from it instead of from the 8s maximum.
    public float RewindTakeDuration => isRewinding ? rewindTakeDuration : 0f;

    private void Awake()
    {
        player = GetComponent<PlayerController>();
        followCamera = FindObjectOfType<FollowCamera>();
        chamberTimer = FindObjectOfType<ChamberTimer>();

        // Enough slots to hold maxDuration seconds at the current physics rate.
        int capacity = Mathf.Max(2, Mathf.CeilToInt(maxDuration / Time.fixedDeltaTime));
        buffer = new Frame[capacity];
    }

    private void Update()
    {
        // The game-over sequence owns input and the player transform.
        // A pause / complete / game-over panel also freezes recording.
        if (ChamberGameOver.InputLocked || RunMenuController.MenuOpen)
        {
            return;
        }

        // F works at any time: freeze / unfreeze the newest echo.
        if (Input.GetKeyDown(toggleEchoKey))
        {
            ToggleNewestEcho();
        }

        // Don't start a new take while the player is scrubbing backward.
        if (isRewinding)
        {
            return;
        }

        // Q: start a take, or finish it and rewind.
        if (Input.GetKeyDown(recordKey))
        {
            if (IsRecording)
            {
                FinishTake();
            }
            else
            {
                StartRecording();
            }
        }
    }

    private void FixedUpdate()
    {
        // Never record or scrub while the game-over rewind drives the player,
        // or while a menu is on screen.
        if (ChamberGameOver.InputLocked || RunMenuController.MenuOpen)
        {
            return;
        }

        if (isRewinding)
        {
            StepRewind();
            return;
        }

        // Sample once per physics step while recording.
        if (IsRecording)
        {
            RecordFrame();
        }
    }

    public void StartRecording()
    {
        // Reset the ring buffer for a new take.
        count = 0;
        head = 0;
        IsRecording = true;

        // Start sound + the looping record hum.
        AudioManager.OnRecordStarted();

        // Drop the anchor exactly where the player is standing right now.
        AnchorPosition = transform.position;
        AnchorRotation = transform.rotation;

        // Record the first frame immediately so an instant stop still has data.
        RecordFrame();

        Debug.Log($"Recording started. Anchor at {AnchorPosition}.");
    }

    // Stops sampling without rewinding (kept for future cancel/UI logic).
    public void StopRecording()
    {
        if (!IsRecording)
        {
            return;
        }

        IsRecording = false;
        Debug.Log($"Recording stopped: {count} frames, {RecordedDuration:F2}s.");

        // Cancel the record hum. Harmless if it was never playing.
        AudioManager.OnRecordStopped();
    }

    // Ends the take: copies the frames, then starts the reverse scrub.
    public void FinishTake()
    {
        if (!IsRecording)
        {
            return;
        }

        IsRecording = false;

        // The take is over, so the hum stops. StartRewind restarts the rewind
        // loop for the scrubbing phase.
        AudioManager.OnRecordStopped();

        if (count == 0)
        {
            ClearRecording();
            return;
        }

        // Copy chronological frames out of the ring buffer before clearing it.
        Frame[] frames = new Frame[count];
        for (int i = 0; i < count; i++)
        {
            frames[i] = GetFrame(i);
        }

        int frameCount = count;
        float duration = RecordedDuration;
        ClearRecording();

        // A take where the player basically stood still should not rewind or
        // loop: the echo just stays where it is, like a frozen past self.
        if (IsStationaryTake(frames))
        {
            Debug.Log($"Take ended: {frameCount} frames ({duration:F2}s). Standing still, echo will hold its spot.");
            SpawnGhost(frames, true, duration);
            return;
        }

        Debug.Log($"Take ended: {frameCount} frames ({duration:F2}s). Rewinding...");

        StartRewind(frames, duration);
    }

    // Compares the take's START anchor with its END anchor.
    // If the player ended up back where they began, the echo spawns
    // auto-paused instead of looping. Tolerance (not rounding) means a
    // tiny drift still counts as "nothing moved".
    private bool IsStationaryTake(Frame[] frames)
    {
        if (frames == null || frames.Length <= 1)
        {
            return true;
        }

        Vector3 start = frames[0].position;
        Vector3 end = frames[frames.Length - 1].position;

        return Vector3.Distance(start, end) <= stationaryTolerance;
    }

    private void RecordFrame()
    {
        // Buffer already full (shouldn't normally happen): finish the take.
        if (count >= buffer.Length)
        {
            FinishTake();
            return;
        }

        // Store the current physics transform.
        buffer[head] = new Frame(transform.position, transform.rotation);
        head = (head + 1) % buffer.Length;
        count++;

        // Reached the 8s window: auto-finish, matching the GDD's max duration.
        if (count >= buffer.Length)
        {
            FinishTake();
        }
    }

    private void StartRewind(Frame[] frames, float takeDuration)
    {
        rewindFrames = frames;
        rewindCursor = frames.Length - 1;
        rewindTotalFrames = frames.Length - 1;
        rewindTakeDuration = takeDuration;
        isRewinding = true;

        // Scrub loop starts now and runs until the echo spawns.
        AudioManager.OnRewindStarted();

        // Lock player input and make the body kinematic for the scripted path.
        if (player != null)
        {
            player.BeginRewind();
        }

        // Let the clock count up by the take's length over the rewind window.
        if (chamberTimer != null)
        {
            float steps = (frames.Length - 1) / Mathf.Max(0.01f, scrubSpeed);
            float rewindDuration = steps * Time.fixedDeltaTime;
            chamberTimer.BeginEchoRewind(takeDuration, rewindDuration);
        }

        // A one-frame take has nothing to scrub.
        if (frames.Length <= 1)
        {
            FinishRewind();
        }
    }

    private void StepRewind()
    {
        // Move backward through the frames. scrubSpeed=4 -> 4 frames per step.
        rewindCursor -= Mathf.Max(0.01f, scrubSpeed);

        if (rewindCursor <= 0f)
        {
            FinishRewind();
            return;
        }

        int index = Mathf.Clamp(
            Mathf.FloorToInt(rewindCursor),
            0,
            rewindFrames.Length - 1);

        Frame frame = rewindFrames[index];

        if (player != null)
        {
            player.RewindTo(frame.position, frame.rotation);
        }

        // Keep the camera glued to the reversing player.
        if (followCamera != null)
        {
            followCamera.SnapToTarget();
        }
    }

    private void FinishRewind()
    {
        isRewinding = false;

        // Echo spawned: the reverse scrub sound is done.
        AudioManager.OnRewindFinished();

        Frame anchor = rewindFrames[0];

        if (player != null)
        {
            player.EndRewind(anchor.position, anchor.rotation);
        }

        if (followCamera != null)
        {
            followCamera.SnapToTarget();
        }

        // Make sure the full refund landed even if the scrub ended early.
        if (chamberTimer != null)
        {
            chamberTimer.EndEchoRewind();
        }

        // The past self now replays the take in a loop from the anchor.
        SpawnGhost(rewindFrames, false, 0f);

        Debug.Log("Rewind complete. Echo is looping.");

        rewindFrames = null;
    }

    private void SpawnGhost(Frame[] frames, bool autoPause, float takeDuration)
    {
        // Drop destroyed entries.
        activeEchoes.RemoveAll(e => e == null);

        // Enforce the echo budget: replace the oldest.
        while (activeEchoes.Count >= Mathf.Max(1, maxActiveEchoes))
        {
            GhostEcho oldest = activeEchoes[0];
            activeEchoes.RemoveAt(0);

            if (oldest != null)
            {
                Destroy(oldest.gameObject);
            }
        }

        // Build a primitive capsule so the ghost matches the graybox player.
        GameObject ghost = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        ghost.name = "Ghost Echo";
        ghost.transform.SetPositionAndRotation(frames[0].position, frames[0].rotation);
        ghost.transform.localScale = transform.localScale;

        GhostEcho echo = ghost.AddComponent<GhostEcho>();
        echo.Initialize(frames, echoLoopDelay, autoPause);
        activeEchoes.Add(echo);

        LoopsUsed++;

        // Auto-paused takes have no rewind to show, so refund instantly.
        if (autoPause && chamberTimer != null)
        {
            chamberTimer.RefundEcho(takeDuration);
        }
    }

    private void ToggleNewestEcho()
    {
        activeEchoes.RemoveAll(e => e == null);

        if (activeEchoes.Count == 0)
        {
            Debug.Log("No echo to freeze.");
            return;
        }

        // Auto-paused echoes are already holding still; F must not touch them.
        GhostEcho newest = null;
        for (int i = activeEchoes.Count - 1; i >= 0; i--)
        {
            if (!activeEchoes[i].IsAutoPaused)
            {
                newest = activeEchoes[i];
                break;
            }
        }

        if (newest == null)
        {
            Debug.Log("No looping echo to freeze (all echoes are auto-paused).");
            return;
        }

        newest.ToggleFreeze();

        Debug.Log(newest.IsFrozen ? "Newest echo frozen." : "Newest echo resumed.");
    }

    // Returns frames oldest -> newest so playback can walk them in order.
    public Frame GetFrame(int index)
    {
        if (index < 0 || index >= count)
        {
            throw new System.ArgumentOutOfRangeException(nameof(index));
        }

        // Oldest frame sits 'count' slots behind the write head.
        int oldest = (head - count + buffer.Length) % buffer.Length;
        return buffer[(oldest + index) % buffer.Length];
    }

    // Lets reset / next-take logic wipe the take cleanly.
    public void ClearRecording()
    {
        count = 0;
        head = 0;
        IsRecording = false;

        // Reset / respawn can wipe a take mid-flight; silence both temporal
        // loops so a rewind sound can never get stuck on.
        AudioManager.OnRecordStopped();
        AudioManager.OnRewindFinished();
    }
}
