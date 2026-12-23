using Stratezone.Simulation;
using Stratezone.Simulation.Content;

// Equal-money fights in the real simulation. Run with: dotnet run --project tests/SimulationSmoke -- --roster
internal static class RosterReport
{
    private const string Player = ContentIds.Factions.PlayerExpedition;
    private const string Enemy = ContentIds.Factions.PrivateMilitary;
    private const int Budget = 2100;

    private static readonly string[] Fighters =
    [
        ContentIds.Units.Cadet, ContentIds.Units.Rifleman, ContentIds.Units.Guardian,
        ContentIds.Units.MediumTank, ContentIds.Units.Tank
    ];

    public static void Print(SmokeTestContext context)
    {
        var units = Fighters.Select(context.Catalog.GetUnit).ToArray();
        var infantry = context.Catalog.GetUnit(ContentIds.Units.Rifleman);
        var armor = context.Catalog.GetUnit(ContentIds.Units.Tank);
        Console.WriteLine("| Unit | Cost | Train | Speed | Range | Health per 100 | Damage/s per 100 vs infantry | vs Heavy Tank |");
        Console.WriteLine("| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |");
        foreach (var unit in units)
        {
            var per100 = 100.0f / unit.Cost;
            Console.WriteLine($"| {unit.DisplayName} | {unit.Cost} | {unit.TrainTimeSeconds:0} s | {unit.MovementSpeed:0.00} | {unit.AttackRange:0} m | " +
                $"{unit.Health * per100:0} | {SmokeTestSupport.DamagePerSecondAgainst(unit, infantry) * per100:0.0} | {SmokeTestSupport.DamagePerSecondAgainst(unit, armor) * per100:0.0} |");
        }

        Console.WriteLine();
        Console.WriteLine($"Row against column, about {Budget} materials each. The number is the health the winner has left.");
        Console.WriteLine();
        Console.WriteLine($"| | {string.Join(" | ", units.Select(unit => $"{unit.DisplayName} x{Count(unit)}"))} |");
        Console.WriteLine($"| --- |{string.Concat(Enumerable.Repeat(" --- |", units.Length))}");
        foreach (var row in units)
        {
            var cells = units.Select(column =>
            {
                if (row == column) return "-";
                // Each side's AI picks targets differently, so fight once from each side.
                var asPlayer = Fight(context, row, column);
                var asEnemy = -Fight(context, column, row);
                var average = (asPlayer + asEnemy) / 2;
                if (MathF.Abs(average) < 0.1f) return "even";
                // "Leans" means the side you control can win it either way.
                var leans = asPlayer * asEnemy <= 0;
                return (average > 0 ? leans ? "leans win" : "**wins**" : leans ? "leans loss" : "loses") + $" {MathF.Abs(average):0%}";
            });
            Console.WriteLine($"| {row.DisplayName} | {string.Join(" | ", cells)} |");
        }

        Console.WriteLine();
        Console.WriteLine("The player's side of the infantry fights when he orders everybody to kneel, and when he never does. The enemy always kneels.");
        Console.WriteLine();
        Console.WriteLine("| Player against enemy | Kneeling | Standing |");
        Console.WriteLine("| --- | ---: | ---: |");
        foreach (var ours in units.Where(unit => unit.CanKneel))
        foreach (var theirs in units.Where(unit => unit.Tags.Contains("infantry")))
            Console.WriteLine($"| {ours.DisplayName} against {theirs.DisplayName} | {Fight(context, ours, theirs):+0%;-0%} | {Fight(context, ours, theirs, playerKneels: false):+0%;-0%} |");
    }

    private static int Count(UnitDefinition unit) => Math.Max(1, (int)MathF.Round(Budget / (float)unit.Cost));

    // Health share left: positive when the player's side wins, negative when the enemy's does.
    internal static float Fight(SmokeTestContext context, UnitDefinition ours, UnitDefinition theirs, int ourCount = 0, int theirCount = 0, bool playerKneels = true)
    {
        var profile = context.FirstLandingMission.EnemyAiProfile! with
        {
            FirstAttackDelaySeconds = 0, AttackGroupSizes = [999], PressureSlowdownMultiplier = 1
        };
        var sim = new RtsSimulation(context.Catalog, 0, [], 0, null, profile);
        var left = Line(sim, ours, Player, -1, ourCount > 0 ? ourCount : Count(ours));
        var right = Line(sim, theirs, Enemy, 1, theirCount > 0 ? theirCount : Count(theirs));
        for (var step = 0; step < 20 * 180 && left.Any(Alive) && right.Any(Alive); step++)
        {
            foreach (var unit in right) unit.IsEnemyAttackCommitted = true;
            foreach (var unit in left.Where(Alive))
            {
                // The player gives the order as quickly as the enemy does it by itself. This compares units, not orders.
                if (playerKneels && unit.StoodSeconds >= sim.EnemyDoctrine.KneelDelaySeconds) sim.CommandUnitKneel(unit.EntityId, true);
                if (right.Any(target => Alive(target) && target.EntityId == unit.TargetUnitEntityId)) continue;
                var nearest = right.Where(Alive).MinBy(target => target.Position.DistanceTo(unit.Position))!;
                sim.CommandUnitAttackUnit(unit.EntityId, nearest.EntityId);
            }

            sim.Step();
        }

        if (left.Any(Alive) && right.Any(Alive))
            throw new InvalidOperationException($"{left.Length} {ours.Id} against {right.Length} {theirs.Id} was not decided in three minutes, so it says nothing about balance.");
        return left.Sum(unit => unit.Health) / left.Sum(unit => unit.Definition.Health) -
            right.Sum(unit => unit.Health) / right.Sum(unit => unit.Definition.Health);
    }

    private static bool Alive(UnitState unit) => !unit.IsDestroyed;

    // Ranks of seven a meter apart, front ranks just inside the enemy's nine-meter pursuit range.
    private static UnitState[] Line(RtsSimulation sim, UnitDefinition definition, string faction, int side, int count)
    {
        var gap = RtsSimulation.ToWorldRadius(definition.CollisionRadius * 2 + 1.0f);
        return Enumerable.Range(0, count).Select(index => sim.AddUnit(definition.Id, faction, new SimVector2(
            side * (RtsSimulation.ToWorldRadius(4.4f) + index / 7 * gap), (index % 7 - (Math.Min(count, 7) - 1) / 2.0f) * gap))).ToArray();
    }
}
