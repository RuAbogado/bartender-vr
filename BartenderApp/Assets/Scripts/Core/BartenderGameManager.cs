using System;
using UnityEngine;
using UnityEngine.SceneManagement;

public enum BartenderGameState { Menu, Playing, Paused, Won, Lost, Lobby }   // Lobby: online room, walking around the bar before the shift

/// <summary>Things that happen during a shift; the mission board listens to these.</summary>
public enum BartenderGameEvent { OrderServed, Mistake, CustomerLost, DrunkRepelled, BodyThrownOut, VomitCleaned, FightEnded }

/// <summary>
/// Owns the match: state machine, timer, tips (score), combo, the bar's reputation and the bartender's resistance.
/// Reputation (0..100) is the main health of the run: good service raises it, mistakes and chaos lower it.
/// At 0 the bar closes (defeat); at the end of the shift the level is won if reputation reached the level goal.
/// Other systems (orders, customers, HUD) talk to it and listen to its events.
/// The current level index survives scene reloads, so retry / next level reload the scene.
/// </summary>
[DisallowMultipleComponent]
public sealed class BartenderGameManager : MonoBehaviour
{
    public const float MaxReputation = 100f;
    public const float StartReputation = 50f;
    // Reputation changes (see GDD.md, "Reputación del local").
    public const float RepServe = 4f;               // + up to RepServePatienceBonus for a fast serve
    public const float RepServePatienceBonus = 3f;
    public const float RepMistake = -5f;
    public const float RepCustomerLost = -10f;
    public const float RepFight = -2f;              // every DisorderInterval while a fight goes on
    public const float RepDrunkRepelled = 5f;
    public const float RepBodyThrownOut = 4f;
    public const float RepVomitCleaned = 5f;
    // Drinking on the job: a full glass gives back resistance but makes you drunk; at 100 you pass out.
    public const float MaxDrunkenness = 100f;
    public const float DrunkPerGlass = 34f;
    public const float ResistancePerGlass = 30f;
    public const float SoberPerSecond = 1.5f;
    public const float PassOutSeconds = 3.5f;
    public const float RepPassOut = -12f;
    public const float MaxResistance = 100f;
    public const int BaseOrderPoints = 100;
    public const int MaxCombo = 5;
    public const int MistakePenalty = 25;
    const float ResistanceRegenPerSecond = 2f;
    const float RestingBonusPerSecond = 4f;   // sitting down with the patrons
    const float ComboWindowSeconds = 20f;
    const float DisorderInterval = 3f;   // seconds between "the fight is wrecking the bar" penalties
    const int DisorderPenalty = 15;

    public static BartenderGameManager Instance { get; private set; }

    // Survives scene reloads. Set by the menu (StartGame) before loading the game scene.
    static int pendingLevel;
    static bool pendingAutoStart;

    [Tooltip("Start the match as soon as the scene loads (turn off in a menu scene).")]
    [SerializeField] bool autoStart = false;

    public BartenderGameState State { get; private set; } = BartenderGameState.Menu;
    public int LevelIndex { get; private set; }
    public BartenderLevelConfig Level => BartenderLevelConfig.Get(LevelIndex);
    public float TimeLeft { get; private set; }
    public int Score { get; private set; }
    public float Reputation { get; private set; }
    /// <summary>Reputation as 0..5 stars (rounded down to half stars).</summary>
    public float Stars => Mathf.Floor(Reputation / MaxReputation * 10f) * 0.5f;
    public float Resistance { get; private set; }
    public float Drunkenness { get; private set; }
    /// <summary>0..1, how strong the drunk effects are (nothing below 30 %).</summary>
    public float DrunkEffect => Mathf.Clamp01((Drunkenness - 30f) / 60f);
    public bool PassedOut => Time.time < passOutUntil;
    float passOutUntil;
    float knockedOutUntil;
    int knockouts;
    public bool KnockedOut => Time.time < knockedOutUntil;
    public int Combo { get; private set; }
    public int OrdersServed { get; private set; }
    public bool IsLastLevel => LevelIndex >= BartenderLevelConfig.Count - 1;

    public event Action<BartenderGameState> StateChanged;
    public event Action<int, int> ScoreChanged;        // score, delta
    public event Action<float, float> ReputationChanged; // reputation, delta
    public event Action<BartenderGameEvent, string> GameEventRaised;   // event, detail (e.g. the drink name)
    public event Action<float> ResistanceChanged;
    public event Action<float> DrunkennessChanged;
    public event Action<int> ComboChanged;
    public event Action<string> AlertRaised;           // short HUD message

    float lastServeTime = float.NegativeInfinity;
    float disorderTimer;

    /// <summary>How many customers are fighting each other right now.</summary>
    public int FightersCount { get; private set; }

    /// <summary>The player is sitting down: resistance comes back faster.</summary>
    public bool Resting { get; set; }

    void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
        if (GetComponent<BartenderMissionBoard>() == null) gameObject.AddComponent<BartenderMissionBoard>();
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        Time.timeScale = 1f;
    }

    void Start()
    {
        LevelIndex = Mathf.Clamp(pendingLevel, 0, BartenderLevelConfig.Count - 1);
        BartenderAudio.StartMusic();
        if (autoStart || pendingAutoStart) BeginLevel();
        else SetState(BartenderGameState.Menu);
        pendingAutoStart = false;
    }

    void Update()
    {
        if (State != BartenderGameState.Playing) return;

        TimeLeft = Mathf.Max(0f, TimeLeft - Time.deltaTime);

        if (Resistance < MaxResistance && !KnockedOut)
        {
            Resistance = Mathf.Min(MaxResistance, Resistance + (ResistanceRegenPerSecond + (Resting ? RestingBonusPerSecond : 0f)) * Time.deltaTime);
            ResistanceChanged?.Invoke(Resistance);
        }

        if (Drunkenness > 0f && !PassedOut)
        {
            Drunkenness = Mathf.Max(0f, Drunkenness - SoberPerSecond * Time.deltaTime);
            DrunkennessChanged?.Invoke(Drunkenness);
        }

        if (Combo > 0 && Time.time - lastServeTime > ComboWindowSeconds)
            SetCombo(0);

        // A bar fight keeps costing points until the player breaks it up.
        if (FightersCount > 0)
        {
            disorderTimer += Time.deltaTime;
            if (disorderTimer >= DisorderInterval)
            {
                disorderTimer = 0f;
                AddScore(-DisorderPenalty);
                ChangeReputation(RepFight);
                AlertRaised?.Invoke($"¡La pelea destroza el bar! -{DisorderPenalty}");
            }
        }
        else disorderTimer = 0f;

        if (TimeLeft <= 0f)
            Finish(Reputation >= Level.reputationGoal);
    }

    // ---- Flow -----------------------------------------------------------------------------

    /// <summary>Start a fresh match of the current level.</summary>
    public void BeginLevel()
    {
        Score = 0;
        OrdersServed = 0;
        Reputation = StartReputation;
        Resistance = MaxResistance;
        Drunkenness = 0f;
        passOutUntil = 0f;
        knockedOutUntil = 0f;
        knockouts = 0;
        Combo = 0;
        TimeLeft = Level.durationSeconds;
        lastServeTime = float.NegativeInfinity;
        FightersCount = 0;
        disorderTimer = 0f;
        Resting = false;

        ScoreChanged?.Invoke(Score, 0);
        ReputationChanged?.Invoke(Reputation, 0f);
        ResistanceChanged?.Invoke(Resistance);
        DrunkennessChanged?.Invoke(Drunkenness);
        ComboChanged?.Invoke(Combo);
        SetState(BartenderGameState.Playing);
    }

    public void Pause()
    {
        if (State != BartenderGameState.Playing) return;
        SetState(BartenderGameState.Paused);
    }

    public void Resume()
    {
        if (State != BartenderGameState.Paused) return;
        SetState(BartenderGameState.Playing);
    }

    public void TogglePause()
    {
        if (State == BartenderGameState.Playing) Pause();
        else if (State == BartenderGameState.Paused) Resume();
    }

    /// <summary>Reload the scene and replay the same level.</summary>
    public void Retry() => LoadLevel(LevelIndex);

    /// <summary>After a win: go to the next level (does nothing past the last one).</summary>
    public void NextLevel()
    {
        if (!IsLastLevel) LoadLevel(LevelIndex + 1);
    }

    /// <summary>Pick a level from the main menu and start it right away (no scene reload).</summary>
    public void StartLevel(int levelIndex)
    {
        LevelIndex = Mathf.Clamp(levelIndex, 0, BartenderLevelConfig.Count - 1);
        BeginLevel();
    }

    /// <summary>Reload the scene in its main-menu state.</summary>
    public void QuitToMenu()
    {
        Time.timeScale = 1f;
        pendingAutoStart = false;
        pendingLevel = 0;
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }

    public void QuitApplication()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    /// <summary>Called by the menu: pick a level and load the game scene.</summary>
    public static void StartGame(string gameSceneName, int levelIndex = 0)
    {
        pendingLevel = Mathf.Clamp(levelIndex, 0, BartenderLevelConfig.Count - 1);
        pendingAutoStart = true;
        Time.timeScale = 1f;
        SceneManager.LoadScene(gameSceneName);
    }

    /// <summary>
    /// Online guest: follow the host. Starts/reloads the host's level when the host is playing and keeps the shift timer equal.
    /// </summary>
    public static void NetApplyHostState(BartenderGameState hostState, int level, float timeLeft)
    {
        var g = Instance;
        if (g == null) return;
        if (hostState == BartenderGameState.Lobby)
        {
            // Host went back to the room: leave the end screen / old shift and walk around the bar again.
            if (g.State == BartenderGameState.Won || g.State == BartenderGameState.Lost || g.State == BartenderGameState.Playing || g.State == BartenderGameState.Paused) g.QuitToMenu();
            return;
        }
        bool hostPlaying = hostState == BartenderGameState.Playing || hostState == BartenderGameState.Paused;
        if (!hostPlaying) return;
        if (g.State == BartenderGameState.Menu || g.State == BartenderGameState.Lobby) g.StartLevel(level);
        else if (g.State == BartenderGameState.Won || g.State == BartenderGameState.Lost || g.LevelIndex != level) { LoadLevel(level); return; }
        if (g.State == BartenderGameState.Playing && Mathf.Abs(g.TimeLeft - timeLeft) > 1.5f) g.TimeLeft = timeLeft;
    }

    /// <summary>Online room joined: walk around the bar (no customers, no timer) until everyone is ready.</summary>
    public void EnterLobby()
    {
        if (State == BartenderGameState.Menu) SetState(BartenderGameState.Lobby);
    }

    /// <summary>Left the online room while in the lobby: back to the main menu.</summary>
    public void LeaveLobby()
    {
        if (State == BartenderGameState.Lobby) SetState(BartenderGameState.Menu);
    }

    static void LoadLevel(int levelIndex)
    {
        pendingLevel = Mathf.Clamp(levelIndex, 0, BartenderLevelConfig.Count - 1);
        pendingAutoStart = true;
        Time.timeScale = 1f;
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }

    // ---- Gameplay events ------------------------------------------------------------------

    /// <summary>
    /// A correct order was served. quality01 = how close the fill was (0..1),
    /// patience01 = customer patience left when served (0..1). Returns points awarded.
    /// </summary>
    public int RegisterOrderServed(float quality01, float patience01, string drinkName = null)
    {
        if (State != BartenderGameState.Playing) return 0;

        SetCombo(Mathf.Min(Combo + 1, MaxCombo));
        BartenderAudio.Play(Combo > 1 ? BartenderSfx.Combo : BartenderSfx.Serve, Vector3.zero);
        lastServeTime = Time.time;
        OrdersServed++;

        float bonus = 0.5f * Mathf.Clamp01(quality01) + 0.5f * Mathf.Clamp01(patience01);
        int basePoints = Mathf.RoundToInt(BaseOrderPoints * (0.6f + 0.4f * bonus));
        int points = basePoints * Mathf.Max(1, Combo);
        AddScore(points);
        ChangeReputation(RepServe + RepServePatienceBonus * Mathf.Clamp01(patience01));
        GameEventRaised?.Invoke(BartenderGameEvent.OrderServed, drinkName);
        return points;
    }

    /// <summary>Wrong drink, spilled order, or similar player mistake: points penalty, combo reset.</summary>
    public void RegisterMistake(string reason)
    {
        if (State != BartenderGameState.Playing) return;
        SetCombo(0);
        AddScore(-MistakePenalty);
        AlertRaised?.Invoke(reason);
        GameEventRaised?.Invoke(BartenderGameEvent.Mistake, reason);
        ChangeReputation(RepMistake);
    }

    /// <summary>A customer ran out of patience, or was hurt, and left: the bar loses reputation.</summary>
    public void RegisterCustomerLost(string reason = "¡Un cliente se fue enojado!")
    {
        if (State != BartenderGameState.Playing) return;
        SetCombo(0);
        AlertRaised?.Invoke(reason);
        GameEventRaised?.Invoke(BartenderGameEvent.CustomerLost, reason);
        ChangeReputation(RepCustomerLost);
    }

    /// <summary>
    /// Raises or lowers the bar's reputation (clamped to 0..MaxReputation). Reaching 0 closes the bar: defeat.
    /// </summary>
    public void ChangeReputation(float delta, string alert = null)
    {
        if (State != BartenderGameState.Playing || Mathf.Approximately(delta, 0f)) return;
        float before = Reputation;
        Reputation = Mathf.Clamp(Reputation + delta, 0f, MaxReputation);
        if (!Mathf.Approximately(before, Reputation)) ReputationChanged?.Invoke(Reputation, Reputation - before);
        if (!string.IsNullOrEmpty(alert)) AlertRaised?.Invoke(alert);
        if (Reputation <= 0f) Finish(false);
    }

    /// <summary>Reports a gameplay event (used for missions) that has no score of its own here.</summary>
    public void ReportEvent(BartenderGameEvent gameEvent, string detail = null)
    {
        if (State != BartenderGameState.Playing) return;
        GameEventRaised?.Invoke(gameEvent, detail);
    }

    /// <summary>
    /// The bartender drank `fill01` of a glass: resistance comes back, drunkenness goes up. Over the limit the
    /// bartender passes out for a few seconds and the bar loses reputation.
    /// </summary>
    public void RegisterPlayerDrink(float fill01)
    {
        if (State != BartenderGameState.Playing || fill01 <= 0f || PassedOut) return;
        fill01 = Mathf.Clamp01(fill01);
        Resistance = Mathf.Min(MaxResistance, Resistance + ResistancePerGlass * fill01);
        ResistanceChanged?.Invoke(Resistance);
        Drunkenness = Mathf.Min(MaxDrunkenness, Drunkenness + DrunkPerGlass * fill01);
        DrunkennessChanged?.Invoke(Drunkenness);
        BartenderAudio.Play(BartenderSfx.Serve, Camera.main != null ? Camera.main.transform.position : Vector3.zero, 0.5f);
        if (Drunkenness >= MaxDrunkenness)
        {
            passOutUntil = Time.time + PassOutSeconds;
            Drunkenness = MaxDrunkenness * 0.55f;
            DrunkennessChanged?.Invoke(Drunkenness);
            ChangeReputation(RepPassOut, "¡Te desmayaste de borracho! El bar se quedó sin bartender.");
        }
        else if (DrunkEffect > 0.5f) AlertRaised?.Invoke("Ya vas muy borracho… cuidado");
    }

    /// <summary>A drunk customer hit the player: lowers resistance.</summary>
    public void DamageResistance(float amount)
    {
        if (State != BartenderGameState.Playing || amount <= 0f || KnockedOut) return;
        Resistance = Mathf.Max(0f, Resistance - amount);
        ResistanceChanged?.Invoke(Resistance);
        AlertRaised?.Invoke("¡Cuidado con los borrachos!");
        if (Resistance <= 0f)
        {
            knockouts++;
            if (knockouts >= 2) { Finish(false); return; }
            knockedOutUntil = Time.time + 4f;
            Resistance = MaxResistance * 0.5f;
            ResistanceChanged?.Invoke(Resistance);
            ChangeReputation(-12f, "Te noquearon: recuperas la conciencia en 4 segundos.");
        }
    }

    /// <summary>The player subdued a drunk: reward points, no combo change.</summary>
    public void RegisterDrunkRepelled(int points = 50)
    {
        if (State != BartenderGameState.Playing) return;
        AddScore(points);
        ChangeReputation(RepDrunkRepelled);
        GameEventRaised?.Invoke(BartenderGameEvent.DrunkRepelled, null);
    }

    /// <summary>Customers call this when they join (true) or leave (false) a fight.</summary>
    public void RegisterFighter(bool joined)
    {
        int before = FightersCount;
        FightersCount = Mathf.Max(0, FightersCount + (joined ? 1 : -1));
        if (before > 0 && FightersCount == 0) ReportEvent(BartenderGameEvent.FightEnded);
    }

    public void RaiseAlert(string message) => AlertRaised?.Invoke(message);

    /// <summary>Flat bonus (e.g. cleaning up a mess). Does not touch the combo.</summary>
    public void AwardPoints(int points, string alert = null)
    {
        if (State != BartenderGameState.Playing || points <= 0) return;
        AddScore(points);
        if (!string.IsNullOrEmpty(alert)) AlertRaised?.Invoke(alert);
    }

    // ---- Internals ------------------------------------------------------------------------

    void AddScore(int delta)
    {
        Score = Mathf.Max(0, Score + delta);
        ScoreChanged?.Invoke(Score, delta);
    }

    void SetCombo(int value)
    {
        if (Combo == value) return;
        Combo = value;
        ComboChanged?.Invoke(Combo);
    }

    void Finish(bool won)
    {
        if (State == BartenderGameState.Won || State == BartenderGameState.Lost) return;
        BartenderAudio.Play(won ? BartenderSfx.Win : BartenderSfx.Lose, Camera.main != null ? Camera.main.transform.position : Vector3.zero);
        SetState(won ? BartenderGameState.Won : BartenderGameState.Lost);
    }

    void SetState(BartenderGameState next)
    {
        State = next;
        // Menu / Paused / Won / Lost freeze the simulation; only Playing runs.
        Time.timeScale = next == BartenderGameState.Playing || next == BartenderGameState.Lobby ? 1f : 0f;
        StateChanged?.Invoke(next);
    }
}
