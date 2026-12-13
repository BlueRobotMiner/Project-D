using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

// Game-over sequence.
//
// 1. Trigger (timer hits 0, or the hurt zone catches the player)
// 2. Lock ALL input (player, recorder, portals) immediately.
// 3. Fast rewind the whole run back to where it started.
// 4. Show the game-over overlay panel and wait for R to retry.
//
// Efficiency: the run path is sampled at a LOW rate (default 10 Hz) into a
// preallocated ring buffer, so the rewind is a few hundred kilobytes at most
// and allocates nothing while it plays.
public class ChamberGameOver : MonoBehaviour
{
    [Header("References")]
    [Tooltip("Leave empty to auto-find the ChamberTimer.")]
    [SerializeField] private ChamberTimer timer;

    [Tooltip("Leave empty to auto-find the PlayerController.")]
    [SerializeField] private PlayerController player;

    [Tooltip("Leave empty to auto-find the FollowCamera.")]
    [SerializeField] private FollowCamera followCamera;

    [Header("UI")]
    [Tooltip("Full-screen game-over overlay. Shown once the rewind finishes.")]
    [SerializeField] private GameObject overlayPanel;

    [Tooltip("Optional text inside the overlay (e.g. 'Press R to retry').")]
    [SerializeField] private TMP_Text statusLabel;

    [Header("Run Rewind")]
    [Tooltip("How often the run path is sampled per second. Lower = cheaper.")]
    [SerializeField] private float samplesPerSecond = 10f;

    [Tooltip("Seconds the fast rewind takes, however long the run was.")]
    [SerializeField] private float rewindDuration = 1.5f;

    [Tooltip("Longest run the buffer can hold in seconds. Oldest samples drop off after this.")]
    [SerializeField] private float maxRunSeconds = 600f;

    [Header("Retry")]
    [SerializeField] private KeyCode retryKey = KeyCode.R;

    // Read by PlayerController-adjacent systems, the recorder and portals.
    public static bool InputLocked { get; private set; }

    // --- Run samples (ring buffer, no allocations after Awake) ---
    private Vector3[] runPositions;
    private Quaternion[] runRotations;
    private int runHead;    // next slot to write
    private int runCount;   // valid samples, oldest first once wrapped
    private float sampleTimer;

    private bool gameOver;
    private bool isRewinding;
    private float rewindElapsed;

    // Why the run ended. Shown on the game-over panel.
    private string cause = "CHRONO-STABILITY DEPLETED";

    // True once RunMenuController takes over the panel, so the old R-reload
    // handler below stops fighting the menu's own R shortcut.
    private bool delegatedToMenu;

    private void Awake()
    {
        // A freshly loaded scene must always start unlocked.
        InputLocked = false;

        if (timer == null) timer = FindObjectOfType<ChamberTimer>();
        if (player == null) player = FindObjectOfType<PlayerController>();
        if (followCamera == null) followCamera = FindObjectOfType<FollowCamera>();

        int capacity = Mathf.Max(2, Mathf.CeilToInt(maxRunSeconds * Mathf.Max(1f, samplesPerSecond)));
        runPositions = new Vector3[capacity];
        runRotations = new Quaternion[capacity];

        if (overlayPanel != null)
        {
            overlayPanel.SetActive(false);
        }
    }

    private void Start()
    {
        // Capture spawn the moment play starts, so the rewind has a clear end.
        if (player != null && runCount == 0)
        {
            WriteSample();
        }
    }

    private void OnEnable()
    {
        if (timer != null)
        {
            timer.Expired += TriggerGameOver;
        }
    }

    private void OnDisable()
    {
        if (timer != null)
        {
            timer.Expired -= TriggerGameOver;
        }
    }

    private void Update()
    {
        // R works any time: it also skips the rest of the rewind.
        if (isRewinding)
        {
            if (Input.GetKeyDown(retryKey))
            {
                Reload();
                return;
            }

            StepRewind();
            return;
        }

        if (gameOver)
        {
            // Once the menu panel is up, R belongs to RunMenuController.
            if (!delegatedToMenu && Input.GetKeyDown(retryKey))
            {
                Reload();
            }
            return;
        }

        SampleRun();
    }

    // ---- the sequence -------------------------------------------------

    // Called by the timer, by HurtZone, or manually.
    public void TriggerGameOver()
    {
        TriggerGameOver("CHRONO-STABILITY DEPLETED");
    }

    // Same sequence, plus the reason shown on the game-over screen.
    public void TriggerGameOver(string causeText)
    {
        if (gameOver || isRewinding)
        {
            return;
        }

        cause = string.IsNullOrEmpty(causeText) ? "CHRONO-STABILITY DEPLETED" : causeText;
        gameOver = true;
        InputLocked = true;

        // Stop the clock so the HUD numbers freeze during the sequence.
        if (timer != null)
        {
            timer.enabled = false;
        }

        // The run is being undone, so every past self disappears with it.
        foreach (GhostEcho echo in FindObjectsOfType<GhostEcho>())
        {
            Destroy(echo);
        }

        if (player != null)
        {
            // Lock control, make the body kinematic and drop any held button.
            player.SetControlEnabled(false);
            player.BeginRewind();
        }

        // Nothing to rewind (instant death): go straight to the panel.
        if (runCount <= 1)
        {
            ShowOverlay();
            return;
        }

        isRewinding = true;
        rewindElapsed = 0f;

        Debug.Log($"Chamber unstable. Rewinding {runCount} run samples.");
    }

    private void StepRewind()
    {
        // Unscaled time: the sequence still finishes if the pause menu froze
        // the game with Time.timeScale = 0.
        rewindElapsed += Time.unscaledDeltaTime;

        float t = Mathf.Clamp01(rewindElapsed / Mathf.Max(0.01f, rewindDuration));

        // Newest sample (runCount - 1) back to the oldest (0).
        float cursor = Mathf.Lerp(runCount - 1, 0f, t);
        int a = Mathf.Clamp(Mathf.FloorToInt(cursor), 0, runCount - 1);
        int b = Mathf.Clamp(Mathf.CeilToInt(cursor), 0, runCount - 1);
        float frac = cursor - a;

        int ia = SampleIndex(a);
        int ib = SampleIndex(b);

        Vector3 position = Vector3.Lerp(runPositions[ia], runPositions[ib], frac);
        Quaternion rotation = Quaternion.Slerp(runRotations[ia], runRotations[ib], frac);

        if (player != null)
        {
            player.RewindTo(position, rotation);
        }

        // Keep the camera glued to the flying body.
        if (followCamera != null)
        {
            followCamera.SnapToTarget();
        }

        if (t >= 1f)
        {
            FinishRewind();
        }
    }

    private void FinishRewind()
    {
        isRewinding = false;

        // Land on the first sample: the start of the run.
        int start = SampleIndex(0);

        if (player != null)
        {
            player.EndRewind(runPositions[start], runRotations[start]);

            // EndRewind hands control back; take it away again for the panel.
            player.SetControlEnabled(false);
        }

        if (followCamera != null)
        {
            followCamera.SnapToTarget();
        }

        ShowOverlay();
    }

    private void ShowOverlay()
    {
        // The scene's menu system owns the panel now (stats, buttons, input lock).
        RunMenuController menus = RunMenuController.Instance;

        if (menus != null)
        {
            delegatedToMenu = true;
            menus.ShowGameOver(cause);
            return;
        }

        // Fallback for a scene without RunMenuController: the old simple overlay.
        if (overlayPanel != null)
        {
            overlayPanel.SetActive(true);
        }

        if (statusLabel != null)
        {
            statusLabel.text = "CHAMBER COLLAPSED\nPress R to retry";
        }

        Debug.Log("Chamber collapsed. Press R to retry.");
    }

    private void Reload()
    {
        // The new scene starts clean.
        InputLocked = false;
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }

    // ---- sampling -----------------------------------------------------

    private void SampleRun()
    {
        if (player == null)
        {
            return;
        }

        float interval = 1f / Mathf.Max(1f, samplesPerSecond);
        sampleTimer += Time.deltaTime;

        if (sampleTimer < interval)
        {
            return;
        }

        sampleTimer -= interval;
        WriteSample();
    }

    private void WriteSample()
    {
        runPositions[runHead] = player.transform.position;
        runRotations[runHead] = player.transform.rotation;

        runHead++;
        if (runHead >= runPositions.Length)
        {
            runHead = 0;
        }

        if (runCount < runPositions.Length)
        {
            runCount++;
        }
    }

    // i = 0 (oldest) .. runCount - 1 (newest), mapped into the ring buffer.
    private int SampleIndex(int i)
    {
        int index = (runHead - runCount + i) % runPositions.Length;
        if (index < 0)
        {
            index += runPositions.Length;
        }
        return index;
    }
}
