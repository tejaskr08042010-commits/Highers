using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(CharacterController))]
public class PlayerController : MonoBehaviour
{
    [Header("References")]
    public Transform playerCamera;
    private CharacterController controller;

    [Header("Movement Settings")]
    public float walkSpeed = 4f;
    public float sprintSpeed = 7f;
    public float gravity = -9.81f;
    public float jumpHeight = 1.5f;

    [Header("Movement Restrictions")]
    public bool canJump = true;
    public bool canSprint = true;
    public bool canCrouch = true;

    [Header("Heavy Object Carrying")]
    public bool URS = false;
    public float reducedSpeed = 2f;

    [Header("Acceleration Settings")]
    public float walkAccelerationTime = 0.3f;
    public float sprintAccelerationTime = 0.8f;
    public float sprintDecelerationBaseTime = 0.8f;
    public float sprintToWalkTime = 0.4f;

    [Header("Surface Friction Settings")]
    public float minStopThreshold = 0.001f;
    public float maxStopThreshold = 2f;
    public float defaultStopThreshold = 1f;

    [Header("Crouch Settings")]
    public float crouchHeight = 1f;
    public float standHeight = 2f;
    public float crouchSpeed = 2f;
    public float crouchTransitionSpeed = 8f;
    public float crouchCameraOffset = -0.5f;
    public float standUpCheckHeight = 3f;

    [Header("Mouse Look Settings")]
    public float mouseSensitivity = 2f;
    public float lookXLimit = 90f;

    [Header("Jump Settings")]
    public float coyoteTime = 0.2f;
    public float jumpBufferTime = 0.2f;

    [Header("Footstep Settings")]
    public AudioSource footstepSource;
    public List<AudioClip> footstepSounds = new List<AudioClip>();
    public float stepDistance = 0.75f;
    public float sprintStepRate = 1.5f;

    private Vector3 lastStepPosition;
    private float baseFootstepVolume;
    private bool airborneFromJump = false;

    private float rotationX = 0f;
    private Vector3 verticalVelocity;
    private Vector3 horizontalVelocity;
    private Vector3 inputDirection;

    private float currentSpeed;
    private bool isGrounded;
    private bool isCrouching = false;

    private bool wasSprinting = false;
    private bool deceleratingToWalk = false;
    private float decelerationTimer = 0f;

    private bool initialized = false;

    private float originalCameraY;
    private float targetCameraY;

    private float timeSinceGrounded = 0f;
    private float timeSinceJumpPressed = 0f;
    private bool jumpPressed = false;

    private Vector3 preservedHorizontalMomentum = Vector3.zero;
    private Vector3 preservedVerticalMomentum = Vector3.zero;
    private float momentumPreservationTime = 0f;
    private bool hasPreservedMomentum = false;

    private float currentStopThreshold = 1f;

    private WallFlipController wallFlipController;
    private JumpBoost jumpBoostController;

    void Start()
    {
        controller = GetComponent<CharacterController>();
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;

        currentSpeed = 0f;
        standHeight = 2f;
        crouchHeight = standHeight / 2f;

        controller.height = standHeight;
        controller.center = new Vector3(0, 0, 0);

        originalCameraY = playerCamera.localPosition.y;
        targetCameraY = originalCameraY;

        wallFlipController = GetComponent<WallFlipController>();
        jumpBoostController = GetComponent<JumpBoost>();

        if (footstepSource == null) footstepSource = GetComponent<AudioSource>();
        if (footstepSource != null) baseFootstepVolume = footstepSource.volume;
        lastStepPosition = transform.position;

        initialized = true;
    }

    void OnEnable()
    {
        airborneFromJump = false;
        lastStepPosition = transform.position;
    }

    void Update()
    {
        HandleMouseLook();
        HandleCrouch();
        UpdateStopThreshold();
        HandleMovement();
        HandleFootsteps();
    }

    public void ApplySpeedReduction(float reductionFactor)
    {
        float previousSpeed = currentSpeed;
        currentSpeed *= reductionFactor;
        horizontalVelocity *= reductionFactor;

        if (hasPreservedMomentum)
        {
            preservedHorizontalMomentum *= reductionFactor;
        }

        Debug.Log($"Speed reduced from {previousSpeed:F2} to {currentSpeed:F2} (factor: {reductionFactor})");
    }

    public void ResetForHandoff()
    {
        StopAllMomentum();
        isCrouching = false;

        if (initialized)
        {
            targetCameraY = originalCameraY;

            Vector3 camPos = playerCamera.localPosition;
            camPos.y = originalCameraY;
            playerCamera.localPosition = camPos;

            controller.height = standHeight;
        }

        lastStepPosition = transform.position;
    }

    public void SetLookPitch(float pitch)
    {
        rotationX = Mathf.Clamp(pitch, -lookXLimit, lookXLimit);
        playerCamera.localRotation = Quaternion.Euler(rotationX, 0f, 0f);
    }

    void UpdateStopThreshold()
    {
        RaycastHit[] hits = Physics.RaycastAll(
            transform.position + Vector3.up * 0.1f,
            Vector3.down,
            controller.height / 2f + 0.2f
        );

        int floorCount = 0;
        float smoothness = 0f;

        foreach (RaycastHit hit in hits)
        {
            if (hit.collider.CompareTag("Floor") && hit.collider.gameObject.layer == LayerMask.NameToLayer("Floor"))
            {
                floorCount++;

                Renderer renderer = hit.collider.GetComponent<Renderer>();
                if (renderer != null && renderer.material != null)
                {
                    smoothness = renderer.material.GetFloat("_Smoothness");
                }
            }
        }

        if (floorCount == 1)
        {
            currentStopThreshold = Mathf.Lerp(maxStopThreshold, minStopThreshold, smoothness);
        }
        else
        {
            currentStopThreshold = defaultStopThreshold;
        }
    }

    void HandleMouseLook()
    {
        float mouseX = Input.GetAxis("Mouse X") * mouseSensitivity;
        float mouseY = Input.GetAxis("Mouse Y") * mouseSensitivity;

        rotationX -= mouseY;
        rotationX = Mathf.Clamp(rotationX, -lookXLimit, lookXLimit);

        playerCamera.localRotation = Quaternion.Euler(rotationX, 0f, 0f);
        transform.Rotate(Vector3.up * mouseX);
    }

    void HandleCrouch()
    {
        if (!canCrouch || URS) return;

        bool wantsToCrouch = Input.GetKey(KeyCode.LeftControl);

        if (wantsToCrouch && !isCrouching)
        {
            isCrouching = true;
            targetCameraY = originalCameraY + crouchCameraOffset;
        }
        else if (!wantsToCrouch && isCrouching)
        {
            if (CanStandUp())
            {
                isCrouching = false;
                targetCameraY = originalCameraY;
            }
        }

        float targetHeight = isCrouching ? crouchHeight : standHeight;
        controller.height = Mathf.Lerp(controller.height, targetHeight, crouchTransitionSpeed * Time.deltaTime);
        controller.center = new Vector3(0, 0, 0);

        Vector3 camPos = playerCamera.localPosition;
        camPos.y = Mathf.Lerp(camPos.y, targetCameraY, crouchTransitionSpeed * Time.deltaTime);
        playerCamera.localPosition = camPos;
    }

    bool CanStandUp()
    {
        float checkDistance = standUpCheckHeight - crouchHeight;
        Vector3 checkStart = transform.position + Vector3.up * crouchHeight;
        return !Physics.SphereCast(checkStart, controller.radius * 0.9f, Vector3.up, out RaycastHit hit, checkDistance);
    }

    void OnControllerColliderHit(ControllerColliderHit hit)
    {
        if (hit.moveDirection.y < -0.3f) return;

        Rigidbody body = hit.collider.attachedRigidbody;

        if (body != null && !body.isKinematic)
        {
            Vector3 pushDir = new Vector3(hit.moveDirection.x, 0, hit.moveDirection.z);
            body.linearVelocity = pushDir * 2f;
        }
    }

    void HandleMovement()
    {
        bool wasGrounded = isGrounded;
        isGrounded = controller.isGrounded;

        if (hasPreservedMomentum)
        {
            momentumPreservationTime -= Time.deltaTime;

            if (momentumPreservationTime > 0f && !isGrounded)
            {
                horizontalVelocity = preservedHorizontalMomentum;
                verticalVelocity = preservedVerticalMomentum;
                currentSpeed = horizontalVelocity.magnitude;

                Vector3 momentumVelocity = horizontalVelocity + new Vector3(0, verticalVelocity.y, 0);
                controller.Move(momentumVelocity * Time.deltaTime);

                verticalVelocity.y += gravity * Time.deltaTime;
                preservedVerticalMomentum = verticalVelocity;
                return;
            }
            else
            {
                hasPreservedMomentum = false;
            }
        }

        if (isGrounded)
        {
            timeSinceGrounded = 0f;
        }
        else
        {
            timeSinceGrounded += Time.deltaTime;
        }

        if (Input.GetButtonDown("Jump") && canJump && !URS)
        {
            jumpPressed = true;
            timeSinceJumpPressed = 0f;
        }

        if (jumpPressed)
        {
            timeSinceJumpPressed += Time.deltaTime;
            if (timeSinceJumpPressed > jumpBufferTime)
            {
                jumpPressed = false;
            }
        }

        float moveX = Input.GetAxisRaw("Horizontal");
        float moveZ = Input.GetAxisRaw("Vertical");
        Vector3 rawInput = new Vector3(moveX, 0, moveZ).normalized;
        inputDirection = (transform.right * moveX + transform.forward * moveZ).normalized;
        bool isMoving = rawInput.magnitude > 0.01f;
        bool wantsToSprint = Input.GetKey(KeyCode.LeftShift) && canSprint && !isCrouching && !URS;

        bool canPerformJump = (timeSinceGrounded <= coyoteTime) && !isCrouching && canJump;
        if (jumpPressed && canPerformJump)
        {
            verticalVelocity.y = Mathf.Sqrt(jumpHeight * -2f * gravity);
            jumpPressed = false;
            timeSinceGrounded = coyoteTime + 1f;
            airborneFromJump = true;
        }

        if (isGrounded || timeSinceGrounded <= coyoteTime)
        {
            if (isMoving)
            {
                float targetSpeed;
                if (URS)
                {
                    targetSpeed = reducedSpeed;
                }
                else if (isCrouching)
                {
                    targetSpeed = crouchSpeed;
                }
                else if (wantsToSprint)
                {
                    targetSpeed = sprintSpeed;
                }
                else
                {
                    targetSpeed = walkSpeed;
                }

                float accelerationRate;

                if (wantsToSprint)
                {
                    if (currentSpeed < walkSpeed)
                    {
                        accelerationRate = walkSpeed / walkAccelerationTime;
                    }
                    else
                    {
                        accelerationRate = (sprintSpeed - walkSpeed) / sprintAccelerationTime;
                    }

                    wasSprinting = true;
                    deceleratingToWalk = false;
                }
                else if (wasSprinting)
                {
                    deceleratingToWalk = true;
                    decelerationTimer = 0f;
                    wasSprinting = false;
                    accelerationRate = (sprintSpeed - walkSpeed) / sprintToWalkTime;
                }
                else
                {
                    accelerationRate = targetSpeed / walkAccelerationTime;
                }

                if (deceleratingToWalk)
                {
                    decelerationTimer += Time.deltaTime;
                    float t = Mathf.Clamp01(decelerationTimer / sprintToWalkTime);
                    currentSpeed = Mathf.Lerp(sprintSpeed, walkSpeed, t);

                    if (t >= 1f)
                    {
                        deceleratingToWalk = false;
                    }
                }
                else
                {
                    currentSpeed = Mathf.MoveTowards(currentSpeed, targetSpeed, accelerationRate * Time.deltaTime);
                }

                horizontalVelocity = inputDirection * currentSpeed;
            }
            else
            {
                wasSprinting = false;

                if (currentSpeed > currentStopThreshold)
                {
                    float proportion = Mathf.Clamp01((currentSpeed - walkSpeed) / (sprintSpeed - walkSpeed));
                    float decelTime = sprintDecelerationBaseTime * proportion;
                    if (decelTime < 0.1f) decelTime = 0.3f;

                    float decelRate = currentSpeed / decelTime;
                    currentSpeed = Mathf.MoveTowards(currentSpeed, 0f, decelRate * Time.deltaTime);
                    horizontalVelocity = horizontalVelocity.normalized * currentSpeed;
                }
                else
                {
                    currentSpeed = 0f;
                    horizontalVelocity = Vector3.zero;
                }
            }
        }

        verticalVelocity.y += gravity * Time.deltaTime;

        Vector3 finalVelocity = horizontalVelocity + new Vector3(0, verticalVelocity.y, 0);
        controller.Move(finalVelocity * Time.deltaTime);

        if (isGrounded && verticalVelocity.y < 0)
        {
            verticalVelocity.y = -2f;
        }
    }

    void HandleFootsteps()
    {
        if (airborneFromJump)
        {
            lastStepPosition = transform.position;

            if (controller.isGrounded && verticalVelocity.y <= 0f)
            {
                airborneFromJump = false;
                PlayLandingSound();
            }
            return;
        }

        if (!controller.isGrounded)
        {
            if (timeSinceGrounded > coyoteTime) lastStepPosition = transform.position;
            return;
        }

        Vector3 offset = transform.position - lastStepPosition;
        offset.y = 0f;

        float sprintStepDistance = stepDistance * sprintSpeed / (walkSpeed * sprintStepRate);
        float speedBlend = Mathf.InverseLerp(walkSpeed, sprintSpeed, currentSpeed);
        float currentStepDistance = Mathf.Lerp(stepDistance, sprintStepDistance, speedBlend);

        if (offset.magnitude < currentStepDistance) return;

        lastStepPosition = transform.position;

        if (footstepSource == null || footstepSounds.Count == 0) return;

        footstepSource.volume = baseFootstepVolume * (1f + speedBlend);
        footstepSource.PlayOneShot(footstepSounds[Random.Range(0, footstepSounds.Count)]);
    }

    void PlayLandingSound()
    {
        if (footstepSource == null || footstepSounds.Count == 0) return;

        int first = Random.Range(0, footstepSounds.Count);
        int second = first;

        if (footstepSounds.Count > 1)
        {
            second = (first + Random.Range(1, footstepSounds.Count)) % footstepSounds.Count;
        }

        footstepSource.volume = baseFootstepVolume;
        footstepSource.PlayOneShot(footstepSounds[first]);
        footstepSource.PlayOneShot(footstepSounds[second]);
    }

    public void ForceUncrouch(bool ignoreHeadCheck = false)
    {
        if (!isCrouching) return;

        if (ignoreHeadCheck || CanStandUp())
        {
            isCrouching = false;
            targetCameraY = originalCameraY;
        }
    }


    public void StopAllMomentum()
    {
        horizontalVelocity = Vector3.zero;
        verticalVelocity = Vector3.zero;
        currentSpeed = 0f;

        wasSprinting = false;
        deceleratingToWalk = false;
        decelerationTimer = 0f;

        jumpPressed = false;
        timeSinceJumpPressed = jumpBufferTime + 1f;
        timeSinceGrounded = coyoteTime + 1f;

        airborneFromJump = false;
        hasPreservedMomentum = false;
        preservedHorizontalMomentum = Vector3.zero;
        preservedVerticalMomentum = Vector3.zero;
    }

    public void InjectMomentum(Vector3 horizontal, Vector3 vertical)
    {
        preservedHorizontalMomentum = horizontal;
        preservedVerticalMomentum = vertical;
        momentumPreservationTime = 2f;
        hasPreservedMomentum = true;

        horizontalVelocity = horizontal;
        verticalVelocity = vertical;
        currentSpeed = horizontal.magnitude;

        timeSinceGrounded = 0f;
        jumpPressed = false;
        airborneFromJump = vertical.y > 0f;

        Debug.Log($"Momentum injected: H={horizontal.magnitude:F2}, V={vertical.y:F2}");
    }

    public void SetReducedSpeed(bool enable, float speed)
    {
        URS = enable;
        if (enable)
        {
            reducedSpeed = speed;

            if (wallFlipController != null)
                wallFlipController.enabled = false;
            if (jumpBoostController != null)
                jumpBoostController.enabled = false;
        }
        else
        {
            if (wallFlipController != null)
                wallFlipController.enabled = true;
            if (jumpBoostController != null)
                jumpBoostController.enabled = true;
        }
    }
}