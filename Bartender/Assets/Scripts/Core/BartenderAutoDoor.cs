using UnityEngine;

/// <summary>Sliding double door: opens while a customer (or the player) is close, closes again afterwards.</summary>
[DisallowMultipleComponent]
public sealed class BartenderAutoDoor : MonoBehaviour
{
    [SerializeField] Transform leftPanel;
    [SerializeField] Transform rightPanel;
    [SerializeField] float openDistance = 0.62f;   // how far each panel slides sideways
    [SerializeField] float triggerRadius = 2.2f;
    [SerializeField] float speed = 2.5f;

    readonly Collider[] hits = new Collider[16];
    Vector3 leftClosed, rightClosed;
    float openAmount;

    public bool IsOpen => openAmount > 0.5f;

    public void Configure(Transform left, Transform right)
    {
        leftPanel = left;
        rightPanel = right;
    }

    void Start()
    {
        if (leftPanel != null) leftClosed = leftPanel.localPosition;
        if (rightPanel != null) rightClosed = rightPanel.localPosition;
    }

    void Update()
    {
        bool near = SomeoneIsNear();
        openAmount = Mathf.MoveTowards(openAmount, near ? 1f : 0f, speed * Time.deltaTime);
        if (leftPanel != null) leftPanel.localPosition = leftClosed + Vector3.left * (openDistance * openAmount);
        if (rightPanel != null) rightPanel.localPosition = rightClosed + Vector3.right * (openDistance * openAmount);
    }

    bool SomeoneIsNear()
    {
        int count = Physics.OverlapSphereNonAlloc(transform.position, triggerRadius, hits, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
            if (hits[i] != null && hits[i].GetComponentInParent<BartenderCustomer>() != null) return true;
        var cam = Camera.main;
        return cam != null && (cam.transform.position - transform.position).sqrMagnitude < triggerRadius * triggerRadius;
    }
}
