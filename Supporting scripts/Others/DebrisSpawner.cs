using System.Collections.Generic;
using UnityEngine;

public class DebrisSpawner : MonoBehaviour
{
    [Header("Camera")]
    [Tooltip("Leave null to auto-grab Camera.main")]
    public Camera targetCamera;

    [Header("Prefabs")]
    public List<GameObject> debrisPrefabs;

    [Header("Velocity (shared)")]
    public float minSpeed = 0.5f;
    public float maxSpeed = 2f;
    public float minRotSpeed = 5f;
    public float maxRotSpeed = 30f;

    // -------------------------------------------------------
    // SYSTEM A — Cone Edge (angle-based)
    // -------------------------------------------------------
    [Header("── System A: Cone Edge ──")]
    public float coneSpawnRate = 10f;
    public float coneSpawnDistance = 2500f;
    [Tooltip("Spawn at FOV/2 + this")]
    public float spawnRingOffset = 10f;
    [Tooltip("Full alpha inside FOV/2 + this")]
    public float fadeStartOffset = 5f;
    [Tooltip("Destroy beyond FOV/2 + this")]
    public float destroyOffset = 15f;

    // -------------------------------------------------------
    // SYSTEM B — Far Frustum Face (distance-based)
    // -------------------------------------------------------
    [Header("── System B: Far Frustum Face ──")]
    public float shellSpawnRate = 10f;
    public float shellSpawnMax = 2500f;  // outer spawn distance
    public float shellSpawnMin = 2400f;  // inner spawn distance
    public float shellFadeStart = 2400f;  // full alpha at this distance and beyond
    public float shellFadeEnd = 2300f;  // fully transparent at this distance

    // -------------------------------------------------------
    private float _coneTimer;
    private float _shellTimer;

    private enum SpawnType { Cone, Shell }

    private List<DebrisParticle> _active = new List<DebrisParticle>();

    void Start()
    {
        if (targetCamera == null)
            targetCamera = Camera.main;
    }

    void Update()
    {
        if (targetCamera == null) return;

        // spawn ticks
        _coneTimer += Time.deltaTime;
        if (_coneTimer >= 1f / coneSpawnRate) { _coneTimer = 0f; SpawnCone(); }

        _shellTimer += Time.deltaTime;
        if (_shellTimer >= 1f / shellSpawnRate) { _shellTimer = 0f; SpawnShell(); }

        float halfFov = targetCamera.fieldOfView * 0.5f;
        float fadeStartAng = halfFov + fadeStartOffset;
        float fadeEndAng = halfFov + spawnRingOffset;
        float destroyAng = halfFov + destroyOffset;

        Vector3 camForward = targetCamera.transform.forward;
        Vector3 camPos = targetCamera.transform.position;

        for (int i = _active.Count - 1; i >= 0; i--)
        {
            var d = _active[i];
            if (d.obj == null) { _active.RemoveAt(i); continue; }

            d.obj.transform.position += d.velocity * Time.deltaTime;
            d.obj.transform.Rotate(d.rotAxis, d.rotSpeed * Time.deltaTime, Space.Self);

            Vector3 toDebris = d.obj.transform.position - camPos;
            float dist = toDebris.magnitude;
            float angleDeg = Vector3.Angle(camForward, toDebris.normalized);

            // both systems: destroy by angle
            if (angleDeg > destroyAng)
            {
                Destroy(d.obj);
                _active.RemoveAt(i);
                continue;
            }

            float alpha = 1f;

            if (d.type == SpawnType.Cone)
            {
                // fade by angle — opaque inside, fades at the edges
                if (angleDeg > fadeStartAng)
                    alpha = 1f - Mathf.InverseLerp(fadeStartAng, fadeEndAng, angleDeg);
            }
            else
            {
                // fade by distance — opaque when close, fades out toward shellFadeEnd (far)
                alpha = 1f - Mathf.InverseLerp(shellFadeEnd, shellFadeStart, dist);
            }

            foreach (var r in d.renderers)
            {
                if (r == null) continue;
                r.material.SetFloat("_FadeAlpha", alpha);
            }
        }
    }

    // System A — spawn on the cone edge ring at coneSpawnDistance
    void SpawnCone()
    {
        float halfFov = targetCamera.fieldOfView * 0.5f;
        float spawnAngDeg = halfFov + spawnRingOffset;
        float azimuth = Random.Range(0f, 360f) * Mathf.Deg2Rad;

        Vector3 right = targetCamera.transform.right;
        Vector3 up = targetCamera.transform.up;
        Vector3 forward = targetCamera.transform.forward;
        Vector3 perpAxis = (Mathf.Cos(azimuth) * right + Mathf.Sin(azimuth) * up).normalized;
        Vector3 spawnDir = Quaternion.AngleAxis(spawnAngDeg, perpAxis) * forward;
        Vector3 spawnPos = targetCamera.transform.position + spawnDir * coneSpawnDistance;

        CreateParticle(spawnPos, SpawnType.Cone);
    }

    // System B — spawn anywhere inside the frustum cone at far distance band
    void SpawnShell()
    {
        float halfFov = targetCamera.fieldOfView * 0.5f;

        // random angle fully inside the cone
        float randomAng = Random.Range(0f, halfFov);
        float azimuth = Random.Range(0f, 360f) * Mathf.Deg2Rad;

        Vector3 right = targetCamera.transform.right;
        Vector3 up = targetCamera.transform.up;
        Vector3 forward = targetCamera.transform.forward;
        Vector3 perpAxis = (Mathf.Cos(azimuth) * right + Mathf.Sin(azimuth) * up).normalized;
        Vector3 spawnDir = Quaternion.AngleAxis(randomAng, perpAxis) * forward;

        float dist = Random.Range(shellSpawnMin, shellSpawnMax);
        Vector3 spawnPos = targetCamera.transform.position + spawnDir * dist;

        CreateParticle(spawnPos, SpawnType.Shell);
    }

    void CreateParticle(Vector3 pos, SpawnType type)
    {
        if (debrisPrefabs == null || debrisPrefabs.Count == 0) return;

        var prefab = debrisPrefabs[Random.Range(0, debrisPrefabs.Count)];
        var go = Instantiate(prefab, pos, Random.rotation);

        _active.Add(new DebrisParticle
        {
            obj = go,
            type = type,
            velocity = Random.onUnitSphere * Random.Range(minSpeed, maxSpeed),
            rotAxis = Random.onUnitSphere,
            rotSpeed = Random.Range(minRotSpeed, maxRotSpeed),
            renderers = go.GetComponentsInChildren<Renderer>()
        });
    }

    private class DebrisParticle
    {
        public GameObject obj;
        public SpawnType type;
        public Vector3 velocity;
        public Vector3 rotAxis;
        public float rotSpeed;
        public Renderer[] renderers;
    }
}