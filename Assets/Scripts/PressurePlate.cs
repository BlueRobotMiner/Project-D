using UnityEngine;

// Occupancy pressure plate.
// The live player OR any Ghost Echo standing in its detection volume holds it down.
// That means a frozen echo can keep a door open for you.
//
// It uses an overlap query every physics step instead of OnTriggerEnter/Exit,
// because teleporting (recall, echo respawn) can skip trigger exit events.
public class PressurePlate : MonoBehaviour
{
    [Header("Detection")]
    [Tooltip("How far above the plate an occupant still counts. Plate width/depth comes from its BoxCollider.")]
    [SerializeField] private float detectionHeight = 2f;

    [Header("Linked")]
    [Tooltip("Doors that open while this plate is pressed.")]
    [SerializeField] private SlidingDoor[] doors;

    [Header("Feedback")]
    [SerializeField] private Color idleColor = new Color(0.55f, 0.55f, 0.55f);
    [SerializeField] private Color pressedColor = new Color(0.2f, 0.9f, 1f);

    private BoxCollider box;
    private Renderer plateRenderer;
    private bool isPressed;

    // Reused buffer so the per-step overlap query allocates no garbage.
    private readonly Collider[] hits = new Collider[16];

    public bool IsPressed => isPressed;

    private void Awake()
    {
        // The plate needs a BoxCollider to define its footprint.
        box = GetComponent<BoxCollider>();
        if (box == null)
        {
            box = gameObject.AddComponent<BoxCollider>();
            Debug.LogWarning("PressurePlate had no BoxCollider; added one automatically.");
        }

        // Trigger, not solid: a solid 0.1m lip makes the capsule pop up when
        // walking on. Detection is done with OverlapBox, so no collision needed.
        box.isTrigger = true;

        plateRenderer = GetComponent<Renderer>();
        Tint(idleColor);
    }

    private void FixedUpdate()
    {
        bool occupied = DetectOccupant();

        // Only react when the state actually changes.
        if (occupied == isPressed)
        {
            return;
        }

        isPressed = occupied;
        Tint(isPressed ? pressedColor : idleColor);
        NotifyDoors();
    }

    private bool DetectOccupant()
    {
        // Build a volume that covers the plate and reaches upward.
        Bounds bounds = box.bounds;
        Vector3 center = bounds.center + Vector3.up * (detectionHeight * 0.5f);
        Vector3 halfExtents = new Vector3(
            bounds.size.x * 0.5f,
            (bounds.size.y + detectionHeight) * 0.5f,
            bounds.size.z * 0.5f);

        // Collide = also see trigger colliders (Ghost Echoes are triggers).
        int count = Physics.OverlapBoxNonAlloc(
            center,
            halfExtents,
            hits,
            transform.rotation,
            ~0,
            QueryTriggerInteraction.Collide);

        for (int i = 0; i < count; i++)
        {
            Collider hit = hits[i];
            if (hit == null)
            {
                continue;
            }

            // Live player counts.
            if (hit.GetComponentInParent<PlayerController>() != null)
            {
                return true;
            }

            // A looping or frozen echo counts too.
            if (hit.GetComponentInParent<GhostEcho>() != null)
            {
                return true;
            }
        }

        return false;
    }

    private void NotifyDoors()
    {
        if (doors == null)
        {
            return;
        }

        foreach (SlidingDoor door in doors)
        {
            if (door != null)
            {
                door.SetPlatePressed(this, isPressed);
            }
        }
    }

    private void Tint(Color color)
    {
        if (plateRenderer == null)
        {
            return;
        }

        // No new material instance; works with URP Lit and built-in shaders.
        MaterialPropertyBlock block = new MaterialPropertyBlock();
        block.SetColor("_BaseColor", color);
        block.SetColor("_Color", color);
        plateRenderer.SetPropertyBlock(block);
    }

    // If the plate is disabled while pressed, release the door.
    private void OnDisable()
    {
        if (!isPressed)
        {
            return;
        }

        isPressed = false;
        NotifyDoors();
    }

    private void OnDrawGizmosSelected()
    {
        // Draw the detection volume so it's easy to line up with the plate.
        BoxCollider b = GetComponent<BoxCollider>();
        if (b == null)
        {
            return;
        }

        Gizmos.color = new Color(0.2f, 0.9f, 1f, 0.35f);
        Vector3 center = b.bounds.center + Vector3.up * (detectionHeight * 0.5f);
        Vector3 size = new Vector3(
            b.bounds.size.x,
            b.bounds.size.y + detectionHeight,
            b.bounds.size.z);
        Gizmos.DrawWireCube(center, size);
    }
}
