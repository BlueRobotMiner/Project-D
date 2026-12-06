using TMPro;
using UnityEngine;

// Shows the chamber timer on a world-space TextMeshPro panel.
// Create it with GameObject > 3D Object > Text - TextMeshPro, then add this script.
public class ChamberClock : MonoBehaviour
{
    [Header("References")]
    [Tooltip("Leave empty to auto-find the ChamberTimer in the scene.")]
    [SerializeField] private ChamberTimer timer;

    [Tooltip("Leave empty to auto-find a TMP_Text on this object or its children.")]
    [SerializeField] private TMP_Text label;

    [Header("Colors")]
    [SerializeField] private Color normalColor = Color.white;
    [SerializeField] private Color warningColor = new Color(1f, 0.25f, 0.2f);

    [Tooltip("Clock turns red at or below this many seconds.")]
    [SerializeField] private float warningThreshold = 10f;

    private void Awake()
    {
        if (timer == null)
        {
            timer = FindObjectOfType<ChamberTimer>();
        }

        if (label == null)
        {
            label = GetComponentInChildren<TMP_Text>();
        }

        if (timer == null)
        {
            Debug.LogWarning("ChamberClock found no ChamberTimer in the scene.");
        }

        if (label == null)
        {
            Debug.LogWarning("ChamberClock found no TMP_Text. Add a TextMeshPro component to this object.");
        }
    }

    private void Update()
    {
        if (timer == null || label == null)
        {
            return;
        }

        float seconds = Mathf.Max(0f, timer.TimeRemaining);
        int minutes = Mathf.FloorToInt(seconds / 60f);
        int wholeSeconds = Mathf.FloorToInt(seconds % 60f);

        label.text = $"{minutes:00}:{wholeSeconds:00}";

        // Simple urgency feedback without any art.
        label.color = seconds <= warningThreshold ? warningColor : normalColor;
    }
}
