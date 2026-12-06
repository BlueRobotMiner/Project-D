using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

// Temporary game-over handler for the timer.
// On expiry: lock the player and wait for R to reload the scene.
// The themed "rewind everything, then retry menu" sequence will replace this.
public class ChamberGameOver : MonoBehaviour
{
    [Header("References")]
    [Tooltip("Leave empty to auto-find the ChamberTimer.")]
    [SerializeField] private ChamberTimer timer;

    [Tooltip("Leave empty to auto-find the PlayerController.")]
    [SerializeField] private PlayerController player;

    [Tooltip("Optional TMP_Text for the retry message. Don't use the clock's text.")]
    [SerializeField] private TMP_Text messageLabel;

    [Header("Retry")]
    [SerializeField] private KeyCode retryKey = KeyCode.R;

    private bool gameOver;

    private void Awake()
    {
        if (timer == null)
        {
            timer = FindObjectOfType<ChamberTimer>();
        }

        if (player == null)
        {
            player = FindObjectOfType<PlayerController>();
        }

        if (messageLabel != null)
        {
            messageLabel.text = string.Empty;
        }
    }

    private void OnEnable()
    {
        if (timer != null)
        {
            timer.Expired += HandleExpired;
        }
    }

    private void OnDisable()
    {
        if (timer != null)
        {
            timer.Expired -= HandleExpired;
        }
    }

    private void HandleExpired()
    {
        if (gameOver)
        {
            return;
        }

        gameOver = true;

        // Freeze the player so they can't keep moving after the chamber fails.
        if (player != null)
        {
            player.SetControlEnabled(false);
        }

        if (messageLabel != null)
        {
            messageLabel.text = "CHAMBER UNSTABLE\nPress R to retry";
        }

        Debug.Log("Chamber unstable. Press R to retry.");
    }

    // Called by HurtZone when the player touches the hazard.
    public void TriggerGameOver()
    {
        HandleExpired();
    }

    private void Update()
    {
        if (!gameOver)
        {
            return;
        }

        if (Input.GetKeyDown(retryKey))
        {
            // SampleScene is index 0 in Build Settings.
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        }
    }
}
