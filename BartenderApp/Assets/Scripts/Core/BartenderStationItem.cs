using System.Collections;
using UnityEngine;

/// <summary>
/// Marks a bar item (bottle, glass) that always has to be available: if it breaks or falls out of the world,
/// an identical copy appears back at its place a few seconds later.
/// </summary>
[DisallowMultipleComponent]
public sealed class BartenderStationItem : MonoBehaviour
{
    [SerializeField] float respawnDelay = 4f;
    [SerializeField] float idleReturnSeconds = 12f;   // left lying somewhere for this long, it goes back to its place

    Rigidbody body;
    float idleTimer;

    Vector3 homePosition;
    Quaternion homeRotation;
    GameObject spare;
    bool isSpare;

    void Awake()
    {
        homePosition = transform.position;
        homeRotation = transform.rotation;
        body = GetComponent<Rigidbody>();
    }

    void Start()
    {
        Park();
        // Keep a hidden twin around so a replacement costs nothing when the original is destroyed.
        if (spare != null || isSpare) return;
        spare = Instantiate(gameObject, homePosition, homeRotation);
        spare.name = name + " (repuesto)";
        spare.GetComponent<BartenderStationItem>().isSpare = true;
        spare.SetActive(false);
    }

    void Update()
    {
        // Fell through the floor or got thrown out of the bar.
        if (transform.position.y < -1f || transform.position.y > 6f) { ReturnHome(); return; }

        // Dropped somewhere out of the way and forgotten: put it back so it can never be lost.
        bool resting = body != null && !body.isKinematic && body.linearVelocity.sqrMagnitude < 0.01f;
        bool away = (transform.position - homePosition).sqrMagnitude > 0.5f * 0.5f;
        if (resting && away && !IsHeldInVr()) idleTimer += Time.deltaTime; else idleTimer = 0f;
        if (idleTimer >= idleReturnSeconds) { idleTimer = 0f; ReturnHome(); }
    }

    bool IsHeldInVr() => false;

    public void ReturnHome()
    {
        var body = GetComponent<Rigidbody>();
        if (body != null)
        {
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
        }
        transform.SetPositionAndRotation(homePosition, homeRotation);
        Park();
    }

    /// <summary>
    /// At home the item is kinematic: it stands still on the shelf. Dynamic glasses resting on the thin shelf collider
    /// could sink through it (low frame rate on phones), get sent home, sink again… and blink in and out.
    /// Grabbing it and letting go makes it physical again (see BartenderDesktopPlayer.Release).
    /// </summary>
    void Park()
    {
        var b = GetComponent<Rigidbody>();
        if (b == null) return;
        if (!b.isKinematic) { b.linearVelocity = Vector3.zero; b.angularVelocity = Vector3.zero; }
        b.isKinematic = true;
    }

    /// <summary>Called when the item is destroyed (e.g. a bottle shatters).</summary>
    public void OnBroken()
    {
        if (spare == null) return;
        var runner = new GameObject("Reposicion " + name).AddComponent<Respawner>();
        runner.Begin(spare, respawnDelay, homePosition, homeRotation);
        spare = null;
    }

    sealed class Respawner : MonoBehaviour
    {
        public void Begin(GameObject target, float delay, Vector3 position, Quaternion rotation) =>
            StartCoroutine(Run(target, delay, position, rotation));

        IEnumerator Run(GameObject target, float delay, Vector3 position, Quaternion rotation)
        {
            yield return new WaitForSeconds(delay);
            if (target != null)
            {
                target.transform.SetPositionAndRotation(position, rotation);
                target.SetActive(true);
                var item = target.GetComponent<BartenderStationItem>();
                if (item != null) item.isSpare = false;
            }
            Destroy(gameObject);
        }
    }
}
