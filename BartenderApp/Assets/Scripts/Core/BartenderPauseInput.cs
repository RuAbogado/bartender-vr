using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>Pause toggle: Esc or P on desktop.</summary>
[DisallowMultipleComponent]
public sealed class BartenderPauseInput : MonoBehaviour
{
    void Update()
    {
        var game = BartenderGameManager.Instance;
        if (game == null) return;

        bool pressed = false;
        var keyboard = Keyboard.current;
        if (keyboard != null && (keyboard.escapeKey.wasPressedThisFrame || keyboard.pKey.wasPressedThisFrame)) pressed = true;

        if (pressed) game.TogglePause();
    }
}
