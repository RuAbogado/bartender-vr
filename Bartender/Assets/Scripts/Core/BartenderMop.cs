using UnityEngine;

/// <summary>Cleans vomit puddles while its head is swept close to the floor (works with VR hands and the desktop preview).</summary>
[DisallowMultipleComponent]
public sealed class BartenderMop : MonoBehaviour
{
    [SerializeField] Transform head;
    [SerializeField] float cleanRadius = 0.8f;      // horizontal reach from the mop head to the puddle centre
    [SerializeField] float maxHeadHeight = 1.1f;    // the head must be down near the floor, not held up in the air
    [SerializeField] float minSweepSpeed = 0.4f;    // m/s: it has to be rubbed, not just held over the mess
    [SerializeField] float cleanPerSecond = 0.45f;

    Vector3 lastHeadPosition;

    public void Configure(Transform headTransform) => head = headTransform;

    void OnEnable()
    {
        if (head != null) lastHeadPosition = head.position;
    }

    void Update()
    {
        if (head == null || Time.deltaTime <= 0f) return;

        Vector3 delta = head.position - lastHeadPosition;
        lastHeadPosition = head.position;
        float speed = new Vector3(delta.x, 0f, delta.z).magnitude / Time.deltaTime;
        if (speed < minSweepSpeed || head.position.y > maxHeadHeight) return;

        var puddles = BartenderVomit.Active;
        for (int i = puddles.Count - 1; i >= 0; i--)
        {
            var puddle = puddles[i];
            if (puddle == null) continue;
            Vector3 flat = puddle.transform.position - head.position;
            flat.y = 0f;
            if (flat.magnitude <= cleanRadius) puddle.Clean(cleanPerSecond * Time.deltaTime);
        }
    }
}
