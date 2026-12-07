using UnityEngine;

/// <summary>
/// A glass a customer throws in a bar fight. It flies on a ballistic arc, shatters on impact, hurts whoever it hits
/// (the player's resistance, or another customer's health) and never lasts long.
/// </summary>
[DisallowMultipleComponent]
public sealed class BartenderThrownGlass : MonoBehaviour
{
    const float Lifetime = 6f;
    const float PlayerHitRadius = 0.45f;
    const float PlayerDamage = 8f;

    public BartenderCustomer Thrower { get; private set; }

    float dieAt;
    bool finished;

    /// <summary>Spawns a glass at `start` flying so that it reaches `target` in about a second.</summary>
    public static BartenderThrownGlass Launch(Vector3 start, Vector3 target, BartenderCustomer thrower)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        go.name = "Vaso lanzado";
        go.transform.position = start;
        go.transform.localScale = new Vector3(0.08f, 0.06f, 0.08f);

        var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        var color = new Color(0.78f, 0.92f, 0.98f);
        var mat = new Material(shader) { color = color };
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
        go.GetComponent<Renderer>().sharedMaterial = mat;

        var body = go.AddComponent<Rigidbody>();
        body.mass = 0.3f;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

        var glass = go.AddComponent<BartenderThrownGlass>();
        glass.Thrower = thrower;
        glass.dieAt = Time.time + Lifetime;

        // Ballistic velocity: where it has to start so gravity brings it to the target after `flight` seconds.
        float flight = Mathf.Clamp(Vector3.Distance(start, target) / 9f, 0.5f, 1.2f);
        body.linearVelocity = (target - start - 0.5f * Physics.gravity * flight * flight) / flight;
        body.angularVelocity = Random.insideUnitSphere * 8f;

        // The thrower must not hit himself on the way out.
        var own = go.GetComponent<Collider>();
        if (thrower != null && own != null)
            foreach (var c in thrower.GetComponentsInChildren<Collider>()) Physics.IgnoreCollision(own, c);
        return glass;
    }

    void Update()
    {
        if (finished) return;
        if (Time.time > dieAt) { Destroy(gameObject); return; }

        // The player has no collider on the camera: use distance to the head.
        var cam = Camera.main;
        if (cam != null && (cam.transform.position - transform.position).sqrMagnitude < PlayerHitRadius * PlayerHitRadius)
        {
            BartenderGameManager.Instance?.DamageResistance(PlayerDamage);
            BartenderGameManager.Instance?.RaiseAlert("¡Te lanzaron un vaso!");
            Shatter();
        }
    }

    void OnCollisionEnter(Collision collision)
    {
        if (!finished && collision.relativeVelocity.magnitude > 2f) Shatter();
    }

    public void Shatter()
    {
        if (finished) return;
        finished = true;
        BartenderAudio.Play(BartenderSfx.Break, transform.position, 0.7f);
        Destroy(gameObject);
    }
}
