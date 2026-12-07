using UnityEngine;

/// <summary>The spoon tip must actually travel inside a glass to mix sangria.</summary>
public sealed class BartenderStirSpoon : MonoBehaviour
{
    Vector3 lastPosition;
    void OnEnable() => lastPosition = transform.position;
    void OnTriggerStay(Collider other)
    {
        var glass = other.GetComponentInParent<BartenderDrinkGlass>();
        if (glass == null || glass.IsEmpty || glass.IsTaken) return;
        float travelled = Vector3.Distance(transform.position, lastPosition);
        glass.Stir(Mathf.Min(travelled, 0.06f));
        lastPosition = transform.position;
    }
    void LateUpdate() => lastPosition = transform.position;
}
