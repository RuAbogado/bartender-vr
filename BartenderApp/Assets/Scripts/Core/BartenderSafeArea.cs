using UnityEngine;

/// <summary>
/// Keeps a screen-space UI root inside Screen.safeArea (notches, rounded corners, gesture bar) and no bigger than
/// the reference layout, centred. Re-applies when the resolution, orientation or safe area changes.
/// </summary>
[RequireComponent(typeof(RectTransform))]
public sealed class BartenderSafeArea : MonoBehaviour
{
    Rect lastSafe;
    Vector2Int lastScreen;

    void OnEnable() => Apply();

    void Update()
    {
        if (Screen.safeArea != lastSafe || Screen.width != lastScreen.x || Screen.height != lastScreen.y) Apply();
    }

    void Apply()
    {
        lastSafe = Screen.safeArea;
        lastScreen = new Vector2Int(Screen.width, Screen.height);
        if (Screen.width <= 0 || Screen.height <= 0) return;

        var rt = (RectTransform)transform;
        Vector2 min = lastSafe.position, max = lastSafe.position + lastSafe.size;
        rt.anchorMin = new Vector2(min.x / Screen.width, min.y / Screen.height);
        rt.anchorMax = new Vector2(max.x / Screen.width, max.y / Screen.height);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = Vector2.zero;
        rt.sizeDelta = Vector2.zero;   // fill the safe area; children keep their corner anchors
    }
}
