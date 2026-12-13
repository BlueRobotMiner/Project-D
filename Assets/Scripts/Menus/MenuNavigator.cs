using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Single-player main menu navigation.
// Every panel (main menu, settings, credits) is a GameObject toggled here, with a
// small history stack so Esc/Back walks back through whatever the player opened —
// never "hide and pray".
//
// Back buttons: drag each panel's Back button into its slot below and the navigator
// wires it to Back() at startup. Do NOT also wire those buttons' OnClick to OnBack —
// one click would then run Back twice and skip a level of history.
public class MenuNavigator : MonoBehaviour
{
    [Header("Panels")]
    [SerializeField] private GameObject mainMenuPanel;
    [SerializeField] private GameObject settingsPanel;
    [SerializeField] private GameObject creditsPanel;

    [Header("Back Buttons (auto-wired at startup)")]
    [Tooltip("Back button inside the Settings panel → returns to Main Menu.")]
    [SerializeField] private Button settingsBackButton;
    [Tooltip("Back button inside the Credits panel → returns to Main Menu.")]
    [SerializeField] private Button creditsBackButton;

    [Header("Scenes")]
    [Tooltip("Gameplay scene loaded by Play. Must be in Build Settings.")]
    [SerializeField] private string prototypeSceneName = "Testing zone";

    private readonly System.Collections.Generic.Stack<GameObject> history = new();

    void Awake()
    {
        // Wire every back button through the SAME rule — Back() handles "no history → main menu".
        Wire(settingsBackButton);
        Wire(creditsBackButton);
    }

    void Start() => Show(mainMenuPanel);   // always land on the main menu

    void Update()
    {
        // Old Input Manager (this project's active handler): Esc = Back.
        if (Input.GetKeyDown(KeyCode.Escape))
            Back();
    }

    // ---- wire to Play / Settings / Credits / Quit via OnClick ----------
    // Single-player: Play goes straight into the level, no server browser.
    public void OnPlay()     => LoadPrototype();
    public void OnSettings() => Show(settingsPanel);
    public void OnCredits()  => Show(creditsPanel);
    public void OnQuit()
    {
        // A build closes when Quit is pressed. In the Editor Application.Quit()
        // is silently ignored, so stop Play mode instead - otherwise the button
        // looks broken while you are testing.
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }
    public void OnBack()     => Back();

    public void LoadPrototype()
    {
        string target = prototypeSceneName;

        // Guard: a leftover serialized value (e.g. "PlayGround") would throw an
        // exception if that scene isn't in Build Settings. Fall back to the
        // first build scene instead of leaving Play dead.
        if (!IsInBuild(target) && SceneManager.sceneCountInBuildSettings > 0)
        {
            string path = SceneUtility.GetScenePathByBuildIndex(0);
            string fallback = Path.GetFileNameWithoutExtension(path);

            Debug.LogWarning($"Scene '{target}' is not in Build Settings. Loading '{fallback}' instead.");
            target = fallback;
        }

        SceneManager.LoadScene(target);
    }

    // ---- core ----------------------------------------------------------
    public void Show(GameObject panel)
    {
        if (panel == null) return;                            // slot not wired yet — do nothing, don't crash

        if (panel == mainMenuPanel) history.Clear();          // main menu is the root
        else if (panel.activeInHierarchy && history.Count > 0 && history.Peek() == panel) return;

        HideAll();
        panel.SetActive(true);
        history.Push(panel);
    }

    public void Back()
    {
        if (history.Count <= 1) { Show(mainMenuPanel); return; }   // already home (or nowhere to go)
        history.Pop();                                             // drop current
        HideAll();
        history.Peek().SetActive(true);
    }

    void HideAll()
    {
        if (mainMenuPanel) mainMenuPanel.SetActive(false);
        if (settingsPanel) settingsPanel.SetActive(false);
        if (creditsPanel)  creditsPanel.SetActive(false);
    }

    // One-liner wiring: the button exists → it backs out exactly like Esc.
    void Wire(Button b)
    {
        if (b != null) b.onClick.AddListener(Back);
    }

    // True when a scene with this name is enabled in Build Settings.
    bool IsInBuild(string sceneName)
    {
        for (int i = 0; i < SceneManager.sceneCountInBuildSettings; i++)
        {
            string path = SceneUtility.GetScenePathByBuildIndex(i);
            if (Path.GetFileNameWithoutExtension(path) == sceneName)
                return true;
        }
        return false;
    }
}
