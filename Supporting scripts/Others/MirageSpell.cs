using UnityEngine;
using System.Collections.Generic;

public class MirageSpell : MonoBehaviour
{
    [Header("Mirage Settings")]
    public float mirageSpeed = 500f;
    public float mirageDuration = 15f;

    [Header("Mirage Avoidance")]
    [Tooltip("Distance at which a mirage stops approaching and starts avoiding the Operator")]
    public float mirageAvoidRange = 1500f;
    [Tooltip("How fast the mirage wanders while avoiding")]
    public float mirageWanderSpeed = 300f;
    [Tooltip("How often (seconds) a wandering mirage picks a new random direction")]
    public float mirageWanderInterval = 1.5f;
    [Tooltip("How strongly mirages steer away from the Operator while wandering")]
    public float mirageAvoidStrength = 2f;

    [Header("References")]
    public GameObject demonModelPrefab;
    public GameObject operatorObject;
    public Transform cameraTransform;


    // Public so OperatorAI can iterate over it directly
    public List<GameObject> ActiveMirages { get; private set; } = new List<GameObject>();

    private Dictionary<GameObject, Vector3> mirageWanderDirections = new Dictionary<GameObject, Vector3>();
    private Dictionary<GameObject, float> mirageWanderTimers = new Dictionary<GameObject, float>();
    private Dictionary<GameObject, float> mirageLifetimeTimers = new Dictionary<GameObject, float>();

    void Start()
    {
        if (cameraTransform == null)
            cameraTransform = Camera.main?.transform;
    }

    void Update()
    {
        UpdateMirages();

        if (Input.GetKeyDown(KeyCode.F))
            TrySpawnMirage();
    }

    void TrySpawnMirage()
    {
        if (demonModelPrefab == null || operatorObject == null || cameraTransform == null)
            return;


        Vector3 spawnOffset = cameraTransform.right * Random.Range(-3f, 3f)
                              + cameraTransform.up * Random.Range(-1f, 1f);
        Vector3 spawnPosition = cameraTransform.position + cameraTransform.forward * 5f + spawnOffset;

        GameObject mirage = Instantiate(demonModelPrefab, spawnPosition, Quaternion.identity);
        ActiveMirages.Add(mirage);

        mirageWanderDirections[mirage] = Random.onUnitSphere;
        mirageWanderTimers[mirage] = Random.Range(0f, mirageWanderInterval);
        mirageLifetimeTimers[mirage] = mirageDuration;

        Debug.Log($"[MirageSpell] Mirage spawned. Active: {ActiveMirages.Count}");
    }

    void UpdateMirages()
    {
        if (operatorObject == null) return;

        Vector3 operatorPos = operatorObject.transform.position;

        for (int i = ActiveMirages.Count - 1; i >= 0; i--)
        {
            GameObject mirage = ActiveMirages[i];

            if (mirage == null)
            {
                CleanMirageData(mirage);
                ActiveMirages.RemoveAt(i);
                continue;
            }

            // Tick lifetime
            mirageLifetimeTimers[mirage] -= Time.deltaTime;
            if (mirageLifetimeTimers[mirage] <= 0f)
            {
                Debug.Log("[MirageSpell] Mirage expired.");
                CleanMirageData(mirage);
                Destroy(mirage);
                ActiveMirages.RemoveAt(i);
                continue;
            }

            float distToOperator = Vector3.Distance(mirage.transform.position, operatorPos);

            if (distToOperator > mirageAvoidRange)
            {
                // Approach phase
                mirage.transform.LookAt(operatorPos);
                mirage.transform.position = Vector3.MoveTowards(
                    mirage.transform.position,
                    operatorPos,
                    mirageSpeed * Time.deltaTime
                );
            }
            else
            {
                // Wander / avoid phase
                mirageWanderTimers[mirage] -= Time.deltaTime;
                if (mirageWanderTimers[mirage] <= 0f)
                {
                    mirageWanderDirections[mirage] = Random.onUnitSphere;
                    mirageWanderTimers[mirage] = mirageWanderInterval;
                }

                Vector3 awayFromOperator = (mirage.transform.position - operatorPos).normalized;
                Vector3 wanderDir = (mirageWanderDirections[mirage] + awayFromOperator * mirageAvoidStrength).normalized;

                mirage.transform.position += wanderDir * mirageWanderSpeed * Time.deltaTime;

                if (wanderDir != Vector3.zero)
                    mirage.transform.rotation = Quaternion.Slerp(
                        mirage.transform.rotation,
                        Quaternion.LookRotation(wanderDir),
                        10f * Time.deltaTime
                    );
            }
        }
    }

    void CleanMirageData(GameObject mirage)
    {
        mirageWanderDirections.Remove(mirage);
        mirageWanderTimers.Remove(mirage);
        mirageLifetimeTimers.Remove(mirage);
    }

    public bool IsMirageActive() => ActiveMirages.Count > 0;
    public int GetActiveMirageCount() => ActiveMirages.Count;
}