using Stratezone.Simulation;
using static SmokeTestSupport;

internal static class MissionTriggerSmoke
{
    public static void Run(SmokeTestContext context)
    {
        ValidateEarlyDiscovery(context);
        var runtime = MissionRuntimeFactory.Create(context.Catalog, ContentIds.Missions.WellsAtTheRidge);
        var simulation = runtime.Simulation;
        var hubPosition = runtime.Markers["player_landing_zone"];

        Assert(simulation.TryPlaceBuilding(ContentIds.Buildings.ColonyHub, hubPosition).Success, "trigger route deploys Level 2 Colony Hub");
        Assert(simulation.TryPlaceBuilding(ContentIds.Buildings.PowerPlant, hubPosition + new SimVector2(-260, -120)).Success, "trigger route places powered support");
        Assert(simulation.TryPlaceBuilding(ContentIds.Buildings.Barracks, hubPosition + new SimVector2(-180, -260)).Success, "trigger route places watched Barracks");
        Assert(simulation.TryPlaceBuilding(ContentIds.Buildings.Pylon, new SimVector2(-1340, 60)).Success, "trigger route starts a legal well power chain");
        Assert(simulation.TryPlaceBuilding(ContentIds.Buildings.Pylon, new SimVector2(-960, 190)).Success, "trigger route relays past the Hub");
        Assert(simulation.TryPlaceBuilding(ContentIds.Buildings.Pylon, new SimVector2(-750, 380)).Success, "trigger route powers the start well approach");
        var extractor = simulation.TryPlaceBuilding(ContentIds.Buildings.ExtractorRefinery, runtime.Markers["player_start_well"]);
        Assert(extractor.Success, $"trigger route places watched first Extractor ({extractor.MessageKey}: {extractor.Message})");

        var control = MissionRuntimeFactory.Create(context.Catalog, ContentIds.Missions.WellsAtTheRidge).Simulation;
        Assert(control.TryPlaceBuilding(ContentIds.Buildings.ColonyHub, hubPosition).Success, "control deploys the same Hub");
        Assert(control.TryPlaceBuilding(ContentIds.Buildings.PowerPlant, hubPosition + new SimVector2(-260, -120)).Success, "control has the same power");
        TickFor(simulation, 74.0f);
        Assert(!simulation.Units.Any(IsCommittedEnemyCombatUnit), "coalesced Mission 2 trigger does not fire before its grace window");

        TickFor(simulation, 6.0f);
        TickFor(control, 80);
        const string enemy = ContentIds.Factions.PrivateMilitary;
        var barracks = simulation.Buildings.Single(b => b.FactionId != enemy && b.Definition.Id == ContentIds.Buildings.Barracks);
        Assert(!simulation.IsExploredByFaction(enemy, barracks.Position) && !simulation.IsExploredByFaction(enemy, extractor.Building!.Position),
            "setup: both watched buildings are still in the dark");
        Assert(!simulation.Units.Any(IsCommittedEnemyCombatUnit) &&
            EnemyCommandSmoke.Troops(simulation).Select(u => u.Position).SequenceEqual(EnemyCommandSmoke.Troops(control).Select(u => u.Position)),
            "hidden construction changes neither orders nor patrols");

        // Reports reach the enemy only when the scouts get there. Start the coalescing window then.
        foreach (var spot in new[] { barracks.Position, extractor.Building!.Position })
        {
            var scout = simulation.AddUnit(ContentIds.Units.Grunt, enemy, spot);
            Assert(simulation.IsExploredByFaction(enemy, spot), "a scout discovers the building");
            scout.ApplyDamage(9999, "debug");
        }
        TickFor(simulation, runtime.Mission.MissionTriggers.Single().CoalesceWindowSeconds - 1);
        Assert(!simulation.Units.Any(IsCommittedEnemyCombatUnit), "discovery starts its own wait");
        TickFor(simulation, 2.0f);
        Assert(simulation.Units.Count(IsCommittedEnemyCombatUnit) == 1, "Barracks and Extractor trigger coalesce into one small pressure commitment");
    }

    private static void ValidateEarlyDiscovery(SmokeTestContext context)
    {
        var runtime = MissionRuntimeFactory.Create(context.Catalog, ContentIds.Missions.WellsAtTheRidge);
        var sim = runtime.Simulation;
        var start = runtime.Markers["player_landing_zone"];
        Assert(sim.TryPlaceBuilding(ContentIds.Buildings.ColonyHub, start).Success &&
            sim.TryPlaceBuilding(ContentIds.Buildings.PowerPlant, start + new SimVector2(-260, -120)).Success,
            "early discovery has a powered base");
        var at = start + new SimVector2(-180, -260);
        Assert(sim.TryPlaceBuilding(ContentIds.Buildings.Barracks, at).Success, "early discovery has a watched building");
        var scout = sim.AddUnit(ContentIds.Units.Grunt, ContentIds.Factions.PrivateMilitary, at);
        sim.Step();
        scout.ApplyDamage(9999, "debug");
        TickFor(sim, runtime.Mission.MissionTriggers.Single().MinElapsedSeconds - 1);
        Assert(!sim.Units.Any(IsCommittedEnemyCombatUnit), "even an early sighting respects the opening grace period");
        TickFor(sim, 2);
        Assert(sim.Units.Count(IsCommittedEnemyCombatUnit) == 1, "a sighting before the grace period ends still leads to a probe");
    }

    private static bool IsCommittedEnemyCombatUnit(UnitState unit)
    {
        return unit.FactionId == ContentIds.Factions.PrivateMilitary &&
            unit.Definition.CanAttack &&
            !unit.IsDestroyed &&
            unit.IsEnemyAttackCommitted;
    }
}
