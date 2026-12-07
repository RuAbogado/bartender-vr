using UnityEngine;

/// <summary>
/// Put on each VR controller. A fast swing that ends inside a customer counts as a hit.
/// The right hand uses the equipped tool (fists / mop / bat); the left hand always punches.
/// Needs no colliders on the controllers themselves.
/// </summary>
[DisallowMultipleComponent]
public sealed class BartenderPunchSensor : MonoBehaviour
{
    [SerializeField] bool isRightHand;
    [SerializeField] float minStrikeHeight = 0.35f;   // sweeping the mop along the floor must not count as hitting legs

    Vector3 lastPoint;
    float nextPunch;
    readonly Collider[] hits = new Collider[8];

    public void Configure(bool rightHand) => isRightHand = rightHand;

    void OnEnable() => lastPoint = Strike(out _);

    Vector3 Strike(out BartenderToolInfo tool)
    {
        var inventory = BartenderInventory.Instance;
        if (isRightHand && inventory != null)
        {
            tool = inventory.Info;
            return inventory.StrikePoint(transform);
        }
        tool = BartenderInventory.Tools[0];
        return transform.position + transform.forward * 0.08f;
    }

    void Update()
    {
        var game = BartenderGameManager.Instance;
        if (game != null && (game.State != BartenderGameState.Playing || game.KnockedOut)) return;
        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        Vector3 point = Strike(out var tool);
        float speed = (point - lastPoint).magnitude / dt;
        lastPoint = point;
        if (speed < tool.minSpeed || Time.time < nextPunch || point.y < minStrikeHeight) return;

        int count = Physics.OverlapSphereNonAlloc(point, tool.radius, hits, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            var customer = hits[i].GetComponentInParent<BartenderCustomer>();
            if (customer == null) continue;
            customer.Hit(tool.damage, transform.position);
            nextPunch = Time.time + tool.cooldown;
            break;
        }
    }
}
