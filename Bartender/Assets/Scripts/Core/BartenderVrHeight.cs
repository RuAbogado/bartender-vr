using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR;

/// <summary>
/// Safety net for the VR eye height. With floor-level tracking the headset already reports the real height; but if the
/// runtime starts in a device-relative space (or adds the camera offset on top of the floor height) the player ends
/// up near the ceiling or in the floor. When the eyes are clearly outside a human range, the camera offset is moved
/// so they sit at a normal standing height. Inside the range nothing is touched (crouching and sitting still work).
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(XROrigin))]
public sealed class BartenderVrHeight : MonoBehaviour
{
    const float StandingEyeHeight = 1.62f;
    const float MaxEyeHeight = 2.1f;
    const float MinEyeHeight = 0.7f;

    XROrigin origin;

    void Awake() => origin = GetComponent<XROrigin>();

    void LateUpdate()
    {
        if (origin == null || origin.Camera == null || origin.CameraFloorOffsetObject == null || !XRSettings.isDeviceActive) return;
        var head = origin.Camera.transform;
        if (head.localPosition == Vector3.zero) return;   // tracking not started yet
        float eye = head.position.y - transform.position.y;
        if (eye <= MaxEyeHeight && eye >= MinEyeHeight) return;
        origin.CameraFloorOffsetObject.transform.position += Vector3.up * (StandingEyeHeight - eye);
    }
}
