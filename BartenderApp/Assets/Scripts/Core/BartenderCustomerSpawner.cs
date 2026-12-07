using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Spawns customers at the entrance, sends them to free counter slots and keeps the list the
/// order board reads from. Difficulty comes from the current BartenderLevelConfig, adjusted on the fly by the
/// bar's reputation (adaptive difficulty): a bartender doing well gets busier, one struggling gets some slack.
/// </summary>
[DisallowMultipleComponent]
public sealed class BartenderCustomerSpawner : MonoBehaviour
{
    public static BartenderCustomerSpawner Instance { get; private set; }

    [SerializeField] GameObject[] customerPrefabs;
    [SerializeField] Transform entrance;
    [SerializeField] Transform exit;
    [Tooltip("Where customers wait. Each slot faces its own forward direction (blue axis) towards the bartender.")]
    [SerializeField] Transform[] slots;


    readonly List<BartenderCustomer> customers = new List<BartenderCustomer>();
    public IReadOnlyList<BartenderCustomer> Customers => customers;
    bool[] slotTaken;
    float nextSpawn;

    public const float MinPressure = 0.8f, MaxPressure = 1.25f;

    /// <summary>
    /// Adaptive difficulty: 1 at the starting reputation, down to MinPressure at 0 and up to MaxPressure at 100.
    /// Customers arrive every interval / pressure, wait patience / pressure, and drunk chance is multiplied by it.
    /// </summary>
    public static float Pressure(float reputation)
    {
        float start = BartenderGameManager.StartReputation;
        if (reputation <= start) return Mathf.Lerp(MinPressure, 1f, Mathf.Clamp01(reputation / start));
        return Mathf.Lerp(1f, MaxPressure, Mathf.Clamp01((reputation - start) / (BartenderGameManager.MaxReputation - start)));
    }

    float CurrentPressure => BartenderGameManager.Instance != null ? Pressure(BartenderGameManager.Instance.Reputation) : 1f;

    void Awake()
    {
        Instance = this;
        slotTaken = new bool[slots != null ? slots.Length : 0];
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    void Update()
    {
        var game = BartenderGameManager.Instance;
        if (game == null || game.State != BartenderGameState.Playing) return;
        if (customerPrefabs == null || customerPrefabs.Length == 0 || slots == null || slots.Length == 0) return;

        if (Time.time < nextSpawn) return;
        var level = game.Level;
        if (customers.Count >= level.maxCustomers) { nextSpawn = Time.time + 1f; return; }

        int free = FreeSlot();
        if (free < 0) { nextSpawn = Time.time + 1f; return; }

        Spawn(free, level);
        nextSpawn = Time.time + level.customerSpawnInterval / CurrentPressure * Random.Range(0.8f, 1.2f);
    }

    /// <summary>Force a customer right now (tests / scripted events). Returns null when no slot is free.</summary>
    public BartenderCustomer SpawnNow(bool drunk)
    {
        var game = BartenderGameManager.Instance;
        int free = FreeSlot();
        if (game == null || free < 0 || customerPrefabs == null || customerPrefabs.Length == 0) return null;
        return Spawn(free, game.Level, drunk);
    }

    void Spawn(int slot, BartenderLevelConfig level) => Spawn(slot, level, Random.value < Mathf.Clamp01(level.drunkChance * CurrentPressure));

    BartenderCustomer Spawn(int slot, BartenderLevelConfig level, bool drunk)
    {
        var prefab = customerPrefabs[Random.Range(0, customerPrefabs.Length)];
        var spawnPos = entrance != null ? entrance.position : transform.position;
        var go = Instantiate(prefab, spawnPos, Quaternion.identity);
        go.name = (drunk ? "Cliente borracho " : "Cliente ") + customers.Count;
        if (go.GetComponent<UnityEngine.AI.NavMeshAgent>() == null)
            go.AddComponent<UnityEngine.AI.NavMeshAgent>();

        var customer = go.GetComponent<BartenderCustomer>();
        if (customer == null) customer = go.AddComponent<BartenderCustomer>();

        var recipe = BartenderDrinkMenu.Pick(BartenderGameManager.Instance != null ? BartenderGameManager.Instance.LevelIndex : 0);
        slotTaken[slot] = true;
        Vector3 exitPos = exit != null ? exit.position : spawnPos;
        customer.Init(this, slot, slots[slot].position, slots[slot].forward, exitPos,
            drunk, level.customerPatienceSeconds / CurrentPressure * (drunk ? 0.8f : 1f), recipe);
        customers.Add(customer);
        BartenderAudio.Play(BartenderSfx.Alert, spawnPos, 0.4f);
        return customer;
    }

    int FreeSlot()
    {
        var order = new List<int>();
        for (int i = 0; i < slotTaken.Length; i++) if (!slotTaken[i]) order.Add(i);
        return order.Count == 0 ? -1 : order[Random.Range(0, order.Count)];
    }

    public void ReleaseSlot(int index)
    {
        if (index >= 0 && index < slotTaken.Length) slotTaken[index] = false;
    }

    public void Unregister(BartenderCustomer customer) => customers.Remove(customer);

    /// <summary>The waiting customer closest to losing patience (the one the board should show).</summary>
    public BartenderCustomer MostUrgent()
    {
        BartenderCustomer best = null;
        for (int i = customers.Count - 1; i >= 0; i--)
        {
            var c = customers[i];
            if (c == null) { customers.RemoveAt(i); continue; }
            if (!c.IsWaiting) continue;
            if (best == null || c.Patience01 < best.Patience01) best = c;
        }
        return best;
    }

    public void Configure(GameObject[] prefabs, Transform entranceTransform, Transform exitTransform, Transform[] slotTransforms)
    {
        customerPrefabs = prefabs;
        entrance = entranceTransform;
        exit = exitTransform;
        slots = slotTransforms;
    }
}
