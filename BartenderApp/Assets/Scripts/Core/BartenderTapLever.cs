using UnityEngine;

/// <summary>A metal tap handle: grab with the free hand and pull down to pour.</summary>
public sealed class BartenderTapLever : MonoBehaviour
{
    Transform handle;
    float pull;
    public bool IsPulled => false;   // the dispenser button handles pouring on PC/mobile

    public void Initialize(Color color)
    {
        var stem = BartenderPrimitives.Create(PrimitiveType.Cylinder);
        stem.name = "Palanca metalica";
        stem.transform.SetParent(transform, false);
        stem.transform.localPosition = new Vector3(0f, 0.09f, 0f);
        stem.transform.localScale = new Vector3(0.018f, 0.09f, 0.018f);
        var knob = BartenderPrimitives.Create(PrimitiveType.Sphere);
        knob.name = "Pomo";
        knob.transform.SetParent(transform, false);
        knob.transform.localPosition = new Vector3(0f, 0.18f, 0f);
        knob.transform.localScale = Vector3.one * 0.075f;
        foreach (var renderer in GetComponentsInChildren<Renderer>())
            renderer.material.color = renderer.gameObject == knob ? color : new Color(0.45f, 0.46f, 0.48f);
        handle = transform;
        var body = gameObject.AddComponent<Rigidbody>();
        body.isKinematic = true;
    }

    void Update()
    {
        pull = Mathf.MoveTowards(pull, 0f, Time.deltaTime * 0.25f);
        if (handle != null) handle.localRotation = Quaternion.Euler(Mathf.Lerp(0f, 35f, pull / 0.09f), 0f, 0f);
    }
}
