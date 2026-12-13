using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Drives the in-game HUD (the separate "Hud Canvas").
//
//  - Recording pop-up: HIDDEN until Q starts a take. It appears instantly, the
//    bar fills over the 8 second window and the small text counts 0.0s -> 8.0s.
//    When the window runs out the recorder rewinds, so the bar DRAINS back to
//    empty and the text counts down to 0.0s with the scrub. After that the
//    panel waits "Hide Delay" seconds, fades out, and disappears.
//  - Chamber timer text, mm:ss.t
//  - STABLE / UNSTABLE / CRITICAL word + colour (based on TIME REMAINING)
//  - LOOPS counter (echoes spawned this chamber)
//
// Stability bands, with a 1:30 chamber:
//   STABLE   = more than 60s left  (the first 30 seconds of the run)
//   UNSTABLE = 31-60s left
//   CRITICAL = 30s or less left
//
// Put this on the "Hud Canvas" object. RunMenuController hides that whole
// canvas while a menu is open, so nothing here runs behind a panel.
public class ChamberHud : MonoBehaviour
{
    [Header("Chamber Timer")]
    [Tooltip("The big 01:24.4 text in the middle of the HUD.")]
    [SerializeField] private TMP_Text timerLabel;

    [Header("Recording Pop-up")]
    [Tooltip("Parent object holding the bar and the record timer text. " +
             "This whole panel is what appears on Q and fades out afterwards.")]
    [SerializeField] private GameObject recordGroup;

    [Tooltip("Optional. Needed only for the fade. If left empty, a CanvasGroup is " +
             "added to the Record Group at runtime.")]
    [SerializeField] private CanvasGroup recordCanvasGroup;

    [Tooltip("Seconds to stay on screen after the rewind ends before fading.")]
    [SerializeField] private float hideDelay = 0.5f;

    [Tooltip("Seconds the fade takes. 0 = disappear instantly once the delay is over.")]
    [SerializeField] private float fadeOutDuration = 0.3f;

    [Tooltip("A UI Slider for the bar. Leave empty if you use a filled Image below.")]
    [SerializeField] private Slider fillSlider;

    [Tooltip("An Image set to Type = Filled / Horizontal. Used only if no Slider is assigned.")]
    [SerializeField] private Image fillImage;

    [Tooltip("The small text inside the pop-up: 0.0s -> 8.0s while recording.")]
    [SerializeField] private TMP_Text recordTimeLabel;

    [Tooltip("Show the 8s maximum too, e.g. \"3.4 / 8.0s\".")]
    [SerializeField] private bool showMaxInRecordLabel = false;

    [SerializeField] private Color recordingColor = new Color(0.2f, 0.9f, 1f);  // cyan
    [SerializeField] private Color rewindColor = new Color(1f, 0.62f, 0.25f);   // orange

    [Header("Stability")]
    [Tooltip("The STABLE / UNSTABLE / CRITICAL text.")]
    [SerializeField] private TMP_Text stabilityLabel;

    [Tooltip("More time remaining than this = STABLE.")]
    [SerializeField] private float stableAbove = 60f;

    [Tooltip("More time remaining than this = UNSTABLE. At or below it = CRITICAL.")]
    [SerializeField] private float unstableAbove = 30f;

    [SerializeField] private Color stableColor = new Color(0.2f, 0.9f, 1f);     // blue
    [SerializeField] private Color unstableColor = new Color(1f, 0.85f, 0.2f);  // yellow
    [SerializeField] private Color criticalColor = new Color(1f, 0.25f, 0.2f);  // red

    [Header("Loops")]
    [Tooltip("The counter on the top left.")]
    [SerializeField] private TMP_Text loopsLabel;

    [Tooltip("Text in front of the number. Clear it if LOOPS is a separate label.")]
    [SerializeField] private string loopsPrefix = "LOOPS: ";

    [Header("Update")]
    [Tooltip("Text refreshes per second. The bar itself moves every frame.")]
    [SerializeField] private float updatesPerSecond = 10f;

    // Small state machine for the pop-up.
    private enum WidgetState { Hidden, Shown, Fading }

    private ChamberTimer timer;
    private TemporalRecorder recorder;
    private Graphic barGraphic;

    private WidgetState widgetState = WidgetState.Hidden;
    private float idleTimer;       // time spent with no take running
    private float fadeTimer;
    private float fadeFromAlpha = 1f;

    private float nextUpdate;
    private int lastLoops = -1;

    // Cached for the throttled text update.
    private float recordSeconds;

    private void Awake()
    {
        timer = FindObjectOfType<ChamberTimer>();
        recorder = FindObjectOfType<TemporalRecorder>();

        // The graphic whose colour changes with recording / rewinding.
        if (fillImage != null)
        {
            barGraphic = fillImage;
        }
        else if (fillSlider != null && fillSlider.fillRect != null)
        {
            barGraphic = fillSlider.fillRect.GetComponent<Image>();
        }

        // Fading needs a CanvasGroup. Add one if the field is left empty so the
        // fade works without extra setup.
        if (recordCanvasGroup == null && recordGroup != null && fadeOutDuration > 0f)
        {
            recordCanvasGroup = recordGroup.GetComponent<CanvasGroup>();
            if (recordCanvasGroup == null)
            {
                recordCanvasGroup = recordGroup.AddComponent<CanvasGroup>();
            }
        }

        if (timer == null)
        {
            Debug.LogWarning("ChamberHud found no ChamberTimer in the scene.");
        }

        if (recorder == null)
        {
            Debug.LogWarning("ChamberHud found no TemporalRecorder in the scene; the record pop-up stays hidden.");
        }

        // Start hidden: no take exists yet.
        HideWidgetImmediate();
    }

    private void Update()
    {
        // Runs every frame so the pop-up reacts the same frame Q is pressed.
        UpdateRecordingWidget();

        // Text is throttled: 10 writes a second is smooth and allocates very little.
        if (Time.unscaledTime < nextUpdate)
        {
            return;
        }

        nextUpdate = Time.unscaledTime + 1f / Mathf.Max(1f, updatesPerSecond);
        UpdateText();
    }

    // ---- recording pop-up ----------------------------------------------

    private void UpdateRecordingWidget()
    {
        bool recording = recorder != null && recorder.IsRecording;
        bool rewinding = recorder != null && recorder.IsRewinding;

        if (recording || rewinding)
        {
            // Pop up immediately; cancel any pending fade.
            ShowWidget();
            idleTimer = 0f;

            if (recording)
            {
                recordSeconds = recorder.RecordingTime;
                ApplyBar(recorder.RecordingProgress, recordingColor);
            }
            else
            {
                // Rewinding: everything runs backward, so the bar drains and the
                // number counts down from the take length to 0.0s.
                float remaining = 1f - recorder.RewindProgress;
                recordSeconds = recorder.RewindTakeDuration * remaining;
                ApplyBar(remaining, rewindColor);
            }

            return;
        }

        // No take running: wait, then fade out.
        if (widgetState == WidgetState.Shown)
        {
            idleTimer += Time.unscaledDeltaTime;

            if (idleTimer >= hideDelay)
            {
                BeginFade();
            }
        }
        else if (widgetState == WidgetState.Fading)
        {
            StepFade();
        }
    }

    private void ShowWidget()
    {
        // Coming back from a fade: cancel it and restore full opacity.
        if (widgetState == WidgetState.Hidden)
        {
            SetPartsActive(true);
        }

        widgetState = WidgetState.Shown;

        if (recordCanvasGroup != null)
        {
            recordCanvasGroup.alpha = 1f;
        }
    }

    private void BeginFade()
    {
        // No group or no fade configured: just vanish after the delay.
        if (recordCanvasGroup == null || fadeOutDuration <= 0f)
        {
            HideWidgetImmediate();
            return;
        }

        widgetState = WidgetState.Fading;
        fadeTimer = 0f;
        fadeFromAlpha = recordCanvasGroup.alpha;
    }

    private void StepFade()
    {
        fadeTimer += Time.unscaledDeltaTime;

        float t = Mathf.Clamp01(fadeTimer / fadeOutDuration);
        recordCanvasGroup.alpha = Mathf.Lerp(fadeFromAlpha, 0f, t);

        if (t >= 1f)
        {
            HideWidgetImmediate();
        }
    }

    private void HideWidgetImmediate()
    {
        widgetState = WidgetState.Hidden;
        idleTimer = 0f;
        fadeTimer = 0f;
        recordSeconds = 0f;

        if (recordCanvasGroup != null)
        {
            recordCanvasGroup.alpha = 1f; // reset for the next pop-up
        }

        SetPartsActive(false);
    }

    private void SetPartsActive(bool active)
    {
        if (recordGroup != null)
        {
            recordGroup.SetActive(active);
            return;
        }

        // No group wired: hide the parts one by one.
        if (fillSlider != null) fillSlider.gameObject.SetActive(active);
        if (fillImage != null && (fillSlider == null || fillImage.gameObject != fillSlider.gameObject))
        {
            fillImage.gameObject.SetActive(active);
        }
        if (recordTimeLabel != null) recordTimeLabel.gameObject.SetActive(active);
    }

    private void ApplyBar(float amount, Color color)
    {
        // Slider and Image fillAmount use the same 0..1 idea.
        if (fillSlider != null)
        {
            fillSlider.value = Mathf.Clamp01(amount);
        }
        else if (fillImage != null)
        {
            fillImage.fillAmount = Mathf.Clamp01(amount);
        }

        if (barGraphic != null)
        {
            barGraphic.color = color;
        }
    }

    // ---- text ----------------------------------------------------------

    private void UpdateText()
    {
        if (timer != null)
        {
            float seconds = Mathf.Max(0f, timer.TimeRemaining);

            if (timerLabel != null)
            {
                timerLabel.text = FormatClock(seconds);
            }

            if (stabilityLabel != null)
            {
                stabilityLabel.text = BandName(seconds);
                stabilityLabel.color = BandColor(seconds);
            }
        }

        UpdateRecordLabel();
        UpdateLoops();
    }

    private void UpdateRecordLabel()
    {
        // Nothing to write while the pop-up is gone.
        if (recordTimeLabel == null || widgetState == WidgetState.Hidden || recorder == null)
        {
            return;
        }

        // Tenths, matching the chamber clock: 3.4s
        float max = recorder.MaxDuration;

        recordTimeLabel.text = showMaxInRecordLabel
            ? $"{recordSeconds:0.0} / {max:0.0}s"
            : $"{recordSeconds:0.0}s";
    }

    private void UpdateLoops()
    {
        if (loopsLabel == null)
        {
            return;
        }

        int loops = recorder != null ? recorder.LoopsUsed : 0;

        // Only touch the text when the number actually changed.
        if (loops == lastLoops)
        {
            return;
        }

        lastLoops = loops;
        loopsLabel.text = loopsPrefix + loops.ToString("00");
    }

    // ---- lookups -------------------------------------------------------

    private string BandName(float seconds)
    {
        if (seconds > stableAbove)
        {
            return "STABLE";
        }

        return seconds > unstableAbove ? "UNSTABLE" : "CRITICAL";
    }

    private Color BandColor(float seconds)
    {
        if (seconds > stableAbove)
        {
            return stableColor;
        }

        return seconds > unstableAbove ? unstableColor : criticalColor;
    }

    // 01:24.4
    private static string FormatClock(float seconds)
    {
        int tenths = Mathf.FloorToInt(seconds * 10f);
        int minutes = tenths / 600;
        int rest = tenths % 600;

        return $"{minutes:00}:{rest / 10:00}.{rest % 10}";
    }
}
