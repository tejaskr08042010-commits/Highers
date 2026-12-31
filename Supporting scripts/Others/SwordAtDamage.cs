using UnityEngine;

public class SwordAtDamage : MonoBehaviour
{
    [Header("Player Damage")]
    [Tooltip("Fixed damage dealt once to the player when entering the trigger")]
    public float damage = 10f;

    [Tooltip("Check this to strictly target the object named 'Demon_Player', ignoring the 'Player' tag.")]
    public bool targetDemonPlayerByName;

    [Tooltip("Player's health script - auto-found on trigger enter if left empty")]
    public PlayerHealth playerHealth;

    [Header("Boss Damage")]
    [Tooltip("If off, this object never damages the boss (e.g. the boss's own attacks)")]
    public bool damageBoss = true;

    [Tooltip("Fixed damage dealt once to the boss. His pool is huge, so scale accordingly.")]
    public float bossDamage = 500f;

    [Tooltip("ON: match the boss by name only. OFF: match by Tag AND Layer together.")]
    public bool targetBossByName = false;

    [Tooltip("Boss object name (used when 'Target Boss By Name' is on)")]
    public string bossName = "ROBOT";

    [Tooltip("Boss tag (used when 'Target Boss By Name' is off)")]
    public string bossTag = "Enemy";

    [Tooltip("Boss layer name (used when 'Target Boss By Name' is off)")]
    public string bossLayerName = "Robot";

    [Header("Ring Destruction")]
    [Tooltip("Destroys ring attack objects that are inside the trigger")]
    public bool destroyRings = true;

    [Tooltip("ON: match rings by name only. OFF: match by Tag AND Layer together.")]
    public bool targetRingByName = false;

    [Tooltip("Ring name (used when 'Target Ring By Name' is on). Also matches '(Clone)' variants.")]
    public string ringName = "RING_ATTACK";

    [Tooltip("Ring tag (used when 'Target Ring By Name' is off)")]
    public string ringTag = "Ring";

    [Tooltip("Ring layer name (used when 'Target Ring By Name' is off)")]
    public string ringLayerName = "Default";

    [Header("Bomb Chain Reaction")]
    [Tooltip("On enable, sets off other bombs inside this object's SphereCollider")]
    public bool chainBombs = true;

    [Tooltip("Bomb object name. Also matches '(Clone)' variants.")]
    public string bombName = "EnergyBomb";

    [Tooltip("Direct child of the bomb to enable")]
    public string deathSphereName = "Death_Sphere";

    [Header("Trigger Lifetime")]
    [Tooltip("Turns off this object's trigger collider(s) right after the first physics frame, so the damage is a one-time burst.")]
    public bool disableTriggerAfterFirstFrame = true;

    [Header("Debug")]
    public bool showDebugLogs = false;

    private bool hasHitPlayer;
    private bool hasHitBoss;
    private int bossLayer;
    private int ringLayer;

    private Collider[] triggerColliders;
    private bool triggerDisabled;
    private int physicsSteps;

    private void Awake()
    {
        triggerColliders = GetComponents<Collider>();
        bossLayer = LayerMask.NameToLayer(bossLayerName);
        ringLayer = LayerMask.NameToLayer(ringLayerName);
    }

    private void Start()
    {
        // Pre-cache the PlayerHealth if we are targeting by name
        if (targetDemonPlayerByName && playerHealth == null)
        {
            GameObject demonPlayer = GameObject.Find("Demon_Player");
            if (demonPlayer != null)
            {
                playerHealth = demonPlayer.GetComponent<PlayerHealth>();
            }
        }
    }

    // Only matters if the prefab is pooled/re-enabled instead of instantiated fresh
    private void OnEnable()
    {
        hasHitPlayer = false;
        hasHitBoss = false;
        physicsSteps = 0;

        if (triggerDisabled)
        {
            foreach (Collider c in triggerColliders) c.enabled = true;
            triggerDisabled = false;
        }

        // Runs on every enable, including the first
        if (chainBombs) DetonateNearbyBombs();
    }

    private void DetonateNearbyBombs()
    {
        SphereCollider sphere = GetComponent<SphereCollider>();
        if (sphere == null) return;

        // World-space center and size of the damage sphere
        Vector3 center = transform.TransformPoint(sphere.center);
        Vector3 s = transform.lossyScale;
        float radius = sphere.radius * Mathf.Max(Mathf.Abs(s.x), Mathf.Abs(s.y), Mathf.Abs(s.z));

        foreach (Collider hit in Physics.OverlapSphere(center, radius, ~0, QueryTriggerInteraction.Collide))
        {
            // The collider may sit on a child of the bomb, so walk up the hierarchy
            for (Transform t = hit.transform; t != null; t = t.parent)
            {
                if (!t.name.StartsWith(bombName)) continue;

                // Skip the bomb this sphere belongs to
                if (!transform.IsChildOf(t))
                {
                    Transform deathSphere = t.Find(deathSphereName);
                    if (deathSphere != null && !deathSphere.gameObject.activeSelf)
                    {
                        if (showDebugLogs)
                            Debug.Log($"[SwordAtDamage] Chain detonated {t.name}.", this);

                        deathSphere.gameObject.SetActive(true);
                    }
                }
                break;
            }
        }
    }

    private void FixedUpdate()
    {
        if (!disableTriggerAfterFirstFrame || triggerDisabled) return;

        // Trigger events for step 1 fire after step 1's physics simulation,
        // so by the 2nd FixedUpdate every first-frame overlap has been delivered.
        physicsSteps++;
        if (physicsSteps >= 2)
        {
            foreach (Collider c in triggerColliders) c.enabled = false;
            triggerDisabled = true;

            if (showDebugLogs)
                Debug.Log("[SwordAtDamage] Trigger collider disabled after first frame.", this);
        }
    }

    private bool IsValidPlayer(Collider other)
    {
        if (targetDemonPlayerByName)
        {
            return other.name == "Demon_Player";
        }

        return other.CompareTag("Player");
    }

    private bool TryGetBoss(Collider other, out OperatorHealth boss)
    {
        boss = null;
        if (!damageBoss) return false;

        boss = other.GetComponentInParent<OperatorHealth>();
        if (boss == null) return false;

        // Match against the object that actually owns the health script
        GameObject bossObj = boss.gameObject;

        if (targetBossByName)
        {
            return bossObj.name == bossName;
        }

        return bossObj.CompareTag(bossTag) && bossObj.layer == bossLayer;
    }

    private bool TryGetRing(Collider other, out GameObject ring)
    {
        ring = null;
        if (!destroyRings) return false;

        // The collider may sit on a child of the ring, so walk up the hierarchy
        for (Transform t = other.transform; t != null; t = t.parent)
        {
            GameObject go = t.gameObject;

            bool match = targetRingByName
                ? go.name.StartsWith(ringName)
                : go.CompareTag(ringTag) && go.layer == ringLayer;

            if (match)
            {
                ring = go;
                return true;
            }
        }
        return false;
    }

    private void OnTriggerEnter(Collider other)
    {
        // --- Ring ---
        if (TryGetRing(other, out GameObject ring))
        {
            if (showDebugLogs)
                Debug.Log($"[SwordAtDamage] Destroyed ring {ring.name}.", this);

            Destroy(ring);
            return;
        }

        // --- Boss ---
        if (!hasHitBoss && TryGetBoss(other, out OperatorHealth bossHealth))
        {
            hasHitBoss = true;
            bossHealth.ApplyDamage(bossDamage);

            if (showDebugLogs)
                Debug.Log($"[SwordAtDamage] Dealt {bossDamage:F2} damage to boss {bossHealth.name}.", this);
            return;
        }

        // --- Player ---
        if (hasHitPlayer) return;
        if (!IsValidPlayer(other)) return;

        PlayerHealth targetHealth = playerHealth != null ? playerHealth : other.GetComponentInParent<PlayerHealth>();
        if (targetHealth == null) return;

        hasHitPlayer = true;
        targetHealth.TakeDamage(damage);

        if (showDebugLogs)
            Debug.Log($"[SwordAtDamage] Dealt {damage:F2} damage to {other.name}.", this);
    }
}