using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Replays a recorded take as the player's looping "past self".
// At the end of the path it parks far below the map, waits, then reappears
// at the anchor. We deliberately avoid disabling the renderer/collider,
// because re-enabling them caused a small hitch every loop.
[RequireComponent(typeof(Rigidbody))]
public class GhostEcho : MonoBehaviour
{
    [Header("Visuals (alpha = how ghostly it looks)")]
    [Tooltip("A looping, live echo: bright blue.")]
    [SerializeField] private Color activeColor = new Color(0.20f, 0.75f, 1f, 0.55f);

    [Tooltip("Held with F: regular amber.")]
    [SerializeField] private Color frozenColor = new Color(1f, 0.65f, 0.10f, 0.60f);

    [Tooltip("A take where the player stood still: darker blue.")]
    [SerializeField] private Color autoPausedColor = new Color(0.10f, 0.38f, 0.62f, 0.45f);

    // Far below the map: outside the camera frustum and away from all triggers.
    private static readonly Vector3 ParkPosition = new Vector3(0f, -10000f, 0f);

    // Every live echo in the scene. Lets the hazard find them without scanning
    // the whole scene every physics step. Maintained by OnEnable / OnDisable.
    public static readonly List<GhostEcho> All = new List<GhostEcho>();

    private TemporalRecorder.Frame[] frames;
    private Rigidbody rb;
    private Renderer ghostRenderer;

    // Our own material instance. Primitives share "Default-Material", so it has
    // to be copied before it can be switched to a transparent blend mode.
    private Material ghostMaterial;

    private int index;
    private bool frozen;

    // A take with no real movement just holds its spot (no loop, no blink).
    // This is separate from the F freeze: F does not touch auto-paused echoes.
    private bool autoPaused;

    // Loop gap: park -> wait -> reappear at the anchor.
    private float loopDelay;
    private float waitTimer;
    private bool waiting;

    public bool IsFrozen => frozen;

    // Auto-paused echoes hold still from birth and ignore the F key.
    public bool IsAutoPaused => autoPaused;

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();

        // Kinematic: the ghost follows the recorded path exactly and is not
        // pushed by gravity, walls, or the live player.
        rb.isKinematic = true;
        rb.useGravity = false;
        rb.interpolation = RigidbodyInterpolation.Interpolate;

        ghostRenderer = GetComponent<Renderer>();
        BuildTransparentMaterial();

        // Trigger: it can activate plates/doors but never blocks the live player.
        Collider col = GetComponent<Collider>();
        if (col != null)
        {
            col.isTrigger = true;
        }

        TintGhost();
    }

    // Copies the capsule's material and switches it to alpha blending, so the
    // echo looks like a see-through past self instead of a solid body.
    // Works for URP Lit (_Surface) and falls back to the built-in Standard (_Mode).
    private void BuildTransparentMaterial()
    {
        if (ghostRenderer == null || ghostRenderer.sharedMaterial == null)
        {
            return;
        }

        Material source = ghostRenderer.sharedMaterial;

        // In a BUILD, CreatePrimitive hands the capsule the built-in Standard
        // shader, which URP cannot render - the echo shows up PINK (magenta).
        // The Editor resolves the primitive's default through the active
        // pipeline instead, which is why this only breaks once built. If the
        // source is not a URP shader, rebuild from the project's URP Lit
        // shader; it ships in the build because the player and bridges use it.
        if (!source.shader.name.StartsWith("Universal"))
        {
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");

            if (urpLit != null)
            {
                source = new Material(urpLit);
            }
        }

        ghostMaterial = new Material(source);
        ghostMaterial.name = source.name + " (Echo)";

        // URP Lit
        if (ghostMaterial.HasProperty("_Surface"))
        {
            ghostMaterial.SetFloat("_Surface", 1f);   // 0 = opaque, 1 = transparent
            ghostMaterial.SetFloat("_Blend", 0f);     // alpha blend
            ghostMaterial.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            ghostMaterial.DisableKeyword("_ALPHATEST_ON");
        }

        // Built-in Standard (harmless if the property is missing)
        if (ghostMaterial.HasProperty("_Mode"))
        {
            ghostMaterial.SetFloat("_Mode", 3f);      // 3 = transparent
            ghostMaterial.EnableKeyword("_ALPHABLEND_ON");
            ghostMaterial.DisableKeyword("_ALPHATEST_ON");
            ghostMaterial.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        }

        // Shared blend setup: normal alpha blending, no depth writes, drawn late.
        if (ghostMaterial.HasProperty("_SrcBlend"))
        {
            ghostMaterial.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        }

        if (ghostMaterial.HasProperty("_DstBlend"))
        {
            ghostMaterial.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        }

        if (ghostMaterial.HasProperty("_ZWrite"))
        {
            ghostMaterial.SetFloat("_ZWrite", 0f);
        }

        ghostMaterial.renderQueue = (int)RenderQueue.Transparent;
        ghostMaterial.SetOverrideTag("RenderType", "Transparent");

        // Only this echo uses the copy.
        ghostRenderer.sharedMaterial = ghostMaterial;
    }

    // ---- registry ------------------------------------------------------
    // The hazard asks this list where the echoes are, so it never has to call
    // FindObjectsOfType every physics step.

    private void OnEnable()
    {
        if (!All.Contains(this))
        {
            All.Add(this);
        }
    }

    private void OnDisable()
    {
        All.Remove(this);
    }

    // Called immediately after the ghost is created.
    // autoPause: the take started and ended on the same spot, so the echo
    // spawns already held in place instead of looping.
    public void Initialize(TemporalRecorder.Frame[] recordedFrames, float delaySeconds, bool autoPause)
    {
        frames = recordedFrames;
        loopDelay = Mathf.Max(0f, delaySeconds);
        autoPaused = autoPause || frames == null || frames.Length <= 1;

        // Apply the auto-paused tint now that the state is known.
        TintGhost();

        index = 0;
        waiting = false;
        waitTimer = 0f;

        // Plant an auto-paused echo on the anchor right away.
        if (autoPaused && frames != null && frames.Length > 0)
        {
            TeleportBody(frames[0].position, frames[0].rotation);
        }
    }

    // F toggles this. Frozen echoes stay put and can hold a plate down.
    // Auto-paused echoes ignore F because they are already holding still.
    public void ToggleFreeze()
    {
        if (autoPaused)
        {
            return;
        }

        frozen = !frozen;
        TintGhost();
    }

    private void FixedUpdate()
    {
        // Frozen or auto-paused: hold position.
        // Also guard against missing data.
        if (frozen || autoPaused || frames == null || frames.Length == 0)
        {
            return;
        }

        // Parked between loops: count down, then reappear at the anchor.
        if (waiting)
        {
            waitTimer -= Time.fixedDeltaTime;

            if (waitTimer <= 0f)
            {
                waiting = false;

                // Renderer/collider were never disabled, so this is just a move.
                TeleportBody(frames[0].position, frames[0].rotation);
            }

            return;
        }

        // Apply this physics step's recorded transform.
        TemporalRecorder.Frame frame = frames[index];
        rb.MovePosition(frame.position);
        rb.MoveRotation(frame.rotation);
        index++;

        if (index < frames.Length)
        {
            return;
        }

        // Finished the path.
        if (loopDelay <= 0f)
        {
            // No gap requested: loop immediately.
            index = 0;
            return;
        }

        // Park out of sight instead of disabling components.
        index = 0;
        TeleportBody(ParkPosition, frames[0].rotation);

        waiting = true;
        waitTimer = loopDelay;
    }

    private void TeleportBody(Vector3 position, Quaternion rotation)
    {
        // Turn interpolation off for the teleport so the echo doesn't streak
        // from one spot to the other, then restore it for smooth playback.
        RigidbodyInterpolation previous = rb.interpolation;
        rb.interpolation = RigidbodyInterpolation.None;

        rb.position = position;
        rb.rotation = rotation;

        rb.interpolation = previous;
    }

    private void TintGhost()
    {
        // Colour the copied material. Alpha travels with the colour, so the
        // echo's see-through look comes straight from the inspector values.
        if (ghostMaterial == null)
        {
            return;
        }

        Color color;
        if (autoPaused)
        {
            color = autoPausedColor;
        }
        else if (frozen)
        {
            color = frozenColor;
        }
        else
        {
            color = activeColor;
        }

        // URP Lit uses _BaseColor; the built-in shaders use _Color.
        if (ghostMaterial.HasProperty("_BaseColor"))
        {
            ghostMaterial.SetColor("_BaseColor", color);
        }

        if (ghostMaterial.HasProperty("_Color"))
        {
            ghostMaterial.SetColor("_Color", color);
        }
    }

    private void OnDestroy()
    {
        // The material copy belongs to this echo only.
        if (ghostMaterial != null)
        {
            Destroy(ghostMaterial);
        }
    }
}
