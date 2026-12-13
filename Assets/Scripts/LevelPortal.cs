using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;

// Level-complete portal. Walk into it and the target scene loads.
// - Trigger only: it never blocks or pushes the player.
// - Only the live player counts; ghost echoes are ignored.
// - If the target scene is missing from Build Settings it logs an error
//   instead of throwing, so a playtest keeps running.
// Setup: put this on an empty (or a graybox cube), add a BoxCollider,
// size it to the doorway, and type the scene name in the inspector.
public class LevelPortal : MonoBehaviour
{
    [Header("Scene")]
    [Tooltip("Scene to load. Must be added to Build Settings.")]
    [SerializeField] private string targetSceneName = "Main Menu";

    [Header("Feel")]
    [Tooltip("Seconds between touching the portal and the scene loading. 0 = instant.")]
    [SerializeField] private float loadDelay = 0.25f;

    [Header("Testing")]
    [Tooltip("ON: walking in shows 'LEVEL COMPLETE' text instead of loading a scene. " +
             "Works even if the target scene is not in Build Settings.")]
    [SerializeField] private bool testingMode = false;

    [Tooltip("How long the testing message stays on screen (seconds).")]
    [SerializeField] private float testingMessageDuration = 2.5f;

    private BoxCollider box;
    private bool loading;   // guards against loading twice in one frame

    // Testing popup state.
    private float messageUntil;
    private GUIStyle messageStyle;   // built once, inside OnGUI

    private void Awake()
    {
        // The portal needs a BoxCollider to define its doorway.
        box = GetComponent<BoxCollider>();
        if (box == null)
        {
            box = gameObject.AddComponent<BoxCollider>();
            Debug.LogWarning("LevelPortal had no BoxCollider; added one automatically.");
        }

        // Always a trigger, so the player walks through rather than into it.
        box.isTrigger = true;
    }

    private void OnTriggerEnter(Collider other)
    {
        // The game-over rewind flies the player backward through the level;
        // never load a scene in the middle of it.
        if (ChamberGameOver.InputLocked || RunMenuController.MenuOpen)
        {
            return;
        }

        if (loading)
        {
            return;
        }

        // Ghost echoes are primitive capsules with no PlayerController,
        // so only the real player can finish the level.
        if (other.GetComponentInParent<PlayerController>() == null)
        {
            return;
        }

        // The win screen now lives in the scene: show the stats panel instead
        // of loading anything. Scene loading is kept only as a fallback for a
        // scene that has no RunMenuController yet.
        RunMenuController menus = RunMenuController.Instance;
        if (menus != null)
        {
            loading = true;
            menus.ShowLevelComplete();
            return;
        }

        // Testing mode: pretend the level is done, never touch SceneManager.
        // Handy while only one level scene exists.
        if (testingMode)
        {
            loading = true;
            messageUntil = Time.unscaledTime + testingMessageDuration;
            Debug.Log($"LevelPortal (testing): would load '{targetSceneName}'.");
            return;
        }

        // Fail loudly in the Console but don't break the run.
        if (!IsInBuild(targetSceneName))
        {
            Debug.LogError($"LevelPortal: scene '{targetSceneName}' is not in Build Settings. " +
                           "File > Build Settings > Add Open Scenes.");
            return;
        }

        loading = true;
        Debug.Log($"Level complete. Loading '{targetSceneName}'...");

        // Small beat so the entry reads as an event, not a teleport.
        if (loadDelay > 0f)
        {
            Invoke(nameof(LoadTarget), loadDelay);
        }
        else
        {
            LoadTarget();
        }
    }

    private void LoadTarget()
    {
        SceneManager.LoadScene(targetSceneName);
    }

    private void OnTriggerExit(Collider other)
    {
        // In testing mode nothing loads, so walking back out must re-arm the
        // portal or you could only test it once per play session.
        if (!testingMode)
        {
            return;
        }

        if (other.GetComponentInParent<PlayerController>() == null)
        {
            return;
        }

        loading = false;
    }

    // Basic debug text drawn with the old IMGUI system on purpose:
    // no Canvas, no TMP font, nothing to wire in the scene.
    private void OnGUI()
    {
        if (!testingMode || Time.unscaledTime > messageUntil)
        {
            return;
        }

        // Build the style once (GUI.skin is only valid inside OnGUI).
        if (messageStyle == null)
        {
            messageStyle = new GUIStyle(GUI.skin.label);
            messageStyle.alignment = TextAnchor.MiddleCenter;
            messageStyle.fontSize = 30;
            messageStyle.fontStyle = FontStyle.Bold;
            messageStyle.wordWrap = true;
            messageStyle.normal.textColor = Color.white;
        }

        // Dim the screen so white text reads over the graybox.
        GUI.color = new Color(0f, 0f, 0f, 0.7f);
        GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);
        GUI.color = Color.white;

        Rect box = new Rect(0f, Screen.height * 0.35f, Screen.width, Screen.height * 0.3f);
        GUI.Label(box, $"LEVEL COMPLETE\n(next scene: {targetSceneName})", messageStyle);
    }

    // True when a scene with this name is enabled in Build Settings.
    private bool IsInBuild(string sceneName)
    {
        for (int i = 0; i < SceneManager.sceneCountInBuildSettings; i++)
        {
            string path = SceneUtility.GetScenePathByBuildIndex(i);
            if (Path.GetFileNameWithoutExtension(path) == sceneName)
            {
                return true;
            }
        }
        return false;
    }

    // Draw the doorway in the Scene view so it's easy to place.
    private void OnDrawGizmos()
    {
        BoxCollider b = GetComponent<BoxCollider>();
        if (b == null)
        {
            return;
        }

        Gizmos.color = new Color(0.2f, 1f, 0.8f, 0.6f);
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.DrawWireCube(b.center, b.size);
    }
}
