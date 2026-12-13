using UnityEngine;

// Place this on a checkpoint object (the same object that has the Collider).
// Walking into its trigger saves THIS object's center as the recall point.
public class Checkpoint : MonoBehaviour
{
    [Header("Spawn Point")]
    [Tooltip("Offset from the checkpoint's center to the player's pivot. Use (0,1,0) for a floor pad.")]
    [SerializeField] private Vector3 spawnOffset = new Vector3(0f, 1f, 0f);

    [Header("Feedback")]
    [Tooltip("Color the checkpoint turns after it saves.")]
    [SerializeField] private Color activatedColor = new Color(0.2f, 0.9f, 1f);

    private Renderer checkpointRenderer;
    private bool activated;

    private void Awake()
    {
        // Make sure this object has a trigger collider, even if it was added
        // to a bare GameObject by mistake.
        Collider col = GetComponent<Collider>();
        if (col == null)
        {
            col = gameObject.AddComponent<BoxCollider>();
            Debug.LogWarning("Checkpoint had no Collider; added a BoxCollider automatically.");
        }

        col.isTrigger = true;
        checkpointRenderer = GetComponent<Renderer>();

        Debug.Log($"Checkpoint ready at {transform.position} (trigger: {col.GetType().Name}).");
    }

    private void OnTriggerEnter(Collider other)
    {
        // Only react to the live player. Ghost Echoes have no PlayerController.
        PlayerController player = other.GetComponentInParent<PlayerController>();
        if (player == null)
        {
            return;
        }

        Debug.Log($"Checkpoint trigger entered by '{other.name}'.");

        if (!player.IsInControl)
        {
            Debug.Log("Checkpoint ignored: player is not in control (rewind/recall).");
            return;
        }

        PlayerRespawn respawn = other.GetComponentInParent<PlayerRespawn>();
        if (respawn == null)
        {
            Debug.LogWarning("Player has no PlayerRespawn component. Add it to the Player.");
            return;
        }

        // Save the checkpoint's center (plus the lift offset), not the player's pose.
        Vector3 spawnPosition = transform.position + spawnOffset;
        respawn.SetCheckpoint(spawnPosition, transform.rotation);

        // Visible confirmation so you know it actually saved.
        if (!activated)
        {
            activated = true;
            TintActivated();
        }
    }

    private void TintActivated()
    {
        if (checkpointRenderer == null)
        {
            return;
        }

        // No new material instance; works with URP Lit and built-in shaders.
        MaterialPropertyBlock block = new MaterialPropertyBlock();
        block.SetColor("_BaseColor", activatedColor);
        block.SetColor("_Color", activatedColor);
        checkpointRenderer.SetPropertyBlock(block);
    }

    private void OnDrawGizmosSelected()
    {
        // Shows exactly where the player will respawn when this is selected.
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireSphere(transform.position + spawnOffset, 0.4f);
        Gizmos.DrawLine(transform.position, transform.position + spawnOffset);
    }
}
