using UnityEngine;

[RequireComponent(typeof(AudioSource))]
public class LineAudio : MonoBehaviour
{
    public enum Axis { X, Y, Z }
    public enum Falloff { Linear, Exponential }

    public Transform listener;
    public AudioClip audioFile;
    public Axis axis = Axis.Z;
    public bool useLocalAxis = true;
    public int maxDistance = 20;
    public Falloff falloff = Falloff.Linear;
    public float exponentialFactor = 4f;
    [Range(0f, 1f)] public float maxVolume = 1f;
    public float gizmoHalfLength = 1000f;

    AudioSource source;

    void Awake()
    {
        source = GetComponent<AudioSource>();
        source.clip = audioFile;
        source.loop = true;
        source.playOnAwake = false;
        source.spatialBlend = 0f;
        source.volume = 0f;

        if (listener == null)
        {
            AudioListener found = FindAnyObjectByType<AudioListener>();
            if (found != null) listener = found.transform;
        }
    }

    void OnEnable()
    {
        if (source.clip != null) source.Play();
    }

    void OnDisable()
    {
        source.Stop();
    }

    void Update()
    {
        if (listener == null) return;

        float distance = Vector3.Distance(listener.position, ClosestPoint(listener.position));
        source.volume = VolumeAt(distance);
    }

    Vector3 Direction()
    {
        Vector3 direction = axis switch
        {
            Axis.X => Vector3.right,
            Axis.Y => Vector3.up,
            _ => Vector3.forward
        };

        return useLocalAxis ? transform.rotation * direction : direction;
    }

    Vector3 ClosestPoint(Vector3 point)
    {
        Vector3 direction = Direction();
        return transform.position + direction * Vector3.Dot(point - transform.position, direction);
    }

    float VolumeAt(float distance)
    {
        float t = Mathf.Clamp01(distance / maxDistance);

        if (falloff == Falloff.Linear || exponentialFactor < 0.001f)
            return (1f - t) * maxVolume;

        float end = Mathf.Exp(-exponentialFactor);
        return (Mathf.Exp(-exponentialFactor * t) - end) / (1f - end) * maxVolume;
    }

    void OnValidate()
    {
        maxDistance = Mathf.Max(1, maxDistance);
        exponentialFactor = Mathf.Max(0f, exponentialFactor);
        gizmoHalfLength = Mathf.Max(1f, gizmoHalfLength);
    }

    void OnDrawGizmos()
    {
        Vector3 direction = Direction();
        Vector3 start = transform.position - direction * gizmoHalfLength;
        Vector3 end = transform.position + direction * gizmoHalfLength;

        Gizmos.color = Color.cyan;
        Gizmos.DrawLine(start, end);

        Vector3 reference = Mathf.Abs(Vector3.Dot(direction, Vector3.up)) > 0.99f ? Vector3.right : Vector3.up;
        Vector3 sideA = Vector3.Cross(direction, reference).normalized * maxDistance;
        Vector3 sideB = Vector3.Cross(direction, sideA).normalized * maxDistance;

        Gizmos.color = new Color(0f, 1f, 1f, 0.25f);
        Gizmos.DrawLine(start + sideA, end + sideA);
        Gizmos.DrawLine(start - sideA, end - sideA);
        Gizmos.DrawLine(start + sideB, end + sideB);
        Gizmos.DrawLine(start - sideB, end - sideB);

        if (listener == null) return;

        Vector3 closest = ClosestPoint(listener.position);
        Gizmos.color = Vector3.Distance(listener.position, closest) <= maxDistance ? Color.green : Color.red;
        Gizmos.DrawLine(closest, listener.position);
        Gizmos.DrawWireSphere(closest, 0.3f);
    }
}