using UnityEngine;

public class Fruit : MonoBehaviour
{
    public GameObject whole;
    public GameObject sliced;

    [Header("Visual Polish")]
    [SerializeField] private bool autoDetectKind = true;
    [SerializeField] private FruitKind fruitKind = FruitKind.Watermelon;
    [SerializeField] private FruitDefinition customDefinition;
    [SerializeField] private Material dropletMaterial;
    [SerializeField] private Material stemMaterial;
    [SerializeField] private Material leafMaterial;

    private Color? customJuiceColor;
    private bool configuredCustom;
    private bool hasEnteredPlayfield;
    private bool wasSliced;

    private Rigidbody fruitRigidbody;
    private Collider fruitCollider;
    private ParticleSystem juiceEffect;

    public int points = 1;

    private void Awake()
    {
        fruitRigidbody = GetComponent<Rigidbody>();
        fruitCollider = GetComponent<Collider>();
        juiceEffect = GetComponentInChildren<ParticleSystem>();

        if (customDefinition != null && !configuredCustom)
        {
            ConfigureCustomFruit(customDefinition);
        }
        else if (!configuredCustom)
        {
            if (autoDetectKind)
            {
                fruitKind = DetectKindFromName(gameObject.name);
            }

            ApplyEnhancedVisuals();
        }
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
        if (customJuiceColor.HasValue) return customJuiceColor.Value;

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

    public void ConfigureCustomFruit(FruitDefinition def)
    {
        if (def == null || def.modelPrefab == null) return;

        configuredCustom = true;
        customDefinition = def;
        points = def.points;
        customJuiceColor = def.juiceColor;
        gameObject.name = def.fruitName;
        transform.localScale = Vector3.one;

        Mesh wholeMesh = MeshSlicer.ExtractNormalizedMesh(def.modelPrefab, 1.95f * def.scale, out Material[] baseMats);
        Material[] stylizedMats = BuildStylizedMaterialArray(baseMats, def.materialOverrides);

        Material capMat = def.insideCapMaterial;
        if (capMat == null)
        {
            Shader stylized = Shader.Find("FruitNinja/StylizedFruit");
            capMat = new Material(stylized != null ? stylized : Shader.Find("Standard"));
            capMat.color = Color.Lerp(def.juiceColor, Color.white, 0.35f);
        }

        Material[] halfMats = new Material[stylizedMats.Length + 1];
        for (int i = 0; i < stylizedMats.Length; i++) halfMats[i] = stylizedMats[i];
        halfMats[stylizedMats.Length] = capMat;

        Vector3 planeNormal = def.slicePlaneNormal.sqrMagnitude > 0.001f
            ? def.slicePlaneNormal.normalized
            : Vector3.up;
        MeshSlicer.Slice(wholeMesh, planeNormal, Vector3.zero, out Mesh topMesh, out Mesh bottomMesh);

        if (whole != null)
        {
            ApplyMeshAndMaterials(whole, wholeMesh, stylizedMats);
        }

        if (sliced != null)
        {
            Rigidbody[] halves = sliced.GetComponentsInChildren<Rigidbody>(true);
            for (int h = 0; h < halves.Length && h < 2; h++)
            {
                bool isTop = (h == 0);
                halves[h].transform.localRotation = Quaternion.identity;
                ApplyMeshAndMaterials(halves[h].gameObject, isTop ? topMesh : bottomMesh, halfMats);

                BoxCollider box = halves[h].GetComponent<BoxCollider>();
                if (box != null)
                {
                    box.size = new Vector3(1.1f, 0.72f, 1.1f);
                    box.center = new Vector3(0f, isTop ? 0.45f : -0.45f, 0f);
                }
            }
        }

        UpgradeJuiceParticles();
    }

    private static void ApplyMeshAndMaterials(GameObject root, Mesh mesh, Material[] mats)
    {
        MeshFilter[] filters = root.GetComponentsInChildren<MeshFilter>(true);
        for (int i = 0; i < filters.Length; i++)
        {
            MeshRenderer mr = filters[i].GetComponent<MeshRenderer>();
            if (i == 0)
            {
                filters[i].sharedMesh = mesh;
                filters[i].transform.localRotation = Quaternion.identity;
                if (mr != null)
                {
                    mr.enabled = true;
                    mr.sharedMaterials = mats;
                }
            }
            else if (mr != null)
            {
                mr.enabled = false;
            }
        }
    }

    private static Material[] BuildStylizedMaterialArray(Material[] baseMats, Material[] overrides)
    {
        Shader stylized = Shader.Find("FruitNinja/StylizedFruit");
        Material[] result = new Material[baseMats.Length];
        for (int i = 0; i < baseMats.Length; i++)
        {
            Material src = (overrides != null && i < overrides.Length && overrides[i] != null)
                ? overrides[i]
                : baseMats[i];

            if (src != null && src.shader != null && src.shader.name == "FruitNinja/StylizedFruit")
            {
                result[i] = src;
                continue;
            }

            Material mat = new Material(stylized != null ? stylized : Shader.Find("Standard"));
            if (src != null)
            {
                mat.color = src.HasProperty("_Color") ? src.color : Color.white;
                if (src.HasProperty("_MainTex") && src.mainTexture != null)
                {
                    mat.mainTexture = src.mainTexture;
                }
            }
            result[i] = mat;
        }
        return result;
    }

    private void ApplyEnhancedVisuals()
    {
        if (TryApplyKenneyModels())
        {
            UpgradeJuiceParticles();
            return;
        }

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

    private bool TryApplyKenneyModels()
    {
        string wholeName;
        string halfName;
        Quaternion firstHalfRot = Quaternion.identity;
        Quaternion secondHalfRot = Quaternion.Euler(0f, 0f, 180f);

        switch (fruitKind)
        {
            case FruitKind.Apple:
                wholeName = "KenneyFruits/apple";
                halfName = "KenneyFruits/appleHalf";
                firstHalfRot = Quaternion.Euler(0f, 0f, 180f);
                secondHalfRot = Quaternion.identity;
                break;
            case FruitKind.Lemon:
                wholeName = "KenneyFruits/lemon";
                halfName = "KenneyFruits/lemonHalf";
                break;
            case FruitKind.Orange:
                wholeName = "KenneyFruits/orange";
                halfName = "KenneyFruits/orangeHalf";
                break;
            case FruitKind.Watermelon:
                wholeName = "KenneyFruits/watermelon";
                halfName = "KenneyFruits/watermelonHalf";
                break;
            default:
                return false;
        }

        GameObject wholePrefab = Resources.Load<GameObject>(wholeName);
        GameObject halfPrefab = Resources.Load<GameObject>(halfName);
        if (wholePrefab == null || halfPrefab == null)
        {
            return false;
        }

        if (whole != null)
        {
            DisableExistingRenderers(whole);
            GameObject vis = Instantiate(wholePrefab, whole.transform, false);
            vis.name = "KenneyWhole";
            StripCollidersAndStylize(vis);
        }

        if (sliced != null)
        {
            Rigidbody[] halves = sliced.GetComponentsInChildren<Rigidbody>(true);
            for (int h = 0; h < halves.Length && h < 2; h++)
            {
                bool isTop = (h == 0);
                Transform halfT = halves[h].transform;
                halfT.localRotation = Quaternion.identity;
                DisableExistingRenderers(halves[h].gameObject);

                GameObject vis = Instantiate(halfPrefab, halfT, false);
                vis.name = "KenneyHalf_" + h;
                vis.transform.localRotation = isTop ? firstHalfRot : secondHalfRot;
                StripCollidersAndStylize(vis);

                BoxCollider box = halves[h].GetComponent<BoxCollider>();
                if (box != null)
                {
                    box.size = new Vector3(1.1f, 0.72f, 1.1f);
                    box.center = new Vector3(0f, isTop ? 0.45f : -0.45f, 0f);
                }
            }
        }

        return true;
    }

    private static void DisableExistingRenderers(GameObject root)
    {
        MeshRenderer[] renderers = root.GetComponentsInChildren<MeshRenderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            renderers[i].enabled = false;
        }
    }

    private static void StripCollidersAndStylize(GameObject visualRoot)
    {
        Collider[] cols = visualRoot.GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < cols.Length; i++)
        {
            Destroy(cols[i]);
        }

        Shader stylized = Shader.Find("FruitNinja/StylizedFruit");
        if (stylized == null) return;

        MeshRenderer[] renderers = visualRoot.GetComponentsInChildren<MeshRenderer>(true);
        for (int r = 0; r < renderers.Length; r++)
        {
            Material[] mats = renderers[r].sharedMaterials;
            Material[] upgraded = new Material[mats.Length];
            for (int m = 0; m < mats.Length; m++)
            {
                if (mats[m] == null) continue;
                Material mat = new Material(stylized);
                mat.color = mats[m].color;
                mat.SetColor("_ShadowColor", new Color(0.46f, 0.38f, 0.54f, 1f));
                mat.SetFloat("_ShadowThreshold", 0.08f);
                mat.SetFloat("_ShadowFeather", 0.045f);
                mat.SetFloat("_SpecStrength", 0.30f);
                mat.SetFloat("_SpecSize", 48f);
                mat.SetColor("_RimColor", new Color(1f, 0.94f, 0.80f, 1f));
                mat.SetFloat("_RimThreshold", 0.68f);
                mat.SetFloat("_RimStrength", 0.26f);
                mat.SetColor("_OutlineColor", new Color(0.11f, 0.06f, 0.05f, 1f));
                mat.SetFloat("_OutlineWidth", 0.022f);
                upgraded[m] = mat;
            }
            renderers[r].sharedMaterials = upgraded;
        }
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

    private void Update()
    {
        if (wasSliced) return;

        if (!hasEnteredPlayfield && transform.position.y > -8f)
        {
            hasEnteredPlayfield = true;
        }
        else if (hasEnteredPlayfield && transform.position.y < -14f)
        {
            wasSliced = true;
            GameManager.Instance?.NotifyMissedFruit();
            Destroy(gameObject);
        }
    }

    private void Slice(Vector3 direction, Vector3 position, float force, string playerId = "local")
    {
        if (wasSliced) return;
        wasSliced = true;
        GameManager.Instance.IncreaseScore(points, playerId);

        // Disable the whole fruit
        fruitCollider.enabled = false;
        whole.SetActive(false);

        // Enable the sliced fruit
        sliced.SetActive(true);
        juiceEffect.Play();

        if (DojoAtmosphere.Instance != null)
        {
            DojoAtmosphere.Instance.SpawnSplatter(transform.position, GetJuiceColor(), transform.localScale.x * 4.2f, direction);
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
            Vector3 splitDir = (i == 0 ? sliced.transform.up : -sliced.transform.up) * 1.45f;
            slice.AddForce((direction * (force * 0.45f)) + splitDir, ForceMode.Impulse);

            float sign = (i == 0) ? 1f : -1f;
            slice.AddTorque(new Vector3(sign * 3.2f, Random.Range(-2.5f, 2.5f), sign * -2.2f), ForceMode.Impulse);
        }
    }

    private void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("Player"))
        {
            Blade blade = other.GetComponent<Blade>();
            Slice(blade.direction, blade.transform.position, blade.sliceForce, blade.playerId);
        }
    }
}
