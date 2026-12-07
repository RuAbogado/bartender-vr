using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;

/// <summary>Pause toggle: left controller menu button in VR, Esc or P on desktop.</summary>
[DisallowMultipleComponent]
public sealed class BartenderPauseInput : MonoBehaviour
{
    bool menuWasDown;

    void Update()
    {
        var game = BartenderGameManager.Instance;
        if (game == null) return;

        bool pressed = false;
        var keyboard = Keyboard.current;
        if (keyboard != null && (keyboard.escapeKey.wasPressedThisFrame || keyboard.pKey.wasPressedThisFrame)) pressed = true;

        var device = InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
        bool menuDown = device.isValid && device.TryGetFeatureValue(UnityEngine.XR.CommonUsages.menuButton, out bool down) && down;
        if (menuDown && !menuWasDown) pressed = true;
        menuWasDown = menuDown;

        if (pressed) game.TogglePause();
    }
}
