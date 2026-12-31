using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public class CompressSpell : MonoBehaviour
{
    [Header("Projectile")]
    public GameObject compressOrbPrefab;
    public float projectileSpeed = 5000f;
    public float projectileLifetime = 10f;
    public float spawnDistance = 3f;
    public float castCooldown = 0.5f;

    [Header("Mana Cost")]
    [Tooltip("Percent of the player's MAX total mana reserves taken from the Total Reserves (NOT the IUMR) on every cast. The cast fails if the current total reserves are lower than this.")]
    public float totalReservesCostPercent = 20f;

    [Header("Cage Settings")]
    public GameObject cageObject;
    public GameObject trails;

    [Header("Hit Effect")]
    public GameObject hitEffectPrefab;

    [Header("Cage Damage")]
    [Tooltip("Constant damage per second dealt to the Operator while caged. Set to 0 for a pure cage with no damage.")]
    public float initialDamagePerSecond = 5f;

    [Header("Crush Objects")]
    public Transform crushObject1;
    public Vector3 crushObject1Initial;
    public Vector3 crushObject1Final;

    public Transform crushObject2;
    public Vector3 crushObject2Initial;
    public Vector3 crushObject2Final;

    public Transform crushObject3;
    public Vector3 crushObject3Initial;
    public Vector3 crushObject3Final;

    public Transform crushObject4;
    public Vector3 crushObject4Initial;
    public Vector3 crushObject4Final;

    public Transform crushObject5;
    public Vector3 crushObject5Initial;
    public Vector3 crushObject5Final;

    public Transform crushObject6;
    public Vector3 crushObject6Initial;
    public Vector3 crushObject6Final;

    [Header("Compression Particles")]
    public ParticleSystem compressionParticle1;
    public ParticleSystem compressionParticle2;
    public float particleMaxZVelocity = 25f;

    [Header("Post Processing")]
    public Volume globalVolume;

    [Header("End Sequence Timing (only used if the cage is released via ReleaseCage())")]
    public float endRampDuration = 0.2f;
    public float endFadeDuration = 1f;

    [Header("Operator Guidance")]
    public float guidanceRange = 1000f;
    [Tooltip("Smooth tracking angle adjustment when HOLDING RMB (degrees per second)")]
    public float guidanceMaxTurnRate = 70f;
    [Tooltip("Instant angle snap applied on the exact frame RMB is TAPPED (degrees per tap)")]
    public float guidanceTapTurnBoost = 20f;
    [Tooltip("Mana consumed per second (from the IUMR) while holding down RMB to guide the projectile.")]
    public float guidanceManaCostPerSec = 5f;
    [Tooltip("If the projectile is closer than this to the target, it locks on and hits in 0.1s, bypassing steering entirely.")]
    public float autoHitRange = 500f;

    [Header("Debug")]
    public bool showDebug = false;

    [Header("References")]
    public Camera playerCamera;           // Assign your camera here
    public AdvanceManaSystem manaSystem;
    public OperatorHealth operatorHealth;
    public OperatorAI operatorAI;
    [Tooltip("OperatorTendrils on the Operator. Auto-resolved from operatorAI if empty. Locked for as long as the cage is up.")]
    public OperatorTendrils operatorTendrils;
    public BasicMovement_2 movementSystem;

    // Internal state
    private float lastCastTime = -999f;
    private bool canCast => Time.time >= lastCastTime + castCooldown;

    // The temp runner that owns the whole post-hit phase (the permanent cage).
    // While this is non-null, the spell is "busy" and can't fire again.
    private CompressionRunner activeRunner;
    public bool IsBusy => activeRunner != null;

    // Cached components
    private Light cageLight;
    private ColorAdjustments colorAdjustments;
    private Transform cameraTransform;

    // Crush object arrays
    private Transform[] crushObjects;
    private Vector3[] crushInitial;
    private Vector3[] crushFinal;

    // Compression particle array
    private ParticleSystem[] compressionParticles;

    // Post exposure constants
    private const float postExposureStart = 0.5f;
    private const float postExposureOnHit = 0f;
    private const float postExposureMin = -3.5f;
    private const float postExposurePeak = 10f;

    // Light constants
    private const float lightIntensityInitial = 1e8f;
    private const float lightIntensityFinal = 1e10f;

    // Cost of one cast in Mezs: a percentage of the MAX total reserves.
    public float TotalReservesCost => manaSystem != null ? manaSystem.totalManaReserves * (totalReservesCostPercent / 100f) : 0f;

    void Start()
    {
        // Resolve camera: prefer assigned slot, fall back to Camera.main
        if (playerCamera == null)
            playerCamera = Camera.main;
        if (playerCamera == null)
            Debug.LogError("CompressSpell: no camera assigned and Camera.main is null!");
        else
            cameraTransform = playerCamera.transform;

        if (manaSystem == null)
            manaSystem = GetComponent<AdvanceManaSystem>();

        if (movementSystem == null)
            movementSystem = GetComponent<BasicMovement_2>();

        if (cageObject != null)
        {
            cageObject.SetActive(false);
            cageLight = cageObject.GetComponentInChildren<Light>();
        }

        if (globalVolume != null)
            globalVolume.profile.TryGet(out colorAdjustments);

        if (colorAdjustments != null)
            colorAdjustments.postExposure.value = postExposureStart;

        crushObjects = new Transform[] { crushObject1, crushObject2, crushObject3, crushObject4, crushObject5, crushObject6 };
        crushInitial = new Vector3[] { crushObject1Initial, crushObject2Initial, crushObject3Initial, crushObject4Initial, crushObject5Initial, crushObject6Initial };
        crushFinal = new Vector3[] { crushObject1Final, crushObject2Final, crushObject3Final, crushObject4Final, crushObject5Final, crushObject6Final };

        compressionParticles = new ParticleSystem[] { compressionParticle1, compressionParticle2 };
    }

    void Update()
    {
        // The post-hit phase is handled entirely by the CompressionRunner,
        // so this only needs to deal with firing. While caged, F does nothing.
        if (IsBusy) return;

        if (Input.GetKeyDown(KeyCode.F) && canCast)
            TryFireProjectile();
    }

    // ─── Firing ───────────────────────────────────────────────────────────────

    void TryFireProjectile()
    {
        if (manaSystem == null || cameraTransform == null) return;

        // Cost comes out of the TOTAL reserves (not the IUMR): a % of the max reserves.
        float cost = TotalReservesCost;
        if (manaSystem.CurrentTotalMana < cost) return;
        manaSystem.DrainTotalReserves(cost);

        // Use camera position and forward so the shot goes where the player is looking,
        // regardless of how the player body is rotated.
        Vector3 spawnPos = cameraTransform.position + cameraTransform.forward * spawnDistance;
        GameObject proj = Instantiate(compressOrbPrefab, spawnPos, Quaternion.identity);

        Rigidbody rb = proj.GetComponent<Rigidbody>();
        if (rb == null) rb = proj.AddComponent<Rigidbody>();
        rb.useGravity = false;
        rb.collisionDetectionMode = CollisionDetectionMode.Continuous;
        rb.linearVelocity = cameraTransform.forward * projectileSpeed;

        CompressProjectileHit hitHandler = proj.AddComponent<CompressProjectileHit>();
        hitHandler.compressSpell = this;

        // --- TARGET SNAPSHOT FOR GUIDANCE ---
        // Grab the target locked on at THIS EXACT MOMENT
        Transform targetForThisProjectile = null;
        if (movementSystem != null && movementSystem.isLockedOn && movementSystem.currentLockedTarget != null)
        {
            targetForThisProjectile = movementSystem.currentLockedTarget;
        }

        // Only attach guidance if a target was locked when fired
        if (targetForThisProjectile != null)
        {
            GuidedCompressProjectile guidance = proj.AddComponent<GuidedCompressProjectile>();
            guidance.operatorTarget = targetForThisProjectile;
            guidance.guidanceRange = guidanceRange;
            guidance.launchSpeed = projectileSpeed;
            guidance.maxTurnRate = guidanceMaxTurnRate;
            guidance.tapTurnBoost = guidanceTapTurnBoost;
            guidance.hitRange = autoHitRange;
            guidance.showDebug = showDebug;

            // Pass mana system references to the projectile
            guidance.manaSystem = manaSystem;
            guidance.guideManaCostPerSec = guidanceManaCostPerSec;
        }

        Destroy(proj, projectileLifetime);
        lastCastTime = Time.time;
    }

    // ─── On hit ───────────────────────────────────────────────────────────────

    public void StartCompression()
    {
        // If a previous runner is somehow still alive, replace it cleanly.
        if (activeRunner != null)
            Destroy(activeRunner.gameObject);

        // Visual / state setup for the start of the cage
        if (cageObject != null)
            cageObject.SetActive(true);

        if (cageLight != null)
            cageLight.intensity = lightIntensityInitial;

        if (colorAdjustments != null)
            colorAdjustments.postExposure.value = postExposureOnHit;

        if (trails != null)
            trails.SetActive(false);

        if (operatorAI != null)
        {
            // Cancel EVERYTHING the Operator is doing (sword, S_Pro, ring, bombs, far ring,
            // teleport incl. its time-freeze / player lock, tendrils, push, velocity lock)
            // BEFORE disabling the component. Disabling a MonoBehaviour does NOT stop its
            // coroutines, so without this the attacks would keep running inside the cage.
            operatorAI.CancelEverything();
            operatorAI.enabled = false;
        }

        // Tendrils stay off for as long as the cage is up (released in OnCompressionEnded)
        OperatorTendrils tendrils = GetTendrils();
        if (tendrils != null) tendrils.SetCompressionLock(true);

        ResetParticleZVelocity();

        // Spawn the temp runner on its own GameObject. It lives independently of this
        // component, so disabling the spell (switching spells) can't affect the cage.
        GameObject runnerGO = new GameObject("CompressionRunner_Temp");
        activeRunner = runnerGO.AddComponent<CompressionRunner>();
        activeRunner.Begin(this);
    }

    // Optional: manually open the cage (e.g. call this when the Operator dies).
    public void ReleaseCage()
    {
        if (activeRunner != null)
            activeRunner.Release();
    }

    // ─── Hooks called by CompressionRunner ────────────────────────────────────

    // Applies the damage-over-time to the operator.
    public void ApplyCompressionDamage(float amount)
    {
        if (operatorHealth != null)
            operatorHealth.ApplyDamage(amount);
    }

    // Updates all the visuals for a given progress t (0..1).
    // No longer driven by F clicks. Call ApplyClickVisuals(1f) from StartCompression()
    // if you want the cage to look fully closed.
    public void ApplyClickVisuals(float t)
    {
        for (int i = 0; i < crushObjects.Length; i++)
        {
            if (crushObjects[i] != null)
                crushObjects[i].localPosition = Vector3.Lerp(crushInitial[i], crushFinal[i], t);
        }

        if (cageLight != null)
            cageLight.intensity = Mathf.Lerp(lightIntensityInitial, lightIntensityFinal, t);

        if (colorAdjustments != null)
            colorAdjustments.postExposure.value = Mathf.Lerp(postExposureOnHit, postExposureMin, t);

        SetParticleZVelocity(Mathf.Lerp(0f, particleMaxZVelocity, t));
    }

    public float GetCurrentExposure()
    {
        return colorAdjustments != null ? colorAdjustments.postExposure.value : postExposureMin;
    }

    public void SetExposure(float value)
    {
        if (colorAdjustments != null)
            colorAdjustments.postExposure.value = value;
    }

    // Called when the cage is released: tears down the cage and hands control back.
    public void OnCompressionEnded()
    {
        if (cageObject != null)
            cageObject.SetActive(false);

        for (int i = 0; i < crushObjects.Length; i++)
        {
            if (crushObjects[i] != null)
                crushObjects[i].localPosition = crushInitial[i];
        }

        if (cageLight != null)
            cageLight.intensity = lightIntensityInitial;

        ResetParticleZVelocity();

        if (operatorAI != null)
            operatorAI.enabled = true;

        OperatorTendrils tendrils = GetTendrils();
        if (tendrils != null) tendrils.SetCompressionLock(false);

        if (trails != null)
            trails.SetActive(true);
    }

    // Uses the assigned slot, otherwise falls back to the one OperatorAI holds / sits next to.
    OperatorTendrils GetTendrils()
    {
        if (operatorTendrils == null && operatorAI != null)
        {
            operatorTendrils = operatorAI.operatorTendrils;
            if (operatorTendrils == null)
                operatorTendrils = operatorAI.GetComponent<OperatorTendrils>();
        }
        return operatorTendrils;
    }

    // Called when the runner is finished; the spell becomes usable again.
    public void OnRunnerFinished(CompressionRunner runner)
    {
        if (activeRunner == runner)
            activeRunner = null;
    }

    // ─── Particle helpers ─────────────────────────────────────────────────────

    void SetParticleZVelocity(float zVel)
    {
        foreach (var ps in compressionParticles)
        {
            if (ps == null) continue;
            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.z = new ParticleSystem.MinMaxCurve(zVel);
        }
    }

    void ResetParticleZVelocity() => SetParticleZVelocity(0f);

    // Expose constants the runner needs
    public float PostExposureStart => postExposureStart;
    public float PostExposurePeak => postExposurePeak;
}

// ==========================================
// TEMP RUNNER: owns the entire post-hit phase.
// The cage is permanent: no timer, no F input.
// It only ends if ReleaseCage() is called manually.
// Lives on its own GameObject so it keeps running even if
// the CompressSpell component is disabled (spell switched).
// ==========================================
public class CompressionRunner : MonoBehaviour
{
    private enum Phase { Caged, RampUp, FadeDown }

    private CompressSpell spell;
    private Phase phase;

    private float endTimer;
    private float endStartExposure;

    public void Begin(CompressSpell owner)
    {
        spell = owner;
        phase = Phase.Caged;
    }

    // Opens the cage and plays the end flash. Only called manually via CompressSpell.ReleaseCage().
    public void Release()
    {
        if (phase != Phase.Caged) return;
        BeginEndSequence();
    }

    void Update()
    {
        // If the spell object was destroyed (scene change etc.), just clean up.
        if (spell == null)
        {
            Destroy(gameObject);
            return;
        }

        switch (phase)
        {
            case Phase.Caged:
                // No timer and no F input: the cage simply holds the Operator.
                spell.ApplyCompressionDamage(spell.initialDamagePerSecond * Time.deltaTime);
                break;
            case Phase.RampUp:
            case Phase.FadeDown:
                HandleEndSequence();
                break;
        }
    }

    void BeginEndSequence()
    {
        endStartExposure = spell.GetCurrentExposure();
        spell.OnCompressionEnded();

        endTimer = 0f;
        phase = Phase.RampUp;
    }

    void HandleEndSequence()
    {
        endTimer += Time.deltaTime;

        if (phase == Phase.RampUp)
        {
            float t = Mathf.Clamp01(endTimer / spell.endRampDuration);
            spell.SetExposure(Mathf.Lerp(endStartExposure, spell.PostExposurePeak, t));

            if (endTimer >= spell.endRampDuration)
            {
                endTimer = 0f;
                phase = Phase.FadeDown;
            }
        }
        else if (phase == Phase.FadeDown)
        {
            float t = Mathf.Clamp01(endTimer / spell.endFadeDuration);
            spell.SetExposure(Mathf.Lerp(spell.PostExposurePeak, spell.PostExposureStart, t));

            if (endTimer >= spell.endFadeDuration)
            {
                spell.SetExposure(spell.PostExposureStart);
                Finish();
            }
        }
    }

    void Finish()
    {
        if (spell != null)
            spell.OnRunnerFinished(this);

        Destroy(gameObject);
    }

    void OnDestroy()
    {
        // Safety: if this runner is destroyed early, make sure the spell isn't left "busy".
        if (spell != null)
            spell.OnRunnerFinished(this);
    }
}

public class CompressProjectileHit : MonoBehaviour
{
    public CompressSpell compressSpell;
    private bool hasHit = false;

    void OnCollisionEnter(Collision collision)
    {
        if (hasHit) return;
        hasHit = true;
        Vector3 hitPoint = collision.GetContact(0).point;
        HandleHit(collision.gameObject, hitPoint);
    }

    void OnTriggerEnter(Collider other)
    {
        if (hasHit) return;
        hasHit = true;
        Vector3 hitPoint = other.ClosestPoint(transform.position);
        HandleHit(other.gameObject, hitPoint);
    }

    public void ForceHit(GameObject target, Vector3 hitNormal)
    {
        if (hasHit || target == null) return;
        hasHit = true;

        Vector3 impactPoint = target.transform.position;
        HandleHit(target, impactPoint);
    }

    void HandleHit(GameObject hit, Vector3 hitPoint)
    {
        if (hit.CompareTag("Player")) { hasHit = false; return; }

        if (hit.CompareTag("Enemy"))
        {
            compressSpell.StartCompression();

            if (compressSpell.hitEffectPrefab != null)
                Instantiate(compressSpell.hitEffectPrefab, hitPoint, Quaternion.identity);
        }

        Destroy(gameObject);
    }
}

// ==========================================
// GUIDANCE TRACKING COMPONENT (Compress Orb)
// ==========================================
public class GuidedCompressProjectile : MonoBehaviour
{
    [HideInInspector] public Transform operatorTarget;
    [HideInInspector] public float guidanceRange = 1000f;
    [HideInInspector] public float hitRange = 500f;
    [HideInInspector] public float launchSpeed = 5000f;
    [HideInInspector] public bool showDebug = false;
    [HideInInspector] public float maxTurnRate = 70f;
    [HideInInspector] public float tapTurnBoost = 20f;

    // Mana System References
    [HideInInspector] public AdvanceManaSystem manaSystem;
    [HideInInspector] public float guideManaCostPerSec = 5f;

    private const float autoHomeDuration = 0.1f;
    private const float resolveEpsilon = 0.0001f;

    private Rigidbody rb;
    private bool tapQueued = false;

    private bool isAutoHoming = false;
    private float autoHomeTimer = 0f;

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
    }

    void Update()
    {
        if (isAutoHoming) return;

        if (Input.GetMouseButtonDown(1))
            tapQueued = true;
    }

    void FixedUpdate()
    {
        if (operatorTarget == null || rb == null) return;

        if (isAutoHoming)
        {
            autoHomeTimer -= Time.fixedDeltaTime;

            if (autoHomeTimer <= resolveEpsilon)
            {
                Vector3 hitNormal = (transform.position - operatorTarget.position);
                hitNormal = hitNormal.sqrMagnitude > 0.0001f ? hitNormal.normalized : Vector3.up;

                rb.position = operatorTarget.position;
                rb.linearVelocity = Vector3.zero;

                CompressProjectileHit hitHandler = GetComponent<CompressProjectileHit>();
                if (hitHandler != null)
                    hitHandler.ForceHit(operatorTarget.gameObject, hitNormal);
                else
                    Destroy(gameObject);

                return;
            }

            rb.linearVelocity = (operatorTarget.position - transform.position) / autoHomeTimer;
            return;
        }

        float distance = Vector3.Distance(transform.position, operatorTarget.position);

        if (distance <= hitRange)
        {
            isAutoHoming = true;
            autoHomeTimer = autoHomeDuration;
            tapQueued = false;
            if (showDebug) Debug.Log("[GuidedCompressProjectile] Hit Range Reached! Auto-Homing Initiated (0.1s to impact).");
            return;
        }

        if (distance > guidanceRange)
        {
            tapQueued = false;
            return;
        }

        bool isHolding = Input.GetMouseButton(1);
        if (!tapQueued && !isHolding) return;

        Vector3 directionToOperator = (operatorTarget.position - transform.position).normalized;
        float currentSpeed = rb.linearVelocity.magnitude;

        float angleStepDegrees = 0f;

        if (tapQueued)
        {
            angleStepDegrees = tapTurnBoost;
            tapQueued = false;

            if (showDebug) Debug.Log($"[GuidedCompressProjectile] Manual Tap Boost Applied! Slew rate: +{tapTurnBoost}°");
        }
        else if (isHolding)
        {
            float manaCostThisFrame = guideManaCostPerSec * Time.fixedDeltaTime;

            if (manaSystem != null)
            {
                if (manaSystem.HasEnoughMana(manaCostThisFrame))
                {
                    manaSystem.UseMana(manaCostThisFrame);
                    angleStepDegrees = maxTurnRate * Time.fixedDeltaTime;
                }
                else
                {
                    // Fail to guide if player ran out of mana
                    angleStepDegrees = 0f;
                }
            }
            else
            {
                // Fallback in case mana system is missing
                angleStepDegrees = maxTurnRate * Time.fixedDeltaTime;
            }
        }

        float angleStepRadians = angleStepDegrees * Mathf.Deg2Rad;

        Vector3 steeredDirection = Vector3.RotateTowards(
            rb.linearVelocity.normalized,
            directionToOperator,
            angleStepRadians,
            0f
        );

        rb.linearVelocity = steeredDirection * currentSpeed;
    }
}