using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;

/// <summary>
/// Lets the player press BartenderPressable things: UI buttons with the mouse (desktop), machine buttons with the
/// crosshair (desktop, cursor locked) or a ray from each VR controller + trigger. Works while Time.timeScale is 0.
/// </summary>
[DefaultExecutionOrder(-50)]
[DisallowMultipleComponent]
public sealed class BartenderMenuPointer : MonoBehaviour
{
    public static BartenderMenuPointer Instance { get; private set; }

    const float MenuRayDistance = 6f;
    const float WorldRayDistance = 3f;

    struct Hand
    {
        public XRNode node;
        public Transform origin;
        public LineRenderer line;
        public bool triggerWasDown;
    }

    readonly Hand[] hands = new Hand[2];
    BartenderPressable hovered;

    /// <summary>True while a menu is on screen (VR rays are always drawn then).</summary>
    public bool MenuVisible { get; set; }
    public BartenderPressable Hovered => hovered;

    void Awake() => Instance = this;
    void OnDestroy() { if (Instance == this) Instance = null; }

    void Start()
    {
        hands[0].node = XRNode.LeftHand;
        hands[0].origin = FindController("XR Controller Left");
        hands[1].node = XRNode.RightHand;
        hands[1].origin = FindController("XR Controller Right");
        for (int i = 0; i < hands.Length; i++) hands[i].line = MakeLine(i);
    }

    static Transform FindController(string name)
    {
        foreach (var t in FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (t.name == name) return t;
        return null;
    }

    LineRenderer MakeLine(int index)
    {
        var go = new GameObject("Rayo de menu " + index);
        go.transform.SetParent(transform, false);
        var line = go.AddComponent<LineRenderer>();
        line.positionCount = 2;
        line.startWidth = 0.006f;
        line.endWidth = 0.003f;
        line.useWorldSpace = true;
        var shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
        if (shader != null) line.sharedMaterial = new Material(shader);
        line.startColor = line.endColor = new Color(1f, 0.85f, 0.4f);
        line.enabled = false;
        return line;
    }

    void Update()
    {
        BartenderPressable newHover = null;
        bool pressEdge = false, holding = false;

        // ---- Desktop ----
        var mouse = Mouse.current;
        var cam = Camera.main;
        if (mouse != null && cam != null)
        {
            bool cursorFree = Cursor.lockState != CursorLockMode.Locked;
            Vector2 mousePos = mouse.position.ReadValue();
            if (cursorFree)
            {
                var all = BartenderPressable.All;
                for (int i = all.Count - 1; i >= 0 && newHover == null; i--)
                    if (all[i].ScreenSpace && all[i].gameObject.activeInHierarchy && all[i].ContainsScreenPoint(mousePos, cam)) newHover = all[i];
            }
            if (newHover == null)
            {
                Vector2 aim = cursorFree ? mousePos : new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
                var hit = Cast(cam.ScreenPointToRay(aim), cursorFree ? MenuRayDistance : WorldRayDistance);
                if (hit != null && !hit.ScreenSpace) newHover = hit;
            }
            if (newHover != null)
            {
                pressEdge = mouse.leftButton.wasPressedThisFrame;
                holding = mouse.leftButton.isPressed;
            }
        }

        // ---- VR controllers ----
        for (int i = 0; i < hands.Length; i++)
        {
            bool trigger = ReadTrigger(hands[i].node);
            bool edge = trigger && !hands[i].triggerWasDown;
            hands[i].triggerWasDown = trigger;
            if (hands[i].origin == null || !hands[i].origin.gameObject.activeInHierarchy) { if (hands[i].line != null) hands[i].line.enabled = false; continue; }

            var ray = new Ray(hands[i].origin.position, hands[i].origin.forward);
            var target = Cast(ray, MenuVisible ? MenuRayDistance : WorldRayDistance);
            bool show = MenuVisible || target != null;
            hands[i].line.enabled = show;
            if (show)
            {
                hands[i].line.SetPosition(0, ray.origin);
                hands[i].line.SetPosition(1, target != null ? lastHitPoint : ray.origin + ray.direction * 1.2f);
            }
            if (target != null && newHover == null)
            {
                newHover = target;
                pressEdge |= edge;
                holding |= trigger;
            }
            else if (target != null && target == newHover)
            {
                pressEdge |= edge;
                holding |= trigger;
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

    Vector3 lastHitPoint;

    BartenderPressable Cast(Ray ray, float distance)
    {
        if (!Physics.Raycast(ray, out var hit, distance, ~0, QueryTriggerInteraction.Collide)) return null;
        lastHitPoint = hit.point;
        return hit.collider.GetComponentInParent<BartenderPressable>();
    }

    static bool ReadTrigger(XRNode node)
    {
        var device = InputDevices.GetDeviceAtXRNode(node);
        return device.isValid && device.TryGetFeatureValue(UnityEngine.XR.CommonUsages.triggerButton, out bool down) && down;
    }
}
