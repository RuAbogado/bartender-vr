using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Builds the main menu, pause, victory and defeat panels with BartenderUi and shows the right one for the current
/// BartenderGameState. Desktop: drawn over the screen (mouse). VR: a floating panel in front of the player (ray + trigger).
/// </summary>
[DisallowMultipleComponent]
public sealed class BartenderMenus : MonoBehaviour
{
    const float WorldDistance = 0.8f;
    const float WorldScale = 0.00082f;
    static readonly Vector2 ButtonSize = new Vector2(640f, 98f);

    static readonly Vector2 TopCenter = new Vector2(0.5f, 1f);
    static readonly Vector2 Center = new Vector2(0.5f, 0.5f);

    BartenderGameManager game;
    BartenderMenuPointer pointer;
    Canvas canvas;
    RectTransform root;
    GameObject panelObject, dimObject;

    void Start()
    {
        game = BartenderGameManager.Instance;
        pointer = GetComponent<BartenderMenuPointer>();
        if (pointer == null) pointer = gameObject.AddComponent<BartenderMenuPointer>();

        root = BartenderUi.NewCanvas("Menu Canvas", transform, WorldScale, out canvas);
        canvas.sortingOrder = 10;

        if (game == null) { Debug.LogWarning("BartenderMenus: no BartenderGameManager in scene."); return; }
        game.StateChanged += OnState;
        BartenderNet.Changed += OnNetChanged;
        if (UnityEngine.InputSystem.Keyboard.current != null) UnityEngine.InputSystem.Keyboard.current.onTextInput += TypeChar;
        OnState(game.State);
    }

    void OnDestroy()
    {
        if (game != null) game.StateChanged -= OnState;
        BartenderNet.Changed -= OnNetChanged;
        if (UnityEngine.InputSystem.Keyboard.current != null) UnityEngine.InputSystem.Keyboard.current.onTextInput -= TypeChar;
    }

    void LateUpdate()
    {
        if (canvas != null && canvas.renderMode == RenderMode.ScreenSpaceCamera && canvas.worldCamera == null)
            canvas.worldCamera = Camera.main;
    }

    void OnState(BartenderGameState state)
    {
        ClearPanel();
        onlineShown = false;
        pointer.MenuVisible = state != BartenderGameState.Playing && state != BartenderGameState.Lobby;
        canvas.enabled = state != BartenderGameState.Playing;
        switch (state)
        {
            case BartenderGameState.Menu: BuildMainMenu(); break;
            case BartenderGameState.Paused: BuildPause(); break;
            case BartenderGameState.Won: BuildWon(); break;
            case BartenderGameState.Lost: BuildLost(); break;
            case BartenderGameState.Lobby: BuildLobby(); break;
        }
        if (state != BartenderGameState.Playing) PlaceInFrontOfPlayer();
    }

    // ---- Panels ---------------------------------------------------------------------------

    void BuildMainMenu()
    {
        // Opened from a shared link (?sala=CODE) or already in a room: go straight to the online screen.
        if (!urlChecked)
        {
            urlChecked = true;
            string fromUrl = BartenderNet.CodeFromUrl();
            if (!string.IsNullOrEmpty(fromUrl) && !BartenderNet.InRoom) { typedCode = fromUrl; BartenderNet.JoinRoom(fromUrl); }
        }
        if (BartenderNet.Busy) { BuildOnline(); return; }

        var panel = StartPanel("BARTENDER VR", (BartenderUi.DesktopMode ? "Haz clic en una opción" : "Apunta con el control y pulsa el gatillo") + "\nVersión " + Application.version + " · Grifos frente a ti · Refrigerador atrás a la izquierda", 6);
        AddButton(panel, 0, "Jugar - Nivel 1", () => game.StartLevel(0));
        AddButton(panel, 1, "Nivel 2 - Hora pico", () => game.StartLevel(1));
        AddButton(panel, 2, "Nivel 3 - Noche loca", () => game.StartLevel(2));
        AddButton(panel, 3, "Jugar en línea", () => { ClearPanel(); BuildOnline(); });
        AddButton(panel, 4, "Cómo jugar", ShowHowToPlay);
        AddButton(panel, 5, "Salir", () => game.QuitApplication());
    }

    // ---- Online rooms ---------------------------------------------------------------------

    static bool urlChecked;
    static string typedCode = "";
    bool onlineShown;

    const string CodeKeys = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";

    void BuildOnline()
    {
        onlineShown = true;
        string status = string.IsNullOrEmpty(BartenderNet.Status) ? "" : BartenderNet.Status;
        if (BartenderNet.Busy)
        {
            StartPanel("EN LÍNEA", status + "\nUn momento...", 0, 160f);
            return;
        }

        // Code box + on-screen keyboard (works with mouse, finger and the real keyboard).
        const float keyW = 132f, keyH = 84f, gap = 10f;
        const int cols = 9;
        int rows = Mathf.CeilToInt(CodeKeys.Length / (float)cols);
        float keypadH = rows * (keyH + gap);
        var panel = StartPanel("JUGAR EN LÍNEA", status.Length > 0 ? status : "Crea una sala o escribe el código de tu amigo", 0, 60f, 34f);
        var panelRt = (RectTransform)panel;
        float top = -230f;

        var box = BartenderUi.Panel(panel, "Caja de codigo", TopCenter, new Vector2(0f, top), new Vector2(620f, 110f), new Color(0f, 0f, 0f, 0.55f), true, 3f);
        string shown = typedCode.Length > 0 ? typedCode + (typedCode.Length < 6 ? "_" : "") : "CÓDIGO";
        BartenderUi.Text(box.transform, "Codigo", Center, Vector2.zero, new Vector2(600f, 110f), shown, 78f,
            typedCode.Length > 0 ? BartenderUi.Gold : BartenderUi.Dim, TextAlignmentOptions.Center, true);
        top -= 130f;

        float rowW = cols * keyW + (cols - 1) * gap;
        for (int i = 0; i < CodeKeys.Length; i++)
        {
            char c = CodeKeys[i];
            int r = i / cols, col = i % cols;
            float x = -rowW * 0.5f + keyW * 0.5f + col * (keyW + gap);
            AddButtonAt(panel, new Vector2(x, top - r * (keyH + gap)), new Vector2(keyW, keyH), c.ToString(), () => TypeChar(c), 44f);
        }
        top -= keypadH + 10f;

        float half = (rowW - gap) * 0.5f;
        AddButtonAt(panel, new Vector2(-half * 0.5f - gap * 0.5f, top), new Vector2(half, 96f), "Borrar", () => TypeChar('\b'));
        AddButtonAt(panel, new Vector2(half * 0.5f + gap * 0.5f, top), new Vector2(half, 96f),
            typedCode.Length >= 4 ? $"Unirse a {typedCode}" : "Unirse", () => BartenderNet.JoinRoom(typedCode), 46f, typedCode.Length >= 4);
        top -= 96f + gap;
        AddButtonAt(panel, new Vector2(-half * 0.5f - gap * 0.5f, top), new Vector2(half, 96f), "Crear sala nueva", () => BartenderNet.CreateRoom());
        AddButtonAt(panel, new Vector2(half * 0.5f + gap * 0.5f, top), new Vector2(half, 96f), "Volver", () => { onlineShown = false; ClearPanel(); BuildMainMenu(); });
        top -= 96f + 40f;

        panelRt.sizeDelta = new Vector2(Mathf.Max(panelRt.sizeDelta.x, rowW + 80f), -top);
    }

    // Online lobby: a strip at the top of the screen while everyone walks around the bar.
    void BuildLobby()
    {
        canvas.enabled = true;
        var level = BartenderLevelConfig.Get(BartenderNet.LobbyLevel);
        var panel = BartenderUi.Panel(root, "Sala en linea", TopCenter, new Vector2(0f, -30f), new Vector2(1320f, 300f), new Color(0.05f, 0.04f, 0.08f, 0.9f), true, 3f);
        panelObject = panel.gameObject;
        var t = panel.transform;
        string who = BartenderNet.IsHost ? "Eres el anfitrión" : "Invitado";
        BartenderUi.Text(t, "Titulo", TopCenter, new Vector2(0f, -18f), new Vector2(1280f, 80f),
            $"SALA <color=#FFFFFF>{BartenderNet.Code}</color>  ·  {BartenderNet.LobbyTotal}/{BartenderNet.MaxPlayers} jugadores", 60f, BartenderUi.Gold, TextAlignmentOptions.Center, true);
        string line = BartenderNet.Countdown >= 0f
            ? $"¡Todos listos! Empieza en {Mathf.CeilToInt(BartenderNet.Countdown)}..."
            : $"{level.name}  ·  Listos {BartenderNet.ReadyCount}/{BartenderNet.LobbyTotal}  ·  {who}";
        BartenderUi.Text(t, "Estado", TopCenter, new Vector2(0f, -100f), new Vector2(1280f, 60f), line, 38f, BartenderUi.Cream, TextAlignmentOptions.Center);

        bool host = BartenderNet.IsHost;
        float w = host ? 400f : 560f, y = -180f;
        string readyLabel = BartenderNet.LocalReady ? "LISTO (L)" : "Estoy listo (L)";
        if (host)
        {
            AddButtonAt(t, new Vector2(-420f, y), new Vector2(w, 96f), readyLabel, BartenderNet.ToggleReady, 42f, true, BartenderNet.LocalReady);
            AddButtonAt(t, new Vector2(0f, y), new Vector2(w, 96f), "Cambiar nivel (N)", BartenderNet.NextLevelChoice, 42f);
            AddButtonAt(t, new Vector2(420f, y), new Vector2(w, 96f), "Cerrar sala (X)", () => BartenderNet.LeaveRoom(), 42f);
        }
        else
        {
            AddButtonAt(t, new Vector2(-290f, y), new Vector2(w, 96f), readyLabel, BartenderNet.ToggleReady, 42f, true, BartenderNet.LocalReady);
            AddButtonAt(t, new Vector2(290f, y), new Vector2(w, 96f), "Salir (X)", () => BartenderNet.LeaveRoom(), 42f);
        }
    }

    void OnNetChanged()
    {
        if (game == null) return;
        if (game.State == BartenderGameState.Lobby) { ClearPanel(); BuildLobby(); }
        else if (onlineShown && game.State == BartenderGameState.Menu) { ClearPanel(); BuildOnline(); }
    }

    void TypeChar(char c)
    {
        if (!onlineShown || BartenderNet.InRoom || BartenderNet.Busy || game == null || game.State != BartenderGameState.Menu) return;
        if (c == '\b') { if (typedCode.Length > 0) typedCode = typedCode.Substring(0, typedCode.Length - 1); }
        else if (char.IsLetterOrDigit(c) && typedCode.Length < 6) typedCode += char.ToUpperInvariant(c);
        else return;
        OnNetChanged();
    }


    public const string HowToPlayText =
        "<b>Objetivo:</b> cuida la <color=#FFD147>REPUTACIÓN</color> del bar. Llega a la meta antes de que acabe el turno; si baja a 0, el bar cierra.\n\n" +
        "<b>Servir:</b> toma un vaso del estante, ponlo bajo el grifo y jala la palanca con la otra mano (en PC, E o clic). Suéltalo frente al cliente o en la zona verde.\n" +
        "<b>Cerveza:</b> abre el refrigerador y saca una botella. <b>Sangría:</b> mezcla el vaso con la cucharilla antes de entregarlo.\n\n" +
        "<b>Encargos:</b> cúmplelos para ganar reputación y propinas extra.\n" +
        "<b>Borrachos:</b> noquéalos (puños o bate), arrástralos a la puerta y limpia el vómito con el trapeador.\n" +
        "<b>Beber:</b> un trago te devuelve resistencia pero te emborracha (todo se mueve); si te pasas te desmayas y el bar pierde reputación.\n\n" +
        "<b>Teclado:</b> WASD mover · ratón mirar · E tomar / servir / entregar / sentarse · R beber · clic golpear · Q lanzar · F patear · 1-2-3 herramientas · Esc pausa · H ayuda\n" +
        "<b>VR:</b> grip agarrar · gatillo usar · stick moverse · B cambiar herramienta · menú pausa";

    void ShowHowToPlay()
    {
        ClearPanel();
        var panel = StartPanel("CÓMO JUGAR", HowToPlayText, 1, 640f, 32f);
        AddButton(panel, 0, "Volver", () => { ClearPanel(); BuildMainMenu(); PlaceInFrontOfPlayer(); });
    }

    void BuildPause()
    {
        var panel = StartPanel("PAUSA", $"{game.Level.name}\nReputación {Mathf.RoundToInt(game.Reputation)} / meta {game.Level.reputationGoal} · Propinas ${game.Score}", 3);
        AddButton(panel, 0, "Reanudar", () => game.Resume());
        AddButton(panel, 1, "Reiniciar nivel", () => game.Retry());
        AddButton(panel, 2, "Menu principal", () => game.QuitToMenu());
    }

    void BuildWon()
    {
        string title = game.IsLastLevel ? "¡GANASTE EL BAR!" : "¡NIVEL SUPERADO!";
        int buttons = game.IsLastLevel ? 2 : 3;
        var panel = StartPanel(title, $"Reputación {Mathf.RoundToInt(game.Reputation)} (meta {game.Level.reputationGoal}) · Propinas ${game.Score}\nPedidos servidos: {game.OrdersServed} · Encargos: {MissionSummary()}", buttons);
        int row = 0;
        if (!game.IsLastLevel) AddButton(panel, row++, "Siguiente nivel", () => game.NextLevel());
        AddButton(panel, row++, "Repetir nivel", () => game.Retry());
        AddButton(panel, row, "Menu principal", () => game.QuitToMenu());
    }

    void BuildLost()
    {
        string reason = game.Reputation <= 0f ? "El bar cerró: perdió toda su reputación"
            : game.Resistance <= 0f ? "Los borrachos te vencieron"
            : "El turno terminó sin llegar a la meta de reputación";
        var panel = StartPanel("DERROTA", $"{reason}\nReputación {Mathf.RoundToInt(game.Reputation)} / meta {game.Level.reputationGoal} · Encargos: {MissionSummary()}", 2);
        AddButton(panel, 0, "Reintentar", () => game.Retry());
        AddButton(panel, 1, "Menu principal", () => game.QuitToMenu());
    }

    static string MissionSummary()
    {
        var board = BartenderMissionBoard.Instance;
        return board == null ? "-" : $"{board.CompletedCount}/{board.TotalCount}";
    }

    // ---- Construction helpers -------------------------------------------------------------

    float bodyHeight = 100f;

    Transform StartPanel(string title, string body, int buttons, float detailHeight = 100f, float detailSize = 38f)
    {
        bodyHeight = detailHeight;
        float height = 190f + detailHeight + buttons * 118f;
        // Desktop: dim the game behind the panel so the menu is the only thing to read.
        if (BartenderUi.DesktopMode)
        {
            var dim = BartenderUi.Panel(root, "Atenuado", Center, Vector2.zero, BartenderUi.ReferenceSize * 1.2f, new Color(0f, 0f, 0f, 0.5f), false, 0.01f);
            dimObject = dim.gameObject;
        }
        float width = detailHeight > 200f ? 1500f : 1000f;
        var panel = BartenderUi.Panel(root, "Panel de menu", Center, Vector2.zero, new Vector2(width, height), new Color(0.05f, 0.04f, 0.08f, 0.98f), true, 3f);
        panelObject = panel.gameObject;
        // The panel was created with its pivot at the centre anchor; re-anchor to the top for easy layout.
        var t = panel.transform;
        BartenderUi.Text(t, "Titulo", TopCenter, new Vector2(0f, -34f), new Vector2(width - 60f, 110f), title, 92f, BartenderUi.Gold, TextAlignmentOptions.Center, true);
        var detail = BartenderUi.Text(t, "Detalle", TopCenter, new Vector2(0f, -156f), new Vector2(width - 100f, detailHeight), body, detailSize, BartenderUi.Cream,
            detailHeight > 200f ? TextAlignmentOptions.TopLeft : TextAlignmentOptions.Center);
        if (detailHeight > 200f) detail.textWrappingMode = TextWrappingModes.Normal;
        return t;
    }

    void AddButton(Transform panel, int row, string label, Action onPress)
        => AddButtonAt(panel, new Vector2(0f, -180f - bodyHeight - row * 118f), ButtonSize, label, onPress);

    void AddButtonAt(Transform panel, Vector2 pos, Vector2 size, string label, Action onPress, float fontSize = 46f, bool enabled = true, bool highlighted = false)
    {
        var rt = BartenderUi.Rect(panel, "Boton " + label, TopCenter, pos, size);
        var image = rt.gameObject.AddComponent<Image>();
        image.sprite = Resources.Load<Sprite>("UI/button_round");
        image.type = Image.Type.Sliced;
        image.pixelsPerUnitMultiplier = 2f;
        var baseColor = !enabled ? new Color(0.25f, 0.22f, 0.3f, 1f) : highlighted ? new Color(0.2f, 0.62f, 0.32f, 1f) : BartenderUi.Purple;
        image.color = baseColor;

        if (enabled)
        {
            var pressable = rt.gameObject.AddComponent<BartenderPressable>();
            pressable.ScreenSpace = BartenderUi.DesktopMode;
            pressable.Setup(image, baseColor, highlighted ? new Color(0.3f, 0.8f, 0.42f, 1f) : BartenderUi.PurpleHover);
            pressable.Pressed += onPress;

            // Collider so the VR ray can hit the button (the rect pivot is top-centre). Screen-space menus are hit-tested
            // in pixels instead; a collider there would sit in the world at pixel coordinates.
            if (!BartenderUi.DesktopMode)
            {
                var box = rt.gameObject.AddComponent<BoxCollider>();
                box.center = new Vector3(0f, -size.y * 0.5f, 0f);
                box.size = new Vector3(size.x, size.y, 12f);
            }
        }

        BartenderUi.Text(rt, "Etiqueta", Center, Vector2.zero, size, label, fontSize, enabled ? BartenderUi.Cream : BartenderUi.Dim, TextAlignmentOptions.Center, true);
    }

    void PlaceInFrontOfPlayer()
    {
        if (canvas.renderMode != RenderMode.WorldSpace) return;
        var cam = Camera.main;
        if (cam == null) return;
        Vector3 forward = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up);
        if (forward.sqrMagnitude < 0.01f) forward = Vector3.forward;
        forward.Normalize();
        // Slightly below eye level and nearer than the counter items, so nothing hides the buttons.
        Vector3 pos = cam.transform.position + forward * WorldDistance + Vector3.down * 0.05f;
        canvas.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(forward, Vector3.up));
    }

    void ClearPanel()
    {
        if (panelObject != null) Destroy(panelObject);
        if (dimObject != null) Destroy(dimObject);
        panelObject = dimObject = null;
    }
}
