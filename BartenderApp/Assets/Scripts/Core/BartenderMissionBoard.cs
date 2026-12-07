using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The shift's tasks ("encargos"). Up to three are active at once; finishing one raises the bar's reputation,
/// gives tips and brings in the next one. Level 1 doubles as the tutorial: its first tasks walk through the basic loop.
/// Lives next to the game manager and listens to its gameplay events.
/// </summary>
[DisallowMultipleComponent]
public sealed class BartenderMissionBoard : MonoBehaviour
{
    public const int ActiveCount = 3;
    public const float RepMissionDone = 10f;
    public const int MissionPoints = 50;

    public static BartenderMissionBoard Instance { get; private set; }

    readonly List<BartenderMission> active = new List<BartenderMission>();
    readonly Queue<BartenderMission> pending = new Queue<BartenderMission>();
    BartenderGameManager game;
    BartenderGameState lastState = BartenderGameState.Menu;

    public IReadOnlyList<BartenderMission> Active => active;
    public int CompletedCount { get; private set; }
    public int TotalCount { get; private set; }

    /// <summary>Raised whenever the list or a progress counter changes.</summary>
    public event Action Changed;

    static BartenderMission[] Plan(int levelIndex)
    {
        switch (levelIndex)
        {
            case 0:
                return new[]
                {
                    new BartenderMission(BartenderMissionKind.ServeAny, 1, "Toma un vaso del estante, llénalo y entrégalo"),
                    new BartenderMission(BartenderMissionKind.ServeDrink, 2, "Sirve Soju", "Soju"),
                    new BartenderMission(BartenderMissionKind.Combo, 3, "Sirve 3 pedidos seguidos sin fallar"),
                    new BartenderMission(BartenderMissionKind.ServeDrink, 2, "Sirve Refresco", "Refresco"),
                    new BartenderMission(BartenderMissionKind.ServeAny, 8, "Atiende a 8 clientes"),
                };
            case 1:
                return new[]
                {
                    new BartenderMission(BartenderMissionKind.ServeDrink, 2, "Sirve Vino blanco", "Vino blanco"),
                    new BartenderMission(BartenderMissionKind.CleanVomit, 1, "Limpia un vómito con el trapeador"),
                    new BartenderMission(BartenderMissionKind.RepelDrunk, 1, "Noquea a un borracho agresivo"),
                    new BartenderMission(BartenderMissionKind.Combo, 4, "Sirve 4 pedidos seguidos sin fallar"),
                    new BartenderMission(BartenderMissionKind.ServeAny, 10, "Atiende a 10 clientes"),
                };
            default:
                return new[]
                {
                    new BartenderMission(BartenderMissionKind.ServeDrink, 2, "Sirve Sangría", "Sangría"),
                    new BartenderMission(BartenderMissionKind.StopFight, 1, "Termina una pelea en el bar"),
                    new BartenderMission(BartenderMissionKind.ThrowOutBody, 1, "Arrastra a un noqueado hasta la puerta"),
                    new BartenderMission(BartenderMissionKind.CleanVomit, 2, "Limpia 2 vómitos"),
                    new BartenderMission(BartenderMissionKind.Combo, 5, "Sirve 5 pedidos seguidos sin fallar"),
                };
        }
    }

    void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(this); return; }
        Instance = this;
    }

    void OnEnable()
    {
        game = GetComponent<BartenderGameManager>();
        if (game == null) game = BartenderGameManager.Instance;
        if (game == null) return;
        game.StateChanged += OnStateChanged;
        game.GameEventRaised += OnGameEvent;
    }

    void OnDisable()
    {
        if (game == null) return;
        game.StateChanged -= OnStateChanged;
        game.GameEventRaised -= OnGameEvent;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    // A fresh shift (not a resume from pause) loads the level's task list.
    void OnStateChanged(BartenderGameState state)
    {
        if (state == BartenderGameState.Playing && lastState != BartenderGameState.Paused) LoadLevel(game.LevelIndex);
        lastState = state;
    }

    void LoadLevel(int levelIndex)
    {
        active.Clear();
        pending.Clear();
        var plan = Plan(levelIndex);
        foreach (var m in plan) pending.Enqueue(m);
        TotalCount = plan.Length;
        CompletedCount = 0;
        Refill();
        Changed?.Invoke();
    }

    void Refill()
    {
        while (active.Count < ActiveCount && pending.Count > 0) active.Add(pending.Dequeue());
    }

    void OnGameEvent(BartenderGameEvent gameEvent, string detail)
    {
        bool changed = false;
        for (int i = active.Count - 1; i >= 0; i--)
        {
            var mission = active[i];
            int before = mission.Progress;
            if (mission.Apply(gameEvent, detail, game.Combo))
            {
                Complete(mission);
                active.RemoveAt(i);
                changed = true;
            }
            else if (mission.Progress != before) changed = true;
        }
        if (!changed) return;
        Refill();
        Changed?.Invoke();
    }

    void Complete(BartenderMission mission)
    {
        CompletedCount++;
        BartenderAudio.Play(BartenderSfx.Combo, Vector3.zero);
        game.AwardPoints(MissionPoints);
        game.ChangeReputation(RepMissionDone, $"¡Encargo cumplido! {mission.text}  +reputación");
    }
}
