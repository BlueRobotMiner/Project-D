using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

// Level intro / "loading" beat for a gameplay scene.
// On scene load the screen starts covered by a black panel, shows the level
// name and the time the player gets, then fades out and UNFREEZES the
// ChamberTimer so the countdown only starts once the player can see the level.
//
// Setup (optional — it still holds the timer without any UI):
//   1. Canvas (Screen Space - Overlay) → child "Level Intro" with a CanvasGroup.
//   2. Full-screen black Image inside it (Alpha 255).
//   3. Two TMP labels: level name, and the time line.
//   4. Add this component (on the Canvas is fine) and drag the fields in.
// Leave Level Name empty to use the scene's name automatically.
public class LevelIntro : MonoBehaviour
{
    [Header("UI (optional)")]
    [Tooltip("CanvasGroup of the full-screen black panel. Starts fully visible.")]
    [SerializeField] private CanvasGroup fadeGroup;

    [Tooltip("Big level title. Empty field = uses the scene name.")]
    [SerializeField] private TMP_Text levelNameLabel;

    [Tooltip("Shows something like 'Time allowed: 90s'.")]
    [SerializeField] private TMP_Text timeLabel;

    [Tooltip("Optional display name. Leave empty to use the scene's name.")]
    [SerializeField] private string levelDisplayName = "";

    [Header("Timing")]
    [Tooltip("Seconds the title stays on screen before fading.")]
    [SerializeField] private float holdTime = 1.2f;

    [Tooltip("Seconds the panel takes to fade out.")]
    [SerializeField] private float fadeOutTime = 0.6f;

    [Header("Player")]
    [Tooltip("Freeze movement until the intro finishes so nobody walks off while blind.")]
    [SerializeField] private bool freezePlayer = true;

    [Header("References")]
    [Tooltip("Leave empty to auto-find the scene's ChamberTimer.")]
    [SerializeField] private ChamberTimer chamberTimer;

    private PlayerController player;

    private void Awake()
    {
        // Auto-find so the scene only needs the UI wired.
        if (chamberTimer == null)
        {
            chamberTimer = FindObjectOfType<ChamberTimer>();
        }

        player = FindObjectOfType<PlayerController>();

        // Cover the screen BEFORE the first frame renders, so the cut into the
        // level is never visible.
        if (fadeGroup != null)
        {
            fadeGroup.alpha = 1f;
            fadeGroup.blocksRaycasts = true;
        }
    }

    private void Start()
    {
        // Hold the countdown until the fade is done. ChamberTimer.Awake has
        // already set the time to its starting value, so nothing drains yet.
        if (chamberTimer != null)
        {
            chamberTimer.enabled = false;
        }

        // Fill in the text.
        if (levelNameLabel != null)
        {
            levelNameLabel.text = string.IsNullOrEmpty(levelDisplayName)
                ? SceneManager.GetActiveScene().name
                : levelDisplayName;
        }

        if (timeLabel != null && chamberTimer != null)
        {
            timeLabel.text = $"Time allowed: {Mathf.RoundToInt(chamberTimer.StartingTime)}s";
        }

        // Freeze the player while the screen is covered.
        if (freezePlayer && player != null)
        {
            player.SetControlEnabled(false);
        }

        StartCoroutine(PlayIntro());
    }

    private IEnumerator PlayIntro()
    {
        // Unscaled time: a leftover Time.timeScale = 0 (e.g. the pause menu)
        // can never leave the intro stuck on screen.
        yield return new WaitForSecondsRealtime(holdTime);

        float elapsed = 0f;

        while (elapsed < fadeOutTime)
        {
            elapsed += Time.unscaledDeltaTime;

            if (fadeGroup != null)
            {
                fadeGroup.alpha = 1f - Mathf.Clamp01(elapsed / Mathf.Max(0.01f, fadeOutTime));
            }

            yield return null;
        }

        // Fully clear the panel.
        if (fadeGroup != null)
        {
            fadeGroup.alpha = 0f;
            fadeGroup.blocksRaycasts = false;

            // Hide it so a full-screen transparent Image costs nothing.
            fadeGroup.gameObject.SetActive(false);
        }

        // Let the player move, then start the countdown.
        if (player != null)
        {
            player.SetControlEnabled(true);
        }

        if (chamberTimer != null)
        {
            chamberTimer.enabled = true;
        }
    }
}
