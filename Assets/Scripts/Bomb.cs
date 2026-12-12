using System.Collections.Generic;
using UnityEngine;

public class Bomb : MonoBehaviour
{
    public static readonly List<Bomb> ActiveBombs = new List<Bomb>();

    private bool triggered;
    private Collider bombCollider;
    private PhysicsMaterial bouncyMaterial;

    private void Awake()
    {
        bombCollider = GetComponent<Collider>();
        if (bombCollider != null)
        {
            bombCollider.isTrigger = true;
        }

        Rigidbody rb = GetComponent<Rigidbody>();
        if (rb != null)
        {
            rb.constraints |= RigidbodyConstraints.FreezePositionZ;
            rb.collisionDetectionMode = CollisionDetectionMode.Continuous;
        }

        EnsureSolidBodyCollider();
    }

    private void Start()
    {
        EnsureSolidBodyCollider();
    }

    private void EnsureSolidBodyCollider()
    {
        if (bouncyMaterial == null)
        {
            bouncyMaterial = new PhysicsMaterial("BombBouncy")
            {
                bounciness = 0.58f,
                dynamicFriction = 0.15f,
                staticFriction = 0.15f,
                bounceCombine = PhysicsMaterialCombine.Maximum
            };
        }

        Transform body = transform.Find("Sphere");
        if (body == null) return;

        SphereCollider solidCol = body.GetComponent<SphereCollider>();
        if (solidCol == null)
        {
            solidCol = body.gameObject.AddComponent<SphereCollider>();
        }
        solidCol.isTrigger = false;
        solidCol.sharedMaterial = bouncyMaterial;

        MeshFilter mf = body.GetComponent<MeshFilter>();
        if (mf != null && mf.sharedMesh != null)
        {
            Bounds b = mf.sharedMesh.bounds;
            solidCol.center = b.center;
            float maxExt = Mathf.Max(b.extents.x, b.extents.y, b.extents.z);
            solidCol.radius = Mathf.Clamp(maxExt * 0.98f, 0.45f, 1.05f);
        }
        else
        {
            solidCol.center = Vector3.zero;
            solidCol.radius = 0.98f;
        }
    }

    private void OnEnable()
    {
        triggered = false;
        if (bombCollider != null) bombCollider.enabled = true;
        if (!ActiveBombs.Contains(this)) ActiveBombs.Add(this);
    }

    private void OnDisable()
    {
        ActiveBombs.Remove(this);
    }

    public float GetHitRadius()
    {
        if (bombCollider is SphereCollider sc)
        {
            return sc.radius * Mathf.Max(transform.lossyScale.x, transform.lossyScale.y);
        }
        return 0.85f * Mathf.Max(transform.lossyScale.x, transform.lossyScale.y);
    }

    public void TriggerExplosion(string offenderPlayerId)
    {
        if (triggered) return;
        triggered = true;
        if (bombCollider != null) bombCollider.enabled = false;
        GameManager.Instance?.Explode(offenderPlayerId);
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
        if (triggered || !other.CompareTag("Player")) return;
        Blade blade = other.GetComponent<Blade>();
        if (blade == null || !blade.slicing) return;
        TriggerExplosion(blade.playerId);
    }
}
