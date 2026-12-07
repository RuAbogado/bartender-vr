using System.Collections.Generic;
using UnityEngine;

/// <summary>A place to sit (stool, chair, sofa cushion). Patrons and the player use these markers to sit down.</summary>
[DisallowMultipleComponent]
public sealed class BartenderSeat : MonoBehaviour
{
    public static readonly List<BartenderSeat> All = new List<BartenderSeat>();

    /// <summary>Someone (an NPC or the player) is sitting here.</summary>
    public bool Occupied { get; set; }

    /// <summary>Where a seated person's root goes: on the floor under the seat, facing the way the seat points.</summary>
    public Vector3 FloorPosition => new Vector3(transform.position.x, FloorY, transform.position.z);
    public float FloorY { get; set; }

    void OnEnable() => All.Add(this);
    void OnDisable() => All.Remove(this);

    /// <summary>The free seat closest to a point (within `maxDistance`), or null.</summary>
    public static BartenderSeat FindFree(Vector3 near, float maxDistance)
    {
        BartenderSeat best = null;
        float bestDistance = maxDistance;
        foreach (var seat in All)
        {
            if (seat == null || seat.Occupied) continue;
            Vector3 delta = seat.transform.position - near;
            delta.y = 0f;   // horizontal only: a seat marker sits at cushion height, people at floor height
            float d = delta.magnitude;
            if (d < bestDistance) { bestDistance = d; best = seat; }
        }
        return best;
    }
}
