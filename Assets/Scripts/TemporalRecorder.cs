using UnityEngine;

// Records the player's transform into a fixed-size ring buffer.
// This is the "past self" data that the Ghost Echo will replay on the next card.
// Attach this to the same Player GameObject as PlayerController.
public class TemporalRecorder : MonoBehaviour
{
    [Header("Recording")]
    [Tooltip("Maximum recording length in seconds (GDD: 8-10s).")]
    [SerializeField] private float maxDuration = 8f;

    [Tooltip("Temporary key. GDD uses E / Left Click, but E is currently Interact.")]
    [SerializeField] private KeyCode recordKey = KeyCode.Q;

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

    public bool IsRecording { get; private set; }
    public bool HasRecording => count > 0;

    // Anchor = where the player stood the moment recording started.
    public Vector3 AnchorPosition { get; private set; }
    public Quaternion AnchorRotation { get; private set; }

    // One frame per physics step, so playback can run at the same rate.
    public float SampleRate => 1f / Time.fixedDeltaTime;

    public float RecordedDuration => count > 1 ? (count - 1) / SampleRate : 0f;

    private void Awake()
    {
        // Enough slots to hold maxDuration seconds at the current physics rate.
        int capacity = Mathf.Max(2, Mathf.CeilToInt(maxDuration / Time.fixedDeltaTime));
        buffer = new Frame[capacity];
    }

    private void Update()
    {
        // Q starts a fresh take, or stops the current one.
        if (Input.GetKeyDown(recordKey))
        {
            if (IsRecording)
            {
                StopRecording();
            }
            else
            {
                StartRecording();
            }
        }
    }

    private void FixedUpdate()
    {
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

        // Drop the anchor exactly where the player is standing right now.
        AnchorPosition = transform.position;
        AnchorRotation = transform.rotation;

        // Record the first frame immediately so an instant stop still has data.
        RecordFrame();

        Debug.Log($"Recording started. Anchor at {AnchorPosition}.");
    }

    public void StopRecording()
    {
        if (!IsRecording)
        {
            return;
        }

        IsRecording = false;
        Debug.Log($"Recording stopped: {count} frames, {RecordedDuration:F2}s. Anchor at {AnchorPosition}.");
    }

    private void RecordFrame()
    {
        // Buffer already full (shouldn't normally happen): finish the take.
        if (count >= buffer.Length)
        {
            StopRecording();
            return;
        }

        // Store the current physics transform.
        buffer[head] = new Frame(transform.position, transform.rotation);
        head = (head + 1) % buffer.Length;
        count++;

        // Reached the 8s window: auto-stop, matching the GDD's max duration.
        if (count >= buffer.Length)
        {
            StopRecording();
        }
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

    // Lets the reset / next-take logic wipe the take cleanly.
    public void ClearRecording()
    {
        count = 0;
        head = 0;
        IsRecording = false;
    }
}
