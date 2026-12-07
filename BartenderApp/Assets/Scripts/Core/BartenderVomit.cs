using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A puddle left by a sick customer. Mop it up (BartenderMop) for bonus points, or throw the culprit out.
/// While it stays dirty it keeps costing the player points.
/// </summary>
[DisallowMultipleComponent]
public sealed class BartenderVomit : MonoBehaviour
{
    public const float PenaltyInterval = 25f;   // seconds between "dirty floor" penalties
    public const int CleanBonus = 25;

    static readonly List<BartenderVomit> active = new List<BartenderVomit>();
    public static IReadOnlyList<BartenderVomit> Active => active;

    Vector3 baseScale;
    float dirt = 1f;
    float penaltyTimer;
    float fadeTimer = -1f;
    bool abandoned;

    public float Dirt => dirt;

    const float GrowSeconds = 1.6f;
    float grow;   // 0..1 while the puddle spreads out

    /// <summary>
    /// A puddle at `position`: a few overlapping wet blobs (irregular shape) that spread out over GrowSeconds.
    /// With `mouth`, a stream of particles falls from it onto the puddle while it forms.
    /// </summary>
    public static BartenderVomit Spawn(Vector3 position, Transform mouth = null)
    {
        var root = new GameObject("Vomito");
        root.transform.position = new Vector3(position.x, 0.012f, position.z);

        var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        var blobs = new[] { new Vector4(0f, 0f, 0.50f, 0.42f), new Vector4(0.20f, 0.10f, 0.26f, 0.22f), new Vector4(-0.18f, -0.08f, 0.24f, 0.28f), new Vector4(0.05f, -0.22f, 0.18f, 0.16f) };
        for (int i = 0; i < blobs.Length; i++)
        {
            var blob = BartenderPrimitives.Create(PrimitiveType.Cylinder);
            blob.name = "Mancha " + (i + 1);
            Destroy(blob.GetComponent<Collider>());
            blob.transform.SetParent(root.transform, false);
            blob.transform.localPosition = new Vector3(blobs[i].x, i * 0.0015f, blobs[i].y);
            blob.transform.localRotation = Quaternion.Euler(0f, Random.Range(0f, 180f), 0f);
            blob.transform.localScale = new Vector3(blobs[i].z, 0.004f, blobs[i].w);
            var color = Color.Lerp(new Color(0.55f, 0.58f, 0.16f), new Color(0.45f, 0.38f, 0.12f), i * 0.3f);
            var mat = new Material(shader) { color = color };
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.85f);   // wet shine
            blob.GetComponent<Renderer>().sharedMaterial = mat;
        }

        var vomit = root.AddComponent<BartenderVomit>();
        if (mouth != null) vomit.PourFrom(mouth);
        return vomit;
    }

    // A short stream of chunky particles from the mouth down to the puddle.
    void PourFrom(Transform mouth)
    {
        var go = new GameObject("Chorro");
        go.transform.SetParent(mouth, false);
        go.transform.localPosition = Vector3.zero;
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.duration = 1.3f;
        main.loop = false;
        main.startLifetime = 0.7f;
        main.startSpeed = 1.6f;
        main.startSize = new ParticleSystem.MinMaxCurve(0.025f, 0.05f);
        main.startColor = new Color(0.58f, 0.6f, 0.18f);
        main.gravityModifier = 1.2f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        var emission = ps.emission;
        emission.rateOverTime = 70f;
        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 12f;
        shape.radius = 0.02f;
        // Aim the cone from the mouth towards the puddle.
        Vector3 to = transform.position - mouth.position;
        go.transform.rotation = Quaternion.LookRotation(Vector3.Lerp(to.normalized, Vector3.ProjectOnPlane(to, Vector3.up).normalized, 0.4f));
        var renderer = go.GetComponent<ParticleSystemRenderer>();
        var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Sprites/Default");
        if (shader != null) renderer.sharedMaterial = new Material(shader) { color = new Color(0.58f, 0.6f, 0.18f) };
        ps.Play();
        Destroy(go, 2.5f);
    }

    void OnEnable()
    {
        baseScale = transform.localScale;
        active.Add(this);
        ApplyScale();
    }

    // Size = how far it has spread × how much is left after mopping.
    void ApplyScale()
    {
        float spread = Mathf.Lerp(0.15f, 1f, Mathf.SmoothStep(0f, 1f, grow));
        float left = Mathf.Lerp(0.3f, 1f, dirt);
        transform.localScale = new Vector3(baseScale.x * spread * left, baseScale.y, baseScale.z * spread * left);
    }

    void OnDisable() => active.Remove(this);

    void Update()
    {
        var game = BartenderGameManager.Instance;
        if (grow < 1f)
        {
            grow = Mathf.Min(1f, grow + Time.deltaTime / GrowSeconds);
            ApplyScale();
        }

        if (fadeTimer >= 0f)
        {
            fadeTimer -= Time.deltaTime;
            if (fadeTimer <= 0f) Destroy(gameObject);
            return;
        }

        if (abandoned || game == null || game.State != BartenderGameState.Playing) return;
        penaltyTimer += Time.deltaTime;
        if (penaltyTimer >= PenaltyInterval)
        {
            penaltyTimer = 0f;
            game.RegisterMistake("¡Hay vómito sin limpiar!");
        }
    }

    /// <summary>The culprit was thrown out: the puddle stops costing points and dries up on its own.</summary>
    public void Abandon()
    {
        abandoned = true;
        if (fadeTimer < 0f) fadeTimer = 8f;
    }

    /// <summary>Called by the mop while it rubs the puddle. Removes it when it reaches zero.</summary>
    public void Clean(float amount)
    {
        if (dirt <= 0f) return;
        dirt = Mathf.Max(0f, dirt - amount);
        ApplyScale();
        if (dirt > 0f) return;

        var game = BartenderGameManager.Instance;
        if (game != null)
        {
            game.AwardPoints(CleanBonus, $"¡Piso limpio! +{CleanBonus}");
            game.ChangeReputation(BartenderGameManager.RepVomitCleaned);
            game.ReportEvent(BartenderGameEvent.VomitCleaned);
        }
        Destroy(gameObject);
    }
}
