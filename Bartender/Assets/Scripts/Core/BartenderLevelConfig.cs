using UnityEngine;

/// <summary>Per-level tuning: 3/4/5 minute shifts; the reputation the bar must reach by the end of the shift to win.</summary>
public readonly struct BartenderLevelConfig
{
    public readonly string name;
    public readonly float durationSeconds;
    public readonly int reputationGoal;   // 0..100, needed at the end of the shift
    public readonly float customerSpawnInterval;
    public readonly float customerPatienceSeconds;
    public readonly float drunkChance;
    public readonly int maxCustomers;
    public readonly float brawlChance;   // chance that an angry drunk starts a fight with another customer

    public BartenderLevelConfig(string name, float durationSeconds, int reputationGoal,
        float customerSpawnInterval, float customerPatienceSeconds, float drunkChance, int maxCustomers, float brawlChance)
    {
        this.name = name;
        this.durationSeconds = durationSeconds;
        this.reputationGoal = reputationGoal;
        this.customerSpawnInterval = customerSpawnInterval;
        this.customerPatienceSeconds = customerPatienceSeconds;
        this.drunkChance = drunkChance;
        this.maxCustomers = maxCustomers;
        this.brawlChance = brawlChance;
    }

    public static readonly BartenderLevelConfig[] All =
    {
        new BartenderLevelConfig("Nivel 1 - Tarde tranquila", 180f, 60,  14f, 45f, 0.10f, 3, 0.25f),
        new BartenderLevelConfig("Nivel 2 - Hora pico",       240f, 70,  10f, 38f, 0.25f, 4, 0.50f),
        new BartenderLevelConfig("Nivel 3 - Noche loca",      300f, 80,  7f, 30f, 0.40f, 5, 0.75f),
    };

    public static int Count => All.Length;

    public static BartenderLevelConfig Get(int index) => All[Mathf.Clamp(index, 0, All.Length - 1)];
}
