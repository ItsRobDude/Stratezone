namespace Stratezone.Simulation;

public enum EnemyGoal
{
    BuildUp,
    Contest,
    Attack,
    Defend,
    Recover
}

// What the enemy is doing and why, in plain English. For developers only: never show it to the player.
public readonly record struct EnemyDecision(float Seconds, EnemyGoal Goal, string Reason);

public sealed class EnemyDecisionLog
{
    private const int Capacity = 400;
    private readonly List<EnemyDecision> _entries = [];

    public IReadOnlyList<EnemyDecision> Entries => _entries;
    public EnemyGoal Goal => _entries.Count == 0 ? EnemyGoal.BuildUp : _entries[^1].Goal;

    // Counts every entry ever made, so a viewer can tell what is new after old ones are dropped.
    public int TotalCount { get; private set; }

    internal void Note(float seconds, EnemyGoal goal, string reason)
    {
        if (_entries.Count > 0 && _entries[^1].Goal == goal && _entries[^1].Reason == reason) return;
        if (_entries.Count == Capacity) _entries.RemoveAt(0);
        _entries.Add(new EnemyDecision(seconds, goal, reason));
        TotalCount++;
    }
}

// Something of the enemy's that is being shot at.
internal sealed class EnemyAlarm(int sourceId, string name, SimVector2 position, int rank, float raisedAt, float health)
{
    public int SourceId => sourceId;
    public string Name => name;
    public SimVector2 Position => position;
    public int Rank => rank;
    public float RaisedAt { get; } = raisedAt;
    public float HealthWhenRaised => health;
    public float LastHitAt { get; set; } = raisedAt;
    public int? AttackerId { get; set; }
}

// Troops fighting for one place: guards who were already there, and anyone sent to join them.
// There is only ever one squad. UnitState.SquadSite says who belongs to it.
internal sealed class EnemySquad(string name, SimVector2 site, bool isRetake, float givesUpAt)
{
    public string Name => name;
    public SimVector2 Site => site;
    public bool IsRetake => isRetake;
    public bool CoversBridge { get; init; }
    public HashSet<int> SentIds { get; } = [];
    public float MarchSpeed { get; set; }
    public bool HasFought { get; set; }
    public float GivesUpAt { get; set; } = givesUpAt;
    public float? ClearSince { get; set; }
}
