using UnityEngine;

public class ClockHandRotator : MonoBehaviour
{
    [Header("Rotation Settings")]
    [Tooltip("Time in seconds for one complete clockwise rotation (0 to 360 degrees). Ignored if Second Hand is on")]
    public float rotationTime = 60f;

    [Tooltip("Tick 6 degrees once every second instead of rotating smoothly")]
    public bool SecondHand = false;

    [Header("Optional Settings")]
    [Tooltip("Start rotation immediately on Start()")]
    public bool startOnAwake = true;

    [Tooltip("Use unscaled time (ignores Time.timeScale)")]
    public bool useUnscaledTime = false;

    private const float TickInterval = 1f;
    private const float DegreesPerTick = 6f;

    private bool isRotating = false;
    private float currentAngle = 0f;
    private float startAngle = 0f;
    private float tickTimer = 0f;

    void Start()
    {
        // Start from wherever the hand is set in the editor (local Y)
        startAngle = transform.localEulerAngles.y;
        currentAngle = startAngle;

        if (startOnAwake)
        {
            StartRotation();
        }
    }

    void Update()
    {
        if (!isRotating) return;

        float deltaTime = useUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime;

        if (SecondHand)
        {
            UpdateTick(deltaTime);
        }
        else
        {
            UpdateSmooth(deltaTime);
        }
    }

    private void UpdateSmooth(float deltaTime)
    {
        if (rotationTime <= 0f) return;

        float degreesPerSecond = 360f / rotationTime;

        // Positive Y is clockwise when viewed from above
        currentAngle = Mathf.Repeat(currentAngle + degreesPerSecond * deltaTime, 360f);
        ApplyAngle();
    }

    private void UpdateTick(float deltaTime)
    {
        tickTimer += deltaTime;
        if (tickTimer < TickInterval) return;

        // Keep the leftover time so the clock doesn't drift
        int ticks = Mathf.FloorToInt(tickTimer / TickInterval);
        tickTimer -= ticks * TickInterval;

        currentAngle = Mathf.Repeat(currentAngle + ticks * DegreesPerTick, 360f);
        ApplyAngle();
    }

    private void ApplyAngle()
    {
        Vector3 e = transform.localEulerAngles;
        e.y = currentAngle;
        transform.localEulerAngles = e;
    }

    public void StartRotation() => isRotating = true;

    public void StopRotation() => isRotating = false;

    public void ToggleRotation() => isRotating = !isRotating;

    /// <summary>
    /// Return to the angle the hand started at
    /// </summary>
    public void ResetRotation()
    {
        currentAngle = startAngle;
        tickTimer = 0f;
        ApplyAngle();
    }

    public void SetRotationTime(float newTime)
    {
        if (newTime > 0f)
        {
            rotationTime = newTime;
        }
    }

    /// <summary>
    /// Set specific local Y angle (0-360)
    /// </summary>
    public void SetAngle(float angle)
    {
        currentAngle = Mathf.Repeat(angle, 360f);
        ApplyAngle();
    }
}