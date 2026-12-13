using UnityEngine;
using UnityEngine.Rendering;

// Energy bridge: a solid slab that grows from a start point toward an end
// point, and retracts when its trigger source is released.
//
// Any angle works. The direction is simply start -> end, and the slab is
// rotated to match, so a bridge that ends higher than it starts IS a ramp
// (the deck tilts with the slope instead of staying flat).
//
// Source: a PressurePlate, a HoldButton, both, or none (always extended).
// Retract From Near End:
//   ON  -> the far end stays put and the bridge shrinks behind the player.
//   OFF -> the near end stays put and the bridge pulls back to where it began.
//
// Unstable Bridge (toggle): instead of retracting, the bridge stays full length
// and flickers while no source is pressed. Press the plate/button and it goes
// solid. Handy for "power is failing" bridges.
//
// Axis note: the object's local +Z is the LENGTH axis. Its X and Y scale are
// the width and thickness, and are kept as you set them in the scene.
public class EnergyBridge : MonoBehaviour
{
    [Header("Span")]
    [Tooltip("Where the bridge starts. Leave empty to use this object's position.")]
    [SerializeField] private Transform startPoint;

    [Tooltip("Where the bridge ends when fully extended. Put it at the far edge / top of the ramp.")]
    [SerializeField] private Transform endPoint;

    [Tooltip("Shortest the bridge can get. Never use 0: a zero-scale collider breaks physics.")]
    [SerializeField] private float minLength = 0.2f;

    [Header("Source")]
    [Tooltip("Extends while this pressure plate is pressed.")]
    [SerializeField] private PressurePlate plate;

    [Tooltip("Extends while this button is pressed or held.")]
    [SerializeField] private HoldButton button;

    [Tooltip("Always extended: a plain bridge with no trigger.")]
    [SerializeField] private bool alwaysExtended = false;

    [Header("Motion")]
    [Tooltip("Meters per second while extending.")]
    [SerializeField] private float extendSpeed = 12f;

    [Tooltip("Meters per second while retracting.")]
    [SerializeField] private float retractSpeed = 2.5f;

    [Tooltip("Seconds to wait after the source turns on before extending.")]
    [SerializeField] private float extendDelay = 0f;

    [Tooltip("Grace period after the source turns off before it starts retracting.")]
    [SerializeField] private float retractDelay = 0.4f;

    [Tooltip("ON: far end stays put, the bridge shrinks behind the player. " +
             "OFF: it pulls back toward the start.")]
    [SerializeField] private bool retractFromNearEnd = true;

    [Header("Unstable Bridge")]
    [Tooltip("ON: the bridge never retracts. With no source pressed it flickers and " +
             "dims like failing power; a pressed source makes it solid.")]
    [SerializeField] private bool unstableWhenIdle = false;

    [Tooltip("Seconds the bridge stays solid after the source is released before it " +
             "starts flickering and dropping collision. This is the sprint window.")]
    [SerializeField] private float fizzleDelay = 2f;

    [Tooltip("Flicker speed in cycles per second.")]
    [SerializeField] private float pulseSpeed = 1.5f;

    [Tooltip("How see-through the bridge gets at the dim part of the pulse.")]
    [Range(0f, 1f)]
    [SerializeField] private float minAlpha = 0.15f;

    [Tooltip("ON: the collider switches off at the dim part of the pulse, so the " +
             "player can actually fall. OFF: visual only.")]
    [SerializeField] private bool unstableLosesCollision = false;

    [Tooltip("Pulse value below which the collider turns off. Lower = shorter gaps.")]
    [Range(0f, 1f)]
    [SerializeField] private float solidThreshold = 0.35f;

    [Header("Feedback")]
    [Tooltip("Keep the colour of the material you assigned. Idle/active then only " +
             "change brightness and transparency instead of replacing the colour.")]
    [SerializeField] private bool useMaterialColor = true;

    [Tooltip("How see-through the bridge is while it is solid and active.")]
    [Range(0f, 1f)]
    [SerializeField] private float activeAlpha = 1f;

    [Tooltip("Used only when Use Material Color is OFF.")]
    [SerializeField] private Color idleColor = new Color(0.35f, 0.8f, 1f);

    [Tooltip("Used only when Use Material Color is OFF.")]
    [SerializeField] private Color activeColor = new Color(0.2f, 1f, 0.9f);

    private BoxCollider box;
    private Renderer bridgeRenderer;
    private Rigidbody body;

    private Vector3 startPos;
    private Vector3 direction;   // normalized start -> end
    private float fullLength;

    private Vector3 baseScale;   // cross-section + original length
    private float length;        // current length along the direction

    private float stateTimer;    // delay before the next extend/retract
    private bool lastActive;

    // Last length written to the transform. Used to skip redundant collider
    // rewrites, which otherwise make PhysX re-resolve contacts every step.
    private float appliedLength = -1f;

    // Reused so the unstable pulse never allocates a new block per frame.
    private MaterialPropertyBlock colorBlock;
    private bool wasSolidVisual;

    // Our own material copy (the assigned one is shared between bridges, and
    // each bridge fades independently). baseColor keeps the look you authored.
    private Material bridgeMaterial;
    private Color baseColor = Color.white;

    // Counts down after the source is released in unstable mode.
    private float fizzleTimer;

    public float Length => length;
    public bool IsExtended => fullLength > 0f && length >= fullLength - 0.05f;

    private void Awake()
    {
        bridgeRenderer = GetComponent<Renderer>();
        baseScale = transform.localScale;

        // Fading needs a material that actually blends by alpha.
        BuildTransparentMaterial();

        // The player must be able to stand on it, so it is a SOLID collider.
        box = GetComponent<BoxCollider>();
        if (box == null)
        {
            box = gameObject.AddComponent<BoxCollider>();
            Debug.LogWarning("EnergyBridge had no BoxCollider; added one automatically.");
        }
        box.isTrigger = false;

        // Kinematic body: a moving/scaling collider is then treated as a moving
        // platform instead of static geometry the player can clip through.
        body = GetComponent<Rigidbody>();
        if (body == null)
        {
            body = gameObject.AddComponent<Rigidbody>();
        }
        body.isKinematic = true;
        body.useGravity = false;

        if (endPoint == null)
        {
            Debug.LogWarning("EnergyBridge has no End Point. Assign an empty at the far edge.");
            enabled = false;
            return;
        }

        startPos = startPoint != null ? startPoint.position : transform.position;

        Vector3 delta = endPoint.position - startPos;
        fullLength = delta.magnitude;

        if (fullLength < 0.01f)
        {
            Debug.LogWarning("EnergyBridge start and end are the same point.");
            enabled = false;
            return;
        }

        direction = delta / fullLength;

        // Aim the local +Z down the bridge. On a slope this tilts the deck,
        // which is what makes an incline actually feel like an incline.
        // Vertical bridges need a different up vector or LookRotation breaks.
        Vector3 up = Vector3.up;
        if (Mathf.Abs(Vector3.Dot(direction, up)) > 0.99f)
        {
            up = Vector3.forward;
        }
        transform.rotation = Quaternion.LookRotation(direction, up);

        if (plate == null && button == null && !alwaysExtended)
        {
            Debug.LogWarning("EnergyBridge has no source. Tick Always Extended or assign a plate/button.");
        }

        // Unstable bridges start at full length; the others start collapsed.
        length = unstableWhenIdle
            ? fullLength
            : Mathf.Min(minLength, fullLength);

        lastActive = IsSourceActive();
        stateTimer = 0f;
        wasSolidVisual = lastActive;

        ApplyTransform();
        SetColor(Look(lastActive ? activeColor : idleColor, lastActive ? activeAlpha : minAlpha));
    }

    // Copies the assigned material and switches it to alpha blending, so a bridge
    // can fade to see-through without flattening the look you set up.
    // Works for URP Lit (_Surface) and falls back to the built-in Standard (_Mode).
    private void BuildTransparentMaterial()
    {
        if (bridgeRenderer == null || bridgeRenderer.sharedMaterial == null)
        {
            return;
        }

        Material source = bridgeRenderer.sharedMaterial;
        bridgeMaterial = new Material(source);
        bridgeMaterial.name = source.name + " (Bridge)";

        // Remember the authored colour; this is what "Use Material Color" keeps.
        if (bridgeMaterial.HasProperty("_BaseColor"))
        {
            baseColor = bridgeMaterial.GetColor("_BaseColor");
        }
        else if (bridgeMaterial.HasProperty("_Color"))
        {
            baseColor = bridgeMaterial.GetColor("_Color");
        }

        // URP Lit
        if (bridgeMaterial.HasProperty("_Surface"))
        {
            bridgeMaterial.SetFloat("_Surface", 1f);   // transparent
            bridgeMaterial.SetFloat("_Blend", 0f);     // alpha blend
            bridgeMaterial.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            bridgeMaterial.DisableKeyword("_ALPHATEST_ON");
        }

        // Built-in Standard
        if (bridgeMaterial.HasProperty("_Mode"))
        {
            bridgeMaterial.SetFloat("_Mode", 3f);      // transparent
            bridgeMaterial.EnableKeyword("_ALPHABLEND_ON");
            bridgeMaterial.DisableKeyword("_ALPHATEST_ON");
            bridgeMaterial.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        }

        if (bridgeMaterial.HasProperty("_SrcBlend"))
        {
            bridgeMaterial.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        }

        if (bridgeMaterial.HasProperty("_DstBlend"))
        {
            bridgeMaterial.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        }

        if (bridgeMaterial.HasProperty("_ZWrite"))
        {
            bridgeMaterial.SetFloat("_ZWrite", 0f);
        }

        bridgeMaterial.renderQueue = (int)RenderQueue.Transparent;
        bridgeMaterial.SetOverrideTag("RenderType", "Transparent");

        bridgeRenderer.sharedMaterial = bridgeMaterial;
    }

    private void FixedUpdate()
    {
        if (endPoint == null)
        {
            return;
        }

        bool active = IsSourceActive();

        // Unstable mode: never retracts. It flickers until a source is pressed,
        // but holds solid for Fizzle Delay after the source is released.
        if (unstableWhenIdle)
        {
            lastActive = active;

            if (active)
            {
                // Pressed: refill the sprint window.
                fizzleTimer = Mathf.Max(0f, fizzleDelay);
            }
            else if (fizzleTimer > 0f)
            {
                fizzleTimer -= Time.fixedDeltaTime;
            }

            // Full length: MoveTowards keeps it there without a hard snap.
            length = Mathf.MoveTowards(length, fullLength, extendSpeed * Time.fixedDeltaTime);

            ApplyTransform();
            UpdateUnstableVisual(active, !active && fizzleTimer > 0f);
            return;
        }

        // Source changed: restart the delay for the new direction.
        if (active != lastActive)
        {
            lastActive = active;
            stateTimer = active ? extendDelay : retractDelay;
            SetColor(Look(active ? activeColor : idleColor, active ? activeAlpha : minAlpha));
        }

        if (stateTimer > 0f)
        {
            stateTimer -= Time.fixedDeltaTime;
        }
        else
        {
            float target = active ? fullLength : Mathf.Min(minLength, fullLength);
            float speed = active ? extendSpeed : retractSpeed;
            length = Mathf.MoveTowards(length, target, speed * Time.fixedDeltaTime);
        }

        ApplyTransform();
    }

    // Resize and reposition. One face stays anchored, the other moves.
    private void ApplyTransform()
    {
        // Length didn't change: don't touch the collider. Re-scaling it every
        // physics step forces PhysX to re-resolve contacts and can pop the
        // player standing on the bridge.
        if (Mathf.Abs(length - appliedLength) < 0.0001f)
        {
            return;
        }

        appliedLength = length;

        // Keep the width/thickness you set; stretch only the travel axis.
        Vector3 scale = baseScale;
        scale.z = length;
        transform.localScale = scale;

        if (retractFromNearEnd)
        {
            // Far face pinned to the end point: the near face chases the player,
            // so the deck disappears BEHIND them.
            transform.position = endPoint.position - direction * (length * 0.5f);
        }
        else
        {
            // Near face pinned to the start: the far face recedes back to it.
            transform.position = startPos + direction * (length * 0.5f);
        }
    }

    private bool IsSourceActive()
    {
        if (alwaysExtended)
        {
            return true;
        }

        if (plate != null && plate.IsPressed)
        {
            return true;
        }

        if (button != null && button.IsPressed)
        {
            return true;
        }

        return false;
    }

    // Solid while pressed, then solid through the fizzle grace, then flickers.
    private void UpdateUnstableVisual(bool active, bool fizzling)
    {
        if (active || fizzling)
        {
            // Steady, fully lit, always solid.
            if (!wasSolidVisual)
            {
                wasSolidVisual = true;
                SetColor(Look(activeColor, activeAlpha));
            }

            if (box != null && !box.enabled)
            {
                box.enabled = true;
            }

            return;
        }

        wasSolidVisual = false;

        // 0..1 sine pulse.
        float p = 0.5f + 0.5f * Mathf.Sin(Time.time * pulseSpeed * Mathf.PI * 2f);

        // Alpha does the fading when the material colour is kept; the flat
        // colour path also dims the RGB so it reads on an opaque blend.
        float alpha = Mathf.Lerp(minAlpha, activeAlpha, p);

        Color dim = useMaterialColor ? baseColor : idleColor;

        if (!useMaterialColor)
        {
            float brightness = Mathf.Lerp(0.3f, 1f, p);
            dim.r *= brightness;
            dim.g *= brightness;
            dim.b *= brightness;
        }

        dim.a = alpha;
        SetColor(dim);

        if (box != null)
        {
            box.enabled = !unstableLosesCollision || p >= solidThreshold;
        }
    }

    // Picks the RGB to draw: the assigned material's colour, or the flat
    // idle/active tint. Alpha always comes from the bridge's own state.
    private Color Look(Color tint, float alpha)
    {
        Color color = useMaterialColor ? baseColor : tint;
        color.a = alpha;
        return color;
    }

    private void SetColor(Color color)
    {
        if (bridgeRenderer == null)
        {
            return;
        }

        // One reused block: no allocation even while pulsing every frame.
        if (colorBlock == null)
        {
            colorBlock = new MaterialPropertyBlock();
        }

        colorBlock.SetColor("_BaseColor", color);
        colorBlock.SetColor("_Color", color);
        bridgeRenderer.SetPropertyBlock(colorBlock);
    }

    private void OnDestroy()
    {
        // The material copy belongs to this bridge only.
        if (bridgeMaterial != null)
        {
            Destroy(bridgeMaterial);
        }
    }

    private void OnDrawGizmosSelected()
    {
        Vector3 a = startPoint != null ? startPoint.position : transform.position;

        Gizmos.color = Color.cyan;
        Gizmos.DrawWireSphere(a, 0.25f);

        if (endPoint == null)
        {
            return;
        }

        Gizmos.DrawLine(a, endPoint.position);
        Gizmos.DrawWireSphere(endPoint.position, 0.25f);
    }
}
