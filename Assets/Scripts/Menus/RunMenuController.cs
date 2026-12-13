using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Owns the three in-game menus: Pause, Game Over, Level Complete.
//
// Rules this script enforces:
//  - Opening any menu hides the HUD canvas, unlocks the cursor, freezes the
//    game (Time.timeScale = 0) and takes control away from the player.
//  - Only the menu can be navigated: W/S or Up/Down moves, Enter/Space picks,
//    Esc backs out (Pause -> resume, Game Over / Complete -> main menu), R retries.
//  - Level Select buttons are disabled on purpose: that feature is not in the
//    prototype, so they are greyed out instead of pretending to work.
//
// Put this on the "Menu Canvas" object. Panels and buttons are found by name,
// so the only things you must drag in are the text labels you want filled.
//
// Efficiency: nothing here runs per frame except the small input check. Menu
// text is written once when a panel opens, never in Update. No LINQ, no GC
// churn while a menu is on screen.
public class RunMenuController : MonoBehaviour
{
    public enum Page { None, Pause, Settings, Complete, GameOver }

    [Header("Panels (found by name under this object if left empty)")]
    [SerializeField] private GameObject pausePanel;
    [SerializeField] private GameObject gameOverPanel;
    [SerializeField] private GameObject levelCompletePanel;
    [SerializeField] private GameObject settingsPanel;

    [Header("HUD")]
    [Tooltip("HUD's own canvas. Hidden while any menu is open.")]
    [SerializeField] private GameObject hudCanvas;
    [SerializeField] private bool hideHudInMenus = true;

    [Header("Chamber")]
    [SerializeField] private string chamberDisplayName = "CHAMBER 01: FIRST REFLECTION";

    [Tooltip("Must match the scene name in Build Settings.")]
    [SerializeField] private string mainMenuScene = "Main Menu";

    [Tooltip("Leave empty to replay the current chamber (only one exists in the prototype).")]
    [SerializeField] private string nextChamberScene = "";

    [Header("Pause Stats")]
    [SerializeField] private TMP_Text pauseChamberLabel;
    [SerializeField] private TMP_Text pauseLoopsLabel;
    [SerializeField] private TMP_Text pauseTimerLabel;
    [SerializeField] private TMP_Text pauseTargetLabel;
    [SerializeField] private TMP_Text pauseBestLabel;

    [Header("Game Over Stats")]
    [SerializeField] private TMP_Text gameOverChamberLabel;
    [SerializeField] private TMP_Text gameOverCauseLabel;        // subtitle under GAME OVER
    [SerializeField] private TMP_Text gameOverCauseDetailLabel;  // "Cause of failure" line
    [SerializeField] private TMP_Text gameOverElapsedLabel;
    [SerializeField] private TMP_Text gameOverLoopsLabel;

    [Header("Level Complete Stats")]
    [SerializeField] private TMP_Text completeChamberLabel;
    [SerializeField] private TMP_Text completeRemainingLabel;
    [SerializeField] private TMP_Text completeElapsedLabel;
    [SerializeField] private TMP_Text completeLoopsLabel;
    [SerializeField] private TMP_Text completeBestLabel;

    [Header("Stars")]
    [Tooltip("The three star images. Star 1 = finish, stars 2 and 3 = speed.")]
    [SerializeField] private Image[] stars = new Image[3];

    public enum StarRule
    {
        FinishTime,     // star = finished FAST (elapsed <= threshold)
        TimeRemaining   // star = finished with time LEFT (remaining >= threshold)
    }

    [Tooltip("Time Remaining is the countdown rule: end the run with at least the seconds below left. " +
             "Finish Time instead rewards a short run.")]
    [SerializeField] private StarRule starRule = StarRule.TimeRemaining;

    [Tooltip("Star 2: finish with AT LEAST this much time left (easy pass). " +
             "Finish Time: finish within this many seconds.")]
    [SerializeField] private float star2Seconds = 30f;

    [Tooltip("Star 3: finish with AT LEAST this much time left (must be higher than star 2). " +
             "Finish Time: finish within this many seconds.")]
    [SerializeField] private float star3Seconds = 75f;

    [Tooltip("Optional label that explains the star rules. Leave empty to keep your own text.")]
    [SerializeField] private TMP_Text starRuleLabel;

    [SerializeField] private Color starEarnedColor = new Color(1f, 0.84f, 0.2f, 1f);
    [SerializeField] private Color starLostColor = new Color(0.22f, 0.24f, 0.28f, 0.75f);

    // --- runtime ---
    public static RunMenuController Instance { get; private set; }

    // Read by the recorder and portal so gameplay stays frozen behind a menu.
    public static bool MenuOpen { get; private set; }

    private Page page = Page.None;

    private PlayerController player;
    private ChamberTimer timer;
    private TemporalRecorder recorder;

    // Buttons found inside each panel, wired once in Awake.
    private Button pauseResume, pauseRestart, pauseSettings, pauseMainMenu;
    private Button overRestart, overMainMenu;
    private Button completeContinue, completeRestart, completeMainMenu;
    private Button settingsBack;

    // Keyboard navigation list, rebuilt each time a panel opens.
    private readonly List<Button> navButtons = new List<Button>();
    private int navIndex;

    private bool loadingScene;

    public bool IsMenuOpen => page != Page.None;

    private void Awake()
    {
        // A freshly loaded scene must always start with real time and no menu.
        Instance = this;
        MenuOpen = false;
        Time.timeScale = 1f;

        // We drive keyboard navigation ourselves, so stop the EventSystem from
        // also moving/submitting on the same key press (that would double-click).
        if (EventSystem.current != null)
        {
            EventSystem.current.sendNavigationEvents = false;
        }

        player = FindObjectOfType<PlayerController>();
        timer = FindObjectOfType<ChamberTimer>();
        recorder = FindObjectOfType<TemporalRecorder>();

        FindPanels();
        FindButtons();
        DisableLevelSelect();
        HideAllPanels();
    }

    // ---- opening -------------------------------------------------------

    // Esc, from gameplay.
    public void OpenPause()
    {
        if (page != Page.None || loadingScene)
        {
            return;
        }

        // Never open pause on top of the game-over rewind.
        if (ChamberGameOver.InputLocked)
        {
            return;
        }

        RefreshPauseStats();
        ShowPage(Page.Pause, pausePanel);
    }

    // Called by LevelPortal when the player walks through the exit.
    public void ShowLevelComplete()
    {
        if (page != Page.None)
        {
            return;
        }

        if (timer == null) timer = FindObjectOfType<ChamberTimer>();
        if (recorder == null) recorder = FindObjectOfType<TemporalRecorder>();

        float elapsed = timer != null ? timer.Elapsed : 0f;
        float remaining = timer != null ? timer.TimeRemaining : 0f;
        float starting = timer != null ? timer.StartingTime : 0f;

        // Stop the clock: the chamber is finished, nothing should expire behind the panel.
        if (timer != null)
        {
            timer.enabled = false;
        }

        int loops = recorder != null ? recorder.LoopsUsed : 0;

        // Best time is stored per scene, so future chambers get their own record.
        float best = PlayerPrefs.GetFloat(BestKey(), -1f);
        bool newRecord = best < 0f || elapsed < best;

        if (newRecord)
        {
            best = elapsed;
            PlayerPrefs.SetFloat(BestKey(), best);
            PlayerPrefs.Save();
        }

        Fill(completeChamberLabel, chamberDisplayName);
        Fill(completeRemainingLabel, $"{FormatLong(remaining)} / {FormatShort(starting)}");
        Fill(completeElapsedLabel, FormatLong(elapsed));
        Fill(completeLoopsLabel, loops.ToString("00"));
        Fill(completeBestLabel, FormatLong(best) + (newRecord ? " (NEW RECORD)" : string.Empty));

        UpdateStars(remaining, elapsed);
        FillStarRuleText();

        ShowPage(Page.Complete, levelCompletePanel);
    }

    // Called by ChamberGameOver after the fast rewind finishes.
    public void ShowGameOver(string cause)
    {
        if (page != Page.None)
        {
            return;
        }

        if (timer == null) timer = FindObjectOfType<ChamberTimer>();
        if (recorder == null) recorder = FindObjectOfType<TemporalRecorder>();

        float elapsed = timer != null ? timer.Elapsed : 0f;
        int loops = recorder != null ? recorder.LoopsUsed : 0;

        string reason = string.IsNullOrEmpty(cause) ? "CHRONO-STABILITY DEPLETED" : cause;

        Fill(gameOverChamberLabel, chamberDisplayName);
        Fill(gameOverCauseLabel, reason);
        Fill(gameOverCauseDetailLabel, reason);

        // Captions ("TIME ELAPSED:", "LOOPS USED:") are their own labels in the
        // scene, so these receive the value only.
        Fill(gameOverElapsedLabel, FormatLong(elapsed));
        Fill(gameOverLoopsLabel, loops.ToString("00"));

        ShowPage(Page.GameOver, gameOverPanel);
    }

    // ---- closing -------------------------------------------------------

    // Resume from the pause menu.
    public void Resume()
    {
        if (page == Page.GameOver || page == Page.Complete)
        {
            return; // those two only leave by loading a scene
        }

        CloseMenus();

        // Hand control back. The level intro may technically still be running,
        // so if that ever happens, pause again instead of walking mid-intro.
        if (player == null) player = FindObjectOfType<PlayerController>();
        if (player != null) player.SetControlEnabled(true);
    }

    public void OpenSettings()
    {
        if (page != Page.Pause)
        {
            return;
        }

        page = Page.Settings;

        if (pausePanel != null) pausePanel.SetActive(false);
        if (settingsPanel != null) settingsPanel.SetActive(true);

        BuildNav(settingsPanel);
    }

    public void BackToPause()
    {
        if (page != Page.Settings)
        {
            return;
        }

        page = Page.Pause;

        if (settingsPanel != null) settingsPanel.SetActive(false);
        if (pausePanel != null) pausePanel.SetActive(true);

        RefreshPauseStats();
        BuildNav(pausePanel);
    }

    public void RetryChamber()
    {
        if (loadingScene)
        {
            return;
        }

        LoadScene(SceneManager.GetActiveScene().buildIndex);
    }

    public void ContinueNextChamber()
    {
        if (loadingScene)
        {
            return;
        }

        // No Chamber 02 exists yet, so "continue" replays this chamber.
        if (!string.IsNullOrEmpty(nextChamberScene) && IsInBuild(nextChamberScene))
        {
            LoadScene(nextChamberScene);
            return;
        }

        RetryChamber();
    }

    public void LoadMainMenu()
    {
        if (loadingScene)
        {
            return;
        }

        if (!IsInBuild(mainMenuScene))
        {
            Debug.LogError($"RunMenuController: scene '{mainMenuScene}' is not in Build Settings. " +
                           "Add it under File > Build Settings.");
            return;
        }

        LoadScene(mainMenuScene);
    }

    // ---- input ---------------------------------------------------------

    private void Update()
    {
        if (page == Page.None)
        {
            // Esc opens pause, but never during the game-over rewind.
            if (Input.GetKeyDown(KeyCode.Escape) && !ChamberGameOver.InputLocked)
            {
                OpenPause();
            }
            return;
        }

        if (loadingScene)
        {
            return;
        }

        if (Input.GetKeyDown(KeyCode.Escape))
        {
            if (page == Page.Settings) BackToPause();
            else if (page == Page.Pause) Resume();
            else LoadMainMenu();
            return;
        }

        if (Input.GetKeyDown(KeyCode.R))
        {
            RetryChamber();
            return;
        }

        // W/S and arrows walk the buttons; Enter, Numpad Enter or Space picks.
        if (Input.GetKeyDown(KeyCode.W) || Input.GetKeyDown(KeyCode.UpArrow))
        {
            MoveSelection(-1);
        }
        else if (Input.GetKeyDown(KeyCode.S) || Input.GetKeyDown(KeyCode.DownArrow))
        {
            MoveSelection(1);
        }
        else if (Input.GetKeyDown(KeyCode.Return) ||
                 Input.GetKeyDown(KeyCode.KeypadEnter) ||
                 Input.GetKeyDown(KeyCode.Space))
        {
            ActivateSelection();
        }
    }

    private void MoveSelection(int step)
    {
        if (navButtons.Count == 0)
        {
            return;
        }

        // The mouse may have selected something else; follow it before moving.
        SyncIndexFromSelection();

        navIndex = (navIndex + step + navButtons.Count) % navButtons.Count;
        HighlightSelection();
    }

    private void ActivateSelection()
    {
        if (navButtons.Count == 0)
        {
            return;
        }

        SyncIndexFromSelection();

        Button button = navButtons[Mathf.Clamp(navIndex, 0, navButtons.Count - 1)];
        if (button != null && button.interactable)
        {
            button.onClick.Invoke();
        }
    }

    private void SyncIndexFromSelection()
    {
        if (EventSystem.current == null)
        {
            return;
        }

        GameObject selected = EventSystem.current.currentSelectedGameObject;
        if (selected == null)
        {
            return;
        }

        int index = navButtons.FindIndex(b => b != null && b.gameObject == selected);
        if (index >= 0)
        {
            navIndex = index;
        }
    }

    private void HighlightSelection()
    {
        if (EventSystem.current == null || navButtons.Count == 0)
        {
            return;
        }

        Button button = navButtons[Mathf.Clamp(navIndex, 0, navButtons.Count - 1)];
        if (button != null)
        {
            EventSystem.current.SetSelectedGameObject(button.gameObject);
        }
    }

    private void BuildNav(GameObject panel)
    {
        navButtons.Clear();
        navIndex = 0;

        if (panel == null)
        {
            return;
        }

        // Only buttons the player can actually press are navigable.
        foreach (Button button in panel.GetComponentsInChildren<Button>(true))
        {
            if (button != null && button.interactable && button.gameObject.activeInHierarchy)
            {
                navButtons.Add(button);
            }
        }

        // Top-to-bottom, matching what the player sees.
        navButtons.Sort((a, b) =>
            ((RectTransform)b.transform).position.y.CompareTo(((RectTransform)a.transform).position.y));

        HighlightSelection();
    }

    // ---- page plumbing --------------------------------------------------

    private void ShowPage(Page next, GameObject panel)
    {
        page = next;
        MenuOpen = true;

        HideAllPanels();
        if (panel != null) panel.SetActive(true);

        // The HUD lives on a SEPARATE canvas, so it must be hidden explicitly.
        if (hideHudInMenus && hudCanvas != null) hudCanvas.SetActive(false);

        if (player == null) player = FindObjectOfType<PlayerController>();
        if (player != null) player.SetControlEnabled(false);

        Time.timeScale = 0f;

        // Menus are clicked and keyboard-driven, so the cursor must be free.
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        BuildNav(panel);
    }

    private void CloseMenus()
    {
        page = Page.None;
        MenuOpen = false;

        HideAllPanels();

        if (hideHudInMenus && hudCanvas != null) hudCanvas.SetActive(true);

        Time.timeScale = 1f;

        // Back to gameplay: hide and re-lock the cursor.
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    private void LoadScene(string sceneName)
    {
        if (loadingScene)
        {
            return;
        }

        if (!IsInBuild(sceneName))
        {
            Debug.LogError($"RunMenuController: scene '{sceneName}' is not in Build Settings.");
            return;
        }

        loadingScene = true;

        // Never carry a frozen clock into the next scene.
        Time.timeScale = 1f;
        MenuOpen = false;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        SceneManager.LoadScene(sceneName);
    }

    private void LoadScene(int buildIndex)
    {
        if (loadingScene)
        {
            return;
        }

        loadingScene = true;

        Time.timeScale = 1f;
        MenuOpen = false;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        SceneManager.LoadScene(buildIndex);
    }

    private void RefreshPauseStats()
    {
        if (timer == null) timer = FindObjectOfType<ChamberTimer>();
        if (recorder == null) recorder = FindObjectOfType<TemporalRecorder>();

        float remaining = timer != null ? timer.TimeRemaining : 0f;
        float starting = timer != null ? timer.StartingTime : 0f;
        int loops = recorder != null ? recorder.LoopsUsed : 0;

        float best = PlayerPrefs.GetFloat(BestKey(), -1f);

        Fill(pauseChamberLabel, chamberDisplayName);
        Fill(pauseLoopsLabel, loops.ToString("00"));
        Fill(pauseTimerLabel, FormatLong(remaining));
        Fill(pauseTargetLabel, FormatShort(starting));
        Fill(pauseBestLabel, best < 0f ? "--:--.-" : FormatLong(best));
    }

    private void UpdateStars(float remaining, float elapsed)
    {
        if (stars == null)
        {
            return;
        }

        // Star 1 is always earned by finishing. Stars 2 and 3 need the speed mark.
        bool starTwo = StarEarned(star2Seconds, remaining, elapsed);
        bool starThree = StarEarned(star3Seconds, remaining, elapsed);

        for (int i = 0; i < stars.Length; i++)
        {
            if (stars[i] == null)
            {
                continue;
            }

            bool earned = i == 0 || (i == 1 && starTwo) || (i == 2 && starThree);
            stars[i].color = earned ? starEarnedColor : starLostColor;
        }
    }

    // One place for "did the player beat this threshold under the chosen rule".
    private bool StarEarned(float threshold, float remaining, float elapsed)
    {
        return starRule == StarRule.FinishTime
            ? elapsed <= threshold
            : remaining >= threshold;
    }

    private void FillStarRuleText()
    {
        if (starRuleLabel == null)
        {
            return;
        }

        string two = FormatShort(star2Seconds);
        string three = FormatShort(star3Seconds);

        starRuleLabel.text = starRule == StarRule.FinishTime
            ? $"STAR 1: FINISH   STAR 2: UNDER {two}   STAR 3: UNDER {three}"
            : $"STAR 1: FINISH   STAR 2: {two}+ LEFT   STAR 3: {three}+ LEFT";
    }

    // ---- scene lookup / setup -------------------------------------------

    private void FindPanels()
    {
        if (pausePanel == null) pausePanel = FindChild("Pause menu");
        if (gameOverPanel == null) gameOverPanel = FindChild("Game over menu");
        if (levelCompletePanel == null) levelCompletePanel = FindChild("Level complete menu");
        if (settingsPanel == null) settingsPanel = FindChild("Settings Panel");

        if (hudCanvas == null)
        {
            // HUD Canvas is a sibling that is already active at startup.
            GameObject found = GameObject.Find("Hud Canvas");
            if (found != null) hudCanvas = found;
        }
    }

    // Looks for a direct child by name. Works on inactive objects, unlike
    // GameObject.Find, which only sees active ones.
    private GameObject FindChild(string childName)
    {
        for (int i = 0; i < transform.childCount; i++)
        {
            Transform child = transform.GetChild(i);
            if (child.name.Trim().Equals(childName, System.StringComparison.OrdinalIgnoreCase))
            {
                return child.gameObject;
            }
        }

        Debug.LogWarning($"RunMenuController: could not find a child named '{childName}'. Wire the panel field.");
        return null;
    }

    private void FindButtons()
    {
        // Pause
        pauseResume = FindButton(pausePanel, "resume");
        pauseRestart = FindButton(pausePanel, "restart");
        pauseSettings = FindButton(pausePanel, "options");
        pauseMainMenu = FindButton(pausePanel, "main menu");

        // Game over
        overRestart = FindButton(gameOverPanel, "restart");
        overMainMenu = FindButton(gameOverPanel, "main menu");

        // Level complete
        completeContinue = FindButton(levelCompletePanel, "resume");
        completeRestart = FindButton(levelCompletePanel, "restart");
        completeMainMenu = FindButton(levelCompletePanel, "main menu");

        // Settings
        settingsBack = FindButton(settingsPanel, "back button");

        Wire(pauseResume, Resume);
        Wire(pauseRestart, RetryChamber);
        Wire(pauseSettings, OpenSettings);
        Wire(pauseMainMenu, LoadMainMenu);

        Wire(overRestart, RetryChamber);
        Wire(overMainMenu, LoadMainMenu);

        Wire(completeContinue, ContinueNextChamber);
        Wire(completeRestart, RetryChamber);
        Wire(completeMainMenu, LoadMainMenu);

        Wire(settingsBack, BackToPause);
    }

    // Finds the first Button under a panel whose name contains the keyword.
    private static Button FindButton(GameObject panel, string keyword)
    {
        if (panel == null)
        {
            return null;
        }

        foreach (Button button in panel.GetComponentsInChildren<Button>(true))
        {
            if (button.name.Trim().ToLowerInvariant().Contains(keyword))
            {
                return button;
            }
        }

        return null;
    }

    private static void Wire(Button button, UnityEngine.Events.UnityAction action)
    {
        if (button != null)
        {
            button.onClick.AddListener(action);
        }
    }

    private void DisableLevelSelect()
    {
        // Level select is not part of the prototype: make it visibly unavailable.
        DisableLevelSelect(pausePanel);
        DisableLevelSelect(gameOverPanel);
        DisableLevelSelect(levelCompletePanel);
    }

    private static void DisableLevelSelect(GameObject panel)
    {
        if (panel == null)
        {
            return;
        }

        foreach (Button button in panel.GetComponentsInChildren<Button>(true))
        {
            if (!button.name.ToLowerInvariant().Contains("level select"))
            {
                continue;
            }

            button.interactable = false;

            // Dim the label so it reads as "not available" even if the button's
            // own colour transition is not set up.
            foreach (TMP_Text label in button.GetComponentsInChildren<TMP_Text>(true))
            {
                Color color = label.color;
                color.a = 0.35f;
                label.color = color;
            }
        }
    }

    private void HideAllPanels()
    {
        if (pausePanel != null) pausePanel.SetActive(false);
        if (gameOverPanel != null) gameOverPanel.SetActive(false);
        if (levelCompletePanel != null) levelCompletePanel.SetActive(false);
        if (settingsPanel != null) settingsPanel.SetActive(false);
    }

    private string BestKey()
    {
        return "best_" + SceneManager.GetActiveScene().name;
    }

    private static bool IsInBuild(string sceneName)
    {
        if (string.IsNullOrEmpty(sceneName))
        {
            return false;
        }

        for (int i = 0; i < SceneManager.sceneCountInBuildSettings; i++)
        {
            string path = SceneUtility.GetScenePathByBuildIndex(i);

            if (System.IO.Path.GetFileNameWithoutExtension(path) == sceneName)
            {
                return true;
            }
        }

        return false;
    }

    private static void Fill(TMP_Text label, string text)
    {
        // Null-safe: an unwired label is simply skipped.
        if (label != null)
        {
            label.text = text;
        }
    }

    // 01:12.8
    private static string FormatLong(float seconds)
    {
        if (seconds < 0f) seconds = 0f;

        int tenths = Mathf.FloorToInt(seconds * 10f);
        int minutes = tenths / 600;
        int rest = tenths % 600;

        return $"{minutes:00}:{rest / 10:00}.{rest % 10}";
    }

    // 1:30
    private static string FormatShort(float seconds)
    {
        if (seconds < 0f) seconds = 0f;

        int total = Mathf.FloorToInt(seconds);
        return $"{total / 60}:{total % 60:00}";
    }

    // Safety net: if this object is disabled mid-menu, never leave the game frozen.
    private void OnDisable()
    {
        if (MenuOpen)
        {
            MenuOpen = false;
            Time.timeScale = 1f;
        }
    }
}
