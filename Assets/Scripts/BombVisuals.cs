using UnityEngine;

public class BombVisuals : MonoBehaviour
{
    [SerializeField] private Material sparkMaterial;

    private void Awake()
    {
        // Replace UV-less FBX sphere mesh with UV-mapped sphere mesh so cast-iron & red emblem render crisply
        Mesh sphereMesh = FruitMeshFactory.GetMeshes(FruitKind.BombSphere).whole;
        Transform sphere = transform.Find("Sphere");
        if (sphere != null)
        {
            MeshFilter mf = sphere.GetComponent<MeshFilter>();
            if (mf != null)
            {
                mf.sharedMesh = sphereMesh;
            }
        }

        SetupFuseSparks();
    }

    private void SetupFuseSparks()
    {
        var sparkGo = new GameObject("FuseSparks");
        sparkGo.transform.SetParent(transform, false);
        sparkGo.transform.localPosition = new Vector3(0f, 1.48f, 0f);

        var ps = sparkGo.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.loop = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.18f, 0.38f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(2.2f, 4.8f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.10f, 0.24f);
        main.gravityModifier = 0.6f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startColor = new ParticleSystem.MinMaxGradient(
            new Color(1f, 0.88f, 0.25f, 1f),
            new Color(1f, 0.35f, 0.05f, 1f)
        );

        var emission = ps.emission;
        emission.rateOverTime = 45f;

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 0.08f;

        var sizeOverLife = ps.sizeOverLifetime;
        sizeOverLife.enabled = true;
        sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0f));

        var psr = sparkGo.GetComponent<ParticleSystemRenderer>();
        psr.renderMode = ParticleSystemRenderMode.Billboard;
        if (sparkMaterial != null)
        {
            psr.sharedMaterial = sparkMaterial;
        }
    }
}
