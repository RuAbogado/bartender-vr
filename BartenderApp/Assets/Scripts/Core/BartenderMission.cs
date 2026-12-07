public enum BartenderMissionKind { ServeAny, ServeDrink, Combo, CleanVomit, RepelDrunk, ThrowOutBody, StopFight }

/// <summary>One task ("encargo") of the shift. Completing it raises the bar's reputation.</summary>
public sealed class BartenderMission
{
    public readonly BartenderMissionKind kind;
    public readonly string drink;   // for ServeDrink
    public readonly int goal;
    public readonly string text;

    public int Progress { get; private set; }
    public bool Done => Progress >= goal;

    public BartenderMission(BartenderMissionKind kind, int goal, string text, string drink = null)
    {
        this.kind = kind;
        this.goal = goal < 1 ? 1 : goal;
        this.text = text;
        this.drink = drink;
    }

    /// <summary>Applies a game event; returns true when the mission just got completed.</summary>
    public bool Apply(BartenderGameEvent gameEvent, string detail, int combo)
    {
        if (Done) return false;
        int before = Progress;
        switch (kind)
        {
            case BartenderMissionKind.ServeAny:
                if (gameEvent == BartenderGameEvent.OrderServed) Progress++;
                break;
            case BartenderMissionKind.ServeDrink:
                if (gameEvent == BartenderGameEvent.OrderServed && detail == drink) Progress++;
                break;
            case BartenderMissionKind.Combo:
                // Orders in a row without a mistake (the game's combo counter).
                if (gameEvent == BartenderGameEvent.OrderServed) Progress = combo > Progress ? combo : Progress;
                else if (gameEvent == BartenderGameEvent.Mistake || gameEvent == BartenderGameEvent.CustomerLost) Progress = 0;
                break;
            case BartenderMissionKind.CleanVomit:
                if (gameEvent == BartenderGameEvent.VomitCleaned) Progress++;
                break;
            case BartenderMissionKind.RepelDrunk:
                if (gameEvent == BartenderGameEvent.DrunkRepelled) Progress++;
                break;
            case BartenderMissionKind.ThrowOutBody:
                if (gameEvent == BartenderGameEvent.BodyThrownOut) Progress++;
                break;
            case BartenderMissionKind.StopFight:
                if (gameEvent == BartenderGameEvent.FightEnded) Progress++;
                break;
        }
        if (Progress > goal) Progress = goal;
        return before < goal && Done;
    }

    public string Label => goal > 1 ? $"{text} ({Progress}/{goal})" : text;
}
