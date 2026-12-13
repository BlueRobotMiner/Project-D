using System.Collections.Generic;
using UnityEngine;

// A hazard volume that grows from its start position toward a configurable
// end point, consuming the level.
// - Horizontal end point = a wall closing in.
// - End point straight up = lava rising from the floor.
// The cube's other two axes keep their size as the cross-section.
// Anything the zone touches is destroyed: the player ends the run, and past
// selves (echoes) are eaten, so they cannot hold plates inside the hazard.
public class HurtZone : MonoBehaviour
{
    public enum GrowthSource
    {
        ChamberTimer, // grows as stability drains, retracts when time is refunded
        Duration      // grows over Grow Duration after Start Delay
    }

    [Header("Span")]
    [Tooltip("Where the zone finishes growing. Place an empty at the far edge of the level (or above it, for lava).")]
    [SerializeField] private Transform endPoint;

    [Header("Growth")]
    [Tooltip("ChamberTimer ties the hazard to the countdown. Duration uses Grow Duration.")]
    [SerializeField] private GrowthSource growthSource = GrowthSource.ChamberTimer;

    [Tooltip("Seconds to travel from start to end when using Duration.")]
    [SerializeField] private float growDuration = 60f;

    [Tooltip("Seconds to wait before growing when using Duration.")]
    [SerializeField] private float startDelay = 0f;

    [Header("Danger")]
    [Tooltip("Leave empty to auto-find ChamberGameOver.")]
    [SerializeField] private ChamberGameOver gameOver;

    [Tooltip("Leave empty to auto-find the PlayerController.")]
    [SerializeField] private PlayerController player;

    // 0 = collapsed at the start, 1 = reached the end point.
    public float Progress { get; private set; }

    private ChamberTimer chamberTimer;
    private BoxCollider box;
    private Vector3 baseScale;
    private Vector3 startPoint;
    private int axis;          // 0 = x, 1 = y, 2 = z
    private float travelSign;
    private float travelDistance;
    private float baseThickness;
    private float elapsed;
    private bool triggered;

    // The player's own colliders, cached once. Testing these against the zone
    // is exact and cannot miss the player the way a capped OverlapBox buffer can.
    private Collider[] playerColliders = new Collider[0];

    private void Awake()
    {
        box = GetComponent<BoxCollider>();
        if (box == null)
        {
            box = gameObject.AddComponent<BoxCollider>();
            Debug.LogWarning("HurtZone had no BoxCollider; added one automatically.");
        }

        // Trigger so it never physically pushes the player.
        box.isTrigger = true;

        chamberTimer = FindObjectOfType<ChamberTimer>();
        if (gameOver == null)
        {
            gameOver = FindObjectOfType<ChamberGameOver>();
        }

        CachePlayer();

        // Remember the starting slab so the near face stays put.
        baseScale = transform.localScale;
        startPoint = transform.position;

        if (endPoint == null)
        {
            Debug.LogWarning("HurtZone has no End Point. Assign an empty at the far edge.");
            enabled = false;
            return;
        }

        Vector3 delta = endPoint.position - startPoint;

        // Graybox boxes are axis-aligned, so grow along the dominant axis.
        if (Mathf.Abs(delta.x) >= Mathf.Abs(delta.y) && Mathf.Abs(delta.x) >= Mathf.Abs(delta.z))
        {
            axis = 0;
        }
        else if (Mathf.Abs(delta.y) >= Mathf.Abs(delta.z))
        {
            axis = 1;
        }
        else
        {
            axis = 2;
        }

        travelSign = Mathf.Sign(delta[axis]);
        baseThickness = Mathf.Max(0.01f, baseScale[axis]);

        // Anchor the NEAR face of the original slab, not its center, so
        // progress 0 looks exactly like the cube as you placed it.
        startPoint[axis] = transform.position[axis] - travelSign * (baseThickness * 0.5f);

        // Recompute the span from that near face to the endpoint.
        travelDistance = Mathf.Abs(endPoint.position[axis] - startPoint[axis]);

        // Don't let a short span invert the growth.
        if (travelDistance < baseThickness)
        {
            travelDistance = baseThickness;
        }

        ApplyProgress(0f);
    }

    private void Update()
    {
        if (endPoint == null || triggered)
        {
            return;
        }

        if (growthSource == GrowthSource.ChamberTimer && chamberTimer != null)
        {
            // Full time = collapsed, empty = fully consumed.
            // Refunding time pulls the hazard back.
            ApplyProgress(1f - chamberTimer.Normalized);
            return;
        }

        elapsed += Time.deltaTime;
        float progress = (elapsed - startDelay) / Mathf.Max(0.01f, growDuration);
        ApplyProgress(progress);
    }

    private void ApplyProgress(float p)
    {
        Progress = Mathf.Clamp01(p);

        // Length grows from the original slab thickness up to the full span.
        float length = Mathf.Lerp(baseThickness, travelDistance, Progress);
        length = Mathf.Max(baseThickness, length);

        // Keep the cross-section, stretch only the travel axis.
        Vector3 scale = baseScale;
        scale[axis] = length;
        transform.localScale = scale;

        // Move the center so the near face stays at the start point.
        Vector3 position = startPoint;
        position[axis] = startPoint[axis] + travelSign * (length * 0.5f);
        transform.position = position;
    }

    private void FixedUpdate()
    {
        if (triggered || box == null)
        {
            return;
        }

        Bounds zone = box.bounds;

        // Echoes are consumed first: the hazard eats past selves even while a
        // rewind owns the live player, so they cannot be parked on a plate.
        ConsumeEchoes(zone);

        // The player may spawn or be swapped after this zone's Awake.
        if (player == null)
        {
            CachePlayer();
            if (player == null)
            {
                return;
            }
        }

        // Ignore the player while a rewind / panel owns the body.
        if (!player.IsInControl)
        {
            return;
        }

        // Direct test: does the growing zone touch any of the player's colliders?
        // No OverlapBox buffer, so a big zone overlapping the whole level can
        // never push the player out of the result list.
        for (int i = 0; i < playerColliders.Length; i++)
        {
            Collider hit = playerColliders[i];
            if (hit == null || !hit.enabled)
            {
                continue;
            }

            if (zone.Intersects(hit.bounds))
            {
                TriggerGameOver();
                return;
            }
        }
    }

    // Destroys any echo the zone is touching. The recorder already drops
    // destroyed echoes from its list, so a new take can be recorded right away.
    private void ConsumeEchoes(Bounds zone)
    {
        List<GhostEcho> echoes = GhostEcho.All;

        // Backwards: removing an entry must not skip the next one.
        for (int i = echoes.Count - 1; i >= 0; i--)
        {
            GhostEcho echo = echoes[i];
            if (echo == null)
            {
                continue;
            }

            Collider col = echo.GetComponent<Collider>();
            if (col == null)
            {
                continue;
            }

            if (!zone.Intersects(col.bounds))
            {
                continue;
            }

            Debug.Log("Hurt zone consumed an echo.");
            Destroy(echo.gameObject);
        }
    }

    // Finds the live player once and remembers its colliders.
    private void CachePlayer()
    {
        if (player == null)
        {
            player = FindObjectOfType<PlayerController>();
        }

        playerColliders = player != null
            ? player.GetComponentsInChildren<Collider>(true)
            : new Collider[0];
    }

    private void TriggerGameOver()
    {
        triggered = true;
        Debug.Log("Hurt zone caught the player.");

        if (gameOver != null)
        {
            gameOver.TriggerGameOver("HAZARD CONTACT - HURT ZONE");
        }
    }
}
