using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Turning;

/// <summary>Right thumbstick rotates the player's body around the tracked head, without moving the head vertically.</summary>
[RequireComponent(typeof(XROrigin))]
public sealed class BartenderVrTurn : MonoBehaviour
{
    const float TurnDegreesPerSecond = 95f;
    const float DeadZone = 0.22f;
    XROrigin origin;

    void Awake()
    {
        origin = GetComponent<XROrigin>();
        // The Starter Assets turn providers would otherwise rotate a second time on the same stick.
        foreach (var turn in GetComponentsInChildren<SnapTurnProvider>(true)) turn.enabled = false;
        foreach (var turn in GetComponentsInChildren<ContinuousTurnProvider>(true)) turn.enabled = false;
    }

    void Update()
    {
        if (origin == null || origin.Camera == null) return;
        var game = BartenderGameManager.Instance;
        if (game != null && (game.State != BartenderGameState.Playing || game.KnockedOut)) return;
        var device = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
        if (!device.isValid || !device.TryGetFeatureValue(CommonUsages.primary2DAxis, out Vector2 stick)) return;
        if (Mathf.Abs(stick.x) < DeadZone) return;
        float amount = Mathf.Sign(stick.x) * Mathf.InverseLerp(DeadZone, 1f, Mathf.Abs(stick.x));
        transform.RotateAround(origin.Camera.transform.position, Vector3.up, amount * TurnDegreesPerSecond * Time.deltaTime);
    }
}
