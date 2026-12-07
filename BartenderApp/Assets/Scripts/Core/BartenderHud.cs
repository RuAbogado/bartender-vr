using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Heads-up display built with BartenderUi: status panel (time, the bar's reputation with the level goal, tips),
/// resistance and combo, alert toast, the shift's tasks, a big order card for the customer who is about to lose
/// patience, and the tool bar.
/// On desktop it is drawn over the screen; in VR it floats in front of the player and follows the view smoothly.
/// </summary>
[DisallowMultipleComponent]
public sealed class BartenderHud : MonoBehaviour
{
    [SerializeField] float worldDistance = 1.3f;
    const float worldScale = 0.0005f;   // 2560 px -> ~1.3 m in VR
    [SerializeField] float followSpeed = 4f;
    [SerializeField] float toastSeconds = 2.6f;

    static readonly Vector2 TopCenter = new Vector2(0.5f, 1f);
    static readonly Vector2 BottomCenter = new Vector2(0.5f, 0f);
    static readonly Vector2 LeftMiddle = new Vector2(0f, 0.5f);
    static readonly Vector2 Center = new Vector2(0.5f, 0.5f);
    static readonly Vector2 TopLeft = new Vector2(0f, 1f);
    const float ReputationBarWidth = 420f;

    BartenderGameManager game;
    Canvas canvas;
    RectTransform root;
    Transform head;
    bool placed;
    float toastUntil;
    float repFlashUntil;
    BartenderMissionBoard missions;

    TextMeshProUGUI timeValue, scoreValue, repValue, repLabel, comboText, toastText, orderKind, orderName, orderHint, orderFill, missionsTitle;
    Image repFill, resistanceFill, drunkFill, patienceFill, swatch;
    GameObject drunkPanel;
    RectTransform repGoalMarker;
    readonly TextMeshProUGUI[] missionLines = new TextMeshProUGUI[BartenderMissionBoard.ActiveCount];
    Image[] slotBackground = new Image[3];
    TextMeshProUGUI[] slotName = new TextMeshProUGUI[3];
    GameObject comboPanel, toastPanel, orderCardObject;

    static readonly string[] ToolNames = { "Puños", "Trapeador", "Bate" };

    void Start()
    {
        game = BartenderGameManager.Instance;
        Build();
        if (game == null) { Debug.LogWarning("BartenderHud: no BartenderGameManager in scene."); return; }

        game.ScoreChanged += OnScore;
        game.ReputationChanged += OnReputation;
        game.ResistanceChanged += OnResistance;
        game.DrunkennessChanged += OnDrunkenness;
        game.ComboChanged += OnCombo;
        game.AlertRaised += OnAlert;
        game.StateChanged += OnState;
        var inventory = BartenderInventory.Instance;
        if (inventory != null)
        {
            inventory.Changed += OnToolChanged;
            OnToolChanged(inventory.Current);
        }

        OnScore(game.Score, 0);
        OnReputation(game.Reputation, 0f);
        OnResistance(game.Resistance);
        OnDrunkenness(game.Drunkenness);
        OnCombo(game.Combo);
        OnState(game.State);
    }

    void OnDestroy()
    {
        if (BartenderInventory.Instance != null) BartenderInventory.Instance.Changed -= OnToolChanged;
        if (game == null) return;
        game.ScoreChanged -= OnScore;
        game.ReputationChanged -= OnReputation;
        if (missions != null) missions.Changed -= OnMissions;
        game.ResistanceChanged -= OnResistance;
        game.DrunkennessChanged -= OnDrunkenness;
        game.ComboChanged -= OnCombo;
        game.AlertRaised -= OnAlert;
        game.StateChanged -= OnState;
    }

    void LateUpdate()
    {
        if (canvas == null || game == null) return;

        if (canvas.renderMode == RenderMode.ScreenSpaceCamera)
        {
            if (canvas.worldCamera == null) canvas.worldCamera = Camera.main;
        }
        else Follow();

        if (game.State == BartenderGameState.Playing || game.State == BartenderGameState.Paused)
        {
            int t = Mathf.CeilToInt(game.TimeLeft);
            timeValue.text = $"{t / 60}:{t % 60:00}";
            timeValue.color = game.TimeLeft <= 30f ? BartenderUi.Red : BartenderUi.Cream;
        }

        RefreshOrderCard();
        if (missions == null && BartenderMissionBoard.Instance != null)
        {
            missions = BartenderMissionBoard.Instance;
            missions.Changed += OnMissions;
            OnMissions();
        }
        // Reputation bar flashes red for a moment when the bar loses reputation.
        repFill.color = Time.unscaledTime < repFlashUntil && Mathf.Repeat(Time.unscaledTime * 6f, 1f) < 0.5f ? BartenderUi.Red : ReputationColor(game.Reputation);

        if (toastPanel.activeSelf && Time.unscaledTime > toastUntil) toastPanel.SetActive(false);
    }

    void Follow()
    {
        if (head == null && Camera.main != null) head = Camera.main.transform;
        if (head == null) return;
        // Keep the panel in front of the view, but smoothly so head motion stays comfortable.
        Vector3 flatForward = Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized;
        if (flatForward.sqrMagnitude < 0.01f) flatForward = transform.forward;
        Vector3 target = head.position + flatForward * worldDistance;
        float k = placed ? 1f - Mathf.Exp(-followSpeed * Time.unscaledDeltaTime) : 1f;
        placed = true;
        transform.position = Vector3.Lerp(transform.position, target, k);
        Quaternion look = Quaternion.LookRotation(transform.position - head.position, Vector3.up);
        transform.rotation = Quaternion.Slerp(transform.rotation, look, k);
    }

    // ---- Events ---------------------------------------------------------------------------

    void OnScore(int score, int delta) => scoreValue.text = $"${score}";

    void OnReputation(float reputation, float delta)
    {
        float f = Mathf.Clamp01(reputation / BartenderGameManager.MaxReputation);
        repFill.fillAmount = f;
        int goal = game.Level.reputationGoal;
        repValue.text = $"{Mathf.RoundToInt(reputation)}";
        repLabel.text = $"REPUTACIÓN  (meta {goal})";
        repValue.color = reputation >= goal ? BartenderUi.Green : BartenderUi.Cream;
        repGoalMarker.anchoredPosition = new Vector2(-ReputationBarWidth * 0.5f + ReputationBarWidth * goal / BartenderGameManager.MaxReputation, repGoalMarker.anchoredPosition.y);
        if (delta < -0.01f) repFlashUntil = Time.unscaledTime + 0.8f;
    }

    static Color ReputationColor(float reputation) =>
        reputation < 25f ? BartenderUi.Red : reputation < 50f ? new Color(1f, 0.6f, 0.25f) : BartenderUi.Green;

    void OnMissions()
    {
        if (missions == null) return;
        var list = missions.Active;
        missionsTitle.text = $"ENCARGOS  {missions.CompletedCount}/{missions.TotalCount}";
        for (int i = 0; i < missionLines.Length; i++)
        {
            missionLines[i].gameObject.SetActive(i < list.Count);
            if (i < list.Count) missionLines[i].text = "• " + list[i].Label;
        }
    }

    void OnResistance(float value)
    {
        float f = Mathf.Clamp01(value / BartenderGameManager.MaxResistance);
        resistanceFill.fillAmount = f;
        resistanceFill.color = Color.Lerp(BartenderUi.Red, BartenderUi.Green, f);
    }

    void OnDrunkenness(float value)
    {
        float f = Mathf.Clamp01(value / BartenderGameManager.MaxDrunkenness);
        drunkPanel.SetActive(value > 0.5f);
        drunkFill.fillAmount = f;
        drunkFill.color = Color.Lerp(new Color(1f, 0.82f, 0.28f), new Color(0.75f, 0.35f, 0.95f), f);
    }

    void OnCombo(int combo)
    {
        comboPanel.SetActive(combo > 1);
        comboText.text = $"COMBO x{combo}";
    }

    void OnAlert(string message)
    {
        toastText.text = message;
        toastPanel.SetActive(true);
        toastUntil = Time.unscaledTime + toastSeconds;
    }

    void OnState(BartenderGameState state)
    {
        // Menus / pause / end screens have their own panels; the HUD is only for playing.
        canvas.enabled = state == BartenderGameState.Playing;
    }

    void OnToolChanged(BartenderTool tool)
    {
        for (int i = 0; i < slotBackground.Length; i++)
        {
            bool selected = i == (int)tool;
            slotBackground[i].color = selected ? new Color(0.42f, 0.30f, 0.06f, 0.95f) : BartenderUi.PanelDark;
            slotName[i].color = selected ? BartenderUi.Gold : BartenderUi.Dim;
        }
    }

    void RefreshOrderCard()
    {
        var spawner = BartenderCustomerSpawner.Instance;
        var customer = spawner != null ? spawner.MostUrgent() : null;
        bool has = customer != null;
        orderCardObject.SetActive(has);   // no customer waiting: no card (nothing to say)
        if (!has) return;

        orderKind.text = customer.IsDrunk ? "BORRACHO" : "CLIENTE";
        orderKind.color = customer.IsDrunk ? BartenderUi.Red : BartenderUi.Dim;
        orderName.text = customer.DrinkName;
        orderHint.text = customer.DrinkHint;
        orderFill.text = $"{Mathf.RoundToInt(customer.TargetFill * 100f)}%";
        var wanted = customer.TargetColor; wanted.a = 1f;
        swatch.color = wanted;
        patienceFill.fillAmount = customer.Patience01;
        patienceFill.color = Color.Lerp(BartenderUi.Red, BartenderUi.Green, customer.Patience01);
    }

    // ---- Layout ---------------------------------------------------------------------------

    void Build()
    {
        root = BartenderUi.NewCanvas("HUD Canvas", transform, worldScale, out canvas);
        canvas.sortingOrder = 0;

        // Status panel: time, the bar's reputation (with the level goal marked on the bar), tips.
        var status = BartenderUi.Panel(root, "Panel estado", TopCenter, new Vector2(0f, -28f), new Vector2(1080f, 170f), BartenderUi.PanelDark).transform;
        BartenderUi.Text(status, "Tiempo etiqueta", Center, new Vector2(-400f, 50f), new Vector2(260f, 34f), "TIEMPO", 26f, BartenderUi.Dim);
        timeValue = BartenderUi.Text(status, "Tiempo", Center, new Vector2(-400f, -14f), new Vector2(300f, 90f), "3:00", 72f, BartenderUi.Cream, TextAlignmentOptions.Center, true);
        repLabel = BartenderUi.Text(status, "Reputacion etiqueta", Center, new Vector2(0f, 50f), new Vector2(440f, 34f), "REPUTACIÓN", 26f, BartenderUi.Dim);
        repValue = BartenderUi.Text(status, "Reputacion", Center, new Vector2(0f, -8f), new Vector2(440f, 80f), "50", 64f, BartenderUi.Cream, TextAlignmentOptions.Center, true);
        repFill = BartenderUi.Bar(status, "Barra de reputacion", Center, new Vector2(0f, -60f), new Vector2(ReputationBarWidth, 20f), BartenderUi.Green);
        repGoalMarker = BartenderUi.Panel(status, "Marca de meta", Center, new Vector2(0f, -60f), new Vector2(6f, 34f), BartenderUi.Gold, false, 1f).rectTransform;
        BartenderUi.Text(status, "Propinas etiqueta", Center, new Vector2(400f, 50f), new Vector2(260f, 34f), "PROPINAS", 26f, BartenderUi.Dim);
        scoreValue = BartenderUi.Text(status, "Propinas", Center, new Vector2(400f, -14f), new Vector2(300f, 90f), "$0", 64f, BartenderUi.Gold, TextAlignmentOptions.Center, true);

        // The shift's tasks, top-left, small.
        var tasks = BartenderUi.Panel(root, "Panel encargos", TopLeft, new Vector2(36f, -28f), new Vector2(680f, 64f + missionLines.Length * 46f), BartenderUi.PanelDark).transform;
        missionsTitle = BartenderUi.Text(tasks, "Encargos titulo", TopLeft, new Vector2(24f, -12f), new Vector2(630f, 36f), "ENCARGOS", 26f, BartenderUi.Gold, TextAlignmentOptions.Left, true);
        for (int i = 0; i < missionLines.Length; i++)
            missionLines[i] = BartenderUi.Text(tasks, "Encargo " + (i + 1), TopLeft, new Vector2(24f, -54f - i * 46f), new Vector2(640f, 44f), "", 26f, BartenderUi.Cream, TextAlignmentOptions.Left);

        // Resistance + combo.
        var res = BartenderUi.Panel(root, "Panel resistencia", TopCenter, new Vector2(-120f, -214f), new Vector2(620f, 48f), BartenderUi.PanelDark).transform;
        BartenderUi.Text(res, "Resistencia etiqueta", Center, new Vector2(-218f, 0f), new Vector2(200f, 32f), "RESISTENCIA", 22f, BartenderUi.Dim, TextAlignmentOptions.Left);
        resistanceFill = BartenderUi.Bar(res, "Barra de resistencia", Center, new Vector2(60f, 0f), new Vector2(360f, 22f), BartenderUi.Green);

        var drunk = BartenderUi.Panel(root, "Panel ebriedad", TopCenter, new Vector2(-120f, -270f), new Vector2(620f, 48f), BartenderUi.PanelDark);
        drunkPanel = drunk.gameObject;
        BartenderUi.Text(drunk.transform, "Ebriedad etiqueta", Center, new Vector2(-218f, 0f), new Vector2(200f, 32f), "EBRIEDAD", 22f, BartenderUi.Dim, TextAlignmentOptions.Left);
        drunkFill = BartenderUi.Bar(drunk.transform, "Barra de ebriedad", Center, new Vector2(60f, 0f), new Vector2(360f, 22f), BartenderUi.Gold);
        drunkPanel.SetActive(false);

        var combo = BartenderUi.Panel(root, "Panel combo", TopCenter, new Vector2(330f, -214f), new Vector2(250f, 48f), new Color(0.32f, 0.22f, 0.04f, 0.92f));
        comboPanel = combo.gameObject;
        comboText = BartenderUi.Text(combo.transform, "Combo", Center, Vector2.zero, new Vector2(250f, 48f), "COMBO x2", 32f, BartenderUi.Gold, TextAlignmentOptions.Center, true);

        // Alert toast.
        var toast = BartenderUi.Panel(root, "Panel alerta", TopCenter, new Vector2(0f, -336f), new Vector2(900f, 74f), new Color(0.2f, 0.07f, 0.05f, 0.94f));
        toastPanel = toast.gameObject;
        toastText = BartenderUi.Text(toast.transform, "Alerta", Center, Vector2.zero, new Vector2(880f, 70f), "", 40f, BartenderUi.Cream);
        toastPanel.SetActive(false);

        // Order card: vertical, on the right edge, so it never hides the counter.
        var cardImage = BartenderUi.Panel(root, "Tarjeta de pedido", new Vector2(1f, 0.5f), new Vector2(-36f, 40f), new Vector2(540f, 420f), BartenderUi.PanelDark);
        orderCardObject = cardImage.gameObject;
        var card = cardImage.transform;
        orderKind = BartenderUi.Text(card, "Tipo", Center, new Vector2(0f, 168f), new Vector2(500f, 34f), "CLIENTE", 26f, BartenderUi.Dim);
        orderName = BartenderUi.Text(card, "Bebida", Center, new Vector2(0f, 112f), new Vector2(500f, 80f), "Soju", 68f, BartenderUi.Cream, TextAlignmentOptions.Center, true);
        orderHint = BartenderUi.Text(card, "Receta", Center, new Vector2(0f, 52f), new Vector2(500f, 44f), "", 28f, BartenderUi.Gold);
        var ring = BartenderUi.Circle(card, "Anillo", Center, new Vector2(-150f, -48f), 146f, BartenderUi.Cream);
        swatch = BartenderUi.Circle(card, "Color objetivo", Center, new Vector2(-150f, -48f), 124f, Color.white);
        var fillLabel = BartenderUi.Text(card, "Llenar etiqueta", Center, new Vector2(100f, -16f), new Vector2(260f, 30f), "LLENAR AL", 24f, BartenderUi.Dim);
        orderFill = BartenderUi.Text(card, "Llenar", Center, new Vector2(100f, -66f), new Vector2(260f, 80f), "55%", 72f, BartenderUi.Cream, TextAlignmentOptions.Center, true);
        var patienceLabel = BartenderUi.Text(card, "Paciencia etiqueta", Center, new Vector2(0f, -140f), new Vector2(400f, 28f), "PACIENCIA", 22f, BartenderUi.Dim);
        patienceFill = BartenderUi.Bar(card, "Barra de paciencia", Center, new Vector2(0f, -176f), new Vector2(440f, 22f), BartenderUi.Green);

        // Tool bar on the left edge: keeps the middle of the view free.
        for (int i = 0; i < slotBackground.Length; i++)
        {
            var slot = BartenderUi.Panel(root, "Herramienta " + (i + 1), LeftMiddle, new Vector2(36f, 120f - i * 112f), new Vector2(230f, 96f), BartenderUi.PanelDark);
            slotBackground[i] = slot;
            BartenderUi.Text(slot.transform, "Numero", Center, new Vector2(-84f, 0f), new Vector2(54f, 60f), (i + 1).ToString(), 44f, BartenderUi.Gold, TextAlignmentOptions.Center, true);
            slotName[i] = BartenderUi.Text(slot.transform, "Nombre", Center, new Vector2(30f, 0f), new Vector2(160f, 60f), ToolNames[i], 34f, BartenderUi.Dim, TextAlignmentOptions.Left);
        }
    }
}
