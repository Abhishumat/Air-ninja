using System.Collections.Generic;
using UnityEngine;

public class Bomb : MonoBehaviour
{
    public static readonly List<Bomb> ActiveBombs = new List<Bomb>();

    private bool triggered;
    private Collider bombCollider;

    private void Awake()
    {
        bombCollider = GetComponent<Collider>();
        Rigidbody rb = GetComponent<Rigidbody>();
        if (rb != null)
        {
            rb.constraints |= RigidbodyConstraints.FreezePositionZ;
            rb.collisionDetectionMode = CollisionDetectionMode.Continuous;
        }
    }

    private void OnEnable()
    {
        triggered = false;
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
        if (other.CompareTag("Player"))
        {
            Blade blade = other.GetComponent<Blade>();
            TriggerExplosion(blade != null ? blade.playerId : "local");
        }
    }
}
