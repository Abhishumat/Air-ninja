using UnityEngine;

public class Blade : MonoBehaviour
{
    public float sliceForce = 5f;
    public float minSliceVelocity = 0.01f;
    public bool useMouseInput = true;

    private Camera mainCamera;
    private Collider sliceCollider;
    private TrailRenderer sliceTrail;

    public string playerId { get; private set; } = "local";
    public Vector3 direction { get; private set; }
    public Vector3 previousPosition { get; private set; }
    public bool slicing { get; private set; }
    [SerializeField] private Material trailMaterial;

    private int strokeComboCount;
    private float lastComboHitTime;
    private Vector3 lastComboHitWorldPos;
    private const float ComboWindowSeconds = 0.32f;

    private Material trailRuntimeMaterial;
    private Material swordCursorMaterial;
    private Color baseTrailColor = new Color(0.80f, 0.96f, 1.00f, 1.00f);
    private float smoothedSpeed;
    private const float BaseTrailWidth = 0.72f;
    private const float MaxFastTrailWidth = 1.12f;
    private static readonly int TrailColorId = Shader.PropertyToID("_Color");
    private static readonly int TrailIntensityId = Shader.PropertyToID("_Intensity");

    private void Awake()
    {
        mainCamera = Camera.main;
        sliceCollider = GetComponent<Collider>();
        sliceTrail = GetComponentInChildren<TrailRenderer>();
        if (sliceTrail != null)
        {
            Material sourceMat = trailMaterial != null ? trailMaterial : sliceTrail.sharedMaterial;
            if (sourceMat != null)
            {
                trailRuntimeMaterial = new Material(sourceMat);
                if (trailRuntimeMaterial.HasProperty(TrailColorId))
                {
                    baseTrailColor = trailRuntimeMaterial.GetColor(TrailColorId);
                }
                sliceTrail.sharedMaterial = trailRuntimeMaterial;
            }

            sliceTrail.time = 0.19f;
            sliceTrail.minVertexDistance = 0.06f;
            sliceTrail.numCornerVertices = 6;
            sliceTrail.numCapVertices = 6;
            sliceTrail.widthMultiplier = BaseTrailWidth;
            sliceTrail.widthCurve = new AnimationCurve(
                new Keyframe(0.00f, 0.90f),
                new Keyframe(0.18f, 1.00f),
                new Keyframe(0.55f, 0.56f),
                new Keyframe(1.00f, 0.00f)
            );
        }
        if (mainCamera == null)
        {
            Debug.LogError("Main Camera not found.", this);
        }

        if (sliceCollider == null)
        {
            Debug.LogError("Blade requires a Collider.", this);
        }

        if (sliceTrail == null)
        {
            Debug.LogError("Blade requires a TrailRenderer.", this);
        }
    }


    private void OnEnable()
    {
        StopSlice();
    }

    private void OnDisable()
    {
        StopSlice();
    }

    private void Update()
    {
        if (!useMouseInput)
        {
            return;
        }

        if (Input.GetMouseButtonDown(0))
        {
            StartSlice();
        }
        else if (Input.GetMouseButtonUp(0))
        {
            StopSlice();
        }
        else if (slicing)
        {
            ContinueSlice();
        }
    }

    private void OnDestroy()
    {
        if (trailRuntimeMaterial != null)
        {
            if (Application.isPlaying) Destroy(trailRuntimeMaterial);
            else DestroyImmediate(trailRuntimeMaterial);
            trailRuntimeMaterial = null;
        }
        if (swordCursorMaterial != null)
        {
            if (Application.isPlaying) Destroy(swordCursorMaterial);
            else DestroyImmediate(swordCursorMaterial);
            swordCursorMaterial = null;
        }
    }

    private void LateUpdate()
    {
        if (slicing)
        {
            // Gently decay speed glow between frames when pointer pauses
            smoothedSpeed = Mathf.Lerp(smoothedSpeed, 0f, Mathf.Clamp01(Time.unscaledDeltaTime * 8f));
            ApplySpeedTrailGlow();
        }

        if (strokeComboCount > 0 && (Time.time - lastComboHitTime) >= ComboWindowSeconds)
        {
            FlushCombo();
        }
    }

    private void UpdateTrailSpeedGlow(float instantSpeed)
    {
        smoothedSpeed = Mathf.Max(smoothedSpeed, instantSpeed);
        smoothedSpeed = Mathf.Lerp(smoothedSpeed, instantSpeed, Mathf.Clamp01(Time.unscaledDeltaTime * 22f));
        ApplySpeedTrailGlow();
    }

    private void ApplySpeedTrailGlow()
    {
        if (sliceTrail == null) return;
        float speedFactor = Mathf.Clamp01((smoothedSpeed - 8f) / 38f);
        sliceTrail.widthMultiplier = Mathf.Lerp(BaseTrailWidth, MaxFastTrailWidth, speedFactor);

        if (trailRuntimeMaterial != null)
        {
            if (trailRuntimeMaterial.HasProperty(TrailIntensityId))
            {
                trailRuntimeMaterial.SetFloat(TrailIntensityId, Mathf.Lerp(1.85f, 4.60f, speedFactor));
            }
            if (trailRuntimeMaterial.HasProperty(TrailColorId))
            {
                trailRuntimeMaterial.SetColor(TrailColorId, Color.Lerp(baseTrailColor, Color.white, speedFactor * 0.55f));
            }
        }
    }

    public void RegisterSuccessfulSlice(Vector3 worldPos)
    {
        if (Time.time - lastComboHitTime > ComboWindowSeconds)
        {
            FlushCombo();
        }

        strokeComboCount++;
        lastComboHitTime = Time.time;
        lastComboHitWorldPos = worldPos;
    }

    private void FlushCombo()
    {
        int count = strokeComboCount;
        Vector3 popupPos = lastComboHitWorldPos;
        strokeComboCount = 0;

        if (count >= 3 && GameManager.Instance != null)
        {
            GameManager.Instance.AwardCombo(count, popupPos, playerId);
        }
    }

    private void PerformSweptSliceCheck(Vector3 segStart, Vector3 segEnd)
    {
        Vector3 move = segEnd - segStart;
        move.z = 0f;
        if (move.sqrMagnitude < 1e-6f) return;

        // Check active fruits via swept XY segment so fast swipes and rim-to-center cuts never tunnel or get stuck
        for (int i = Fruit.ActiveFruits.Count - 1; i >= 0; i--)
        {
            Fruit f = Fruit.ActiveFruits[i];
            if (f == null || f.WasSliced) continue;

            Vector2 a = new Vector2(segStart.x, segStart.y);
            Vector2 b = new Vector2(segEnd.x, segEnd.y);
            Vector2 c = f.GetWorldCenter2D();

            Vector2 ab = b - a;
            float abLenSq = Vector2.Dot(ab, ab);
            float t = abLenSq > 1e-6f ? Mathf.Clamp01(Vector2.Dot(c - a, ab) / abLenSq) : 0f;
            Vector2 closest = a + ab * t;
            float hitRadius = f.GetTriggerHitRadius() + 0.32f;

            if ((closest - c).sqrMagnitude <= hitRadius * hitRadius)
            {
                f.SliceFromBlade(move, new Vector3(closest.x, closest.y, 0f), sliceForce, playerId, this);
            }
        }

        // Check active bombs via same swept XY segment
        for (int i = Bomb.ActiveBombs.Count - 1; i >= 0; i--)
        {
            Bomb bomb = Bomb.ActiveBombs[i];
            if (bomb == null) continue;

            Vector2 a = new Vector2(segStart.x, segStart.y);
            Vector2 b = new Vector2(segEnd.x, segEnd.y);
            Vector3 bp = bomb.transform.position;
            Vector2 c = new Vector2(bp.x, bp.y);

            Vector2 ab = b - a;
            float abLenSq = Vector2.Dot(ab, ab);
            float t = abLenSq > 1e-6f ? Mathf.Clamp01(Vector2.Dot(c - a, ab) / abLenSq) : 0f;
            Vector2 closest = a + ab * t;
            float hitRadius = bomb.GetHitRadius() + 0.25f;

            if ((closest - c).sqrMagnitude <= hitRadius * hitRadius)
            {
                bomb.TriggerExplosion(playerId);
            }
        }
    }

    public void InitializePlayer(string id, Color trailColor)
    {
        playerId = id;
        baseTrailColor = Color.Lerp(trailColor, Color.white, 0.25f);
        if (sliceTrail != null)
        {
            sliceTrail.startColor = trailColor;
            sliceTrail.endColor = new Color(trailColor.r, trailColor.g, trailColor.b, 0f);
        }
        ApplySpeedTrailGlow();

        // Create a visible cursor dot so the player always sees where their sword is pointing
        GameObject marker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        marker.name = "SwordCursor";
        Destroy(marker.GetComponent<Collider>());
        marker.transform.SetParent(transform, false);
        marker.transform.localScale = Vector3.one * 0.35f;

        Renderer r = marker.GetComponent<Renderer>();
        if (r != null)
        {
            swordCursorMaterial = new Material(r.sharedMaterial);
            swordCursorMaterial.color = trailColor;
            r.sharedMaterial = swordCursorMaterial;
        }

        MoveToNormalized(new Vector2(0.5f, 0.5f));
    }

    public void MoveToNormalized(Vector2 normalizedPos)
    {
        Vector3 screenPos = new Vector3(normalizedPos.x * Screen.width, normalizedPos.y * Screen.height, 0f);
        transform.position = ScreenToPlayPlane(screenPos);
    }

    public void BeginNormalizedSlice(Vector2 normalizedPos)
    {
        Vector3 screenPos = new Vector3(normalizedPos.x * Screen.width, normalizedPos.y * Screen.height, 0f);
        transform.position = ScreenToPlayPlane(screenPos);
        previousPosition = transform.position;

        strokeComboCount = 0;
        slicing = true;
        sliceCollider.enabled = true;
        sliceTrail.enabled = true;
        sliceTrail.Clear();
    }

    public void UpdateNormalizedSlice(Vector2 normalizedPos)
    {
        if (!slicing) return;

        Vector3 screenPos = new Vector3(normalizedPos.x * Screen.width, normalizedPos.y * Screen.height, 0f);
        Vector3 newPosition = ScreenToPlayPlane(screenPos);
        Vector3 prev = transform.position;
        previousPosition = prev;
        direction = newPosition - prev;

        float dt = Mathf.Max(Time.deltaTime, 0.0001f);
        float velocity = direction.magnitude / dt;
        bool activeMove = velocity > minSliceVelocity || direction.sqrMagnitude > 0.0001f;
        sliceCollider.enabled = activeMove;

        transform.position = newPosition;
        UpdateTrailSpeedGlow(velocity);
        if (activeMove)
        {
            PerformSweptSliceCheck(prev, newPosition);
        }
    }

    public void EndNormalizedSlice()
    {
        StopSlice();
    }

    private void StartSlice()
    {
        transform.position = ScreenToPlayPlane(Input.mousePosition);
        previousPosition = transform.position;
        smoothedSpeed = 0f;

        strokeComboCount = 0;
        slicing = true;
        sliceCollider.enabled = true;
        sliceTrail.enabled = true;
        sliceTrail.Clear();
        ApplySpeedTrailGlow();
    }

    private void StopSlice()
    {
        FlushCombo();
        smoothedSpeed = 0f;
        slicing = false;
        sliceCollider.enabled = false;
        sliceTrail.enabled = false;
    }

    private void ContinueSlice()
    {
        Vector3 newPosition = ScreenToPlayPlane(Input.mousePosition);
        Vector3 prev = transform.position;
        previousPosition = prev;
        direction = newPosition - prev;

        float dt = Mathf.Max(Time.deltaTime, 0.0001f);
        float velocity = direction.magnitude / dt;
        bool activeMove = velocity > minSliceVelocity || direction.sqrMagnitude > 0.0001f;
        sliceCollider.enabled = activeMove;

        transform.position = newPosition;
        UpdateTrailSpeedGlow(velocity);
        if (activeMove)
        {
            PerformSweptSliceCheck(prev, newPosition);
        }
    }

    private Vector3 ScreenToPlayPlane(Vector3 screenPos)
    {
        if (mainCamera == null) return Vector3.zero;
        if (mainCamera.orthographic)
        {
            Vector3 p = mainCamera.ScreenToWorldPoint(screenPos);
            p.z = 0f;
            return p;
        }

        Ray ray = mainCamera.ScreenPointToRay(screenPos);
        if (Mathf.Abs(ray.direction.z) > 0.0001f)
        {
            float t = -ray.origin.z / ray.direction.z;
            Vector3 hit = ray.origin + ray.direction * t;
            hit.z = 0f;
            return hit;
        }

        screenPos.z = Mathf.Abs(mainCamera.transform.position.z);
        Vector3 fallback = mainCamera.ScreenToWorldPoint(screenPos);
        fallback.z = 0f;
        return fallback;
    }

}
