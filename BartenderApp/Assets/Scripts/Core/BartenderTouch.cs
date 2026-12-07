using UnityEngine;
using UnityEngine.InputSystem.EnhancedTouch;
using Touch = UnityEngine.InputSystem.EnhancedTouch.Touch;
using TouchPhase = UnityEngine.InputSystem.TouchPhase;

/// <summary>
/// On-screen controls for phones/tablets: virtual joystick (left), drag to look (right), round action buttons
/// arranged in an arc around the main "Tomar" button (bottom right), styled like the HUD (dark glass + gold ring).
/// Exposes a tiny static API that BartenderDesktopPlayer reads together with keyboard/mouse.
/// </summary>
[DefaultExecutionOrder(-100)]
[DisallowMultipleComponent]
public sealed class BartenderTouch : MonoBehaviour
{
    /// <summary>True when a touchscreen is the main input (phones, tablets) and the overlay should show.</summary>
    public static bool Active { get; private set; }
    public static Vector2 Move { get; private set; }
    /// <summary>Look rotation this frame, in degrees (x = yaw right, y = pitch up).</summary>
    public static Vector2 Look { get; private set; }
    public static bool Action { get; private set; }     // E: grab / drop / hand over / pour / sit
    public static bool Throw { get; private set; }      // Q
    public static bool Kick { get; private set; }       // F
    public static bool Drink { get; private set; }      // R
    public static bool Jump { get; private set; }
    public static bool AttackDown { get; private set; }
    public static bool AttackHeld { get; private set; }
    public static bool NextTool { get; private set; }

    const float LookDegreesPerPixel = 0.16f;
    const float JoystickRadiusInches = 0.5f;

    static readonly Color Glass = new Color(0.06f, 0.05f, 0.09f, 0.55f);
    static readonly Color GlassPressed = new Color(1f, 0.82f, 0.28f, 0.85f);
    static readonly Color Ring = new Color(1f, 0.82f, 0.28f, 0.9f);
    static readonly Color RingSoft = new Color(1f, 0.96f, 0.88f, 0.35f);
    static readonly Color Label = new Color(1f, 0.96f, 0.88f, 1f);
    static readonly Color LabelPressed = new Color(0.12f, 0.08f, 0.02f, 1f);

    enum B { Action, Throw, Kick, Jump, Drink, Tool, Pause }

    // Buttons are circles in GUI coordinates (origin top-left, y down).
    struct Btn { public string label; public Vector2 center; public float radius; public int touchId; public bool down; public bool primary; }

    readonly Btn[] buttons = new Btn[7];
    int joyId = -1, lookId = -1;
    Vector2 joyOrigin, joyNow;   // screen coordinates (y up)
    GUIStyle style;
    static Texture2D disk, ring;
    static Font font;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (FindFirstObjectByType<BartenderTouch>() != null) return;
        if (!Application.isMobilePlatform) return;   // PC uses keyboard + mouse; use ForceForTest to try it
        new GameObject("Controles tactiles").AddComponent<BartenderTouch>();
    }

    public static void ForceForTest()
    {
        if (FindFirstObjectByType<BartenderTouch>() == null) new GameObject("Controles tactiles").AddComponent<BartenderTouch>();
    }

    void OnEnable()
    {
        EnhancedTouchSupport.Enable();
        Active = true;
        DontDestroyOnLoad(gameObject);
        for (int i = 0; i < buttons.Length; i++) buttons[i].touchId = -1;
    }

    void OnDisable() { EnhancedTouchSupport.Disable(); Active = false; Clear(); }

    static void Clear()
    {
        Move = Look = Vector2.zero;
        Action = Throw = Kick = Drink = Jump = AttackDown = AttackHeld = NextTool = false;
    }

    static float Dpi => Screen.dpi > 1f ? Screen.dpi : 160f;

    // ---- Layout ---------------------------------------------------------------------------

    void Layout()
    {
        Rect safe = Screen.safeArea;
        // Safe area in GUI coordinates (y down).
        float left = safe.xMin, right = safe.xMax, top = Screen.height - safe.yMax, bottom = Screen.height - safe.yMin;

        float unit = Mathf.Clamp(Dpi * 0.36f, 52f, 150f);   // small button diameter in pixels
        float m = unit * 0.3f;
        float bigR = unit * 0.72f, smallR = unit * 0.5f;

        // Main button in the bottom-right corner; the others sit on an arc around it (left → up).
        Vector2 main = new Vector2(right - m - bigR, bottom - m - bigR);
        Set(B.Action, "Tomar", main, bigR, true);

        float d = bigR + smallR + unit * 0.22f;
        Vector2 Arc(float degrees)
        {
            float a = degrees * Mathf.Deg2Rad;
            return main + new Vector2(Mathf.Cos(a), -Mathf.Sin(a)) * d;
        }
        Set(B.Throw, "Lanzar", Arc(180f), smallR, false);
        Set(B.Kick, "Patada", Arc(140f), smallR, false);
        Set(B.Jump, "Saltar", Arc(100f), smallR, false);
        Set(B.Drink, "Beber", Arc(62f), smallR, false);

        // Top-right corner: pause, and the tool switch next to it.
        float pauseR = unit * 0.38f;
        Vector2 pause = new Vector2(right - m - pauseR, top + m + pauseR);
        Set(B.Pause, "II", pause, pauseR, false);
        Set(B.Tool, "Arma", pause + new Vector2(-(pauseR + smallR * 0.85f + m), 0f), smallR * 0.85f, false);

        _ = left;
    }

    void Set(B b, string label, Vector2 center, float radius, bool primary)
    {
        ref var btn = ref buttons[(int)b];
        btn.label = label; btn.center = center; btn.radius = radius; btn.primary = primary;
    }

    // ---- Input ----------------------------------------------------------------------------

    void Update()
    {
        Layout();
        Move = Vector2.zero;
        Look = Vector2.zero;
        Action = Throw = Kick = Drink = Jump = NextTool = AttackDown = false;

        foreach (var touch in Touch.activeTouches)
        {
            Vector2 p = touch.screenPosition;
            int id = touch.touchId;
            var phase = touch.phase;
            bool began = phase == TouchPhase.Began;
            bool ended = phase == TouchPhase.Ended || phase == TouchPhase.Canceled;

            if (began)
            {
                int hit = HitButton(p);
                if (hit >= 0) { buttons[hit].touchId = id; Press((B)hit); continue; }
                if (p.x < Screen.width * 0.4f && joyId < 0) { joyId = id; joyOrigin = joyNow = p; continue; }
                if (lookId < 0) lookId = id;
            }

            if (id == joyId)
            {
                if (ended) { joyId = -1; continue; }
                joyNow = p;
                Move = Vector2.ClampMagnitude((joyNow - joyOrigin) / (Dpi * JoystickRadiusInches), 1f);
            }
            else if (id == lookId)
            {
                if (ended)
                {
                    // A quick tap with little movement is a punch / swing.
                    bool tap = (touch.time - touch.startTime) < 0.25f && (p - touch.startScreenPosition).magnitude < Dpi * 0.12f;
                    if (tap) AttackDown = true;
                    lookId = -1;
                    continue;
                }
                Look += touch.delta * LookDegreesPerPixel;   // screen y is up: finger up = look up
            }
        }

        // The mop scrubs while a finger stays on the look area.
        AttackHeld = lookId >= 0 && IsMopHeld();
        if (AttackHeld) AttackDown = true;

        for (int i = 0; i < buttons.Length; i++)
        {
            bool stillDown = false;
            foreach (var touch in Touch.activeTouches)
                if (touch.touchId == buttons[i].touchId && touch.phase != TouchPhase.Ended && touch.phase != TouchPhase.Canceled) stillDown = true;
            buttons[i].down = stillDown;
            if (!stillDown) buttons[i].touchId = -1;
        }
    }

    static bool IsMopHeld() => BartenderInventory.Instance != null && BartenderInventory.Instance.Current == BartenderTool.Mop;

    int HitButton(Vector2 screenPos)
    {
        Vector2 gui = new Vector2(screenPos.x, Screen.height - screenPos.y);
        int best = -1;
        float bestD = float.MaxValue;
        for (int i = 0; i < buttons.Length; i++)
        {
            // A little slack around each circle: fingers are fat and the buttons are close together.
            float d = (gui - buttons[i].center).magnitude;
            if (d <= buttons[i].radius * 1.15f && d < bestD) { bestD = d; best = i; }
        }
        return best;
    }

    void Press(B b)
    {
        switch (b)
        {
            case B.Action: Action = true; break;
            case B.Throw: Throw = true; break;
            case B.Kick: Kick = true; break;
            case B.Drink: Drink = true; break;
            case B.Jump: Jump = true; break;
            case B.Tool: NextTool = true; BartenderInventory.Instance?.Next(); break;
            case B.Pause: BartenderGameManager.Instance?.TogglePause(); break;
        }
    }

    // ---- Drawing --------------------------------------------------------------------------

    void OnGUI()
    {
        var game = BartenderGameManager.Instance;
        if (game != null && game.State != BartenderGameState.Playing && game.State != BartenderGameState.Lobby) return;
        EnsureTextures();
        if (style == null)
        {
            if (font == null) font = Resources.Load<Font>("Fonts/TouchFont");
            style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, wordWrap = false, clipping = TextClipping.Overflow };
            if (font != null) style.font = font;
        }

        // Joystick: a soft ring where the thumb landed (or a hint where it can go) and a solid knob.
        float joyR = Dpi * JoystickRadiusInches;
        if (joyId >= 0)
        {
            Vector2 o = Gui(joyOrigin);
            Draw(disk, o, joyR, new Color(0.06f, 0.05f, 0.09f, 0.35f));
            Draw(ring, o, joyR, RingSoft);
            Vector2 knob = o + Vector2.ClampMagnitude(Gui(joyNow) - o, joyR);
            Draw(disk, knob, joyR * 0.42f, new Color(1f, 0.96f, 0.88f, 0.75f));
            Draw(ring, knob, joyR * 0.42f, Ring);
        }
        else
        {
            Rect safe = Screen.safeArea;
            Vector2 hint = new Vector2(safe.xMin + joyR * 1.5f, Screen.height - safe.yMin - joyR * 1.5f);
            Draw(disk, hint, joyR, new Color(0.06f, 0.05f, 0.09f, 0.22f));
            Draw(ring, hint, joyR, new Color(1f, 0.96f, 0.88f, 0.18f));
            Draw(disk, hint, joyR * 0.42f, new Color(1f, 0.96f, 0.88f, 0.22f));
        }

        for (int i = 0; i < buttons.Length; i++)
        {
            var btn = buttons[i];
            Draw(disk, btn.center, btn.radius, btn.down ? GlassPressed : Glass);
            Draw(ring, btn.center, btn.radius, btn.primary || btn.down ? Ring : RingSoft);

            style.fontSize = Mathf.RoundToInt(btn.radius * (btn.primary ? 0.42f : (btn.label.Length <= 2 ? 0.6f : 0.36f)));
            var r = new Rect(btn.center.x - btn.radius, btn.center.y - btn.radius, btn.radius * 2f, btn.radius * 2f);
            if (!btn.down)
            {
                style.normal.textColor = new Color(0f, 0f, 0f, 0.6f);
                GUI.Label(new Rect(r.x + 1.5f, r.y + 2f, r.width, r.height), btn.label, style);
            }
            style.normal.textColor = btn.down ? LabelPressed : Label;
            GUI.Label(r, btn.label, style);
        }
        GUI.color = Color.white;
    }

    static Vector2 Gui(Vector2 screen) => new Vector2(screen.x, Screen.height - screen.y);

    static void Draw(Texture2D tex, Vector2 center, float radius, Color color)
    {
        GUI.color = color;
        GUI.DrawTexture(new Rect(center.x - radius, center.y - radius, radius * 2f, radius * 2f), tex);
        GUI.color = Color.white;
    }

    // Anti-aliased disk and ring, generated once (no texture assets needed).
    static void EnsureTextures()
    {
        if (disk != null && ring != null) return;
        const int size = 128;
        const float edge = 1.5f;
        float c = (size - 1) * 0.5f, outer = size * 0.5f - 1f, inner = outer - size * 0.06f;
        disk = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        ring = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        var dp = new Color32[size * size];
        var rp = new Color32[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c));
                float aOut = Mathf.Clamp01((outer - d) / edge + 0.5f);
                float aIn = Mathf.Clamp01((d - inner) / edge + 0.5f);
                dp[y * size + x] = new Color32(255, 255, 255, (byte)(aOut * 255));
                rp[y * size + x] = new Color32(255, 255, 255, (byte)(aOut * aIn * 255));
            }
        disk.SetPixels32(dp); disk.Apply();
        ring.SetPixels32(rp); ring.Apply();
    }
}
