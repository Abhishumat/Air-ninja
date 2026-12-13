using System.Collections;
using System.Collections.Generic;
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
    [SerializeField] private Material watermelonStripeMaterial;
    [SerializeField] private Material insideMaterialOverride;

    public static readonly List<Fruit> ActiveFruits = new List<Fruit>();

    private Color? customJuiceColor;
    private bool configuredCustom;
    private bool hasEnteredPlayfield;
    private bool hasPlayedSpawnWhoosh;
    private bool wasSliced;
    private bool supportsDynamicCut;
    private bool hasCuttableLeaf;
    private Vector3 leafLocalCenter;
    private float leafLocalRadius;
    private float lastGrazeTime = -10f;
    private float cachedTriggerRadius = 1.05f;
    private float spawnScaleMultiplier = 1f;
    private PhysicsMaterial bouncyMaterialCache;
    private Material cachedInsideMaterial;
    private Camera cachedMainCamera;
    private readonly List<Mesh> runtimeGeneratedMeshes = new List<Mesh>();
    private readonly List<Material> runtimeGeneratedMaterials = new List<Material>();

    public bool WasSliced => wasSliced;

    private static Shader cachedFlashShader;
    private static Material cachedFlashMaterial;
    private static readonly int FlashColorId = Shader.PropertyToID("_Color");
    private static Shader cachedStylizedShader;
    private static Material cachedWatermelonStripeMaterial;
    private static Material cachedWatermelonStripeSource;
    private static PhysicsMaterial sharedFallbackBouncyMaterial;
    private static Mesh cachedQuadMesh;

    private enum SliceOutcome
    {
        Sliced,
        LeafCritical,
        Grazed
    }

    private Rigidbody fruitRigidbody;
    private Collider fruitCollider;
    private ParticleSystem juiceEffect;

    public int points = 1;

    private void Awake()
    {
        fruitRigidbody = GetComponent<Rigidbody>();
        fruitCollider = GetComponent<Collider>();
        juiceEffect = GetComponentInChildren<ParticleSystem>();
        cachedMainCamera = Camera.main;

        if (customDefinition != null && !configuredCustom)
        {
            ConfigureCustomFruit(customDefinition);
        }
        else if (!configuredCustom)
        {
            if (autoDetectKind)
            {
                fruitKind = FruitCatalog.DetectKindFromName(gameObject.name);
            }

            ApplyEnhancedVisuals();
        }

        EnsurePhysicsCollisionSetup();
    }

    private void OnEnable()
    {
        if (!ActiveFruits.Contains(this)) ActiveFruits.Add(this);
    }

    private void OnDisable()
    {
        ActiveFruits.Remove(this);
    }

    public FruitKind Kind => fruitKind;

    public void SetSpawnScaleMultiplier(float scaleMult)
    {
        spawnScaleMultiplier = Mathf.Clamp(scaleMult, 0.55f, 1.65f);
        transform.localScale = transform.localScale * spawnScaleMultiplier;
        if (fruitCollider is SphereCollider triggerSphere)
        {
            cachedTriggerRadius = triggerSphere.radius * Mathf.Max(transform.lossyScale.x, transform.lossyScale.y);
        }
    }

    public Vector2 GetWorldCenter2D()
    {
        Vector3 p = transform.position;
        return new Vector2(p.x, p.y);
    }

    public float GetTriggerHitRadius()
    {
        return cachedTriggerRadius;
    }

    private Color GetJuiceColor()
    {
        if (customJuiceColor.HasValue) return customJuiceColor.Value;
        return FruitCatalog.GetSpec(fruitKind).juiceColor;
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
        StylizedMeshUtility.BakeSmoothOutlineNormals(wholeMesh);
        runtimeGeneratedMeshes.Add(wholeMesh);
        Material[] stylizedMats = BuildStylizedMaterialArray(baseMats, def.materialOverrides, runtimeGeneratedMaterials);
        CacheLeafMetadata(wholeMesh, stylizedMats);

        Material capMat = def.insideCapMaterial;
        if (capMat == null)
        {
            Shader stylized = GetStylizedShader();
            capMat = new Material(stylized != null ? stylized : Shader.Find("Standard"));
            capMat.color = Color.Lerp(def.juiceColor, Color.white, 0.35f);
            runtimeGeneratedMaterials.Add(capMat);
        }
        cachedInsideMaterial = capMat;
        supportsDynamicCut = true;

        if (whole != null)
        {
            ApplyMeshAndMaterials(whole, wholeMesh, stylizedMats);
        }

        // Pre-populate fallback sliced halves along definition plane for previewing in EditMode
        Material[] halfMats = new Material[stylizedMats.Length + 1];
        for (int i = 0; i < stylizedMats.Length; i++) halfMats[i] = stylizedMats[i];
        halfMats[stylizedMats.Length] = capMat;

        Vector3 planeNormal = def.slicePlaneNormal.sqrMagnitude > 0.001f
            ? def.slicePlaneNormal.normalized
            : Vector3.up;
        MeshSlicer.Slice(wholeMesh, planeNormal, Vector3.zero, out Mesh topMesh, out Mesh bottomMesh);
        StylizedMeshUtility.BakeSmoothOutlineNormals(topMesh);
        StylizedMeshUtility.BakeSmoothOutlineNormals(bottomMesh);
        runtimeGeneratedMeshes.Add(topMesh);
        runtimeGeneratedMeshes.Add(bottomMesh);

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

    private static Shader GetStylizedShader()
    {
        if (cachedStylizedShader == null)
        {
            cachedStylizedShader = Shader.Find("FruitNinja/StylizedFruit");
        }
        return cachedStylizedShader;
    }

    private static Material[] BuildStylizedMaterialArray(Material[] baseMats, Material[] overrides, List<Material> createdMaterials)
    {
        Shader stylized = GetStylizedShader();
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
            createdMaterials?.Add(mat);
            result[i] = mat;
        }
        return result;
    }

    [ContextMenu("Apply Stylized Visuals")]
    public void ApplyEnhancedVisuals()
    {
        if (autoDetectKind)
        {
            fruitKind = FruitCatalog.DetectKindFromName(gameObject.name);
        }

        if (TryApplyStylizedModels())
        {
            UpgradeJuiceParticles();
            return;
        }

        FruitMeshFactory.FruitMeshSet meshes = FruitMeshFactory.GetMeshes(fruitKind);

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
        }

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
            }
        }

        UpgradeJuiceParticles();
    }

    private bool TryApplyStylizedModels()
    {
        string prefix = FruitCatalog.GetSpec(fruitKind).resourcePrefix;
        if (string.IsNullOrEmpty(prefix)) return false;

        GameObject wholePrefab = Resources.Load<GameObject>($"StylizedFruits/{prefix}_Whole");
        if (wholePrefab == null)
        {
            return false;
        }

        Material outsideMat = ExtractSlotMaterial(whole, 0) ?? ExtractFirstHalfMaterial(sliced, 0);
        Material insideMat = insideMaterialOverride != null
            ? insideMaterialOverride
            : (ExtractFirstHalfMaterial(sliced, 1) ?? outsideMat);
        Material stripeMat = ResolveWatermelonStripeMaterial(outsideMat);

        cachedInsideMaterial = insideMat;
        supportsDynamicCut = true;

        if (whole != null)
        {
            AssignStylizedModel(whole, wholePrefab, outsideMat, insideMat, stripeMat);
        }

        return true;
    }

    private static Material ExtractSlotMaterial(GameObject root, int slot)
    {
        if (root == null) return null;
        MeshRenderer mr = root.GetComponentInChildren<MeshRenderer>(true);
        if (mr == null || mr.sharedMaterials == null || slot >= mr.sharedMaterials.Length) return null;
        return mr.sharedMaterials[slot];
    }

    private static Material ExtractFirstHalfMaterial(GameObject slicedRoot, int slot)
    {
        if (slicedRoot == null) return null;
        Rigidbody[] halves = slicedRoot.GetComponentsInChildren<Rigidbody>(true);
        if (halves.Length == 0) return null;
        return ExtractSlotMaterial(halves[0].gameObject, slot);
    }

    private Material ResolveWatermelonStripeMaterial(Material outsideMat)
    {
        if (watermelonStripeMaterial != null) return watermelonStripeMaterial;
        if (fruitKind != FruitKind.Watermelon || outsideMat == null) return outsideMat;

        if (cachedWatermelonStripeMaterial == null || cachedWatermelonStripeSource != outsideMat)
        {
            if (cachedWatermelonStripeMaterial != null)
            {
                if (Application.isPlaying) Destroy(cachedWatermelonStripeMaterial);
                else DestroyImmediate(cachedWatermelonStripeMaterial);
            }
            cachedWatermelonStripeSource = outsideMat;
            cachedWatermelonStripeMaterial = new Material(outsideMat)
            {
                name = "Watermelon_Stripe_Runtime",
                hideFlags = HideFlags.HideAndDontSave
            };
            cachedWatermelonStripeMaterial.color = new Color(1.55f, 1.85f, 1.15f, 1f);
            if (cachedWatermelonStripeMaterial.HasProperty("_ShadowColor"))
                cachedWatermelonStripeMaterial.SetColor("_ShadowColor", new Color(0.36f, 0.60f, 0.34f, 1f));
        }
        return cachedWatermelonStripeMaterial;
    }

    private void AssignStylizedModel(GameObject targetRoot, GameObject modelPrefab, Material outsideMat, Material insideMat, Material stripeMat)
    {
        MeshFilter srcFilter = modelPrefab.GetComponentInChildren<MeshFilter>(true);
        if (srcFilter == null || srcFilter.sharedMesh == null) return;

        Mesh mesh = srcFilter.sharedMesh;
        StylizedMeshUtility.BakeSmoothOutlineNormals(mesh);

        MeshRenderer srcRenderer = srcFilter.GetComponent<MeshRenderer>();
        Material[] srcMats = srcRenderer != null ? srcRenderer.sharedMaterials : new Material[0];
        Material[] mapped = new Material[Mathf.Max(1, mesh.subMeshCount)];

        for (int i = 0; i < mapped.Length; i++)
        {
            string slotName = (i < srcMats.Length && srcMats[i] != null) ? srcMats[i].name : string.Empty;
            if (slotName.IndexOf("Stripe", System.StringComparison.OrdinalIgnoreCase) >= 0)
            {
                mapped[i] = stripeMat != null ? stripeMat : outsideMat;
            }
            else if (slotName.IndexOf("Inside", System.StringComparison.OrdinalIgnoreCase) >= 0)
            {
                mapped[i] = insideMat != null ? insideMat : outsideMat;
            }
            else if (slotName.IndexOf("Leaf", System.StringComparison.OrdinalIgnoreCase) >= 0)
            {
                mapped[i] = leafMaterial != null ? leafMaterial : outsideMat;
            }
            else if (slotName.IndexOf("Stem", System.StringComparison.OrdinalIgnoreCase) >= 0)
            {
                mapped[i] = stemMaterial != null ? stemMaterial : outsideMat;
            }
            else
            {
                mapped[i] = outsideMat;
            }
        }

        CacheLeafMetadata(mesh, srcMats);
        ApplyMeshAndMaterials(targetRoot, mesh, mapped);
    }

    private void CacheLeafMetadata(Mesh mesh, Material[] sourceMaterials)
    {
        hasCuttableLeaf = false;
        leafLocalCenter = Vector3.zero;
        leafLocalRadius = 0.25f;
        if (mesh == null || sourceMaterials == null) return;

        int leafSubmesh = -1;
        for (int i = 0; i < sourceMaterials.Length && i < mesh.subMeshCount; i++)
        {
            if (sourceMaterials[i] != null &&
                sourceMaterials[i].name.IndexOf("Leaf", System.StringComparison.OrdinalIgnoreCase) >= 0)
            {
                leafSubmesh = i;
                break;
            }
        }

        if (leafSubmesh < 0) return;

        int[] leafTris = mesh.GetTriangles(leafSubmesh);
        if (leafTris == null || leafTris.Length == 0) return;

        Vector3[] verts = mesh.vertices;
        Vector3 min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
        Vector3 max = new Vector3(float.MinValue, float.MinValue, float.MinValue);
        Vector3 sum = Vector3.zero;
        int count = 0;

        var visited = new HashSet<int>();
        for (int i = 0; i < leafTris.Length; i++)
        {
            int idx = leafTris[i];
            if (!visited.Add(idx) || idx < 0 || idx >= verts.Length) continue;
            Vector3 v = verts[idx];
            min = Vector3.Min(min, v);
            max = Vector3.Max(max, v);
            sum += v;
            count++;
        }

        if (count == 0) return;
        hasCuttableLeaf = true;
        leafLocalCenter = sum / count;
        leafLocalRadius = Mathf.Max(0.22f, (max - min).magnitude * 0.5f);
    }

    private void EnsurePhysicsCollisionSetup()
    {
        if (bouncyMaterialCache == null && sliced != null)
        {
            Collider[] halfCols = sliced.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < halfCols.Length; i++)
            {
                if (halfCols[i].sharedMaterial != null)
                {
                    bouncyMaterialCache = halfCols[i].sharedMaterial;
                    break;
                }
            }
        }

        if (bouncyMaterialCache == null)
        {
            if (sharedFallbackBouncyMaterial == null)
            {
                sharedFallbackBouncyMaterial = new PhysicsMaterial("FruitBouncyFallback")
                {
                    bounciness = 0.55f,
                    dynamicFriction = 0.15f,
                    staticFriction = 0.15f,
                    bounceCombine = PhysicsMaterialCombine.Maximum
                };
            }
            bouncyMaterialCache = sharedFallbackBouncyMaterial;
        }

        if (fruitRigidbody != null)
        {
            fruitRigidbody.collisionDetectionMode = CollisionDetectionMode.Continuous;
            fruitRigidbody.constraints |= RigidbodyConstraints.FreezePositionZ;
        }

        if (fruitCollider != null)
        {
            fruitCollider.isTrigger = true;
            SphereCollider triggerSphere = fruitCollider as SphereCollider;
            if (triggerSphere != null)
            {
                if (whole != null)
                {
                    MeshFilter wf = whole.GetComponentInChildren<MeshFilter>(true);
                    if (wf != null && wf.sharedMesh != null)
                    {
                        float maxBoundRadius = wf.sharedMesh.bounds.extents.magnitude;
                        triggerSphere.radius = Mathf.Max(triggerSphere.radius, Mathf.Clamp(maxBoundRadius * 0.85f, 1.02f, 1.35f));
                    }
                }
                cachedTriggerRadius = triggerSphere.radius * Mathf.Max(transform.lossyScale.x, transform.lossyScale.y);
            }
        }

        if (whole != null)
        {
            SphereCollider wholeSolid = whole.GetComponent<SphereCollider>();
            if (wholeSolid == null)
            {
                wholeSolid = whole.AddComponent<SphereCollider>();
            }
            wholeSolid.isTrigger = false;
            wholeSolid.sharedMaterial = bouncyMaterialCache;

            MeshFilter wf = whole.GetComponentInChildren<MeshFilter>(true);
            if (wf != null && wf.sharedMesh != null)
            {
                Bounds b = wf.sharedMesh.bounds;
                wholeSolid.center = b.center;
                float maxExt = Mathf.Max(b.extents.x, b.extents.y, b.extents.z);
                wholeSolid.radius = Mathf.Clamp(maxExt * 0.90f, 0.42f, 0.95f);
            }
            else
            {
                wholeSolid.center = Vector3.zero;
                wholeSolid.radius = 0.78f;
            }
        }

        if (sliced != null)
        {
            Rigidbody[] halves = sliced.GetComponentsInChildren<Rigidbody>(true);
            for (int i = 0; i < halves.Length; i++)
            {
                halves[i].collisionDetectionMode = CollisionDetectionMode.Continuous;
                // Keep sliced halves free on Z so cut pieces tumble toward camera (DoF) & bounce off dojo wall
                halves[i].constraints &= ~RigidbodyConstraints.FreezePositionZ;
                BoxCollider box = halves[i].GetComponent<BoxCollider>();
                if (box != null)
                {
                    box.isTrigger = false;
                    box.sharedMaterial = bouncyMaterialCache;
                }
            }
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

        if (cachedMainCamera == null) cachedMainCamera = Camera.main;
        Vector3 vp = cachedMainCamera != null
            ? cachedMainCamera.WorldToViewportPoint(transform.position)
            : new Vector3(0.5f, 0.5f, 10f);

        // Exiting off the left or right sides should never cost a life or points
        if (vp.x < -0.08f || vp.x > 1.08f || Mathf.Abs(transform.position.x) > 36f)
        {
            wasSliced = true;
            Destroy(gameObject);
            return;
        }

        // Trigger swosh slightly earlier right as fruit approaches bottom viewport edge
        if (!hasPlayedSpawnWhoosh
            && vp.z > 0f
            && vp.x >= -0.04f && vp.x <= 1.04f
            && vp.y >= -0.04f && vp.y <= 0.98f)
        {
            hasPlayedSpawnWhoosh = true;
            SliceAudioManager.PlaySpawnWhoosh(spawnScaleMultiplier);
        }

        if (!hasEnteredPlayfield && transform.position.y > -8f)
        {
            hasEnteredPlayfield = true;
        }
        else if (hasEnteredPlayfield && transform.position.y < -14f)
        {
            wasSliced = true;
            if (vp.x >= -0.02f && vp.x <= 1.02f)
            {
                GameManager.Instance?.NotifyMissedFruit(transform.position);
            }
            Destroy(gameObject);
        }
    }

    public void SliceFromBlade(Vector3 direction, Vector3 position, float force, string playerId, Blade slicingBlade)
    {
        Slice(direction, position, force, playerId, slicingBlade);
    }

    private void OnDestroy()
    {
        for (int i = 0; i < runtimeGeneratedMeshes.Count; i++)
        {
            Mesh mesh = runtimeGeneratedMeshes[i];
            if (mesh != null)
            {
                StylizedMeshUtility.ForgetMesh(mesh);
                if (Application.isPlaying) Destroy(mesh);
                else DestroyImmediate(mesh);
            }
        }
        runtimeGeneratedMeshes.Clear();

        for (int i = 0; i < runtimeGeneratedMaterials.Count; i++)
        {
            Material mat = runtimeGeneratedMaterials[i];
            if (mat != null)
            {
                if (Application.isPlaying) Destroy(mat);
                else DestroyImmediate(mat);
            }
        }
        runtimeGeneratedMaterials.Clear();
    }

    private void Slice(Vector3 direction, Vector3 position, float force, string playerId = "local", Blade slicingBlade = null)
    {
        if (wasSliced) return;

        Vector3 cutDir = new Vector3(direction.x, direction.y, 0f);
        if (cutDir.sqrMagnitude < 1e-5f) cutDir = Vector3.right;
        cutDir.Normalize();

        SliceOutcome outcome = SliceOutcome.Sliced;
        Vector3 worldNormal = new Vector3(-cutDir.y, cutDir.x, 0f).normalized;
        float topFraction = 0.5f;
        Vector3 leafWorldCenter = transform.position + Vector3.up * 0.6f;

        if (supportsDynamicCut)
        {
            bool cutOk = PerformDynamicCut(
                cutDir, position, true,
                out outcome, out worldNormal, out topFraction, out leafWorldCenter
            );

            if (!cutOk)
            {
                if (outcome == SliceOutcome.Grazed)
                {
                    if (Time.time - lastGrazeTime < 0.18f) return;
                    lastGrazeTime = Time.time;

                    if (fruitRigidbody != null)
                    {
                        float nudgeSide = Vector2.Dot(
                            new Vector2(transform.position.x - position.x, transform.position.y - position.y),
                            new Vector2(worldNormal.x, worldNormal.y)
                        ) >= 0f ? 1f : -1f;
                        fruitRigidbody.AddForce(worldNormal * (nudgeSide * 1.6f) + cutDir * 0.7f, ForceMode.Impulse);
                    }
                    SpawnGrazeSpark(position, cutDir);
                }
                return;
            }
        }
        else
        {
            float angle = Mathf.Atan2(cutDir.y, cutDir.x) * Mathf.Rad2Deg;
            sliced.transform.rotation = Quaternion.Euler(0f, 0f, angle);
            worldNormal = sliced.transform.up;
        }

        wasSliced = true;
        slicingBlade?.RegisterSuccessfulSlice(transform.position);

        bool isLeafCritical = (outcome == SliceOutcome.LeafCritical);
        int awardedPoints = points + (isLeafCritical ? 3 : 0);
        GameManager.Instance?.IncreaseScore(awardedPoints, playerId);
        SliceAudioManager.PlayFruitSlice(fruitKind, spawnScaleMultiplier, isLeafCritical);

        if (isLeafCritical)
        {
            DojoMenuUI.Instance?.ShowFloatingPopup(
                leafWorldCenter + Vector3.up * 0.25f,
                "LEAF +3",
                new Color(0.45f, 1f, 0.56f, 1f),
                26f,
                0.68f,
                46f
            );
        }

        // Disable the whole fruit
        if (fruitCollider != null) fruitCollider.enabled = false;
        whole.SetActive(false);

        // Enable the sliced fruit
        sliced.SetActive(true);

        if (juiceEffect != null)
        {
            var emission = juiceEffect.emission;
            if (emission.burstCount > 0)
            {
                ParticleSystem.Burst burst = emission.GetBurst(0);
                burst.count = isLeafCritical ? new ParticleSystem.MinMaxCurve(34, 42) : new ParticleSystem.MinMaxCurve(26, 34);
                emission.SetBurst(0, burst);
            }

            if (isLeafCritical)
            {
                var main = juiceEffect.main;
                main.startColor = new ParticleSystem.MinMaxGradient(
                    new Color(0.40f, 0.92f, 0.24f, 1f),
                    new Color(1f, 0.92f, 0.38f, 1f)
                );
                main.startSpeed = new ParticleSystem.MinMaxCurve(6.0f, 13.5f);
            }
            juiceEffect.Play();
        }

        Color slashColor = isLeafCritical
            ? new Color(0.55f, 1f, 0.45f, 1f)
            : Color.Lerp(GetJuiceColor(), Color.white, 0.65f);
        SpawnSlashFlash(transform.position, cutDir, slashColor, isLeafCritical ? 1.25f : 1.0f);

        if (DojoAtmosphere.Instance != null)
        {
            float splatScale = transform.localScale.x * (isLeafCritical ? 4.9f : 4.2f);
            DojoAtmosphere.Instance.SpawnSplatter(transform.position, GetJuiceColor(), splatScale, cutDir);
        }

        Rigidbody[] slices = sliced.GetComponentsInChildren<Rigidbody>();

        // Immediate visible separation gap along cut normal so the contrasting interior is instantly clear
        for (int i = 0; i < slices.Length && i < 2; i++)
        {
            float sign = (i == 0) ? 1f : -1f;
            slices[i].transform.position += worldNormal * (sign * 0.16f);
        }

        if (slices.Length >= 2)
        {
            Collider c0 = slices[0].GetComponent<Collider>();
            Collider c1 = slices[1].GetComponent<Collider>();
            if (c0 != null && c1 != null)
            {
                StartCoroutine(RestoreSiblingHalfCollision(c0, c1));
            }
        }

        // Propel halves away from the cut plane with 3D depth scatter toward camera for Depth of Field
        bool flipDepthDirection = Random.value < 0.5f;
        for (int i = 0; i < slices.Length; i++)
        {
            Rigidbody slice = slices[i];
            if (fruitRigidbody != null)
            {
                slice.linearVelocity = fruitRigidbody.linearVelocity;
            }

            float sign = (i == 0) ? 1f : -1f;
            float pieceShare = (i == 0) ? topFraction : (1f - topFraction);
            float splitStrength = Mathf.Lerp(2.75f, 1.35f, pieceShare);

            bool forwardHalf = (i == 0) ? flipDepthDirection : !flipDepthDirection;
            float zImpulse = forwardHalf ? -Random.Range(2.4f, 5.2f) : Random.Range(-1.2f, 2.2f);

            Vector3 splitImpulse = worldNormal * (sign * splitStrength) + Vector3.forward * zImpulse;
            Vector3 carryImpulse = cutDir * (force * 0.42f);
            slice.AddForce(carryImpulse + splitImpulse, ForceMode.Impulse);

            // Peel halves outward around the blade cut line with 3D tumble
            Vector3 peelTorque = cutDir * (sign * Mathf.Lerp(4.4f, 2.3f, pieceShare))
                               + Vector3.forward * (sign * -1.4f)
                               + Vector3.right * Random.Range(-1.4f, 1.4f);
            slice.AddTorque(peelTorque, ForceMode.Impulse);
        }
    }

    private void FixedUpdate()
    {
        if (!wasSliced || sliced == null || !sliced.activeInHierarchy) return;

        float maxZ = DojoAtmosphere.Instance != null ? DojoAtmosphere.Instance.BackstopZ : 3.65f;
        Rigidbody[] halves = sliced.GetComponentsInChildren<Rigidbody>(true);
        for (int i = 0; i < halves.Length; i++)
        {
            Rigidbody rb = halves[i];
            if (rb == null) continue;
            Vector3 pos = rb.position;
            if (pos.z > maxZ)
            {
                pos.z = maxZ;
                rb.position = pos;
                Vector3 vel = rb.linearVelocity;
                if (vel.z > 0f)
                {
                    vel.z = -vel.z * 0.52f;
                    rb.linearVelocity = vel;
                }
            }
        }
    }

    private IEnumerator RestoreSiblingHalfCollision(Collider col0, Collider col1)
    {
        Physics.IgnoreCollision(col0, col1, true);
        yield return new WaitForSeconds(0.15f);
        if (col0 != null && col1 != null)
        {
            Physics.IgnoreCollision(col0, col1, false);
        }
    }

    /// <summary>
    /// Slices the fruit dynamically in EditMode/batchmode tests without requiring Rigidbodies or GameManager.
    /// </summary>
    public bool SliceDynamicForPreview(Vector3 worldCutDir, float normalizedOffset)
    {
        Vector3 cutDir = new Vector3(worldCutDir.x, worldCutDir.y, 0f);
        if (cutDir.sqrMagnitude < 1e-5f) cutDir = Vector3.right;
        cutDir.Normalize();

        Vector3 worldNormal = new Vector3(-cutDir.y, cutDir.x, 0f).normalized;
        float radius = GetWholeProjectedRadius(worldNormal);
        Vector3 worldPos = whole.transform.position + worldNormal * (Mathf.Clamp(normalizedOffset, -0.52f, 0.52f) * radius);

        bool ok = PerformDynamicCut(cutDir, worldPos, false, out _, out worldNormal, out _, out _);
        if (ok)
        {
            whole.SetActive(false);
            sliced.SetActive(true);
        }
        return ok;
    }

    private bool PerformDynamicCut(Vector3 cutDir, Vector3 bladeWorldPos, bool isRuntime,
        out SliceOutcome outcome, out Vector3 worldNormal, out float topFraction, out Vector3 leafWorldCenter)
    {
        outcome = SliceOutcome.Sliced;
        worldNormal = new Vector3(-cutDir.y, cutDir.x, 0f).normalized;
        topFraction = 0.5f;
        leafWorldCenter = transform.position;

        if (whole == null || sliced == null) return false;
        MeshFilter wholeFilter = whole.GetComponentInChildren<MeshFilter>(true);
        MeshRenderer wholeRenderer = wholeFilter != null ? wholeFilter.GetComponent<MeshRenderer>() : null;
        if (wholeFilter == null || wholeFilter.sharedMesh == null || wholeRenderer == null) return false;

        Mesh wholeMesh = wholeFilter.sharedMesh;
        if (!wholeMesh.isReadable) return false;

        Transform wholeT = wholeFilter.transform;
        Vector3 fruitCenter = wholeT.TransformPoint(wholeMesh.bounds.center);
        float worldRadius = GetWholeProjectedRadius(worldNormal);

        float rawOffset = Vector2.Dot(
            new Vector2(bladeWorldPos.x - fruitCenter.x, bladeWorldPos.y - fruitCenter.y),
            new Vector2(worldNormal.x, worldNormal.y)
        );

        bool leafCritCandidate = false;
        if (hasCuttableLeaf)
        {
            leafWorldCenter = wholeT.TransformPoint(leafLocalCenter);
            float worldLeafRadius = leafLocalRadius * Mathf.Max(wholeT.lossyScale.x, wholeT.lossyScale.y, wholeT.lossyScale.z);
            Vector2 blade2 = new Vector2(bladeWorldPos.x, bladeWorldPos.y);
            Vector2 dir2 = new Vector2(cutDir.x, cutDir.y);
            Vector2 leaf2 = new Vector2(leafWorldCenter.x, leafWorldCenter.y);

            float tAlongLine = Vector2.Dot(leaf2 - blade2, dir2);
            Vector2 closestToLeaf = blade2 + dir2 * tAlongLine;
            float distBladeLineToLeaf = Vector2.Distance(closestToLeaf, leaf2);

            float leafOffsetAlongNormal = Vector2.Dot(
                new Vector2(leafWorldCenter.x - fruitCenter.x, leafWorldCenter.y - fruitCenter.y),
                new Vector2(worldNormal.x, worldNormal.y)
            );

            bool sameSideAsLeaf = Mathf.Abs(leafOffsetAlongNormal) < (worldLeafRadius * 0.45f)
                || (Mathf.Sign(rawOffset) == Mathf.Sign(leafOffsetAlongNormal) && Mathf.Abs(rawOffset) >= Mathf.Abs(leafOffsetAlongNormal) * 0.65f);
            bool farFromBodyCenter = Mathf.Abs(rawOffset) >= worldRadius * 0.58f;

            if (distBladeLineToLeaf <= Mathf.Clamp(worldLeafRadius * 0.60f, 0.14f, 0.28f)
                && sameSideAsLeaf
                && farFromBodyCenter)
            {
                leafCritCandidate = true;
            }
        }

        Vector3 worldPlanePoint = fruitCenter + worldNormal * rawOffset;
        Vector3 localNormal = wholeT.InverseTransformDirection(worldNormal).normalized;
        Vector3 localPoint = wholeT.InverseTransformPoint(worldPlanePoint);

        MeshSlicer.Slice(wholeMesh, localNormal, localPoint, out Mesh topMesh, out Mesh bottomMesh);

        int origSkinSubmeshes = wholeMesh.subMeshCount;
        float topArea = ComputeSkinSurfaceArea(topMesh, origSkinSubmeshes);
        float botArea = ComputeSkinSurfaceArea(bottomMesh, origSkinSubmeshes);
        float totalArea = Mathf.Max(1e-5f, topArea + botArea);
        float minAreaFraction = Mathf.Min(topArea, botArea) / totalArea;

        // Trigger Leaf Critical only when cleanly clipping the outer leaf tip (< 12% body area)
        if (leafCritCandidate && (topMesh.triangles.Length == 0 || bottomMesh.triangles.Length == 0 || minAreaFraction < 0.12f))
        {
            DestroyGeneratedMesh(topMesh, isRuntime);
            DestroyGeneratedMesh(bottomMesh, isRuntime);

            Vector3 neckWorld = Vector3.Lerp(fruitCenter, leafWorldCenter, 0.70f);
            Vector3 neckLocal = wholeT.InverseTransformPoint(neckWorld);
            MeshSlicer.Slice(wholeMesh, localNormal, neckLocal, out topMesh, out bottomMesh);

            if (topMesh.triangles.Length == 0 || bottomMesh.triangles.Length == 0)
            {
                DestroyGeneratedMesh(topMesh, isRuntime);
                DestroyGeneratedMesh(bottomMesh, isRuntime);
                outcome = SliceOutcome.Grazed;
                return false;
            }

            outcome = SliceOutcome.LeafCritical;
            topArea = ComputeSkinSurfaceArea(topMesh, origSkinSubmeshes);
            botArea = ComputeSkinSurfaceArea(bottomMesh, origSkinSubmeshes);
            totalArea = Mathf.Max(1e-5f, topArea + botArea);
        }
        else if (topMesh.triangles.Length == 0 || bottomMesh.triangles.Length == 0 || minAreaFraction < 0.20f)
        {
            // Under 20% slice area without hitting a leaf -> graze deflection, do not count as cut!
            DestroyGeneratedMesh(topMesh, isRuntime);
            DestroyGeneratedMesh(bottomMesh, isRuntime);
            outcome = SliceOutcome.Grazed;
            return false;
        }
        else
        {
            outcome = SliceOutcome.Sliced;
        }

        StylizedMeshUtility.BakeSmoothOutlineNormals(topMesh);
        StylizedMeshUtility.BakeSmoothOutlineNormals(bottomMesh);
        runtimeGeneratedMeshes.Add(topMesh);
        runtimeGeneratedMeshes.Add(bottomMesh);

        topFraction = Mathf.Clamp(topArea / totalArea, 0.08f, 0.92f);

        Material[] baseMats = wholeRenderer.sharedMaterials;
        Material capMat = cachedInsideMaterial != null
            ? cachedInsideMaterial
            : (baseMats.Length > 0 ? baseMats[0] : null);
        Material[] halfMats = new Material[baseMats.Length + 1];
        for (int i = 0; i < baseMats.Length; i++) halfMats[i] = baseMats[i];
        halfMats[baseMats.Length] = capMat;

        // Preserve exact 3D pose of the whole fruit so cuts never snap or rotate unexpectedly
        sliced.transform.position = wholeT.position;
        sliced.transform.rotation = wholeT.rotation;

        Rigidbody[] halves = sliced.GetComponentsInChildren<Rigidbody>(true);
        for (int h = 0; h < halves.Length && h < 2; h++)
        {
            bool isTop = (h == 0);
            Mesh halfMesh = isTop ? topMesh : bottomMesh;
            halves[h].transform.localPosition = Vector3.zero;
            halves[h].transform.localRotation = Quaternion.identity;
            ApplyMeshAndMaterials(halves[h].gameObject, halfMesh, halfMats);

            BoxCollider box = halves[h].GetComponent<BoxCollider>();
            if (box != null)
            {
                Bounds b = halfMesh.bounds;
                box.center = b.center;
                box.size = Vector3.Max(b.size * 1.04f, new Vector3(0.28f, 0.28f, 0.28f));
                box.isTrigger = false;
                if (bouncyMaterialCache != null) box.sharedMaterial = bouncyMaterialCache;
            }
        }

        return true;
    }

    private static void DestroyGeneratedMesh(Mesh m, bool isRuntime)
    {
        if (m == null) return;
        if (isRuntime) Destroy(m);
        else DestroyImmediate(m);
    }

    private static float ComputeSkinSurfaceArea(Mesh m, int skinSubmeshCount)
    {
        if (m == null || m.vertexCount == 0) return 0f;
        Vector3[] verts = m.vertices;
        float area = 0f;
        int limit = Mathf.Min(skinSubmeshCount, m.subMeshCount);
        for (int s = 0; s < limit; s++)
        {
            int[] tris = m.GetTriangles(s);
            for (int i = 0; i + 2 < tris.Length; i += 3)
            {
                Vector3 a = verts[tris[i]];
                Vector3 b = verts[tris[i + 1]];
                Vector3 c = verts[tris[i + 2]];
                area += Vector3.Cross(b - a, c - a).magnitude * 0.5f;
            }
        }
        return area;
    }

    private void SpawnSlashFlash(Vector3 worldPos, Vector3 cutDir, Color tint, float scaleMult)
    {
        if (cachedFlashMaterial == null)
        {
            if (cachedFlashShader == null)
            {
                cachedFlashShader = Shader.Find("Sprites/Default") ?? Shader.Find("Unlit/Color");
            }
            if (cachedFlashShader == null) return;
            cachedFlashMaterial = new Material(cachedFlashShader)
            {
                name = "SlashFlash_SharedRuntime",
                hideFlags = HideFlags.HideAndDontSave
            };
        }

        if (cachedQuadMesh == null)
        {
            GameObject tmp = GameObject.CreatePrimitive(PrimitiveType.Quad);
            cachedQuadMesh = tmp.GetComponent<MeshFilter>().sharedMesh;
            Destroy(tmp);
        }

        var flashGo = new GameObject("SlashFlashVFX");
        flashGo.transform.position = worldPos + Vector3.back * 0.65f;
        float angle = Mathf.Atan2(cutDir.y, cutDir.x) * Mathf.Rad2Deg;
        flashGo.transform.rotation = Quaternion.Euler(0f, 0f, angle);
        flashGo.transform.localScale = new Vector3(3.6f * scaleMult, 0.24f * scaleMult, 1f);

        MeshFilter mf = flashGo.AddComponent<MeshFilter>();
        mf.sharedMesh = cachedQuadMesh;

        MeshRenderer mr = flashGo.AddComponent<MeshRenderer>();
        mr.sharedMaterial = cachedFlashMaterial;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;

        SlashFlashFade fade = flashGo.AddComponent<SlashFlashFade>();
        fade.Initialize(mr, new Color(tint.r, tint.g, tint.b, 0.95f), flashGo.transform.localScale, 0.18f);
    }

    private void SpawnGrazeSpark(Vector3 worldPos, Vector3 cutDir)
    {
        SpawnSlashFlash(worldPos, cutDir, new Color(0.85f, 0.88f, 0.94f, 0.65f), 0.45f);
    }

    private sealed class SlashFlashFade : MonoBehaviour
    {
        private MeshRenderer mr;
        private MaterialPropertyBlock propBlock;
        private Vector3 startScale;
        private Color baseColor;
        private float duration;
        private float elapsed;

        public void Initialize(MeshRenderer renderer, Color color, Vector3 initialScale, float life)
        {
            mr = renderer;
            propBlock = new MaterialPropertyBlock();
            startScale = initialScale;
            baseColor = color;
            duration = life;
            ApplyColor(baseColor);
        }

        private void ApplyColor(Color c)
        {
            if (mr == null) return;
            mr.GetPropertyBlock(propBlock);
            propBlock.SetColor(FlashColorId, c);
            mr.SetPropertyBlock(propBlock);
        }

        private void Update()
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);

            transform.localScale = new Vector3(
                startScale.x * Mathf.Lerp(0.85f, 1.35f, t),
                startScale.y * Mathf.Lerp(1.0f, 0.05f, t),
                1f
            );

            Color c = baseColor;
            c.a = Mathf.Lerp(baseColor.a, 0f, t);
            ApplyColor(c);

            if (elapsed >= duration)
            {
                Destroy(gameObject);
            }
        }
    }

    private float GetWholeProjectedRadius(Vector3 worldNormal)
    {
        if (whole == null) return 1f;
        MeshFilter mf = whole.GetComponentInChildren<MeshFilter>(true);
        if (mf == null || mf.sharedMesh == null) return 1f;

        Vector3 ext = mf.sharedMesh.bounds.extents;
        Vector3 localN = mf.transform.InverseTransformDirection(worldNormal);
        Vector3 worldExt = Vector3.Scale(ext, mf.transform.lossyScale);
        float r = Mathf.Abs(localN.x) * worldExt.x + Mathf.Abs(localN.y) * worldExt.y + Mathf.Abs(localN.z) * worldExt.z;
        return Mathf.Max(0.25f, r);
    }

    private void OnTriggerEnter(Collider other)
    {
        TryHandleBladeTrigger(other);
    }

    private void OnTriggerStay(Collider other)
    {
        TryHandleBladeTrigger(other);
    }

    private void TryHandleBladeTrigger(Collider other)
    {
        if (wasSliced || !other.CompareTag("Player")) return;
        Blade blade = other.GetComponent<Blade>();
        if (blade == null || !blade.slicing) return;

        Vector2 a = new Vector2(blade.previousPosition.x, blade.previousPosition.y);
        Vector2 b = new Vector2(blade.transform.position.x, blade.transform.position.y);
        Vector2 c = GetWorldCenter2D();
        Vector2 ab = b - a;
        float lenSq = Vector2.Dot(ab, ab);
        Vector2 hitPos2D = lenSq > 1e-6f ? a + ab * Mathf.Clamp01(Vector2.Dot(c - a, ab) / lenSq) : b;

        Slice(blade.direction, new Vector3(hitPos2D.x, hitPos2D.y, 0f), blade.sliceForce, blade.playerId, blade);
    }
}
