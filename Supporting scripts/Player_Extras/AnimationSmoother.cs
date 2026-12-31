using System.Collections;
using UnityEngine;

public class AnimationSmoother : MonoBehaviour
{
    public enum TriggerMode { OnTriggerEnter, OnEnable, OnKeyPress }

    [Header("Trigger")]
    public TriggerMode triggerMode = TriggerMode.OnTriggerEnter;
    [Tooltip("Only used in OnKeyPress mode.")]
    public KeyCode key = KeyCode.E;
    [Tooltip("If true, the sequence can only play once, and this GameObject is destroyed once the sequence is done and the object below is enabled.")]
    public bool onlyOnce = true;
    [Tooltip("If true, the sequence also performs once when this component is enabled, whatever the trigger mode is.")]
    public bool performOnEnable = false;

    [Header("Player")]
    [Tooltip("PlayerController version of the player. Optional in OnTriggerEnter mode (found from the object that enters). " +
             "In OnEnable and OnKeyPress modes, assign it here or it will be looked up by the 'Player' tag. Ignored when Non Player is assigned.")]
    public PlayerController player;
    [Tooltip("BasicMovement_2 version of the player. Same rules as the Player slot. Its internal rotation is synced to the final pose so it can't snap back.")]
    public BasicMovement_2 basicMovementPlayer;

    [Header("Non Player")]
    [Tooltip("If assigned, this object is moved instead of the player. It needs no player controller, " +
             "and its camera (a child of it) goes in the 'Camera Transform' slot further down. It can be enabled or disabled while the sequence runs.")]
    public Transform nonPlayer;

    [Header("Target (World Space)")]
    [Tooltip("If true, the target position/rotation fields below are ignored. The moved object glides to where its own camera " +
             "(the 'Camera Transform' slot further down, must be a child of it) lands exactly on the cam below. " +
             "Reverse of CamToPlayer.")]
    public bool cameraSpecific = false;
    [Tooltip("The camera whose world pose the moved object's camera should end up matching. Only used when Camera Specific is on.")]
    public Transform specificCamera;
    public Vector3 targetPosition;
    public Vector3 targetEulerAngles;

    [Header("Camera")]
    [Tooltip("The camera (or camera pivot) to rotate. Leave empty to skip camera rotation. " +
             "Required when Camera Specific is on (it must be the moved object's camera).")]
    public Transform cameraTransform;
    [Tooltip("Target rotation for the camera. Ignored when Camera Specific is on.")]
    public Vector3 cameraTargetEulerAngles;
    [Tooltip("If true, the camera target is in local space (use this when the camera is a child of the moved object). " +
             "If false, it's a world-space rotation. Camera Specific always uses local space.")]
    public bool cameraLocalSpace = true;

    [Header("Max Velocities")]
    [Tooltip("If true, the player / non-player and camera are set to the final pose instantly, and the velocities below are ignored.")]
    public bool instant = false;
    [Tooltip("Peak movement speed in units/second.")]
    public float maxMoveSpeed = 3f;
    [Tooltip("Peak rotation speed in degrees/second.")]
    public float maxAngularSpeed = 90f;
    [Tooltip("Peak camera rotation speed in degrees/second.")]
    public float cameraMaxAngularSpeed = 90f;

    [Header("After Finishing")]
    [Tooltip("If true, the player controller(s) disabled for the movement are re-enabled right after the movement ends.")]
    public bool reEnableControllers = false;
    [Tooltip("Enabled when the sequence is done. Don't make it a child of this GameObject if 'Only Once' is on, it would be destroyed along with it.")]
    public GameObject objectToEnable;

    private bool isRunning = false;
    private bool hasPlayed = false;
    private bool enablePerformed = false;

    private const float SmoothstepPeak = 1.5f;

    void OnEnable()
    {
        if (triggerMode == TriggerMode.OnEnable)
        {
            StartFromLookup();
            return;
        }

        if (performOnEnable && !enablePerformed)
        {
            enablePerformed = true;
            StartFromLookup();
        }
    }

    void Update()
    {
        if (triggerMode != TriggerMode.OnKeyPress) return;
        if (!Input.GetKeyDown(key)) return;
        StartFromLookup();
    }

    void OnTriggerEnter(Collider other)
    {
        if (triggerMode != TriggerMode.OnTriggerEnter) return;
        if (!other.CompareTag("Player")) return;

        if (nonPlayer != null)
        {
            TryStart(null, null);
            return;
        }

        ResolvePlayer(other.gameObject, out PlayerController p, out BasicMovement_2 b);
        TryStart(p, b);
    }

    void StartFromLookup()
    {
        if (nonPlayer != null)
        {
            TryStart(null, null);
            return;
        }

        ResolvePlayer(null, out PlayerController p, out BasicMovement_2 b);
        TryStart(p, b);
    }

    void ResolvePlayer(GameObject source, out PlayerController p, out BasicMovement_2 b)
    {
        p = player;
        b = basicMovementPlayer;
        if (p != null || b != null) return;

        if (source == null) source = GameObject.FindGameObjectWithTag("Player");
        if (source == null) return;

        p = source.GetComponentInParent<PlayerController>();
        b = source.GetComponentInParent<BasicMovement_2>();
    }

    void TryStart(PlayerController p, BasicMovement_2 b)
    {
        bool hasController = (p != null && p.enabled) || (b != null && b.enabled);
        if (nonPlayer == null && !hasController) return;
        if (isRunning) return;
        if (onlyOnce && hasPlayed) return;

        if (cameraSpecific && (specificCamera == null || cameraTransform == null))
        {
            Debug.LogError("AnimationSmoother: Camera Specific needs both the Specific Camera and the Camera Transform (moved object's camera) assigned!", this);
            return;
        }

        hasPlayed = true;
        StartCoroutine(Run(p, b));
    }

    IEnumerator Run(PlayerController p, BasicMovement_2 b)
    {
        isRunning = true;

        Transform t;
        if (nonPlayer != null)
        {
            t = nonPlayer;
        }
        else
        {
            if (p != null)
            {
                p.StopAllMomentum();
                p.enabled = false;
            }
            if (b != null)
            {
                b.SetVelocity(Vector3.zero);
                b.enabled = false;
            }
            t = p != null ? p.transform : b.transform;
        }

        Vector3 startPos = t.position;
        Quaternion startRot = t.rotation;

        Vector3 endPos = targetPosition;
        Quaternion endRot = Quaternion.Euler(targetEulerAngles);

        bool hasCam = cameraTransform != null;
        bool camLocal = cameraSpecific || cameraLocalSpace;
        Quaternion camStartRot = Quaternion.identity;
        Quaternion camEndRot = Quaternion.identity;
        if (hasCam)
        {
            camStartRot = camLocal ? cameraTransform.localRotation : cameraTransform.rotation;
            camEndRot = Quaternion.Euler(cameraTargetEulerAngles);
        }

        if (cameraSpecific)
        {
            endRot = Quaternion.Euler(0f, specificCamera.eulerAngles.y, 0f);

            Vector3 camOffset = Quaternion.Inverse(startRot) * (cameraTransform.position - startPos);

            endPos = specificCamera.position - endRot * camOffset;

            Vector3 localFwd = Quaternion.Inverse(endRot) * specificCamera.forward;
            float pitch = -Mathf.Asin(Mathf.Clamp(localFwd.y, -1f, 1f)) * Mathf.Rad2Deg;
            camEndRot = Quaternion.Euler(pitch, 0f, 0f);
        }

        float duration = 0f;
        if (!instant)
        {
            float distance = Vector3.Distance(startPos, endPos);
            float angle = Quaternion.Angle(startRot, endRot);
            float camAngle = hasCam ? Quaternion.Angle(camStartRot, camEndRot) : 0f;

            float moveTime = maxMoveSpeed > 0f ? distance / maxMoveSpeed * SmoothstepPeak : 0f;
            float rotTime = maxAngularSpeed > 0f ? angle / maxAngularSpeed * SmoothstepPeak : 0f;
            float camTime = (hasCam && cameraMaxAngularSpeed > 0f) ? camAngle / cameraMaxAngularSpeed * SmoothstepPeak : 0f;

            duration = Mathf.Max(moveTime, Mathf.Max(rotTime, camTime));
        }

        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float k = Mathf.Clamp01(elapsed / duration);
            float s = k * k * (3f - 2f * k);

            t.SetPositionAndRotation(
                Vector3.Lerp(startPos, endPos, s),
                Quaternion.Slerp(startRot, endRot, s)
            );

            if (hasCam)
            {
                Quaternion camRot = Quaternion.Slerp(camStartRot, camEndRot, s);
                if (camLocal) cameraTransform.localRotation = camRot;
                else cameraTransform.rotation = camRot;
            }

            yield return null;
        }

        t.SetPositionAndRotation(endPos, endRot);
        if (hasCam)
        {
            if (camLocal) cameraTransform.localRotation = camEndRot;
            else cameraTransform.rotation = camEndRot;
        }
        Physics.SyncTransforms();

        if (nonPlayer == null && b != null)
        {
            Quaternion finalRot = hasCam ? cameraTransform.rotation : t.rotation;
            b.SetRotationInstantly(finalRot);
        }

        if (reEnableControllers && nonPlayer == null)
        {
            if (p != null) p.enabled = true;
            if (b != null) b.enabled = true;
        }

        if (objectToEnable != null) objectToEnable.SetActive(true);

        isRunning = false;

        if (onlyOnce)
            Destroy(gameObject);
    }
}