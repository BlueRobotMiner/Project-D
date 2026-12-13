using System;
using UnityEngine;

// Chamber stability countdown.
// - Counts down in real time.
// - Each spawned echo refunds the time its take lasted (a 3s take gives 3s back).
// - Fires Expired once at 0 so the game-over sequence can react.
// Attach to an empty GameObject in the scene.
public class ChamberTimer : MonoBehaviour
{
    [Header("Time")]
    [Tooltip("Seconds the chamber starts with.")]
    [SerializeField] private float startingTime = 90f;

    [Tooltip("Start counting as soon as the scene loads.")]
    [SerializeField] private bool autoStart = true;

    private float timeRemaining;
    private float multiplier = 1f;
    private bool expired;

    // Real run time spent in the chamber (pauses and menu freezes don't count).
    private float elapsed;

    // Visible refund while the player rewinds: the clock counts up.
    private float refundRemaining;
    private float refundRate;
    private bool isRefunding;

    public float TimeRemaining => timeRemaining;
    public float StartingTime => startingTime;
    public float Elapsed => elapsed;
    public bool IsExpired => expired;
    public float Multiplier => multiplier;

    // 1 at full time, 0 at empty. The shrinking border will read this.
    public float Normalized =>
        startingTime > 0f ? Mathf.Clamp01(timeRemaining / startingTime) : 0f;

    // Fired once when the timer reaches 0.
    public event Action Expired;

    private void Awake()
    {
        timeRemaining = startingTime;
    }

    private void Update()
    {
        if (!autoStart || expired)
        {
            return;
        }

        // "Time elapsed" for the stats screens. Refunds only move TimeRemaining,
        // so this keeps counting the real run length.
        elapsed += Time.deltaTime;

        // While rewinding, count the clock UP instead of down so the
        // refund is visible for the whole reverse scrub.
        if (isRefunding)
        {
            float step = Mathf.Min(refundRemaining, refundRate * Time.deltaTime);
            timeRemaining += step;
            refundRemaining -= step;

            if (refundRemaining <= 0f)
            {
                refundRemaining = 0f;
                isRefunding = false;
            }

            return;
        }

        // multiplier lets future zones slow down or drain time faster.
        timeRemaining -= Time.deltaTime * multiplier;

        if (timeRemaining <= 0f)
        {
            timeRemaining = 0f;
            expired = true;

            Debug.Log("Chamber timer expired.");
            Expired?.Invoke();
        }
    }

    // Instant refund for takes that have no rewind (standing still).
    public void RefundEcho(float amount)
    {
        AddTime(amount);
    }

    // Starts the visible refund, spread over the rewind's duration.
    // refundAmount = how long the take lasted.
    // rewindDuration = how long the player's reverse scrub takes.
    public void BeginEchoRewind(float refundAmount, float rewindDuration)
    {
        if (expired || refundAmount <= 0f)
        {
            return;
        }

        // Too short to animate: just add it.
        if (rewindDuration <= 0.01f)
        {
            AddTime(refundAmount);
            return;
        }

        refundRemaining = refundAmount;
        refundRate = refundAmount / rewindDuration;
        isRefunding = true;
    }

    // Adds whatever refund is left (the rewind may end slightly early).
    public void EndEchoRewind()
    {
        if (!isRefunding)
        {
            return;
        }

        timeRemaining = Mathf.Max(0f, timeRemaining + refundRemaining);
        refundRemaining = 0f;
        isRefunding = false;
    }

    public void AddTime(float seconds)
    {
        // Don't revive an already-expired run.
        if (expired)
        {
            return;
        }

        // Bonus can push the clock above its starting value on purpose.
        timeRemaining = Mathf.Max(0f, timeRemaining + seconds);
    }

    // Future slow/drain zones: 0.5 = half speed, 2 = double drain.
    public void SetMultiplier(float value)
    {
        multiplier = Mathf.Max(0f, value);
    }

    public void ResetTimer()
    {
        timeRemaining = startingTime;
        expired = false;
        multiplier = 1f;
        refundRemaining = 0f;
        refundRate = 0f;
        isRefunding = false;
    }
}
