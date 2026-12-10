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
    public bool slicing { get; private set; }
    [SerializeField] private Material trailMaterial;

    private void Awake()
    {

        mainCamera = Camera.main;
        sliceCollider = GetComponent<Collider>();
        sliceTrail = GetComponentInChildren<TrailRenderer>();
        if (sliceTrail != null)
        {
            if (trailMaterial != null)
            {
                sliceTrail.sharedMaterial = trailMaterial;
            }

            sliceTrail.time = 0.16f;
            sliceTrail.widthMultiplier = 0.58f;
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

    public void InitializePlayer(string id, Color trailColor)
    {
        playerId = id;
        if (sliceTrail != null)
        {
            sliceTrail.startColor = trailColor;
            sliceTrail.endColor = new Color(trailColor.r, trailColor.g, trailColor.b, 0f);
        }

        // Create a visible cursor dot so the player always sees where their sword is pointing
        GameObject marker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        marker.name = "SwordCursor";
        Destroy(marker.GetComponent<Collider>());
        marker.transform.SetParent(transform, false);
        marker.transform.localScale = Vector3.one * 0.35f;

        Renderer r = marker.GetComponent<Renderer>();
        if (r != null)
        {
            r.material.color = trailColor;
        }

        MoveToNormalized(new Vector2(0.5f, 0.5f));
    }

    public void MoveToNormalized(Vector2 normalizedPos)
    {
        Vector3 screenPos = new Vector3(normalizedPos.x * Screen.width, normalizedPos.y * Screen.height, 0f);
        Vector3 position = mainCamera.ScreenToWorldPoint(screenPos);
        position.z = 0f;
        transform.position = position;
    }

    public void BeginNormalizedSlice(Vector2 normalizedPos)
    {
        Vector3 screenPos = new Vector3(normalizedPos.x * Screen.width, normalizedPos.y * Screen.height, 0f);
        Vector3 position = mainCamera.ScreenToWorldPoint(screenPos);
        position.z = 0f;
        transform.position = position;

        slicing = true;
        sliceCollider.enabled = true;
        sliceTrail.enabled = true;
        sliceTrail.Clear();
    }

    public void UpdateNormalizedSlice(Vector2 normalizedPos)
    {
        if (!slicing) return;

        Vector3 screenPos = new Vector3(normalizedPos.x * Screen.width, normalizedPos.y * Screen.height, 0f);
        Vector3 newPosition = mainCamera.ScreenToWorldPoint(screenPos);
        newPosition.z = 0f;
        direction = newPosition - transform.position;

        float velocity = direction.magnitude / Time.deltaTime;
        sliceCollider.enabled = velocity > minSliceVelocity;

        transform.position = newPosition;
    }

    public void EndNormalizedSlice()
    {
        StopSlice();
    }

    private void StartSlice()
    {
        Vector3 position = mainCamera.ScreenToWorldPoint(Input.mousePosition);
        position.z = 0f;
        transform.position = position;

        slicing = true;
        sliceCollider.enabled = true;
        sliceTrail.enabled = true;
        sliceTrail.Clear();
    }

    private void StopSlice()
    {
        slicing = false;
        sliceCollider.enabled = false;
        sliceTrail.enabled = false;
    }

    private void ContinueSlice()
    {
        Vector3 newPosition = mainCamera.ScreenToWorldPoint(Input.mousePosition);
        newPosition.z = 0f;
        direction = newPosition - transform.position;

        float velocity = direction.magnitude / Time.deltaTime;
        sliceCollider.enabled = velocity > minSliceVelocity;

        transform.position = newPosition;
    }

}
