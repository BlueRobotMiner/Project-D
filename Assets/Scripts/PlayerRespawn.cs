using System.Collections;
using UnityEngine;

// Stores the last checkpoint and lets the player recall to it with T.
// Recalling hides the capsule briefly ("disintegrates"), teleports, and
// leaves active echoes untouched so placed echoes keep working.
[RequireComponent(typeof(PlayerController))]
public class PlayerRespawn : MonoBehaviour
{
    [Header("Recall")]
    [Tooltip("Key that disintegrates the player and returns them to the last checkpoint.")]
    [SerializeField] private KeyCode recallKey = KeyCode.T;

    [Tooltip("How long the player stays hidden during the recall blink.")]
    [SerializeField] private float disintegrateTime = 0.15f;

    private PlayerController player;
    private TemporalRecorder recorder;
    private FollowCamera followCamera;
    private Renderer[] playerRenderers;

    private Vector3 checkpointPosition;
    private Quaternion checkpointRotation;
    private bool hasCheckpoint;
    private bool isRecalling;

    public bool HasCheckpoint => hasCheckpoint;

    private void Awake()
    {
        player = GetComponent<PlayerController>();
        recorder = GetComponent<TemporalRecorder>();
        followCamera = FindObjectOfType<FollowCamera>();

        // Cache every renderer so the whole avatar can blink out.
        playerRenderers = GetComponentsInChildren<Renderer>();
    }

    private void Update()
    {
        if (isRecalling)
        {
            return;
        }

        if (!Input.GetKeyDown(recallKey))
        {
            return;
        }

        if (!hasCheckpoint)
        {
            Debug.Log("No checkpoint saved yet.");
            return;
        }

        TryRecall();
    }

    // Called by a Checkpoint trigger when the live player walks through it.
    public void SetCheckpoint(Vector3 position, Quaternion rotation)
    {
        checkpointPosition = position;
        checkpointRotation = rotation;
        hasCheckpoint = true;

        Debug.Log($"Checkpoint saved at {position}.");
    }

    private void TryRecall()
    {
        // Don't recall in the middle of a take or reverse scrub.
        if (recorder != null && (recorder.IsRecording || recorder.IsRewinding))
        {
            Debug.Log("Can't recall during a recording or rewind.");
            return;
        }

        StartCoroutine(RecallRoutine());
    }

    private IEnumerator RecallRoutine()
    {
        isRecalling = true;

        // Lock input and vanish.
        player.SetControlEnabled(false);
        SetRenderersVisible(false);

        // Teleport while invisible, then snap the camera so it doesn't fly across.
        player.Teleport(checkpointPosition, checkpointRotation);

        if (followCamera != null)
        {
            followCamera.SnapToTarget();
        }

        yield return new WaitForSeconds(disintegrateTime);

        // Reappear at the checkpoint with control returned.
        SetRenderersVisible(true);
        player.SetControlEnabled(true);

        isRecalling = false;
        Debug.Log("Recalled to checkpoint. Echoes remain active.");
    }

    private void SetRenderersVisible(bool visible)
    {
        foreach (Renderer rend in playerRenderers)
        {
            if (rend != null)
            {
                rend.enabled = visible;
            }
        }
    }
}
