using System.Collections;
using UnityEngine;

[RequireComponent(typeof(Collider))]
public class Spawner : MonoBehaviour
{
    private Collider spawnArea;

    public GameObject[] fruitPrefabs;
    [Tooltip("Drop FruitDefinition assets here (created via Tools -> Fruit Ninja -> Add Fruit From OBJ) to spawn auto-sliced custom OBJs.")]
    public FruitDefinition[] customFruits;
    public GameObject bombPrefab;

    [Header("Wave & Difficulty")]
    [Range(0f, 0.5f)]
    public float bombChance = 0.05f;
    [Range(0f, 0.5f)]
    public float maxBombChance = 0.24f;
    public float minWaveBreak = 1.0f;
    public float maxWaveBreak = 2.4f;
    public float minBurstDelay = 0.08f;
    public float maxBurstDelay = 0.28f;

    [Header("Launch Arc")]
    public float minAngle = -15f;
    public float maxAngle = 15f;
    public float minForce = 18f;
    public float maxForce = 22f;
    public float maxLifetime = 5f;

    [Header("3D Tumble")]
    public float minSpinSpeed = 1.5f;
    public float maxSpinSpeed = 4.5f;

    private int waveIndex;

    private void Awake()
    {
        spawnArea = GetComponent<Collider>();
    }

    private void OnEnable()
    {
        waveIndex = 0;
        StartCoroutine(SpawnWaves());
    }

    private void OnDisable()
    {
        StopAllCoroutines();
    }

    private IEnumerator SpawnWaves()
    {
        yield return new WaitForSeconds(0.9f);

        while (enabled)
        {
            waveIndex++;

            // Difficulty ramps from 0.0 (wave 1) -> 1.0 (around wave 16+)
            float difficulty = Mathf.Clamp01((waveIndex - 1) / 15f);
            bool isTimedFrenzy = GameManager.Instance != null
                && GameManager.Instance.CurrentMode == GameManager.Instance.TimedModeValue
                && GameManager.Instance.TimeRemaining <= 10f;

            int minFruits = Mathf.RoundToInt(Mathf.Lerp(1f, 3f, difficulty));
            int maxFruits = Mathf.RoundToInt(Mathf.Lerp(2f, 7f, difficulty));
            if (isTimedFrenzy)
            {
                minFruits = Mathf.Max(minFruits, 4);
                maxFruits = Mathf.Max(maxFruits, 7);
            }

            int waveCount = (waveIndex == 1) ? Random.Range(1, 3) : Random.Range(minFruits, maxFruits + 1);
            bool simultaneousBurst = waveIndex >= 3 && Random.value < 0.35f;

            // Warm-up: no bombs in the first 2 waves
            float currentBombChance = waveIndex <= 2
                ? 0f
                : Mathf.Lerp(Mathf.Max(0.06f, bombChance), maxBombChance, difficulty);

            int bombsInWave = 0;
            int maxBombsThisWave = difficulty > 0.5f ? 2 : 1;

            for (int i = 0; i < waveCount; i++)
            {
                bool spawnBomb = bombPrefab != null
                    && bombsInWave < maxBombsThisWave
                    && Random.value < currentBombChance;

                if (spawnBomb)
                {
                    bombsInWave++;
                    SpawnSingleItem(true);
                }
                else
                {
                    SpawnSingleItem(false);
                }

                if (i < waveCount - 1)
                {
                    float delay = simultaneousBurst
                        ? Random.Range(0.03f, 0.09f)
                        : Random.Range(minBurstDelay, Mathf.Lerp(maxBurstDelay, minBurstDelay + 0.08f, difficulty));
                    yield return new WaitForSeconds(delay);
                }
            }

            // Breathing room between waves; occasional longer breather before a bigger wave
            float breakMin = Mathf.Lerp(1.55f, minWaveBreak, difficulty);
            float breakMax = Mathf.Lerp(maxWaveBreak, 1.55f, difficulty);
            if (isTimedFrenzy)
            {
                breakMin = 0.55f;
                breakMax = 0.85f;
            }
            else if (waveIndex % 5 == 0)
            {
                breakMin += 0.5f;
                breakMax += 0.6f;
            }

            yield return new WaitForSeconds(Random.Range(breakMin, breakMax));
        }
    }

    private void SpawnSingleItem(bool isBomb)
    {
        int prefabCount = fruitPrefabs != null ? fruitPrefabs.Length : 0;
        int customCount = customFruits != null ? customFruits.Length : 0;
        int totalFruits = prefabCount + customCount;
        if (!isBomb && totalFruits == 0) return;

        GameObject prefab = bombPrefab;
        bool isCustom = false;
        int pick = 0;

        if (!isBomb)
        {
            pick = Random.Range(0, totalFruits);
            isCustom = pick >= prefabCount;
            prefab = isCustom ? fruitPrefabs[0] : fruitPrefabs[pick];
        }

        Vector3 position = new Vector3
        {
            x = Random.Range(spawnArea.bounds.min.x, spawnArea.bounds.max.x),
            y = Random.Range(spawnArea.bounds.min.y, spawnArea.bounds.max.y),
            z = Random.Range(spawnArea.bounds.min.z, spawnArea.bounds.max.z)
        };

        // Bias inward toward screen center so edge spawns arc gracefully across the playfield
        float centerBiasAngle = Mathf.Clamp(-position.x * 1.4f, minAngle, maxAngle);
        float launchAngle = Mathf.Lerp(Random.Range(minAngle, maxAngle), centerBiasAngle, 0.45f);

        Quaternion rotation = Quaternion.Euler(
            Random.Range(-20f, 20f),
            Random.Range(0f, 360f),
            launchAngle
        );

        GameObject obj = Instantiate(prefab, position, rotation);
        if (!isBomb && isCustom)
        {
            Fruit f = obj.GetComponent<Fruit>();
            if (f != null)
            {
                f.ConfigureCustomFruit(customFruits[pick - prefabCount]);
            }
        }
        Destroy(obj, maxLifetime);

        float force = Random.Range(minForce, maxForce);
        Rigidbody rb = obj.GetComponent<Rigidbody>();
        if (rb != null)
        {
            Vector3 launchDir = Quaternion.Euler(0f, 0f, launchAngle) * Vector3.up;
            rb.AddForce(launchDir * force, ForceMode.Impulse);

            Vector3 spinAxis = Random.onUnitSphere;
            rb.AddTorque(spinAxis * Random.Range(minSpinSpeed, maxSpinSpeed), ForceMode.Impulse);
        }
    }
}
