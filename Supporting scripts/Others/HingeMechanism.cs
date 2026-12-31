using UnityEngine;
using System.Collections;
using System.Collections.Generic;

[RequireComponent(typeof(AudioSource))]
public class HingeMechanism : MonoBehaviour
{
    [Header("Support Mode (Optional)")]
    [Tooltip("If on, rotates 'Actual Object' instead of this GameObject")]
    public bool support = false;
    [Tooltip("The object that actually rotates when Support is on")]
    public Transform actualObject;

    [Header("Rotation Parameters")]
    [Tooltip("How many degrees to rotate on X axis")]
    public float rotationAmountX = 0f;
    [Tooltip("How many degrees to rotate on Y axis")]
    public float rotationAmountY = 0f;
    [Tooltip("How many degrees to rotate on Z axis")]
    public float rotationAmountZ = 90f;
    [Tooltip("Time it takes to complete the rotation")]
    public float rotationDuration = 0.75f;
    [Tooltip("Delay before starting rotation")]
    public float startDelay = 0.2f;

    [Header("Audio (Optional)")]
    [Tooltip("Plays as soon as the hinge is told to open")]
    public AudioClip openSound;
    [Tooltip("Plays as soon as the hinge is told to close")]
    public AudioClip closeSound;

    [Header("Single Use (Optional)")]
    [Tooltip("If on, after the hinge finishes moving once, all colliders on this GameObject are removed and this script is destroyed")]
    public bool FunctionOnce = false;

    [Header("State Tracking")]
    [Tooltip("0 = Closed (First position), 1 = Open (Second position)")]
    [SerializeField] private float state = 0f;

    [Header("Linked Mechanisms (Optional)")]
    [Tooltip("Other HingeMechanism objects that will move together with this one")]
    public List<HingeMechanism> linkedMechanisms = new List<HingeMechanism>();

    [Header("Particle Gravity (Optional)")]
    [Tooltip("If on, when the hinge starts opening, the listed particle systems stop emitting and fall with gravity")]
    public bool dropParticles = false;
    [Tooltip("Particle systems affected when Drop Particles triggers")]
    public List<ParticleSystem> gravityParticles = new List<ParticleSystem>();
    [Tooltip("Seconds to wait before the particle systems are destroyed when Function Once finishes")]
    public float particleDestroyDelay = 3f;
    [Tooltip("Seconds the hinge waits before rotating open, after the particles are released (only when Drop Particles is on). Colliders stay on during this wait and only turn off once the hinge actually starts moving. The hinge ignores all input during this wait.")]
    public float rotateDelayAfterParticles = 1f;

    [Header("Current Rotation Values (Inspector View)")]
    [SerializeField] private float currentXRotation;
    [SerializeField] private float currentYRotation;
    [SerializeField] private float currentZRotation;
    [SerializeField] private float startingXRotation;
    [SerializeField] private float startingYRotation;
    [SerializeField] private float startingZRotation;

    private AudioSource audioSource;
    private Coroutine currentRotationCoroutine;
    private bool isRotatingFirst = false;
    private bool isRotatingSecond = false;

    // Set when a parent closes this mechanism; blocks input until both are fully closed
    private HingeMechanism lockingParent;

    // True from the moment the particles are released until the hinge actually starts moving.
    // All open/close input is ignored meanwhile: a second click here would reverse a swing that
    // hasn't started yet, leaving the hinge stuck in its initial position.
    private bool lockedDuringParticleDelay = false;

    // Colliders this script switched off, so only those get switched back on afterwards
    private readonly List<Collider> disabledColliders = new List<Collider>();

    public bool IsRotating { get { return currentRotationCoroutine != null; } }

    /// <summary>True while the hinge is waiting out the particle delay and ignoring input.</summary>
    public bool IsInParticleDelay { get { return lockedDuringParticleDelay; } }

    // The transform that actually gets rotated
    private Transform Target
    {
        get { return (support && actualObject != null) ? actualObject : transform; }
    }

    void Awake()
    {
        if (support && actualObject == null)
        {
            Debug.LogWarning($"{name}: Support is on but no Actual Object is assigned. Rotating this object instead.", this);
        }

        // RequireComponent doesn't update objects that already had this script, so add one if missing
        audioSource = GetComponent<AudioSource>();
        if (audioSource == null) audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;

        // Store the target's starting rotation for all axes
        Vector3 startRot = Target.localEulerAngles;
        startingXRotation = startRot.x;
        startingYRotation = startRot.y;
        startingZRotation = startRot.z;

        currentXRotation = startingXRotation;
        currentYRotation = startingYRotation;
        currentZRotation = startingZRotation;

        // Initialize state as closed
        state = 0f;
    }

    void Update()
    {
        // Constantly update the display values
        Vector3 currentRot = Target.localEulerAngles;
        currentXRotation = currentRot.x;
        currentYRotation = currentRot.y;
        currentZRotation = currentRot.z;
    }

    // Public method for Interactor to check current state
    public float GetState()
    {
        return state;
    }

    // True while a parent-triggered close is still in progress (this one or the parent still moving)
    private bool IsLockedByParent()
    {
        if (lockingParent == null) return false;

        if (IsRotating || lockingParent.IsRotating || lockingParent.IsLockedByParent())
            return true;

        // Both are done moving, release the lock
        lockingParent = null;
        return false;
    }

    private void PlayMoveSound(AudioClip clip)
    {
        // Cut off the previous sound so open and close don't overlap on a reversal
        audioSource.Stop();
        if (clip == null) return;

        audioSource.clip = clip;
        audioSource.Play();
    }

    // Disables velocity over lifetime, enables collision, sets gravity to 1, and stops emitting.
    // Already-emitted particles are kept and live out their lifetime.
    private void ApplyParticleGravity()
    {
        if (gravityParticles == null) return;

        foreach (ParticleSystem ps in gravityParticles)
        {
            if (ps == null) continue;

            var vel = ps.velocityOverLifetime;
            vel.enabled = false;

            var col = ps.collision;
            col.enabled = true;

            var main = ps.main;
            main.gravityModifier = 1f;

            ps.Stop(false, ParticleSystemStopBehavior.StopEmitting);
        }
    }

    void OnDisable()
    {
        // Coroutines stop when disabled, so clear anything that would otherwise stay locked forever
        currentRotationCoroutine = null;
        lockingParent = null;
        lockedDuringParticleDelay = false;

        // The swing was cut off, so give the colliders back instead of leaving them off forever
        EnableColliders();
    }

    public void First()
    {
        // Can't open while a parent is closing this one
        if (IsLockedByParent()) return;

        // Ignore input while waiting out the particle delay
        if (lockedDuringParticleDelay) return;

        // Play instantly, but not again if already open or opening
        if (state < 0.5f) PlayMoveSound(openSound);

        if (dropParticles) ApplyParticleGravity();

        // Colliders are NOT switched off here: that happens in RotateDoor, once the hinge actually starts moving

        // If already mid-rotation, reverse immediately with no delay
        float delay = currentRotationCoroutine != null ? 0f : startDelay;

        // The particle delay only applies to a fresh opening (not a mid-swing reversal)
        bool addParticleDelay = dropParticles && currentRotationCoroutine == null;
        if (addParticleDelay) delay += rotateDelayAfterParticles;

        if (currentRotationCoroutine != null)
        {
            StopCoroutine(currentRotationCoroutine);
            isRotatingFirst = false;
            isRotatingSecond = false;
        }

        // Lock input for the whole wait before the hinge starts moving
        lockedDuringParticleDelay = addParticleDelay && rotateDelayAfterParticles > 0f;

        isRotatingFirst = true;
        isRotatingSecond = false;
        currentRotationCoroutine = StartCoroutine(RotateDoor(
            startingXRotation + rotationAmountX,
            startingYRotation + rotationAmountY,
            startingZRotation + rotationAmountZ,
            1f, // Set state to 1 (open)
            delay
        ));
    }

    public void Second()
    {
        if (IsLockedByParent()) return;

        // Ignore input while waiting out the particle delay
        if (lockedDuringParticleDelay) return;

        CloseInternal();
    }

    // Called by a parent mechanism: closes this one and locks it until both are closed
    private void CloseFromParent(HingeMechanism parent)
    {
        // Ignore while waiting out the particle delay
        if (lockedDuringParticleDelay) return;

        lockingParent = parent;
        CloseInternal();
    }

    private void CloseInternal()
    {
        // Play instantly, but not again if already closed or closing
        if (state > 0.5f) PlayMoveSound(closeSound);

        // Colliders are NOT switched off here: that happens in RotateDoor, once the hinge actually starts moving

        // If already mid-rotation, reverse immediately with no delay
        float delay = currentRotationCoroutine != null ? 0f : startDelay;

        if (currentRotationCoroutine != null)
        {
            StopCoroutine(currentRotationCoroutine);
            isRotatingFirst = false;
            isRotatingSecond = false;
        }

        isRotatingSecond = true;
        isRotatingFirst = false;
        currentRotationCoroutine = StartCoroutine(RotateDoor(
            startingXRotation,
            startingYRotation,
            startingZRotation,
            0f, // Set state to 0 (closed)
            delay
        ));

        // Close all linked mechanisms and lock them to this one until both are closed
        if (linkedMechanisms != null && linkedMechanisms.Count > 0)
        {
            foreach (HingeMechanism linked in linkedMechanisms)
            {
                if (linked != null && linked != this)
                {
                    linked.CloseFromParent(this);
                }
            }
        }
    }

    // True while any linked mechanism is still moving
    private bool AnyLinkedRotating()
    {
        if (linkedMechanisms == null) return false;

        foreach (HingeMechanism linked in linkedMechanisms)
        {
            if (linked != null && linked != this && linked.IsRotating)
                return true;
        }
        return false;
    }

    // Instantly disables every enabled collider on this GameObject and remembers which ones
    private void DisableColliders()
    {
        Collider[] colliders = GetComponents<Collider>();
        for (int i = 0; i < colliders.Length; i++)
        {
            if (colliders[i].enabled)
            {
                colliders[i].enabled = false;
                disabledColliders.Add(colliders[i]);
            }
        }
    }

    // Re-enables only the colliders this script disabled
    private void EnableColliders()
    {
        for (int i = 0; i < disabledColliders.Count; i++)
        {
            if (disabledColliders[i] != null)
            {
                disabledColliders[i].enabled = true;
            }
        }
        disabledColliders.Clear();
    }

    private void FinishSingleUse()
    {
        // Colliders are being destroyed, so nothing should be re-enabled
        disabledColliders.Clear();

        Collider[] colliders = GetComponents<Collider>();
        for (int i = 0; i < colliders.Length; i++)
        {
            Destroy(colliders[i]);
        }

        // This script is about to be destroyed, so hand the delayed cleanup to a temp script on each particle system
        if (dropParticles && gravityParticles != null)
        {
            foreach (ParticleSystem ps in gravityParticles)
            {
                if (ps == null) continue;

                ParticleDestroyTimer timer = ps.gameObject.AddComponent<ParticleDestroyTimer>();
                timer.Begin(ps, particleDestroyDelay, ps.gameObject == gameObject);
            }
        }

        Destroy(this);
    }

    private IEnumerator RotateDoor(float targetXRotation, float targetYRotation, float targetZRotation, float targetState, float delay)
    {
        // Update state right away so the Interactor sees the new direction even mid-rotation
        state = targetState;

        // Wait out the start delay (and, when opening, the particle delay). Colliders stay on during this wait.
        if (delay > 0f) yield return new WaitForSeconds(delay);

        // The wait is over: input is accepted again (the hinge is about to actually move)
        lockedDuringParticleDelay = false;

        // The hinge is about to actually move: colliders go off now and stay off for the whole movement
        DisableColliders();

        // Cache the target so it can't change mid-rotation
        Transform rotTarget = Target;

        Vector3 currentRot = rotTarget.localEulerAngles;
        float startX = currentRot.x;
        float startY = currentRot.y;
        float startZ = currentRot.z;

        // Calculate shortest path for each axis
        float deltaX = Mathf.DeltaAngle(startX, targetXRotation);
        float deltaY = Mathf.DeltaAngle(startY, targetYRotation);
        float deltaZ = Mathf.DeltaAngle(startZ, targetZRotation);

        // Scale duration by how much of the full swing is left, so speed stays constant
        float fullSwing = Mathf.Max(
            Mathf.Abs(Mathf.DeltaAngle(0f, rotationAmountX)),
            Mathf.Abs(Mathf.DeltaAngle(0f, rotationAmountY)),
            Mathf.Abs(Mathf.DeltaAngle(0f, rotationAmountZ)));
        float remaining = Mathf.Max(Mathf.Abs(deltaX), Mathf.Abs(deltaY), Mathf.Abs(deltaZ));
        float fraction = fullSwing > 0.001f ? Mathf.Clamp01(remaining / fullSwing) : 1f;
        float duration = rotationDuration * fraction;

        float elapsed = 0f;

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;

            float linearT = Mathf.Clamp01(elapsed / duration);
            float t = Mathf.SmoothStep(0f, 1f, linearT);

            // Add the delta angles instead of direct lerp to ensure shortest path
            float newX = startX + (deltaX * t);
            float newY = startY + (deltaY * t);
            float newZ = startZ + (deltaZ * t);

            rotTarget.localEulerAngles = new Vector3(newX, newY, newZ);

            yield return null;
        }

        // Snap to exact target
        rotTarget.localEulerAngles = new Vector3(targetXRotation, targetYRotation, targetZRotation);

        isRotatingFirst = false;
        isRotatingSecond = false;

        if (FunctionOnce)
        {
            // Let linked mechanisms finish closing first so their parent lock doesn't release early.
            // currentRotationCoroutine stays set during the wait, so IsRotating remains true.
            while (AnyLinkedRotating()) yield return null;

            currentRotationCoroutine = null;
            FinishSingleUse();
            yield break;
        }

        // Movement done, colliders come back
        currentRotationCoroutine = null;
        EnableColliders();
    }
}

// Temporary helper: waits, destroys the particle system, then removes itself
public class ParticleDestroyTimer : MonoBehaviour
{
    public void Begin(ParticleSystem ps, float delay, bool componentsOnly)
    {
        StartCoroutine(Run(ps, delay, componentsOnly));
    }

    private IEnumerator Run(ParticleSystem ps, float delay, bool componentsOnly)
    {
        yield return new WaitForSeconds(delay);

        if (ps != null)
        {
            if (componentsOnly)
            {
                // Particle system shares a GameObject with the hinge, so only remove the particle components
                ParticleSystemRenderer r = ps.GetComponent<ParticleSystemRenderer>();
                if (r != null) Destroy(r);
                Destroy(ps);
            }
            else
            {
                Destroy(ps.gameObject);
            }
        }

        Destroy(this);
    }
}