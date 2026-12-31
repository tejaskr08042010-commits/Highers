using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Launcher. Attach this to ONE object (not to the prefabs).
/// Each time this script is enabled, it waits launchDelay seconds, then spawns every prefab
/// in the list at once, fires them radially outward in a plane (360 / count degrees apart),
/// and adds a Chaser_MultipleUnit sub-script to each one.
/// Every projectile is guaranteed to reach the player (enter damage range) exactly
/// 'period' seconds after launch, no matter how or how fast the player moves.
/// Exception: if the player uses Switch on a far-away target while projectiles are in flight,
/// the projectiles dodge instead (see "Switch Dodge" below).
/// </summary>
public class Chaser_Multiple : MonoBehaviour
{
    [Header("Prefabs")]
    [Tooltip("All of these are spawned and launched at once")]
    public List<GameObject> prefabs = new List<GameObject>();

    [Header("Launch")]
    [Tooltip("Seconds to wait after this script is enabled before launching (0 = launch immediately)")]
    public float launchDelay = 0f;
    [Tooltip("Initial outward speed of each object, in units/second. This burst fades out smoothly over the period while the projectile homes in.")]
    public float launchSpeed = 15f;
    [Tooltip("Distance from this object's position at which each prefab is spawned")]
    public float spawnRadius = 0f;

    [Header("Launch Plane (default plane = horizontal XZ plane)")]
    [Tooltip("Rotation offset of the launch plane around X, in degrees")]
    public float planeRotationX = 0f;
    [Tooltip("Rotation offset of the launch plane around Y, in degrees")]
    public float planeRotationY = 0f;
    [Tooltip("Rotation offset of the launch plane around Z, in degrees")]
    public float planeRotationZ = 0f;
    [Tooltip("If true, the plane is also rotated by this object's own rotation")]
    public bool relativeToThisTransform = false;

    [Header("Arrival Timing")]
    [Tooltip("Seconds after launch at which EVERY projectile hits the player. Exact, regardless of player speed or direction. Speed and acceleration are unlimited and worked out automatically to make this happen.")]
    public float period = 1f;
    [Tooltip("Shape of the approach. 1 = constant closing speed (no acceleration). Lower values = slower start and harder acceleration as the gap closes (0.5 is a good default).")]
    [Range(0.1f, 1f)]
    public float approachExponent = 0.5f;

    [Header("Damage On Contact")]
    [Tooltip("Distance at which a chaser hits the player and destroys itself. Projectiles reach this distance exactly at 'period'.")]
    public float damageRange = 30f;
    [Tooltip("Damage dealt to the player on contact")]
    public float damageAmount = 100f;

    [Header("Switch Dodge")]
    [Tooltip("Drag the player here (the object that has the Switch script on it). It is also used as the chase target. If left empty, the object tagged 'Player' is used and its Switch is looked up automatically.")]
    public Switch playerSwitch;
    [Tooltip("Dodge condition: the player uses Switch while projectiles are in flight, on a target at least this far from the player's position at that moment. Every projectile in flight then keeps following its path to where the player was BEFORE the Switch, they all converge on that point at 'period' and keep going forward without hitting. If the Switch target is closer than this, the projectiles keep chasing the player's new position and hit as normal.")]
    public float switchMinDistance = 5000f;

    [Header("Lifetime")]
    [Tooltip("Total time in seconds before each object is destroyed")]
    public float lifetime = 10f;
    [Tooltip("Time in seconds after which each object starts fading (scale + particles + trail) until lifetime")]
    public float fadeTime = 8f;

    [Header("Push Spell")]
    [Tooltip("If on, the push spell works on these projectiles. If off, the push spell ignores them.")]
    public bool pushSpellAffectsProjectiles = false;
    [Tooltip("After a push ends, the projectile re-homes and hits the player at the original deadline, or this many seconds after the push ends if that is later.")]
    public float pushRecoveryTime = 0.5f;

    private Transform player;
    private PlayerHealth playerHealth;
    private Switch activeSwitch;
    private Coroutine launchRoutine;

    /// <summary>The Switch script of the player (slot, or found on the Player-tagged object). Null if none.</summary>
    public Switch ActiveSwitch { get { return activeSwitch; } }

    // Starts the delay countdown every time this script is enabled
    private void OnEnable()
    {
        if (launchDelay <= 0f)
        {
            Launch();
            return;
        }

        launchRoutine = StartCoroutine(LaunchAfterDelay());
    }

    // If disabled during the delay, the pending launch is cancelled
    private void OnDisable()
    {
        if (launchRoutine != null)
        {
            StopCoroutine(launchRoutine);
            launchRoutine = null;
        }
    }

    private IEnumerator LaunchAfterDelay()
    {
        yield return new WaitForSeconds(launchDelay);

        launchRoutine = null;
        Launch();
    }

    /// <summary>Spawns and launches every prefab in the list immediately (ignores launchDelay).</summary>
    public void Launch()
    {
        FindPlayer();

        int validCount = 0;
        for (int i = 0; i < prefabs.Count; i++)
        {
            if (prefabs[i] != null)
                validCount++;
        }

        if (validCount == 0)
        {
            Debug.LogWarning("[Chaser_Multiple] No prefabs assigned.", this);
            return;
        }

        if (lifetime < period)
            Debug.LogWarning("[Chaser_Multiple] 'lifetime' is shorter than 'period' - projectiles will be destroyed before they can hit the player.", this);

        float angleStep = 360f / validCount;
        Quaternion planeRotation = GetPlaneRotation();

        int n = 0;
        for (int i = 0; i < prefabs.Count; i++)
        {
            GameObject prefab = prefabs[i];
            if (prefab == null)
                continue;

            Vector3 direction = GetLaunchDirection(planeRotation, angleStep * n);
            n++;

            Vector3 spawnPosition = transform.position + direction * spawnRadius;
            GameObject instance = Instantiate(prefab, spawnPosition, prefab.transform.rotation);

            // If the prefab already carries the old Chaser, remove it so they don't fight over movement
            Chaser oldChaser = instance.GetComponent<Chaser>();
            if (oldChaser != null)
                Destroy(oldChaser);

            Chaser_MultipleUnit unit = instance.AddComponent<Chaser_MultipleUnit>();
            unit.Init(this, player, playerHealth, direction * launchSpeed);
        }
    }

    private void FindPlayer()
    {
        if (player != null)
            return;

        // The Switch slot (if assigned) is the player. Otherwise fall back to the 'Player' tag.
        if (playerSwitch != null)
        {
            player = playerSwitch.transform;
        }
        else
        {
            GameObject playerObject = GameObject.FindGameObjectWithTag("Player");
            if (playerObject != null)
                player = playerObject.transform;
            else
                Debug.LogWarning("[Chaser_Multiple] No GameObject tagged 'Player' found in the scene.", this);
        }

        if (player == null)
            return;

        playerHealth = player.GetComponent<PlayerHealth>();

        activeSwitch = playerSwitch != null ? playerSwitch : player.GetComponent<Switch>();
        if (activeSwitch == null)
            Debug.LogWarning("[Chaser_Multiple] No Switch script found on the player - Switch dodge is disabled. Assign 'playerSwitch' to enable it.", this);
    }

    private Quaternion GetPlaneRotation()
    {
        Quaternion offset = Quaternion.Euler(planeRotationX, planeRotationY, planeRotationZ);
        return relativeToThisTransform ? transform.rotation * offset : offset;
    }

    // Base plane is XZ (normal = up). Directions are spread around the up axis, then the plane is rotated.
    private Vector3 GetLaunchDirection(Quaternion planeRotation, float angleDegrees)
    {
        Vector3 flatDirection = Quaternion.AngleAxis(angleDegrees, Vector3.up) * Vector3.forward;
        return (planeRotation * flatDirection).normalized;
    }

    // Shows the launch directions in the Scene view so the plane alignment can be checked
    private void OnDrawGizmosSelected()
    {
        int validCount = 0;
        for (int i = 0; i < prefabs.Count; i++)
        {
            if (prefabs[i] != null)
                validCount++;
        }
        if (validCount == 0)
            return;

        float angleStep = 360f / validCount;
        Quaternion planeRotation = GetPlaneRotation();
        float length = Mathf.Max(5f, spawnRadius + 5f);

        Gizmos.color = Color.cyan;
        for (int n = 0; n < validCount; n++)
        {
            Vector3 direction = GetLaunchDirection(planeRotation, angleStep * n);
            Vector3 start = transform.position + direction * spawnRadius;
            Gizmos.DrawLine(start, start + direction * length);
            Gizmos.DrawSphere(start, 0.5f);
        }
    }
}

/// <summary>
/// Added automatically by Chaser_Multiple to each spawned prefab. Do not add this by hand.
/// Settings are copied from the launcher at launch time.
///
/// How the exact arrival works:
/// Every frame the unit knows how much time is left until its deadline and how far it still has to
/// travel (distance to the player minus damageRange). It re-aims at the player's CURRENT position and
/// moves so the remaining distance shrinks as  remaining ~ timeLeft ^ approachExponent.
/// Because it is recomputed every frame from the live player position, it adapts to any player movement,
/// its speed and acceleration rise as the gap closes (unbounded), and at timeLeft = 0 the remaining
/// distance is exactly 0, i.e. it is on the damage boundary and hits.
///
/// How the Switch dodge works:
/// When the player's Switch finishes while this unit is in flight, and the Switch target was at least
/// switchMinDistance away from the player when it was used, the unit becomes a decoy: it keeps the same
/// time-to-go law but aims at the player's position from BEFORE the Switch instead (all decoys therefore
/// converge on that one point exactly at the deadline) and then keeps going forward at the speed it had
/// when it got there, with no hit. Decoys still damage the player if they pass within damageRange.
/// </summary>
public class Chaser_MultipleUnit : MonoBehaviour
{
    // Settings (copied from Chaser_Multiple)
    private float period;
    private float approachExponent;
    private float damageRange;
    private float damageAmount;
    private float lifetime;
    private float fadeTime;
    private bool canBePushed;
    private float pushRecoveryTime;
    private float switchMinDistance;

    private Transform player;
    private PlayerHealth playerHealth;
    private Switch activeSwitch;

    private ParticleSystem ps;
    private ParticleSystem.EmissionModule emissionModule;
    private float initialEmissionRate;
    private Vector3 initialScale;

    private TrailRenderer trail;
    private float initialTrailWidth;

    private Vector3 launchVelocity;   // initial outward burst, fades out over the period
    private Vector3 currentVelocity;  // measured velocity of the last frame (used for pushes / coasting)
    private float timer;
    private float hitTime;            // moment (in unit time) at which this projectile hits the player
    private float referenceSpeed;     // average closing speed needed at launch (distance / period)
    private bool hasHit = false;

    // Switch dodge (decoy) state
    private bool isDecoy = false;
    private Vector3 decoyPoint;           // player's position from before the Switch
    private bool decoyPassed = false;     // true once converged on decoyPoint and flying on
    private Vector3 decoyExitVelocity;    // velocity it keeps going forward with after converging

    // Push state
    private bool isPushed = false;
    private float pushTimer = 0f;
    private float pushDuration = 0f;
    private Vector3 pushTargetVelocity;
    private Vector3 pushStartVelocity;

    // Read by PushSpell. There is no fixed max speed anymore, so this returns the average
    // closing speed required at launch (distance to player / period).
    public float MaxSpeed { get { return referenceSpeed; } }
    public bool CanBePushed { get { return canBePushed; } }

    public void Init(Chaser_Multiple owner, Transform playerTransform, PlayerHealth health, Vector3 launchVelocityVector)
    {
        period = Mathf.Max(0.01f, owner.period);
        approachExponent = Mathf.Clamp(owner.approachExponent, 0.1f, 1f);
        damageRange = owner.damageRange;
        damageAmount = owner.damageAmount;
        lifetime = owner.lifetime;
        fadeTime = owner.fadeTime;
        canBePushed = owner.pushSpellAffectsProjectiles;
        pushRecoveryTime = Mathf.Max(0.01f, owner.pushRecoveryTime);
        switchMinDistance = Mathf.Max(0f, owner.switchMinDistance);

        player = playerTransform;
        playerHealth = health;

        // Listen for the player's Switch for as long as this projectile is alive
        activeSwitch = owner.ActiveSwitch;
        if (activeSwitch != null)
            activeSwitch.OnSwitchFinished += HandleSwitchFinished;

        launchVelocity = launchVelocityVector;
        currentVelocity = launchVelocityVector;
        hitTime = period;

        referenceSpeed = launchVelocityVector.magnitude;
        if (player != null)
        {
            float gap = Vector3.Distance(transform.position, player.position) - damageRange;
            if (gap > 0f)
                referenceSpeed = gap / period;
        }

        initialScale = transform.localScale;

        ps = GetComponent<ParticleSystem>();
        if (ps != null)
        {
            emissionModule = ps.emission;
            initialEmissionRate = emissionModule.rateOverTimeMultiplier;
        }

        trail = GetComponent<TrailRenderer>();
        if (trail != null)
        {
            initialTrailWidth = trail.widthMultiplier;
        }
    }

    private void OnDestroy()
    {
        if (activeSwitch != null)
            activeSwitch.OnSwitchFinished -= HandleSwitchFinished;
    }

    // Called by the player's Switch when it finishes (time is running again at this point)
    private void HandleSwitchFinished(Vector3 positionBefore, Vector3 positionAfter, float targetDistance)
    {
        if (hasHit || isDecoy)
            return;

        // Only a Switch used on a far enough target counts as a dodge
        if (targetDistance < switchMinDistance)
            return;

        isDecoy = true;
        decoyPoint = positionBefore;
    }

    private void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f)
            return;

        timer += dt;

        // Lifetime expired - destroy regardless of anything else
        if (timer >= lifetime)
        {
            Destroy(gameObject);
            return;
        }

        // Fade scale + particle emission + trail linearly from fadeTime to lifetime
        if (timer >= fadeTime)
        {
            UpdateFade();
        }

        // No player: just coast on the launch velocity
        if (player == null)
        {
            transform.position += currentVelocity * dt;
            return;
        }

        // Already inside damage range (e.g. player ran into it) - hit now
        float distanceToPlayer = Vector3.Distance(transform.position, player.position);
        if (distanceToPlayer < damageRange)
        {
            Hit();
            return;
        }

        Vector3 positionBefore = transform.position;

        if (isPushed)
        {
            HandlePush(dt);
        }
        else if (isDecoy)
        {
            FlyDecoy(dt);
        }
        else
        {
            HomeIn(dt);
        }

        if (hasHit)
            return;

        currentVelocity = (transform.position - positionBefore) / dt;
    }

    // Launch burst - starts at full launch velocity and fades out linearly over the period.
    private void ApplyLaunchBurst(float dt)
    {
        if (launchVelocity == Vector3.zero)
            return;

        float burst = Mathf.Clamp01(1f - (timer - dt) / period);
        transform.position += launchVelocity * (burst * dt);
    }

    private void HomeIn(float dt)
    {
        // Time left until the deadline at the start and at the end of this frame
        float timeBefore = hitTime - (timer - dt);
        float timeAfter = hitTime - timer;

        // 1) Launch burst. The homing below re-aims from wherever this leaves the projectile,
        //    so it can't spoil the timing.
        ApplyLaunchBurst(dt);

        // 2) Distance still to cover before reaching the damage boundary
        Vector3 toPlayer = player.position - transform.position;
        float distance = toPlayer.magnitude;
        float remaining = distance - damageRange;

        if (remaining <= 0f)
        {
            Hit();
            return;
        }

        Vector3 direction = toPlayer / distance;

        // 3) Deadline reached this frame - land exactly on the damage boundary and hit
        if (timeAfter <= 0f)
        {
            transform.position += direction * remaining;
            Hit();
            return;
        }

        // 4) Time-to-go law: remaining distance shrinks like (timeLeft ^ exponent).
        //    exponent < 1 -> closing speed and acceleration keep growing as the gap closes.
        //    Re-evaluated every frame from the player's live position, so any player motion is absorbed.
        float ratio = Mathf.Pow(timeAfter / timeBefore, approachExponent);
        float step = remaining * (1f - ratio);
        transform.position += direction * step;
    }

    // Same time-to-go law as HomeIn, but aimed at the fixed point where the player was before the Switch.
    // Every decoy has the same deadline, so they all arrive on that point at the same moment, then fly on.
    private void FlyDecoy(float dt)
    {
        // Already past the convergence point - keep going straight forward
        if (decoyPassed)
        {
            transform.position += decoyExitVelocity * dt;
            return;
        }

        float timeBefore = hitTime - (timer - dt);
        float timeAfter = hitTime - timer;

        ApplyLaunchBurst(dt);

        Vector3 toPoint = decoyPoint - transform.position;
        float distance = toPoint.magnitude;

        // Deadline reached (or already on the point): converge exactly on it, then keep going forward
        if (timeAfter <= 0f || distance <= 0.0001f)
        {
            Vector3 forward = distance > 0.0001f ? toPoint / distance : currentVelocity.normalized;
            if (forward == Vector3.zero)
                forward = transform.forward;

            // Keep the speed it had on its way in (measured last frame)
            float speed = currentVelocity.magnitude;
            if (speed < 0.01f)
                speed = referenceSpeed;

            transform.position = decoyPoint;
            decoyExitVelocity = forward * speed;
            decoyPassed = true;
            return;
        }

        Vector3 direction = toPoint / distance;
        float ratio = Mathf.Pow(timeAfter / timeBefore, approachExponent);
        transform.position += direction * (distance * (1f - ratio));
    }

    private void HandlePush(float dt)
    {
        pushTimer += dt;

        // Progress from 0 to 1 over the duration of the VFX
        float t = pushDuration > 0f ? Mathf.Clamp01(pushTimer / pushDuration) : 1f;

        // Linearly accelerate from whatever velocity it had, to the target push velocity
        currentVelocity = Vector3.Lerp(pushStartVelocity, pushTargetVelocity, t);
        transform.position += currentVelocity * dt;

        // Release the push hold once the duration completes, then re-home.
        // The deadline moves back only if the push made it overdue (or too close to it).
        if (pushTimer >= pushDuration)
        {
            isPushed = false;
            hitTime = Mathf.Max(hitTime, timer + pushRecoveryTime);
        }
    }

    // Same signature as Chaser.ApplyPush, so PushSpell can call it
    public void ApplyPush(Vector3 pushOrigin, float targetSpeed, float duration)
    {
        // Dodged (decoy) projectiles are no longer a threat, so the push ignores them
        if (!canBePushed || isDecoy)
            return;

        isPushed = true;
        pushTimer = 0f;
        pushDuration = duration;

        // The launch burst is over once the projectile has been knocked around
        launchVelocity = Vector3.zero;

        // Radial direction directly away from the push origin
        Vector3 pushDir = (transform.position - pushOrigin).normalized;
        if (pushDir == Vector3.zero)
            pushDir = transform.forward; // fallback if positions overlap perfectly

        pushStartVelocity = currentVelocity;
        pushTargetVelocity = pushDir * targetSpeed;
    }

    private void Hit()
    {
        if (hasHit)
            return;

        hasHit = true;

        if (playerHealth != null)
            playerHealth.TakeDamage(damageAmount);

        Destroy(gameObject);
    }

    private void UpdateFade()
    {
        float fadeDuration = Mathf.Max(0f, lifetime - fadeTime);
        float t = fadeDuration > 0f ? Mathf.Clamp01((timer - fadeTime) / fadeDuration) : 1f;

        transform.localScale = initialScale * (1f - t);

        if (ps != null)
            emissionModule.rateOverTimeMultiplier = Mathf.Lerp(initialEmissionRate, 0f, t);

        if (trail != null)
            trail.widthMultiplier = Mathf.Lerp(initialTrailWidth, 0f, t);
    }
}