using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR;

/// <summary>
/// VR-only actions that have no natural gesture. A (right controller): sit on the free seat in front of you, or stand
/// up again. Sitting moves the rig so your head is over the seat and rests the bartender (resistance comes back
/// faster), like E on desktop.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(XROrigin))]
public sealed class BartenderVrActions : MonoBehaviour
{
    const float SeatReach = 1.6f;

    XROrigin origin;
    BartenderSeat seat;
    bool aWasDown;

    public bool IsSitting => seat != null;

    void Awake() => origin = GetComponent<XROrigin>();

    void Update()
    {
        if (!XRSettings.isDeviceActive || origin == null || origin.Camera == null) return;
        var game = BartenderGameManager.Instance;
        if (game != null && (game.State != BartenderGameState.Playing || game.KnockedOut)) return;

        var right = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
        bool down = right.isValid && right.TryGetFeatureValue(CommonUsages.primaryButton, out bool a) && a;
        if (down && !aWasDown)
        {
            if (seat != null) Stand();
            else TrySit();
        }
        aWasDown = down;
    }

    void TrySit()
    {
        var head = origin.Camera.transform;
        Vector3 forward = Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized;
        BartenderSeat best = null;
        float bestScore = float.MaxValue;
        foreach (var s in BartenderSeat.All)
        {
            if (s == null || s.Occupied) continue;
            Vector3 to = s.FloorPosition - head.position; to.y = 0f;
            float distance = to.magnitude;
            if (distance > SeatReach) continue;
            float score = distance + Vector3.Angle(forward, to) * 0.01f;
            if (score < bestScore) { bestScore = score; best = s; }
        }
        if (best == null)
        {
            BartenderGameManager.Instance?.RaiseAlert("No hay un asiento libre cerca");
            return;
        }

        seat = best;
        seat.Occupied = true;
        // Face the way the seat faces, then put the head straight above it.
        float yaw = seat.transform.eulerAngles.y;
        origin.MatchOriginUpCameraForward(Vector3.up, Quaternion.Euler(0f, yaw, 0f) * Vector3.forward);
        Vector3 headFlat = origin.Camera.transform.position; headFlat.y = transform.position.y;
        transform.position += new Vector3(seat.FloorPosition.x, transform.position.y, seat.FloorPosition.z) - headFlat;
        var game = BartenderGameManager.Instance;
        if (game != null) { game.Resting = true; game.RaiseAlert("Te sientas a descansar (A para levantarte)"); }
    }

    void Stand()
    {
        var head = origin.Camera.transform;
        Vector3 forward = Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized;
        transform.position += forward * 0.6f;
        seat.Occupied = false;
        seat = null;
        var game = BartenderGameManager.Instance;
        if (game != null) game.Resting = false;
    }
}
