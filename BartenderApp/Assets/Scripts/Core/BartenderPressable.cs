using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Anything the player can point at and press: menu buttons (UI) or machine buttons in the world.
/// BartenderMenuPointer drives hover / press / hold from a controller ray, the mouse or the screen centre.
/// </summary>
[DisallowMultipleComponent]
public sealed class BartenderPressable : MonoBehaviour
{
    public static readonly List<BartenderPressable> All = new List<BartenderPressable>();

    public event Action Pressed;

    /// <summary>UI buttons drawn over the screen are hit-tested with the mouse position instead of a 3D ray.</summary>
    public bool ScreenSpace { get; set; }
    public bool IsHeld { get; private set; }
    public bool IsHovered { get; private set; }

    Renderer buttonRenderer;
    Graphic graphic;
    Color normalColor, hoverColor;

    void OnEnable() => All.Add(this);
    void OnDisable() { All.Remove(this); IsHeld = false; }

    /// <summary>3D button (renderer tint).</summary>
    public void Setup(Color normal, Color hover)
    {
        normalColor = normal; hoverColor = hover;
        buttonRenderer = GetComponent<Renderer>();
        graphic = null;
        Refresh();
    }

    /// <summary>UI button (Image tint).</summary>
    public void Setup(Graphic target, Color normal, Color hover)
    {
        normalColor = normal; hoverColor = hover;
        graphic = target;
        buttonRenderer = null;
        Refresh();
    }

    public void SetHover(bool hovered)
    {
        IsHovered = hovered;
        if (!hovered) IsHeld = false;
        Refresh();
    }

    public void SetHeld(bool held) => IsHeld = held && IsHovered;

    void Refresh()
    {
        var color = IsHovered ? hoverColor : normalColor;
        if (graphic != null) graphic.color = color;
        else if (buttonRenderer != null)
        {
            var mat = buttonRenderer.material;
            mat.color = color;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
        }
    }

    public bool ContainsScreenPoint(Vector2 screenPoint, Camera cam)
    {
        var rect = transform as RectTransform;
        if (rect == null) return false;
        // Overlay canvases live in screen pixels: the hit test must not use a camera.
        var canvas = GetComponentInParent<Canvas>();
        if (canvas != null && canvas.rootCanvas.renderMode == RenderMode.ScreenSpaceOverlay) cam = null;
        return RectTransformUtility.RectangleContainsScreenPoint(rect, screenPoint, cam);
    }

    public void Press()
    {
        BartenderAudio.Play(BartenderSfx.Serve, transform.position, 0.5f);
        Pressed?.Invoke();
    }
}
