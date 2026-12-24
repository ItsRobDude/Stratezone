namespace Stratezone.Simulation;

public sealed class EnemyOfficerState
{
    internal EnemyAttackMemory Losses { get; } = new();
    public string Id { get; } = "enemy_officer_private_military_lieutenant";
    public bool CommanderSighted { get; internal set; }
    public bool ScoutDispatched { get; internal set; }
    public float NextAttackAllowedSeconds { get; internal set; }
}
