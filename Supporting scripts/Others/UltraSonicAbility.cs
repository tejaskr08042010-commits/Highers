using UnityEngine;
using System.Collections;
using UnityEngine.Rendering;

public class UltraSonicAbility : MonoBehaviour
{
    [Header("Enhanced Mode")]
    public bool enhanced = false;

    [Header("References")]
    public Transform orbTransform;
    public Camera playerCamera;
    public TimeControl timeControl;
    public Volume globalVolume;
    public ManaSystem manaSystem;

    private PlayerController playerController;
    private CharacterController characterController;
    private JumpBoost jumpBoostController;
    private WallFlipController wallFlipController;
    private TrailRenderer orbTrail;

    [Header("Orb Settings")]
    public float orbSpawnDistance = 0.5f;
    public float orbMoveSpeed = 5f;
    public float orbMaxDistance = 20f;
    public float orbCollisionCheckRadius = 0.3f;
    public LayerMask orbCollisionLayers = -1;

    [Header("Time Settings")]
    public float abilityDuration = 5f;
    public float timeSlowValue = 0.1f;

    [Header("Teleport Settings")]
    public float teleportSpeed = 50f;

    [Header("Post Processing Settings")]
    public float chromaticAberrationIntensity = 1f;
    public float maxLensDistortion = 0.75f;
    public float effectTransitionDuration = 0.3f;

    [Header("Input")]
    public KeyCode abilityKey = KeyCode.Q;
    public KeyCode cancelKey = KeyCode.Backspace;

    [Header("Cooldown Settings")]
    public float fullCooldown = 10f;
    public float cancelCooldownPercent = 0.5f;
    private float currentCooldown = 0f;

    private bool isAbilityActive = false;
    private Transform originalOrbParent;
    private Vector3 originalOrbLocalPosition;
    private Quaternion originalOrbLocalRotation;
    private float abilityTimer;
    private float originalTimeSliderValue;

    private Quaternion originalCameraRotation;
    private bool wasPlayerControllerEnabled;
    private bool wasJumpBoostEnabled;
    private bool wasWallFlipEnabled;

    private UnityEngine.Rendering.Universal.ChromaticAberration chromaticAberration;
    private UnityEngine.Rendering.Universal.LensDistortion lensDistortion;

    void Start()
    {
        playerController = GetComponent<PlayerController>();
        characterController = GetComponent<CharacterController>();
        jumpBoostController = GetComponent<JumpBoost>();
        wallFlipController = GetComponent<WallFlipController>();

        if (playerCamera == null)
        {
            playerCamera = Camera.main;
        }

        if (timeControl == null)
        {
            timeControl = FindObjectOfType<TimeControl>();
            if (timeControl == null)
            {
                Debug.LogError("UltraSonicAbility: TimeControl script not found in scene!");
            }
        }

        if (manaSystem == null)
        {
            manaSystem = FindObjectOfType<ManaSystem>();
            if (manaSystem == null)
            {
                Debug.LogError("UltraSonicAbility: ManaSystem not found in scene!");
            }
        }

        if (globalVolume != null)
        {
            if (!globalVolume.profile.TryGet(out chromaticAberration))
            {
                Debug.LogError("UltraSonicAbility: Chromatic Aberration not found in Global Volume profile!");
            }
            if (!globalVolume.profile.TryGet(out lensDistortion))
            {
                Debug.LogError("UltraSonicAbility: Lens Distortion not found in Global Volume profile!");
            }
        }
        else
        {
            Debug.LogError("UltraSonicAbility: Global Volume not assigned!");
        }

        if (orbTransform != null)
        {
            originalOrbParent = orbTransform.parent;
            originalOrbLocalPosition = orbTransform.localPosition;
            originalOrbLocalRotation = orbTransform.localRotation;
            orbTransform.gameObject.SetActive(false);

            orbTrail = orbTransform.GetComponent<TrailRenderer>();
        }
        else
        {
            Debug.LogError("UltraSonicAbility: Orb Transform not assigned!");
        }
    }

    void Update()
    {
        if (currentCooldown > 0f)
        {
            currentCooldown -= Time.deltaTime;
        }

        if (!isAbilityActive)
        {
            if (Input.GetKeyDown(abilityKey) && currentCooldown <= 0f)
            {
                if (manaSystem != null && manaSystem.isTeleporterUsable)
                {
                    ActivateAbility();
                }
                else if (manaSystem != null)
                {
                    Debug.Log("Not enough mana to use teleporter!");
                }
            }
        }
        else
        {
            HandleOrbMovement();
            UpdatePostProcessingEffects();

            abilityTimer -= Time.unscaledDeltaTime;

            if (Input.GetKeyDown(cancelKey))
            {
                CancelAbility();
            }
            else if (Input.GetKeyDown(abilityKey) || abilityTimer <= 0f)
            {
                ExecuteTeleport();
            }
        }
    }

    void ActivateAbility()
    {
        isAbilityActive = true;
        abilityTimer = abilityDuration;

        if (timeControl != null)
        {
            originalTimeSliderValue = timeControl.timeSlider;
            timeControl.timeSlider = timeSlowValue;
        }

        wasPlayerControllerEnabled = playerController.enabled;
        wasJumpBoostEnabled = jumpBoostController != null && jumpBoostController.enabled;
        wasWallFlipEnabled = wallFlipController != null && wallFlipController.enabled;

        playerController.enabled = false;
        if (jumpBoostController != null) jumpBoostController.enabled = false;
        if (wallFlipController != null) wallFlipController.enabled = false;

        originalCameraRotation = playerCamera.transform.rotation;

        if (orbTransform != null)
        {
            orbTransform.SetParent(null);
            orbTransform.position = playerCamera.transform.position + playerCamera.transform.forward * orbSpawnDistance;
            orbTransform.gameObject.SetActive(true);

            if (orbTrail != null)
            {
                orbTrail.Clear();
            }
        }

        StartCoroutine(LerpChromaticAberration(0f, chromaticAberrationIntensity, effectTransitionDuration));

        Debug.Log("Ultra Sonic Ability Activated!");
    }

    void CancelAbility()
    {
        if (orbTransform == null) return;

        Debug.Log("Ultra Sonic Ability Cancelled!");

        orbTransform.gameObject.SetActive(false);
        orbTransform.SetParent(originalOrbParent);
        orbTransform.localPosition = originalOrbLocalPosition;
        orbTransform.localRotation = originalOrbLocalRotation;

        if (timeControl != null)
        {
            timeControl.timeSlider = originalTimeSliderValue;
        }

        StartCoroutine(LerpChromaticAberration(chromaticAberrationIntensity, 0f, effectTransitionDuration));
        StartCoroutine(LerpLensDistortion(lensDistortion.intensity.value, 0f, effectTransitionDuration));

        if (wasPlayerControllerEnabled) playerController.enabled = true;
        if (wasJumpBoostEnabled && jumpBoostController != null) jumpBoostController.enabled = true;
        if (wasWallFlipEnabled && wallFlipController != null) wallFlipController.enabled = true;

        currentCooldown = fullCooldown * cancelCooldownPercent;

        isAbilityActive = false;
    }

    void HandleOrbMovement()
    {
        if (orbTransform == null) return;

        float moveX = Input.GetAxisRaw("Horizontal");
        float moveZ = Input.GetAxisRaw("Vertical");

        Vector3 cameraRight = playerCamera.transform.right;
        Vector3 cameraForward = playerCamera.transform.forward;

        cameraRight.y = 0;
        cameraForward.y = 0;
        cameraRight.Normalize();
        cameraForward.Normalize();

        Vector3 moveDirection = (cameraRight * moveX + cameraForward * moveZ).normalized;

        if (moveDirection.magnitude > 0.01f)
        {
            float moveDistance = orbMoveSpeed * Time.unscaledDeltaTime;
            Vector3 targetPosition = orbTransform.position + moveDirection * moveDistance;

            // Only check for collisions if enhanced mode is disabled
            if (!enhanced)
            {
                RaycastHit hit;
                if (Physics.SphereCast(orbTransform.position, orbCollisionCheckRadius, moveDirection, out hit, moveDistance, orbCollisionLayers))
                {
                    targetPosition = orbTransform.position + moveDirection * (hit.distance - 0.01f);
                }
            }
            else
            {
                // In enhanced mode, only collide with objects tagged "Wall"
                RaycastHit hit;
                if (Physics.SphereCast(orbTransform.position, orbCollisionCheckRadius, moveDirection, out hit, moveDistance, orbCollisionLayers))
                {
                    if (hit.collider.tag == "Wall")
                    {
                        targetPosition = orbTransform.position + moveDirection * (hit.distance - 0.01f);
                    }
                }
            }

            Vector3 toCameraDir = targetPosition - playerCamera.transform.position;
            if (toCameraDir.magnitude > orbMaxDistance)
            {
                targetPosition = playerCamera.transform.position + toCameraDir.normalized * orbMaxDistance;
            }

            orbTransform.position = targetPosition;
        }
    }

    void UpdatePostProcessingEffects()
    {
        if (orbTransform == null || playerCamera == null || lensDistortion == null) return;

        float distance = Vector3.Distance(playerCamera.transform.position, orbTransform.position);

        float distortionIntensity = 0f;
        if (distance >= 1f)
        {
            float normalizedDistance = Mathf.Clamp01((distance - 1f) / (orbMaxDistance - 1f));
            distortionIntensity = Mathf.Lerp(0f, maxLensDistortion, normalizedDistance);
        }

        lensDistortion.intensity.value = distortionIntensity;
    }

    void ExecuteTeleport()
    {
        if (orbTransform == null) return;

        Vector3 targetPosition = orbTransform.position;

        orbTransform.gameObject.SetActive(false);
        orbTransform.SetParent(originalOrbParent);
        orbTransform.localPosition = originalOrbLocalPosition;
        orbTransform.localRotation = originalOrbLocalRotation;

        if (timeControl != null)
        {
            timeControl.timeSlider = originalTimeSliderValue;
        }

        StartCoroutine(LerpChromaticAberration(chromaticAberrationIntensity, 0f, effectTransitionDuration));
        StartCoroutine(LerpLensDistortion(lensDistortion.intensity.value, 0f, effectTransitionDuration));

        currentCooldown = fullCooldown;

        StartCoroutine(TeleportToPosition(targetPosition));
    }

    IEnumerator TeleportToPosition(Vector3 targetPosition)
    {
        Vector3 startPosition = transform.position;
        Vector3 direction = (targetPosition - startPosition).normalized;
        float distance = Vector3.Distance(startPosition, targetPosition);

        characterController.enabled = false;

        float traveled = 0f;
        while (traveled < distance)
        {
            float step = teleportSpeed * Time.deltaTime;
            traveled += step;

            if (traveled >= distance)
            {
                transform.position = targetPosition;
                break;
            }
            else
            {
                transform.position += direction * step;
            }

            yield return null;
        }

        characterController.enabled = true;

        if (wasPlayerControllerEnabled) playerController.enabled = true;
        if (wasJumpBoostEnabled && jumpBoostController != null) jumpBoostController.enabled = true;
        if (wasWallFlipEnabled && wallFlipController != null) wallFlipController.enabled = true;

        isAbilityActive = false;

        Debug.Log("Ultra Sonic Teleport Complete!");
    }

    IEnumerator LerpChromaticAberration(float startValue, float endValue, float duration)
    {
        if (chromaticAberration == null) yield break;

        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            chromaticAberration.intensity.value = Mathf.Lerp(startValue, endValue, t);
            yield return null;
        }

        chromaticAberration.intensity.value = endValue;
    }

    IEnumerator LerpLensDistortion(float startValue, float endValue, float duration)
    {
        if (lensDistortion == null) yield break;

        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            lensDistortion.intensity.value = Mathf.Lerp(startValue, endValue, t);
            yield return null;
        }

        lensDistortion.intensity.value = endValue;
    }

    public bool IsAbilityActive()
    {
        return isAbilityActive;
    }

    public float GetRemainingTime()
    {
        return abilityTimer;
    }

    public float GetCurrentCooldown()
    {
        return currentCooldown;
    }

    public bool IsOnCooldown()
    {
        return currentCooldown > 0f;
    }
}