using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using TMPro;
using Unity.Collections;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Multiplayer;
using UnityEngine;

/// <summary>
/// Online co-op rooms (phase 1): create a room and share its code, or join one with a code (web: also ?sala=CODE).
/// Unity Multiplayer sessions + Relay (WebSockets on WebGL) + Netcode custom messages; the host is the authority:
/// it decides when the level starts and keeps everyone's timer in sync. Every player sees the others as avatars.
/// </summary>
public sealed class BartenderNet : MonoBehaviour
{
    public const int MaxPlayers = 4;
    const string MsgPose = "bt.pose";
    const string MsgState = "bt.state";
    const string MsgReady = "bt.ready";
    const string MsgLobby = "bt.lobby";
    const float CountdownSeconds = 3f;
    const float PoseInterval = 1f / 15f;
    const float StateInterval = 1f;

    static BartenderNet instance;
    ISession session;
    float nextPose, nextState;
    readonly Dictionary<ulong, RemoteAvatar> avatars = new Dictionary<ulong, RemoteAvatar>();

    public static string Status { get; private set; } = "";

    // Lobby (everyone walking around the bar before the shift). Host-owned; guests get copies via MsgLobby.
    public static bool LocalReady { get; private set; }
    public static int LobbyLevel { get; private set; }
    public static int ReadyCount { get; private set; }
    public static int LobbyTotal { get; private set; } = 1;
    public static float Countdown { get; private set; } = -1f;   // seconds to the start, -1 = not counting
    readonly HashSet<ulong> ready = new HashSet<ulong>();
    float countdownEnd = -1f, nextLobby;
    public static bool Busy { get; private set; }
    public static event Action Changed;

    public static bool InRoom => instance != null && instance.session != null && NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;
    public static bool IsHost => InRoom && NetworkManager.Singleton.IsServer;
    public static bool IsGuest => InRoom && !NetworkManager.Singleton.IsServer;
    public static string Code => instance?.session?.Code ?? "";
    public static int Players => InRoom ? instance.session.PlayerCount : 1;

    static BartenderNet Get()
    {
        if (instance != null) return instance;
        var go = new GameObject("Red (multijugador)");
        DontDestroyOnLoad(go);
        instance = go.AddComponent<BartenderNet>();
        return instance;
    }

    static void SetStatus(string s) { Status = s; Debug.Log("BartenderNet: " + s); Changed?.Invoke(); }

    // is in; "-nettest join CODE" joins it. Both log what they see.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void CommandLineTest()
    {
        var args = Environment.GetCommandLineArgs();
        int i = Array.IndexOf(args, "-nettest");
        if (i < 0 || i + 1 >= args.Length) return;
        Get().StartCoroutine(Get().TestRoutine(args[i + 1], i + 2 < args.Length ? args[i + 2] : null));
    }

    System.Collections.IEnumerator TestRoutine(string mode, string code)
    {
        yield return new WaitForSecondsRealtime(2f);
        if (mode == "host")
        {
            CreateRoom();
            while (Busy || !InRoom) yield return null;
            while (NetworkManager.Singleton.ConnectedClientsIds.Count < 2) yield return null;
            Debug.Log("NETTEST guest connected");
            yield return new WaitForSecondsRealtime(1f);
            LobbyLevel = 1;
            ToggleReady();
        }
        else
        {
            JoinRoom(code);
            while (Busy) yield return null;
            yield return new WaitForSecondsRealtime(3f);
            ToggleReady();
        }
        for (int t = 0; t < 20; t++)
        {
            yield return new WaitForSecondsRealtime(1f);
            var g = BartenderGameManager.Instance;
            Debug.Log($"NETTEST {mode} inRoom={InRoom} players={Players} avatars={avatars.Count} state={g?.State} level={g?.LevelIndex} time={g?.TimeLeft:F0}");
        }
        Application.Quit();
    }

    /// <summary>Room code passed in the page URL (?sala=ABC123), if any.</summary>
    public static string CodeFromUrl()
    {
        string url = Application.absoluteURL;
        if (string.IsNullOrEmpty(url)) return null;
        int q = url.IndexOf('?');
        if (q < 0) return null;
        foreach (var part in url.Substring(q + 1).Split('&', '#'))
        {
            var kv = part.Split('=');
            if (kv.Length == 2 && (kv[0] == "sala" || kv[0] == "room") && kv[1].Length >= 4) return kv[1].ToUpperInvariant();
        }
        return null;
    }

    /// <summary>Link that opens the web game straight into this room.</summary>
    public static string ShareLink => "https://bartender-web-production.up.railway.app/?sala=" + Code;

    // ---- Room flow ------------------------------------------------------------------------

    public static void CreateRoom() => _ = Get().Run(async () =>
    {
        SetStatus("Creando sala...");
        var options = new SessionOptions { MaxPlayers = MaxPlayers, IsPrivate = true }.WithRelayNetwork();
        instance.session = await MultiplayerService.Instance.CreateSessionAsync(options);
        instance.OnJoined();
        SetStatus($"Sala creada. Código: {Code}");
    });

    public static void JoinRoom(string code) => _ = Get().Run(async () =>
    {
        code = (code ?? "").Trim().ToUpperInvariant();
        if (code.Length < 4) { SetStatus("Escribe el código de la sala."); return; }
        SetStatus($"Entrando a la sala {code}...");
        instance.session = await MultiplayerService.Instance.JoinSessionByCodeAsync(code);
        instance.OnJoined();
        SetStatus($"Dentro de la sala {Code}. Espera a que el anfitrión empiece.");
    });

    public static void LeaveRoom() => _ = Get().Run(async () =>
    {
        var s = instance.session;
        instance.session = null;
        instance.ClearAvatars();
        if (s != null) await s.LeaveAsync();
        SetStatus("Saliste de la sala.");
    });

    async Task Run(Func<Task> work)
    {
        if (Busy) return;
        Busy = true;
        Changed?.Invoke();
        try
        {
            await EnsureReady();
            await work();
        }
        catch (Exception e)
        {
            Debug.LogWarning("BartenderNet: " + e);
            string msg = e is SessionException se ? se.Error.ToString() : e.Message;
            SetStatus("No se pudo conectar: " + msg);
            session = null;
        }
        finally
        {
            Busy = false;
            Changed?.Invoke();
        }
    }

    async Task EnsureReady()
    {
        if (UnityServices.State != ServicesInitializationState.Initialized)
        {
            SetStatus("Conectando con el servidor...");
            // A random profile per launch: two tabs/devices on the same browser get different anonymous players.
            var options = new InitializationOptions().SetProfile("p" + UnityEngine.Random.Range(0, int.MaxValue).ToString("x"));
            await UnityServices.InitializeAsync(options);
        }
        if (!AuthenticationService.Instance.IsSignedIn) await AuthenticationService.Instance.SignInAnonymouslyAsync();

        if (NetworkManager.Singleton == null)
        {
            var go = new GameObject("NetworkManager");
            DontDestroyOnLoad(go);
            var transport = go.AddComponent<UnityTransport>();
#if UNITY_WEBGL && !UNITY_EDITOR
            transport.UseWebSockets = true;
#endif
            var manager = go.AddComponent<NetworkManager>();
            manager.NetworkConfig ??= new NetworkConfig();
            manager.NetworkConfig.NetworkTransport = transport;
            manager.NetworkConfig.EnableSceneManagement = false;
            manager.NetworkConfig.ConnectionApproval = false;
        }
    }

    void OnJoined()
    {
        var nm = NetworkManager.Singleton;
        nm.CustomMessagingManager.RegisterNamedMessageHandler(MsgPose, OnPose);
        nm.CustomMessagingManager.RegisterNamedMessageHandler(MsgState, OnState);
        nm.CustomMessagingManager.RegisterNamedMessageHandler(MsgReady, OnReady);
        nm.CustomMessagingManager.RegisterNamedMessageHandler(MsgLobby, OnLobby);
        LocalReady = false; ready.Clear(); countdownEnd = -1f; Countdown = -1f; LobbyLevel = 0;
        nm.OnClientDisconnectCallback -= OnDisconnect;
        nm.OnClientDisconnectCallback += OnDisconnect;
        session.RemovedFromSession += OnRemoved;
        session.Deleted += OnRemoved;
        session.PlayerJoined += _ => Changed?.Invoke();
        session.PlayerHasLeft += _ => Changed?.Invoke();
    }

    void OnRemoved()
    {
        session = null;
        ClearAvatars();
        SetStatus("La sala se cerró.");
    }

    void OnDisconnect(ulong id)
    {
        if (avatars.TryGetValue(id, out var a)) { if (a != null) Destroy(a.gameObject); avatars.Remove(id); }
        var nm = NetworkManager.Singleton;
        if (nm != null && !nm.IsServer)   // a guest only hears about its own link to the host dropping
        {
            session = null;
            ClearAvatars();
            SetStatus("Se perdió la conexión con el anfitrión.");
        }
        Changed?.Invoke();
    }

    void ClearAvatars()
    {
        foreach (var a in avatars.Values) if (a != null) Destroy(a.gameObject);
        avatars.Clear();
    }

    // ---- Per-frame sync -------------------------------------------------------------------

    void Update()
    {
        var game = BartenderGameManager.Instance;
        if (!InRoom)
        {
            if (game != null && game.State == BartenderGameState.Lobby) game.LeaveLobby();
            return;
        }
        var nm = NetworkManager.Singleton;
        SpreadOut(nm);
        if (game != null && game.State == BartenderGameState.Menu) { LocalReady = false; ready.Remove(nm.LocalClientId); game.EnterLobby(); Changed?.Invoke(); }
        if (game != null && game.State == BartenderGameState.Lobby)
        {
            var k = UnityEngine.InputSystem.Keyboard.current;
            if (k != null && k.lKey.wasPressedThisFrame) ToggleReady();
            if (k != null && k.nKey.wasPressedThisFrame) NextLevelChoice();
            if (k != null && k.xKey.wasPressedThisFrame) LeaveRoom();
            if (nm.IsServer) HostLobby(nm, game);
        }

        if (Time.unscaledTime >= nextPose)
        {
            nextPose = Time.unscaledTime + PoseInterval;
            var player = BartenderDesktopPlayer.Local;
            if (player != null)
            {
                var cam = Camera.main;
                float pitch = cam != null ? cam.transform.eulerAngles.x : 0f;
                SendPose(nm.LocalClientId, player.transform.position, player.transform.eulerAngles.y, pitch, nm.IsServer ? ulong.MaxValue : NetworkManager.ServerClientId);
            }
        }

        if (nm.IsServer && Time.unscaledTime >= nextState)
        {
            nextState = Time.unscaledTime + StateInterval;
            if (game != null && nm.ConnectedClientsIds.Count > 1 && game.State != BartenderGameState.Menu)
            {
                using var w = new FastBufferWriter(16, Allocator.Temp);
                w.WriteValueSafe((byte)game.State);
                w.WriteValueSafe(game.LevelIndex);
                w.WriteValueSafe(game.TimeLeft);
                nm.CustomMessagingManager.SendNamedMessageToAll(MsgState, w, NetworkDelivery.Reliable);
            }
        }
    }

    BartenderDesktopPlayer spreadPlayer;

    // Everyone spawns on the same spot: guests step aside (one body width per player) so nobody is inside anybody.
    void SpreadOut(NetworkManager nm)
    {
        var player = BartenderDesktopPlayer.Local;
        if (player == null || player == spreadPlayer) return;
        spreadPlayer = player;
        if (nm.IsServer) return;
        int slot = (int)(nm.LocalClientId % 4);
        if (slot == 0) slot = 1;
        Vector3 offset = player.transform.right * (slot % 2 == 1 ? 1f : -1f) * 0.9f * ((slot + 1) / 2) + player.transform.forward * -0.4f * slot;
        var cc = player.GetComponent<CharacterController>();
        if (cc != null) cc.enabled = false;
        player.transform.position += offset;
        if (cc != null) cc.enabled = true;
    }

    // ---- Lobby: ready up, the host starts when everyone is ready ----------------------------

    public static void ToggleReady()
    {
        if (!InRoom || instance == null) return;
        LocalReady = !LocalReady;
        var nm = NetworkManager.Singleton;
        if (nm.IsServer) { if (LocalReady) instance.ready.Add(nm.LocalClientId); else instance.ready.Remove(nm.LocalClientId); }
        else
        {
            using var w = new FastBufferWriter(4, Allocator.Temp);
            w.WriteValueSafe(LocalReady);
            nm.CustomMessagingManager.SendNamedMessage(MsgReady, NetworkManager.ServerClientId, w, NetworkDelivery.Reliable);
        }
        Changed?.Invoke();
    }

    /// <summary>Host only: cycle the level the room will play.</summary>
    public static void NextLevelChoice()
    {
        if (!IsHost) return;
        LobbyLevel = (LobbyLevel + 1) % BartenderLevelConfig.Count;
        Changed?.Invoke();
    }

    void OnReady(ulong sender, FastBufferReader r)
    {
        r.ReadValueSafe(out bool isReady);
        if (isReady) ready.Add(sender); else ready.Remove(sender);
    }

    void HostLobby(NetworkManager nm, BartenderGameManager game)
    {
        ready.RemoveWhere(id => !nm.ConnectedClients.ContainsKey(id));
        int total = nm.ConnectedClientsIds.Count;
        int count = ready.Count;
        bool all = count >= total && total > 0;
        if (all && countdownEnd < 0f) countdownEnd = Time.unscaledTime + CountdownSeconds;
        if (!all) countdownEnd = -1f;
        float cd = countdownEnd < 0f ? -1f : Mathf.Max(0f, countdownEnd - Time.unscaledTime);
        ApplyLobby(LobbyLevel, count, total, cd);

        if (Time.unscaledTime >= nextLobby || (countdownEnd >= 0f && cd <= 0f))
        {
            nextLobby = Time.unscaledTime + 0.25f;
            using var w = new FastBufferWriter(16, Allocator.Temp);
            w.WriteValueSafe(LobbyLevel);
            w.WriteValueSafe(count);
            w.WriteValueSafe(total);
            w.WriteValueSafe(cd);
            nm.CustomMessagingManager.SendNamedMessageToAll(MsgLobby, w, NetworkDelivery.Reliable);
        }

        if (countdownEnd >= 0f && cd <= 0f)
        {
            countdownEnd = -1f;
            ready.Clear();
            LocalReady = false;
            game.StartLevel(LobbyLevel);
            nextState = 0f;   // tell the guests right away
        }
    }

    void OnLobby(ulong sender, FastBufferReader r)
    {
        r.ReadValueSafe(out int level);
        r.ReadValueSafe(out int count);
        r.ReadValueSafe(out int total);
        r.ReadValueSafe(out float cd);
        ApplyLobby(level, count, total, cd);
    }

    static void ApplyLobby(int level, int count, int total, float cd)
    {
        bool changed = level != LobbyLevel || count != ReadyCount || total != LobbyTotal
            || Mathf.CeilToInt(cd) != Mathf.CeilToInt(Countdown) || (cd < 0f) != (Countdown < 0f);
        LobbyLevel = level; ReadyCount = count; LobbyTotal = total; Countdown = cd;
        if (changed) Changed?.Invoke();
    }

    /// <summary>to = ulong.MaxValue: everyone except `from` (host broadcast); otherwise that one client.</summary>
    static void SendPose(ulong from, Vector3 pos, float yaw, float pitch, ulong to)
    {
        var nm = NetworkManager.Singleton;
        using var w = new FastBufferWriter(40, Allocator.Temp);
        w.WriteValueSafe(from);
        w.WriteValueSafe(pos);
        w.WriteValueSafe(yaw);
        w.WriteValueSafe(pitch);
        if (to != ulong.MaxValue) { nm.CustomMessagingManager.SendNamedMessage(MsgPose, to, w, NetworkDelivery.UnreliableSequenced); return; }
        foreach (var id in nm.ConnectedClientsIds)
            if (id != from && id != nm.LocalClientId)
                nm.CustomMessagingManager.SendNamedMessage(MsgPose, id, w, NetworkDelivery.UnreliableSequenced);
    }

    void OnPose(ulong sender, FastBufferReader r)
    {
        r.ReadValueSafe(out ulong from);
        r.ReadValueSafe(out Vector3 pos);
        r.ReadValueSafe(out float yaw);
        r.ReadValueSafe(out float pitch);
        var nm = NetworkManager.Singleton;
        if (nm.IsServer) { from = sender; SendPose(from, pos, yaw, pitch, ulong.MaxValue); }   // relay to the other guests
        if (from == nm.LocalClientId) return;
        if (!avatars.TryGetValue(from, out var avatar) || avatar == null)
        {
            avatar = RemoteAvatar.Create(from);
            avatars[from] = avatar;
        }
        avatar.SetTarget(pos, yaw, pitch);
    }

    void OnState(ulong sender, FastBufferReader r)
    {
        r.ReadValueSafe(out byte state);
        r.ReadValueSafe(out int level);
        r.ReadValueSafe(out float timeLeft);
        if ((BartenderGameState)state == BartenderGameState.Playing) LocalReady = false;
        BartenderGameManager.NetApplyHostState((BartenderGameState)state, level, timeLeft);
    }

    // ---- Remote player avatar -------------------------------------------------------------

    sealed class RemoteAvatar : MonoBehaviour
    {
        static readonly Color[] Colors = { new Color(0.25f, 0.6f, 1f), new Color(1f, 0.45f, 0.3f), new Color(0.4f, 0.9f, 0.45f), new Color(0.95f, 0.8f, 0.25f) };
        Vector3 targetPos;
        float targetYaw, targetPitch;
        Transform head;
        bool placed;

        public static RemoteAvatar Create(ulong id)
        {
            var root = new GameObject($"Jugador remoto {id}");
            var color = Colors[(int)(id % (ulong)Colors.Length)];

            var body = Part(PrimitiveType.Capsule, root.transform, new Vector3(0f, 0.85f, 0f), new Vector3(0.45f, 0.62f, 0.32f), color);
            body.name = "Cuerpo";
            var apron = Part(PrimitiveType.Cube, root.transform, new Vector3(0f, 0.75f, 0.15f), new Vector3(0.36f, 0.6f, 0.03f), new Color(0.1f, 0.1f, 0.12f));
            apron.name = "Mandil";

            var headPivot = new GameObject("Cabeza").transform;
            headPivot.SetParent(root.transform, false);
            headPivot.localPosition = new Vector3(0f, 1.62f, 0f);
            Part(PrimitiveType.Sphere, headPivot, Vector3.zero, Vector3.one * 0.26f, new Color(0.93f, 0.76f, 0.62f));
            Part(PrimitiveType.Cube, headPivot, new Vector3(0f, 0.03f, 0.12f), new Vector3(0.2f, 0.05f, 0.04f), new Color(0.05f, 0.05f, 0.06f));   // shades: shows where they look
            Part(PrimitiveType.Cylinder, headPivot, new Vector3(0f, 0.12f, 0f), new Vector3(0.27f, 0.03f, 0.27f), color);   // cap

            var tagGo = new GameObject("Nombre");
            tagGo.transform.SetParent(root.transform, false);
            tagGo.transform.localPosition = new Vector3(0f, 2.0f, 0f);
            var tag = tagGo.AddComponent<TextMeshPro>();
            tag.text = id == NetworkManager.ServerClientId ? "Anfitrión" : $"Bartender {id + 1}";
            tag.fontSize = 2.2f;
            tag.alignment = TextAlignmentOptions.Center;
            tag.color = color;
            tagGo.AddComponent<FaceCamera>();

            var avatar = root.AddComponent<RemoteAvatar>();
            avatar.head = headPivot;
            return avatar;
        }

        static GameObject Part(PrimitiveType type, Transform parent, Vector3 pos, Vector3 scale, Color color)
        {
            var go = BartenderPrimitives.Create(type);
            if (go.TryGetComponent<Collider>(out var c)) Destroy(c);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().material.color = color;
            return go;
        }

        public void SetTarget(Vector3 pos, float yaw, float pitch)
        {
            targetPos = pos; targetYaw = yaw; targetPitch = pitch;
            if (!placed) { placed = true; transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f)); }
        }

        void Update()
        {
            float k = 1f - Mathf.Exp(-12f * Time.unscaledDeltaTime);
            transform.position = Vector3.Lerp(transform.position, targetPos, k);
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.Euler(0f, targetYaw, 0f), k);
            if (head != null) head.localRotation = Quaternion.Slerp(head.localRotation, Quaternion.Euler(Mathf.DeltaAngle(0f, targetPitch) * 0.6f, 0f, 0f), k);
        }
    }

    sealed class FaceCamera : MonoBehaviour
    {
        void LateUpdate()
        {
            var cam = Camera.main;
            if (cam != null) transform.rotation = Quaternion.LookRotation(transform.position - cam.transform.position);
        }
    }
}
