using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Small UI toolkit shared by the HUD and the menus: fonts, rounded sprites, colours and builders.
/// On desktop (editor without a headset) canvases fill the screen; in VR they float in the world.
/// </summary>
public static class BartenderUi
{
    public static readonly Vector2 ReferenceSize = new Vector2(2560f, 1440f);   // virtual canvas: bigger than the screen so the UI stays compact

    public static readonly Color Gold = new Color(1f, 0.82f, 0.28f);
    public static readonly Color Cream = new Color(1f, 0.96f, 0.88f);
    public static readonly Color Dim = new Color(1f, 0.96f, 0.88f, 0.62f);
    public static readonly Color PanelDark = new Color(0.06f, 0.05f, 0.09f, 0.84f);
    public static readonly Color Outline = new Color(1f, 1f, 1f, 0.14f);
    public static readonly Color Purple = new Color(0.36f, 0.2f, 0.62f, 1f);
    public static readonly Color PurpleHover = new Color(0.66f, 0.42f, 0.95f, 1f);
    public static readonly Color Red = new Color(0.96f, 0.32f, 0.3f);
    public static readonly Color Green = new Color(0.34f, 0.86f, 0.46f);

    static TMP_FontAsset titleFont, bodyFont;
    static Sprite panel, outline, button, bar, slot, circle, heart;
    static bool loaded;

    static void Load()
    {
        if (loaded) return;
        loaded = true;
        titleFont = Resources.Load<TMP_FontAsset>("Fonts/Titulos SDF");
        bodyFont = Resources.Load<TMP_FontAsset>("Fonts/Texto SDF");
        panel = Resources.Load<Sprite>("UI/panel_round");
        outline = Resources.Load<Sprite>("UI/panel_outline");
        button = Resources.Load<Sprite>("UI/button_round");
        bar = Resources.Load<Sprite>("UI/bar_round");
        slot = Resources.Load<Sprite>("UI/slot_round");
        circle = Resources.Load<Sprite>("UI/circle");
        heart = Resources.Load<Sprite>("UI/heart");
    }

    public static Sprite HeartSprite { get { Load(); return heart; } }

    /// <summary>True on desktop (no headset): the UI is drawn over the screen instead of floating in the world.</summary>
    public static bool DesktopMode => true;

    // ---- Canvas ---------------------------------------------------------------------------

    /// <summary>Creates a canvas plus a content root of ReferenceSize. Returns the content root.</summary>
    public static RectTransform NewCanvas(string name, Transform parent, float worldScale, out Canvas canvas)
    {
        var go = new GameObject(name, typeof(Canvas), typeof(CanvasScaler));
        if (parent != null) go.transform.SetParent(parent, false);
        canvas = go.GetComponent<Canvas>();
        var scaler = go.GetComponent<CanvasScaler>();

        if (DesktopMode)
        {
            // Overlay: drawn on top of everything. ScreenSpaceCamera put the UI 0.5 m in front of the camera,
            // so walls and faces closer than that cut through the menus and the HUD.
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = ReferenceSize;
            // Expand: the canvas is never smaller than ReferenceSize in either axis, so the 16:9 layout fits
            // whole on 19.5:9 phones too (MatchWidthOrHeight 0.5 cut the top and bottom of the HUD).
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
        }
        else
        {
            canvas.renderMode = RenderMode.WorldSpace;
            var rect = go.GetComponent<RectTransform>();
            rect.sizeDelta = ReferenceSize;
            rect.localScale = Vector3.one * worldScale;
        }

        var root = new GameObject("Contenido", typeof(RectTransform)).GetComponent<RectTransform>();
        root.SetParent(go.transform, false);
        root.anchorMin = root.anchorMax = new Vector2(0.5f, 0.5f);
        root.pivot = new Vector2(0.5f, 0.5f);
        root.sizeDelta = ReferenceSize;
        root.anchoredPosition = Vector2.zero;
        if (DesktopMode) root.gameObject.AddComponent<BartenderSafeArea>();
        return root;
    }

    // ---- Builders -------------------------------------------------------------------------

    public static RectTransform Rect(Transform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size)
    {
        var go = new GameObject(name, typeof(RectTransform));
        var rt = go.GetComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchorMin = rt.anchorMax = anchor;
        rt.pivot = anchor;
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        return rt;
    }

    public static Image Panel(Transform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size, Color color, bool withOutline = true, float corner = 3f)
    {
        Load();
        var rt = Rect(parent, name, anchor, pos, size);
        var image = rt.gameObject.AddComponent<Image>();
        image.sprite = panel;
        image.type = Image.Type.Sliced;
        image.pixelsPerUnitMultiplier = corner;
        image.color = color;
        image.raycastTarget = false;
        if (withOutline)
        {
            var ring = new GameObject("Borde", typeof(RectTransform)).GetComponent<RectTransform>();
            ring.SetParent(rt, false);
            ring.anchorMin = Vector2.zero; ring.anchorMax = Vector2.one;
            ring.offsetMin = ring.offsetMax = Vector2.zero;
            var ringImage = ring.gameObject.AddComponent<Image>();
            ringImage.sprite = outline;
            ringImage.type = Image.Type.Sliced;
            ringImage.pixelsPerUnitMultiplier = corner;
            ringImage.color = Outline;
            ringImage.raycastTarget = false;
        }
        return image;
    }

    public static Image Sprite(Transform parent, string name, Sprite sprite, Vector2 anchor, Vector2 pos, Vector2 size, Color color)
    {
        var rt = Rect(parent, name, anchor, pos, size);
        var image = rt.gameObject.AddComponent<Image>();
        image.sprite = sprite;
        image.color = color;
        image.raycastTarget = false;
        image.preserveAspect = true;
        return image;
    }

    public static Image Circle(Transform parent, string name, Vector2 anchor, Vector2 pos, float diameter, Color color)
    {
        Load();
        return Sprite(parent, name, circle, anchor, pos, new Vector2(diameter, diameter), color);
    }

    public static Image Heart(Transform parent, string name, Vector2 anchor, Vector2 pos, float size, Color color)
    {
        Load();
        return Sprite(parent, name, heart, anchor, pos, new Vector2(size, size), color);
    }

    /// <summary>Rounded progress bar. Returns the fill image (drive it with fillAmount).</summary>
    public static Image Bar(Transform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size, Color fillColor)
    {
        Load();
        var bg = Rect(parent, name, anchor, pos, size);
        var bgImage = bg.gameObject.AddComponent<Image>();
        bgImage.sprite = bar; bgImage.type = Image.Type.Sliced; bgImage.pixelsPerUnitMultiplier = 1f;
        bgImage.color = new Color(0f, 0f, 0f, 0.55f);
        bgImage.raycastTarget = false;

        var fill = new GameObject("Relleno", typeof(RectTransform)).GetComponent<RectTransform>();
        fill.SetParent(bg, false);
        fill.anchorMin = Vector2.zero; fill.anchorMax = Vector2.one;
        fill.offsetMin = new Vector2(3f, 3f); fill.offsetMax = new Vector2(-3f, -3f);
        var fillImage = fill.gameObject.AddComponent<Image>();
        fillImage.sprite = bar; fillImage.type = Image.Type.Filled;
        fillImage.fillMethod = Image.FillMethod.Horizontal;
        fillImage.fillOrigin = 0;
        fillImage.color = fillColor;
        fillImage.raycastTarget = false;
        return fillImage;
    }

    public static TextMeshProUGUI Text(Transform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size,
        string text, float fontSize, Color color, TextAlignmentOptions align = TextAlignmentOptions.Center, bool title = false)
    {
        Load();
        var rt = Rect(parent, name, anchor, pos, size);
        var tmp = rt.gameObject.AddComponent<TextMeshProUGUI>();
        var font = title ? titleFont : bodyFont;
        if (font != null) tmp.font = font;
        tmp.text = text;
        tmp.fontSize = fontSize;
        tmp.color = color;
        tmp.alignment = align;
        tmp.textWrappingMode = TextWrappingModes.NoWrap;
        tmp.overflowMode = TextOverflowModes.Overflow;
        tmp.raycastTarget = false;
        // Dark outline keeps the text readable on any background (bright walls, neon, glass).
        tmp.outlineWidth = title ? 0.22f : 0.18f;
        tmp.outlineColor = new Color32(10, 8, 16, 255);
        return tmp;
    }
}
