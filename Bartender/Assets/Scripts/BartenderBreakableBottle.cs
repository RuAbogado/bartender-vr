using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

/// <summary>Physics bottle that can be grabbed and shatters after a hard impact.</summary>
[DisallowMultipleComponent]
public sealed class BartenderBreakableBottle : MonoBehaviour
{
    [SerializeField, Min(0.5f)] float impactSpeed = 3.0f;
    [SerializeField, Range(5, 14)] int shardCount = 9;
    [SerializeField, Min(1f)] float shardLifetime = 6f;

    Rigidbody body;
    XRGrabInteractable grab;
    Collider[] bottleColliders;
    bool[] colliderStatesBeforeHold;
    bool held;
    bool broken;
    Transform desktopHand;
    readonly Vector3 desktopHandOffset = new Vector3(0f, -0.12f, 0.72f);
    Quaternion desktopHandRotationOffset = Quaternion.identity;
    static Mesh shardMesh;
    static AudioClip shatterClip;

    public bool IsHeld => held;

    void Awake()
    {
        body = GetComponent<Rigidbody>();
        if (body == null) body = gameObject.AddComponent<Rigidbody>();
        body.mass = Mathf.Clamp(body.mass, 0.2f, 0.8f);
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        bottleColliders = GetComponentsInChildren<Collider>(true);
        foreach (var col in bottleColliders)
            if (col is MeshCollider meshCollider && !meshCollider.convex)
                meshCollider.enabled = false;
        grab = GetComponent<XRGrabInteractable>();
        if (grab != null)
        {
            grab.selectEntered.AddListener(_ => held = true);
            grab.selectExited.AddListener(_ => held = false);
        }
    }

    /// <summary>Desktop preview: lean the held bottle forward so it pours (degrees around the hand's X axis).</summary>
    public void SetDesktopTilt(float degrees) => desktopHandRotationOffset = Quaternion.Euler(degrees, 0f, 0f);

    public void HoldForDesktop(Transform hand)
    {
        if (broken || held || hand == null) return;
        desktopHand = hand;
        desktopHandRotationOffset = Quaternion.identity;
        held = true;
        body.linearVelocity = Vector3.zero;
        body.angularVelocity = Vector3.zero;
        body.isKinematic = true;
        colliderStatesBeforeHold = new bool[bottleColliders.Length];
        for (int i = 0; i < bottleColliders.Length; i++)
        {
            var col = bottleColliders[i];
            colliderStatesBeforeHold[i] = col != null && col.enabled;
            if (col != null) col.enabled = false;
        }
        // Keep the rigidbody outside the camera hierarchy and drive its pose
        // after the player has moved for this frame.
        transform.SetParent(null, true);
        UpdateDesktopHandPose();
    }

    void LateUpdate()
    {
        if (held && desktopHand != null) UpdateDesktopHandPose();
    }

    void UpdateDesktopHandPose()
    {
        transform.SetPositionAndRotation(
            desktopHand.TransformPoint(desktopHandOffset),
            desktopHand.rotation * desktopHandRotationOffset);
        if (body != null) body.position = transform.position;
    }

    public void ThrowForDesktop(Vector3 velocity)
    {
        if (!held || desktopHand == null || broken) return;
        transform.SetParent(null, true);
        desktopHand = null;
        for (int i = 0; i < bottleColliders.Length; i++)
            if (bottleColliders[i] != null) bottleColliders[i].enabled = colliderStatesBeforeHold != null && colliderStatesBeforeHold[i];
        colliderStatesBeforeHold = null;
        body.isKinematic = false;
        body.linearVelocity = velocity;
        body.angularVelocity = Random.onUnitSphere * 4f;
        held = false;
    }

    void OnCollisionEnter(Collision collision)
    {
        if (broken || held || body == null || body.isKinematic) return;
        float impact = Mathf.Max(collision.relativeVelocity.magnitude, body.linearVelocity.magnitude);
        if (impact < impactSpeed) return;
        Vector3 point = collision.contactCount > 0 ? collision.GetContact(0).point : transform.position;
        Break(point, collision.relativeVelocity);
    }

    void Break(Vector3 point, Vector3 impactVelocity)
    {
        broken = true;
        if (grab != null) grab.enabled = false;
        var renderers = GetComponentsInChildren<Renderer>(true);
        Material sourceMaterial = null;
        foreach (var renderer in renderers)
        {
            if (renderer != null && renderer.enabled) { sourceMaterial = renderer.sharedMaterial; break; }
        }
        if (sourceMaterial != null) sourceMaterial = new Material(sourceMaterial);

        foreach (var col in bottleColliders) if (col != null) col.enabled = false;
        foreach (var renderer in renderers) if (renderer != null) renderer.enabled = false;
        if (body != null) { body.isKinematic = true; body.detectCollisions = false; }

        SpawnShards(point, impactVelocity, sourceMaterial);
        if (sourceMaterial != null) Destroy(sourceMaterial, shardLifetime + 0.5f);
        if (shatterClip == null) shatterClip = CreateShatterSound();
        BartenderAudio.Play(BartenderSfx.Break, point, 0.9f);
        var station = GetComponent<BartenderStationItem>();
        if (station != null) station.OnBroken();   // a replacement shows up on the counter
        Destroy(gameObject, 0.1f);
    }

    void SpawnShards(Vector3 point, Vector3 impactVelocity, Material material)
    {
        EnsureShardMesh();
        for (int i = 0; i < shardCount; i++)
        {
            var shard = new GameObject("Fragmento de vidrio");
            shard.transform.position = transform.position + Random.insideUnitSphere * 0.12f;
            shard.transform.rotation = Random.rotation;
            float scale = Random.Range(0.045f, 0.11f);
            shard.transform.localScale = new Vector3(scale * Random.Range(0.6f, 1.2f), scale * Random.Range(0.7f, 1.5f), scale * 0.35f);
            var filter = shard.AddComponent<MeshFilter>();
            filter.sharedMesh = shardMesh;
            var renderer = shard.AddComponent<MeshRenderer>();
            if (material != null) renderer.sharedMaterial = material;
            var collider = shard.AddComponent<BoxCollider>();
            collider.size = Vector3.one;
            var shardBody = shard.AddComponent<Rigidbody>();
            shardBody.mass = 0.025f;
            shardBody.collisionDetectionMode = CollisionDetectionMode.Continuous;
            Vector3 burst = (shard.transform.position - point).normalized;
            if (burst.sqrMagnitude < 0.01f) burst = Random.onUnitSphere;
            burst = (burst + Vector3.up * Random.Range(0.1f, 0.65f)).normalized;
            shardBody.AddForce(burst * Random.Range(1.2f, 2.8f) + impactVelocity * 0.12f, ForceMode.Impulse);
            shardBody.AddTorque(Random.insideUnitSphere * 2.5f, ForceMode.Impulse);
            Destroy(shard, shardLifetime);
        }
    }

    static void EnsureShardMesh()
    {
        if (shardMesh != null) return;
        shardMesh = new Mesh { name = "Fragmento tetraédrico de vidrio" };
        shardMesh.vertices = new[]
        {
            new Vector3(-0.5f, -0.45f, 0f), new Vector3(0.5f, -0.45f, 0f),
            new Vector3(-0.1f, 0.55f, 0f), new Vector3(0f, -0.05f, 0.6f)
        };
        shardMesh.triangles = new[] { 0, 2, 1, 0, 1, 3, 1, 2, 3, 2, 0, 3 };
        shardMesh.RecalculateNormals();
        shardMesh.RecalculateBounds();
    }

    static AudioClip CreateShatterSound()
    {
        const int sampleRate = 22050;
        const int sampleCount = 6600;
        var samples = new float[sampleCount];
        uint seed = 78123;
        for (int i = 0; i < sampleCount; i++)
        {
            float time = (float)i / sampleRate;
            seed = 1664525 * seed + 1013904223;
            float noise = ((seed >> 8) / 8388608f) - 1f;
            float envelope = Mathf.Exp(-time * 13f);
            float ring = Mathf.Sin(time * 2f * Mathf.PI * 2480f) * Mathf.Exp(-time * 7f)
                       + 0.45f * Mathf.Sin(time * 2f * Mathf.PI * 3650f) * Mathf.Exp(-time * 9f);
            samples[i] = Mathf.Clamp((noise * 0.31f + ring * 0.16f) * envelope, -1f, 1f);
        }
        var clip = AudioClip.Create("Botella rompiéndose", sampleCount, 1, sampleRate, false);
        clip.SetData(samples, 0);
        return clip;
    }
}
