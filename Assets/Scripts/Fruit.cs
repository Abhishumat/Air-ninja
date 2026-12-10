using UnityEngine;

public class Fruit : MonoBehaviour
{
    public GameObject whole;
    public GameObject sliced;

    [Header("Visual Polish")]
    [SerializeField] private bool autoDetectKind = true;
    [SerializeField] private FruitKind fruitKind = FruitKind.Watermelon;
    [SerializeField] private Material dropletMaterial;
    [SerializeField] private Material stemMaterial;
    [SerializeField] private Material leafMaterial;

    private Rigidbody fruitRigidbody;
    private Collider fruitCollider;
    private ParticleSystem juiceEffect;

    public int points = 1;

    private void Awake()
    {
        fruitRigidbody = GetComponent<Rigidbody>();
        fruitCollider = GetComponent<Collider>();
        juiceEffect = GetComponentInChildren<ParticleSystem>();

        if (autoDetectKind)
        {
            fruitKind = DetectKindFromName(gameObject.name);
        }

        ApplyEnhancedVisuals();
    }

    private static FruitKind DetectKindFromName(string objName)
    {
        string lower = objName.ToLowerInvariant();
        if (lower.Contains("apple")) return FruitKind.Apple;
        if (lower.Contains("orange")) return FruitKind.Orange;
        if (lower.Contains("lemon")) return FruitKind.Lemon;
        if (lower.Contains("kiwi")) return FruitKind.Kiwi;
        return FruitKind.Watermelon;
    }

    private Color GetJuiceColor()
    {
        switch (fruitKind)
        {
            case FruitKind.Apple: return new Color(0.92f, 0.24f, 0.18f, 1f);
            case FruitKind.Orange: return new Color(1.00f, 0.50f, 0.05f, 1f);
            case FruitKind.Lemon: return new Color(0.98f, 0.88f, 0.14f, 1f);
            case FruitKind.Kiwi: return new Color(0.45f, 0.82f, 0.14f, 1f);
            case FruitKind.Watermelon:
            default:
                return new Color(0.95f, 0.16f, 0.22f, 1f);
        }
    }

    private void ApplyEnhancedVisuals()
    {
        FruitMeshFactory.FruitMeshSet meshes = FruitMeshFactory.GetMeshes(fruitKind);

        // Replace UV-less whole mesh
        if (whole != null)
        {
            MeshFilter[] wholeFilters = whole.GetComponentsInChildren<MeshFilter>(true);
            for (int i = 0; i < wholeFilters.Length; i++)
            {
                if (i == 0)
                {
                    wholeFilters[i].sharedMesh = meshes.whole;
                }
                else
                {
                    var mr = wholeFilters[i].GetComponent<MeshRenderer>();
                    if (mr != null) mr.enabled = false;
                }
            }

            AddStemAndLeafDetails(whole.transform, true);
        }

        // Replace UV-less sliced half meshes and align their cut plane to Y=0
        if (sliced != null)
        {
            Rigidbody[] halves = sliced.GetComponentsInChildren<Rigidbody>(true);
            for (int h = 0; h < halves.Length && h < 2; h++)
            {
                bool isTop = (h == 0);
                Transform halfT = halves[h].transform;
                halfT.localRotation = Quaternion.identity;

                MeshFilter[] halfFilters = halves[h].GetComponentsInChildren<MeshFilter>(true);
                for (int i = 0; i < halfFilters.Length; i++)
                {
                    if (i == 0)
                    {
                        halfFilters[i].sharedMesh = isTop ? meshes.topHalf : meshes.bottomHalf;
                        halfFilters[i].transform.localRotation = Quaternion.identity;
                    }
                    else
                    {
                        var mr = halfFilters[i].GetComponent<MeshRenderer>();
                        if (mr != null) mr.enabled = false;
                    }
                }

                BoxCollider box = halves[h].GetComponent<BoxCollider>();
                if (box != null)
                {
                    box.size = new Vector3(1.4f, 0.85f, 1.4f);
                    box.center = new Vector3(0f, isTop ? 0.42f : -0.42f, 0f);
                }

                if (isTop)
                {
                    AddStemAndLeafDetails(halfT, false);
                }
            }
        }

        UpgradeJuiceParticles();
    }

    private void AddStemAndLeafDetails(Transform parent, bool isWhole)
    {
        if (fruitKind != FruitKind.Apple && fruitKind != FruitKind.Orange) return;
        if (stemMaterial == null) return;

        float topY = (fruitKind == FruitKind.Apple) ? 0.76f : 0.86f;

        GameObject stem = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        stem.name = "Stem";
        Destroy(stem.GetComponent<Collider>());
        stem.transform.SetParent(parent, false);
        stem.transform.localPosition = new Vector3(0f, topY + 0.14f, 0f);
        stem.transform.localRotation = Quaternion.Euler(0f, 0f, -10f);
        stem.transform.localScale = new Vector3(0.08f, 0.18f, 0.08f);
        stem.GetComponent<MeshRenderer>().sharedMaterial = stemMaterial;

        if (leafMaterial != null)
        {
            GameObject leaf = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            leaf.name = "Leaf";
            Destroy(leaf.GetComponent<Collider>());
            leaf.transform.SetParent(parent, false);
            leaf.transform.localPosition = new Vector3(0.18f, topY + 0.22f, 0f);
            leaf.transform.localRotation = Quaternion.Euler(15f, 0f, -32f);
            leaf.transform.localScale = isWhole
                ? new Vector3(0.32f, 0.06f, 0.15f)
                : new Vector3(0.28f, 0.06f, 0.14f);
            leaf.GetComponent<MeshRenderer>().sharedMaterial = leafMaterial;
        }
    }

    private void UpgradeJuiceParticles()
    {
        if (juiceEffect == null) return;

        Color juiceColor = GetJuiceColor();
        Color brightColor = Color.Lerp(juiceColor, Color.white, 0.28f);

        var main = juiceEffect.main;
        main.startColor = new ParticleSystem.MinMaxGradient(juiceColor, brightColor);
        main.startSpeed = new ParticleSystem.MinMaxCurve(4f, 10f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.22f, 0.65f);
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.65f);
        main.gravityModifier = 1.6f;

        var emission = juiceEffect.emission;
        if (emission.burstCount > 0)
        {
            ParticleSystem.Burst burst = emission.GetBurst(0);
            burst.count = new ParticleSystem.MinMaxCurve(22, 30);
            emission.SetBurst(0, burst);
        }

        var sizeOverLifetime = juiceEffect.sizeOverLifetime;
        sizeOverLifetime.enabled = true;
        sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.15f));

        var psr = juiceEffect.GetComponent<ParticleSystemRenderer>();
        if (psr != null && dropletMaterial != null)
        {
            psr.renderMode = ParticleSystemRenderMode.Billboard;
            psr.sharedMaterial = dropletMaterial;
        }
    }

    private void Slice(Vector3 direction, Vector3 position, float force)
    {
        GameManager.Instance.IncreaseScore(points);

        // Disable the whole fruit
        fruitCollider.enabled = false;
        whole.SetActive(false);

        // Enable the sliced fruit
        sliced.SetActive(true);
        juiceEffect.Play();

        if (DojoAtmosphere.Instance != null)
        {
            DojoAtmosphere.Instance.SpawnSplatter(transform.position, GetJuiceColor(), transform.localScale.x * 4.2f);
        }

        // Rotate based on the slice angle
        float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;
        sliced.transform.rotation = Quaternion.Euler(0f, 0f, angle);

        Rigidbody[] slices = sliced.GetComponentsInChildren<Rigidbody>();

        // Add a force to each slice based on the blade direction + subtle separation & tumble
        for (int i = 0; i < slices.Length; i++)
        {
            Rigidbody slice = slices[i];
            slice.linearVelocity = fruitRigidbody.linearVelocity;
            Vector3 splitDir = (i == 0 ? sliced.transform.up : -sliced.transform.up) * 1.35f;
            slice.AddForceAtPosition((direction * force) + splitDir, position, ForceMode.Impulse);

            float sign = (i == 0) ? 1f : -1f;
            slice.AddTorque(new Vector3(sign * 3.2f, Random.Range(-2.5f, 2.5f), sign * -2.2f), ForceMode.Impulse);
        }
    }

    private void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("Player"))
        {
            Blade blade = other.GetComponent<Blade>();
            Slice(blade.direction, blade.transform.position, blade.sliceForce);
        }
    }
}
