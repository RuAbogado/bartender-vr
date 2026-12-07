using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Lets the player press BartenderPressable things: UI buttons with the mouse or a finger, machine buttons with the
/// crosshair (cursor locked) or by touching them. Works while Time.timeScale is 0.
/// </summary>
[DefaultExecutionOrder(-50)]
[DisallowMultipleComponent]
public sealed class BartenderMenuPointer : MonoBehaviour
{
    public static BartenderMenuPointer Instance { get; private set; }

    const float MenuRayDistance = 6f;
    const float WorldRayDistance = 3f;

    BartenderPressable hovered;

    /// <summary>True while a menu is on screen.</summary>
    public bool MenuVisible { get; set; }
    public BartenderPressable Hovered => hovered;

    void Awake() => Instance = this;
    void OnDestroy() { if (Instance == this) Instance = null; }

    void Update()
    {
        BartenderPressable newHover = null;
        bool pressEdge = false, holding = false;

        var mouse = Mouse.current;
        var touch = Touchscreen.current;
        var cam = Camera.main;
        if (cam != null)
        {
            bool touching = touch != null && touch.primaryTouch.press.isPressed;
            bool touchEdge = touch != null && touch.primaryTouch.press.wasPressedThisFrame;
            bool hasMouse = mouse != null;
            bool cursorFree = touch != null || Cursor.lockState != CursorLockMode.Locked;
            Vector2 pos = touching || touchEdge
                ? touch.primaryTouch.position.ReadValue()
                : hasMouse ? mouse.position.ReadValue() : new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);

            if (cursorFree && (hasMouse || touching || touchEdge))
            {
                var all = BartenderPressable.All;
                for (int i = all.Count - 1; i >= 0 && newHover == null; i--)
                    if (all[i].ScreenSpace && all[i].gameObject.activeInHierarchy && all[i].ContainsScreenPoint(pos, cam)) newHover = all[i];
            }
            if (newHover == null)
            {
                Vector2 aim = cursorFree ? pos : new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
                var hit = Cast(cam.ScreenPointToRay(aim), cursorFree ? MenuRayDistance : WorldRayDistance);
                if (hit != null && !hit.ScreenSpace) newHover = hit;
            }
            if (newHover != null)
            {
                pressEdge = touchEdge || (hasMouse && mouse.leftButton.wasPressedThisFrame);
                holding = touching || (hasMouse && mouse.leftButton.isPressed);
            }
        }

        if (newHover != hovered)
        {
            if (hovered != null) hovered.SetHover(false);
            hovered = newHover;
            if (hovered != null) hovered.SetHover(true);
        }
        if (hovered != null)
        {
            hovered.SetHeld(holding);
            if (pressEdge) hovered.Press();
        }
    }

    BartenderPressable Cast(Ray ray, float distance)
    {
        if (!Physics.Raycast(ray, out var hit, distance, ~0, QueryTriggerInteraction.Collide)) return null;
        return hit.collider.GetComponentInParent<BartenderPressable>();
    }
}
