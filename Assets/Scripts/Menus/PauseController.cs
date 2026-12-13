using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Single-player pause menu.
// Esc toggles pause; Esc closes Settings before it ever unpauses.
// Pause freezes the game with Time.timeScale = 0 (the only script that writes it),
// so nothing needs to know about pausing individually.
// Attach to a scene object (e.g. the Canvas) and wire the fields in the inspector.
public class PauseController : MonoBehaviour
{
    [Header("UI")]
    [SerializeField] private GameObject pausePanel;
    [SerializeField] private TMP_Text  pausedByText;   // kept for old scene wiring; shows "Paused"
    [SerializeField] private GameObject settingsPanel;

    [Header("Buttons")]
    [SerializeField] private Button resumeButton;
    [SerializeField] private Button settingsButton;
    [SerializeField] private Button mainMenuButton;
    [SerializeField] private Button quitButton;

    [Header("Scenes")]
    [Tooltip("Must match the scene name in Build Settings exactly.")]
    [SerializeField] private string mainMenuScene = "Main Menu";

    // Other scripts can ask "is the game paused?" without finding this component.
    public static bool SessionPaused { get; private set; }

    private bool paused;

    void Awake()
    {
        // Wire UI buttons once. They all call simple local methods now.
        if (resumeButton   != null) resumeButton.onClick.AddListener(Resume);
        if (settingsButton != null) settingsButton.onClick.AddListener(OpenSettings);
        if (mainMenuButton != null) mainMenuButton.onClick.AddListener(LeaveToMenu);
        if (quitButton     != null) quitButton.onClick.AddListener(QuitGame);

        // Start clean: unpaused, running at normal speed.
        SetPaused(false);
    }

    void Update()
    {
        // Old Input Manager (this project's active handler).
        if (Input.GetKeyDown(KeyCode.Escape))
        {
            // Esc backs out of Settings FIRST — it never touches the pause state.
            if (settingsPanel != null && settingsPanel.activeSelf)
            {
                CloseSettings();
                return;
            }

            SetPaused(!paused);
        }
    }

    // ---- pause state ----
    public void SetPaused(bool value)
    {
        paused = value;
        SessionPaused = value;

        if (pausePanel != null) pausePanel.SetActive(value);
        if (resumeButton != null) resumeButton.interactable = value;

        if (pausedByText != null)
            pausedByText.text = value ? "Paused" : string.Empty;

        // Freeze / resume the whole game. Only this script writes timeScale.
        Time.timeScale = value ? 0f : 1f;
    }

    public void Resume() => SetPaused(false);

    // ---- settings panel ----
    public void OpenSettings()
    {
        if (settingsPanel != null) settingsPanel.SetActive(true);
    }

    public void CloseSettings()
    {
        if (settingsPanel != null) settingsPanel.SetActive(false);
    }

    // ---- buttons ----
    public void LeaveToMenu()
    {
        // Back to real time or the menu would be frozen too.
        Time.timeScale = 1f;
        SessionPaused = false;
        SceneManager.LoadScene(mainMenuScene);
    }

    public void QuitGame()
    {
        Time.timeScale = 1f;

#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;   // stops Play mode in the editor
#else
        Application.Quit();
#endif
    }

    // Safety net: if this object is destroyed while paused (scene change),
    // always restore real time.
    void OnDisable()
    {
        if (paused)
        {
            paused = false;
            SessionPaused = false;
            Time.timeScale = 1f;
        }
    }
}
