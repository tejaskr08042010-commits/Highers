using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.InputSystem;

public class Switch : MonoBehaviour
{
    [Header("References")]
    [Tooltip("The camera used to determine look direction.")]
    public Camera playerCamera;

    [Tooltip("The player's flight/movement script — used to read whatever is currently locked on via its lock-on system.")]
    public BasicMovement_2 mover;

    [Tooltip("Global Volume containing the Color Adjustments override.")]
    public Volume globalVolume;

    [Tooltip("The player's mana system.")]
    public AdvanceManaSystem manaSystem;

    [Header("Ability Settings")]
    [Tooltip("IUMR mana consumed each time the switch is used.")]
    public float iumrCost = 15f;

    [Tooltip("Maximum angle (degrees) between camera forward and direction to the locked target for the ability to activate.")]
    public float maxAngle = 10f;

    [Tooltip("Total real-world duration of the rotation animation (seconds).")]
    public float swapDuration = 3f;

    [Tooltip("How far behind the locked target the player ends up once the ability completes.")]
    public float finalDistance = 3f;

    [Header("Material Flash")]
    [Tooltip("Material applied to every renderer while the switch is active.")]
    public Material flashMaterial;

    // ── Events ───────────────────────────────────────────────────
    /// <summary>
    /// Fired once a switch has completely finished and time is running again.
    /// Arguments: player position BEFORE the switch, player position AFTER the switch,
    /// and how far the locked target was from the player at the moment the switch was used.
    /// Used by Chaser_Multiple projectiles to dodge.
    /// </summary>
    public event System.Action<Vector3, Vector3, float> OnSwitchFinished;

    // ── Color filter values ──────────────────────────────────────
    private readonly Color defaultFilterColor = new Color(207f / 255f, 207f / 255f, 207f / 255f);
    private readonly Color activeFilterColor = new Color(100f / 255f, 202f / 255f, 105f / 255f);

    private bool _isAbilityActive = false;

    // Stores each renderer's original material arrays during the flash
    private Dictionary<Renderer, Material[]> _originalMaterials = new();

    void Awake()
    {
        if (mover == null) mover = GetComponent<BasicMovement_2>();
    }

    // ─────────────────────────────────────────────────────────────
    void Update()
    {
        if (_isAbilityActive) return;

        if (Keyboard.current != null && Keyboard.current.fKey.wasPressedThisFrame)
            TryActivateSwitch();
    }

    // ─────────────────────────────────────────────────────────────
    void TryActivateSwitch()
    {
        if (playerCamera == null) { Debug.LogWarning("[Switch] No camera assigned."); return; }
        if (manaSystem == null) { Debug.LogWarning("[Switch] No mana system assigned."); return; }
        if (mover == null) { Debug.LogWarning("[Switch] No BasicMovement_2 reference assigned."); return; }

        if (!mover.isLockedOn || mover.currentLockedTarget == null)
        {
            Debug.Log("[Switch] No locked-on target.");
            return;
        }

        Transform targetEntity = mover.currentLockedTarget;

        Vector3 toEntity = (targetEntity.position - transform.position).normalized;
        Vector3 camForward = playerCamera.transform.forward.normalized;

        if (Vector3.Angle(camForward, toEntity) > maxAngle)
        {
            Debug.Log("[Switch] Locked target not in sight cone.");
            return;
        }

        if (!manaSystem.UseMana(iumrCost))
        {
            Debug.LogWarning("[Switch] Not enough IUMR.");
            return;
        }

        StartCoroutine(SwitchRoutine(targetEntity));
    }

    // ─────────────────────────────────────────────────────────────
    IEnumerator SwitchRoutine(Transform targetEntity)
    {
        _isAbilityActive = true;

        // Remember where the player was, and how far the target was, when the switch was used
        // (reported to listeners when it ends)
        Vector3 positionBeforeSwitch = transform.position;
        float targetDistance = Vector3.Distance(positionBeforeSwitch, targetEntity.position);

        // Disable all other MonoBehaviours on this GameObject
        List<MonoBehaviour> disabledScripts = new List<MonoBehaviour>();
        foreach (MonoBehaviour mb in GetComponents<MonoBehaviour>())
        {
            if (mb == this || !mb.enabled) continue;
            mb.enabled = false;
            disabledScripts.Add(mb);
        }

        if (Keyboard.current != null) InputSystem.DisableDevice(Keyboard.current);
        if (Mouse.current != null) InputSystem.DisableDevice(Mouse.current);

        SetColorFilter(activeFilterColor);
        Time.timeScale = 0f;

        // ── Flash all materials ON ────────────────────────────────
        FlashMaterials();

        // Rotate the player around an enlarged pivot so they land behind
        // the target instead of swapping places with it.
        Quaternion finalRot = Quaternion.identity;
        yield return StartCoroutine(RotateBehindTargetRoutine(targetEntity, r => finalRot = r));

        // ── Restore all materials ─────────────────────────────────
        RestoreMaterials();

        Time.timeScale = 1f;
        SetColorFilter(defaultFilterColor);

        if (Keyboard.current != null) InputSystem.EnableDevice(Keyboard.current);
        if (Mouse.current != null) InputSystem.EnableDevice(Mouse.current);

        // ── Patch BasicMovement_2 internal rotation state ─────────
        if (mover != null)
        {
            var type = typeof(BasicMovement_2);
            var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;

            Quaternion newRot = transform.rotation;
            type.GetField("targetRotation", flags)?.SetValue(mover, newRot);
            type.GetField("currentRotation", flags)?.SetValue(mover, newRot);
        }

        foreach (MonoBehaviour mb in disabledScripts)
            if (mb != null) mb.enabled = true;

        _isAbilityActive = false;

        // Tell listeners (e.g. Chaser_Multiple projectiles in flight) that the switch is done
        OnSwitchFinished?.Invoke(positionBeforeSwitch, transform.position, targetDistance);
    }

    // ─────────────────────────────────────────────────────────────
    // Swaps every Renderer in the scene to flashMaterial.
    void FlashMaterials()
    {
        if (flashMaterial == null)
        {
            Debug.LogWarning("[Switch] No flash material assigned — skipping material swap.");
            return;
        }

        _originalMaterials.Clear();

        Renderer[] allRenderers = FindObjectsByType<Renderer>(FindObjectsSortMode.None);
        foreach (Renderer rend in allRenderers)
        {
            _originalMaterials[rend] = rend.sharedMaterials;          // save originals

            Material[] swapped = new Material[rend.sharedMaterials.Length];
            for (int i = 0; i < swapped.Length; i++)
                swapped[i] = flashMaterial;

            rend.sharedMaterials = swapped;
        }
    }

    // ─────────────────────────────────────────────────────────────
    // Restores every Renderer to its saved materials.
    void RestoreMaterials()
    {
        foreach (var kvp in _originalMaterials)
        {
            if (kvp.Key != null)
                kvp.Key.sharedMaterials = kvp.Value;
        }

        _originalMaterials.Clear();
    }

    // ─────────────────────────────────────────────────────────────
    // Rotates ONLY the player 180° around a pivot placed between the
    // player's start position and a "landing point" that sits
    // 'finalDistance' units beyond the target, along the same line the
    // player approached from. The target's transform is never touched —
    // this is the same mirror-point math the original swap used, just
    // with an enlarged radius on the player's side so the mirror point
    // lands past the target instead of exactly on it.
    IEnumerator RotateBehindTargetRoutine(Transform targetEntity, System.Action<Quaternion> onComplete)
    {
        Vector3 startPosA = transform.position;
        Quaternion startRotA = transform.rotation;

        Vector3 toEntity = (targetEntity.position - startPosA).normalized;
        Vector3 landingPoint = targetEntity.position + toEntity * finalDistance;

        Vector3 midpoint = (startPosA + landingPoint) * 0.5f;

        Vector3 camForward = playerCamera.transform.forward.normalized;
        Vector3 rotAxis = Vector3.Cross(camForward, toEntity).normalized;

        if (rotAxis.sqrMagnitude < 0.001f)
            rotAxis = playerCamera.transform.up;

        Quaternion rot180 = Quaternion.AngleAxis(180f, rotAxis);
        float elapsed = 0f;

        while (elapsed < swapDuration)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(elapsed / swapDuration);
            float angleDeg = 180f * EaseInOutSine(t);

            Quaternion rot = Quaternion.AngleAxis(angleDeg, rotAxis);

            transform.position = midpoint + rot * (startPosA - midpoint);
            transform.rotation = rot * startRotA;

            yield return null;
        }

        // Exact snap at end
        transform.position = midpoint + rot180 * (startPosA - midpoint);
        transform.rotation = rot180 * startRotA;

        onComplete(rot180);
    }

    // ─────────────────────────────────────────────────────────────
    static float EaseInOutSine(float t)
        => -(Mathf.Cos(Mathf.PI * t) - 1f) / 2f;

    // ─────────────────────────────────────────────────────────────
    void SetColorFilter(Color color)
    {
        if (globalVolume == null) return;

        if (globalVolume.profile.TryGet<ColorAdjustments>(out ColorAdjustments ca))
            ca.colorFilter.Override(color);
        else
            Debug.LogWarning("[Switch] No ColorAdjustments found in Global Volume profile.");
    }
}