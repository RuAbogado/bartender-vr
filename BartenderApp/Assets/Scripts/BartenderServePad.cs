using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>Counts a drink when a sufficiently full glass is placed on the serving pad.</summary>
[DisallowMultipleComponent]
public sealed class BartenderServePad : MonoBehaviour
{
    [SerializeField, Range(0.05f, 1f)] float minimumFill = 0.1f;
    readonly HashSet<BartenderDrinkGlass> servedGlasses = new HashSet<BartenderDrinkGlass>();
    int drinksServed;

    void OnTriggerStay(Collider other)
    {
        var glass = other.GetComponentInParent<BartenderDrinkGlass>();
        if (glass == null || glass.Fill01 < minimumFill || !servedGlasses.Add(glass)) return;
        drinksServed++;
        var orders = FindFirstObjectByType<BartenderOrderManager>();
        if (orders != null)
        {
            if (!orders.TryComplete(glass)) { servedGlasses.Remove(glass); drinksServed--; }
            else
            {
                // The used glass is "washed": it reappears at its place on the counter a moment later.
                var item = glass.GetComponentInParent<BartenderStationItem>();
                if (item != null && !glass.IsTaken) StartCoroutine(SendBack(item, 1.5f));
            }
        }
        else Debug.Log($"Bartender VR: bebida servida ({drinksServed} en esta sesión).", glass);
        var label = GetComponentInChildren<TextMeshPro>();
        if (label != null) label.text = $"SERVIDAS\n{drinksServed}";
    }

    System.Collections.IEnumerator SendBack(BartenderStationItem item, float delay)
    {
        yield return new WaitForSeconds(delay);
        if (item != null) item.ReturnHome();
    }

    void OnTriggerExit(Collider other)
    {
        var glass = other.GetComponentInParent<BartenderDrinkGlass>();
        if (glass != null) servedGlasses.Remove(glass);
    }
}
