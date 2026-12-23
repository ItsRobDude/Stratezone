using Stratezone.Simulation.Content;

namespace Stratezone.Simulation;

// "Can we win this?" Each side is worth its damage per second against the other side times its health.
// Above one, ours should win. tests/SimulationSmoke/EnemyCommandSmoke.cs checks it against real fights.
internal static class EnemyOdds
{
    // Also what the enemy remembers of somebody it can no longer see.
    public readonly record struct Fighter(
        int EntityId,
        float Damage,
        float Cooldown,
        string DamageType,
        IReadOnlyList<string> Filters,
        float Health,
        IReadOnlyDictionary<string, float> Resistances,
        UnitDefinition? Unit);

    public static float Estimate(IEnumerable<UnitState> ours, IEnumerable<UnitState> theirs, IEnumerable<BuildingState> theirGuns)
    {
        return Estimate(ours, theirs.Select(ToFighter).Concat(theirGuns.Select(ToFighter)));
    }

    public static float Estimate(IEnumerable<UnitState> ours, IEnumerable<Fighter> theirs)
    {
        var us = ours.Select(ToFighter).ToArray();
        var them = theirs.ToArray();
        if (them.Length == 0) return float.PositiveInfinity;
        if (us.Length == 0) return 0.0f;
        var danger = DamagePerSecond(them, us) * them.Sum(fighter => fighter.Health);
        return danger <= 0.0f
            ? float.PositiveInfinity
            : DamagePerSecond(us, them) * us.Sum(fighter => fighter.Health) / danger;
    }

    // Shooters of one kind all do the same, so each kind is worked out once. In a big raid this runs every step.
    private static float DamagePerSecond(Fighter[] shooters, Fighter[] targets) =>
        shooters.GroupBy(shooter => (shooter.Damage, shooter.Cooldown, shooter.DamageType, shooter.Filters))
            .Sum(kind => kind.Count() * targets.Average(target => DamagePerSecond(kind.First(), target)));

    private static float DamagePerSecond(Fighter shooter, Fighter target)
    {
        var canHit = target.Unit is null
            ? shooter.Filters.Contains("building", StringComparer.Ordinal)
            : CombatResolver.MatchesUnitFilters(target.Unit, shooter.Filters);
        if (!canHit || shooter.Damage <= 0.0f) return 0.0f;
        var hit = shooter.Damage * MathF.Max(0.0f, 1.0f - target.Resistances.GetValueOrDefault(shooter.DamageType));
        // A shell that kills twice over is still one kill.
        return MathF.Min(hit, target.Health) / MathF.Max(0.05f, shooter.Cooldown);
    }

    public static Fighter ToFighter(UnitState unit) => new(
        unit.EntityId,
        unit.Definition.CanAttack ? unit.Definition.AttackDamage : 0.0f,
        unit.Definition.AttackCooldown,
        unit.Definition.DamageType,
        unit.Definition.TargetFilters,
        unit.Health,
        unit.Definition.DamageResistances,
        unit.Definition);

    public static Fighter ToFighter(BuildingState building) => new(
        building.EntityId,
        building.Definition.AttackDamage,
        building.Definition.AttackCooldown,
        building.Definition.DamageType,
        building.Definition.TargetFilters,
        building.Health,
        building.Definition.DamageResistances,
        null);
}
