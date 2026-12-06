using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Single-player game-over panel.
// Shows a full-screen panel with Play Again / Back to Lobby / Main Menu buttons.
// Other scripts can check GameOverController.Frozen to block input.
// Attach to the Canvas (or any scene object) and wire the fields in the inspector.
public class GameOverController : MonoBehaviour
{
    [Header("UI")]
    [SerializeField] private GameObject panel;               // full-screen "You Died" panel
    [SerializeField] private Button playAgainButton;         // → reload level one
    [SerializeField] private Button lobbyButton;             // kept for old wiring; also reloads the level
    [SerializeField] private Button mainMenuButton;          // → back to the menu

    [Header("Scenes")]
    [Tooltip("Must match the scene names in Build Settings exactly.")]
    [SerializeField] private string levelOneScene = "Testing zone";
    [SerializeField] private string lobbyScene    = "Testing zone";
    [SerializeField] private string mainMenuScene = "Main Menu";

    // Simple global flag: gameplay code can read this to freeze while dead.
    public static bool Frozen { get; private set; }

    private bool loading;   // guards double-clicks → double LoadScene

    void Awake()
    {
        // Wire the buttons once.
        if (playAgainButton != null) playAgainButton.onClick.AddListener(OnPlayAgainClicked);
        if (lobbyButton     != null) lobbyButton.onClick.AddListener(OnLobbyClicked);
        if (mainMenuButton  != null) mainMenuButton.onClick.AddListener(OnMainMenuClicked);

        // A fresh scene always starts alive (the static flag survives scene loads).
        SetFrozen(false);
    }

    // Called by ChamberGameOver / HurtZone when the run ends.
    public void TriggerGameOver()
    {
        SetFrozen(true);
    }

    void SetFrozen(bool value)
    {
        Frozen = value;
        if (panel != null) panel.SetActive(value);
    }

    // ---- buttons ----
    private void OnPlayAgainClicked() => Load(levelOneScene);
    private void OnLobbyClicked()     => Load(lobbyScene);

    private void OnMainMenuClicked()
    {
        Load(mainMenuScene);
    }

    // One place for scene loads so the static flag and time always get reset.
    private void Load(string sceneName)
    {
        if (loading) return;   // only once per death

        if (string.IsNullOrEmpty(sceneName))
        {
            Debug.LogError("GameOverController: scene name is empty. Set it in the inspector.");
            return;
        }

        loading = true;
        SetFrozen(false);

        // The pause menu may have been open; never carry timeScale = 0 into a new scene.
        Time.timeScale = 1f;

        SceneManager.LoadScene(sceneName);
    }
}
