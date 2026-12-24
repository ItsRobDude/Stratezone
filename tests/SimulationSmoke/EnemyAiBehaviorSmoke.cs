using Stratezone.Simulation;
using static SmokeTestSupport;

internal static class EnemyAiBehaviorSmoke
{
    public static void Run(SmokeTestContext context)
    {
        ValidateCommanderSightedTargetingFallsBack(context);
        ValidateWallGuards(context);
    }

    private static void ValidateWallGuards(SmokeTestContext context)
    {
        const string enemy = ContentIds.Factions.PrivateMilitary;
        var profile = context.FirstLandingMission.EnemyAiProfile;
        (MissionRuntime Runtime, RtsSimulation Simulation) Start()
        {
            var runtime = MissionRuntimeFactory.Create(context.Catalog, ContentIds.Missions.FirstLanding);
            runtime.Simulation.Step();
            return (runtime, runtime.Simulation);
        }
        static UnitState[] Guards(RtsSimulation sim) => sim.Units.Where(unit => !unit.IsDestroyed && unit.GuardPost is not null).ToArray();
        static int AtHome(RtsSimulation sim) => sim.Units.Count(unit => unit.FactionId == enemy && !unit.IsDestroyed &&
            unit.GuardPost is null && !unit.IsEnemyAttackCommitted && !unit.IsEnemyRoaming);

        var (mission, simulation) = Start();
        while (simulation.EnemyMaterials < profile.WallGuardMinMaterials)
        {
            Assert(Guards(simulation).Length == 0 && simulation.ElapsedSeconds < profile.FirstAttackDelaySeconds, "the wall is unguarded until the enemy has the money");
            simulation.Step();
        }

        simulation.Step();
        Assert(Guards(simulation).Length == 2, "two guards leave as soon as the enemy can pay to replace them");
        TickFor(simulation, 15);
        var guards = Guards(simulation);
        Assert(guards.Length == 2 && guards.All(guard => guard.Definition.Id == ContentIds.Units.Rifleman &&
            guard.Position.DistanceTo(guard.GuardPost!.Value) < 12), "two Riflemen stand at the wall posts");
        Assert(AtHome(simulation) == 1, "one defender stays at the enemy base");

        TickFor(simulation, profile.FirstAttackDelaySeconds + 15 - simulation.ElapsedSeconds);
        Assert(simulation.Units.Any(unit => unit.IsEnemyAttackCommitted) && Guards(simulation).Length == 2 &&
            guards.All(guard => !guard.IsEnemyAttackCommitted) && AtHome(simulation) >= 1, "attacks take neither the guards nor the last defender");

        // A lost guard is replaced only while somebody else is left at home and the wall still stands.
        (mission, simulation) = Start();
        while (Guards(simulation).Length < 2 && simulation.ElapsedSeconds < profile.FirstAttackDelaySeconds) simulation.Step();
        Guards(simulation)[0].ApplyDamage(9999, "debug");
        TickFor(simulation, 2);
        Assert(Guards(simulation).Length == 1 && AtHome(simulation) == 1, "the last man at home is not sent to the wall");
        var pylon = simulation.Buildings.Single(building => building.Position == mission.Markers["enemy_pylon_weak_point"]);
        pylon.ApplyDamage(9999, "explosive");
        simulation.Step();
        simulation.AddUnit(ContentIds.Units.Rifleman, enemy, mission.Markers["enemy_base"] + new SimVector2(-132, 0));
        TickFor(simulation, 1);
        Assert(Guards(simulation).Length == 1, "nobody is sent to a wall that is down");
        TickFor(simulation, profile.RebuildCooldownSeconds + 2);
        Assert(simulation.EnergyWalls.Count == 1 && Guards(simulation).Length == 2, "the post is filled again once the wall is back");

        // An attack on the base calls the guards home.
        var intruder = simulation.AddUnit(ContentIds.Units.Rover, ContentIds.Factions.PlayerExpedition, mission.Markers["enemy_base"] + new SimVector2(-250, 0));
        simulation.Step();
        Assert(Guards(simulation).Length == 2, "an unarmed Rover does not call the guards home");
        intruder.ApplyDamage(9999, "debug");
        intruder = simulation.AddUnit(ContentIds.Units.Tank, ContentIds.Factions.PlayerExpedition, mission.Markers["enemy_base"] + new SimVector2(-250, 0));
        TickFor(simulation, 0.2f);
        Assert(Guards(simulation).Length == 0, "an armed intruder calls the guards home");
        intruder.ApplyDamage(9999, "debug");
        TickFor(simulation, profile.Doctrine!.AlarmQuietSeconds + 1);
        Assert(Guards(simulation).Length > 0, "the guards go back once the base is safe");

        // Keep the enemy off the well and it never has the money.
        (_, simulation) = Start();
        while (simulation.ElapsedSeconds < profile.FirstAttackDelaySeconds)
        {
            foreach (var extractor in simulation.Buildings.Where(building => building.FactionId == enemy &&
                building.Definition.Id == ContentIds.Buildings.ExtractorRefinery)) extractor.ApplyDamage(9999, "debug");
            simulation.Step();
        }
        Assert(Guards(simulation).Length == 0, "an enemy without income cannot spare guards");
    }

    private static void ValidateCommanderSightedTargetingFallsBack(SmokeTestContext context)
    {
        var simulation = new RtsSimulation(context.Catalog, 1000, [], 0);
        var playerHub = simulation.AddStartingBuilding(ContentIds.Buildings.ColonyHub, new SimVector2(-300, 0));
        ScoutPlayerHub(simulation);
        simulation.AddStartingBuilding(ContentIds.Buildings.ColonyHub, EnemyAiMarkers.FirstLanding.HubPosition, ContentIds.Factions.PrivateMilitary);
        var commander = simulation.AddUnit(ContentIds.Units.Commander, ContentIds.Factions.PlayerExpedition, new SimVector2(120, 0));
        var observer = simulation.AddUnit(ContentIds.Units.Rifleman, ContentIds.Factions.PrivateMilitary, new SimVector2(150, 0));
        var attacker = simulation.AddUnit(ContentIds.Units.Rifleman, ContentIds.Factions.PrivateMilitary, EnemyAiMarkers.FirstLanding.HubPosition + new SimVector2(-180, 0));

        TickFor(simulation, 0.2f);
        TickFor(simulation, 0.2f);

        Assert(simulation.EnemyOfficer.CommanderSighted, "enemy officer behavior state records a currently visible Commander");
        Assert(attacker.TargetUnitEntityId == commander.EntityId, "committed enemy attacker prioritizes a visible Commander beyond normal local pursuit");

        observer.ApplyDamage(9999, "debug");
        TickFor(simulation, 0.3f);

        Assert(!simulation.EnemyOfficer.CommanderSighted, "Commander sight behavior state falls off when no enemy currently observes the Commander");
        Assert(attacker.TargetBuildingEntityId == playerHub.EntityId, "enemy attacker falls back to normal building targets after Commander sight is lost");
    }
}
