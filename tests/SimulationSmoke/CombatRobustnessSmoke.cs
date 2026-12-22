using Stratezone.Simulation;
using static SmokeTestSupport;

internal static class CombatRobustnessSmoke
{
    public static void Run(SmokeTestContext context)
    {
        ValidateDirectTargetDamage(context);
        ValidateUnitSplashBuildingDestructionUpdatesPower(context);
        ValidateGuardiansCounterHeavyTank(context);
        ValidateShellsHurtTroopsOnABridge(context);
    }

    // A Heavy Tank costs about three Guardians. It wins the duel and loses to its price in Guardians, from either side.
    private static void ValidateGuardiansCounterHeavyTank(SmokeTestContext context)
    {
        var guardian = context.Catalog.GetUnit(ContentIds.Units.Guardian);
        var tank = context.Catalog.GetUnit(ContentIds.Units.Tank);
        Assert(guardian.Cost * 3 <= tank.Cost, "three Guardians cost no more than one Heavy Tank");
        Assert(RosterReport.Fight(context, tank, guardian, 1, 1) > 0, "the player's Heavy Tank beats one Guardian");
        Assert(RosterReport.Fight(context, guardian, tank, 1, 1) < 0, "the enemy's Heavy Tank beats one Guardian");
        Assert(RosterReport.Fight(context, guardian, tank, 3, 1) > 0, "three player Guardians beat a Heavy Tank");
        Assert(RosterReport.Fight(context, tank, guardian, 1, 3) < 0, "three enemy Guardians beat a Heavy Tank");
    }

    // The player sees the blast, so whoever stands in it has to feel it.
    private static void ValidateShellsHurtTroopsOnABridge(SmokeTestContext context)
    {
        foreach (var (shooterId, hurts) in new[] { (ContentIds.Units.MediumTank, true), (ContentIds.Units.Rifleman, false) })
        {
            var simulation = MissionRuntimeFactory.Create(context.Catalog, ContentIds.Missions.WellsAtTheRidge).Simulation;
            var bridge = simulation.Bridges.First(candidate => candidate.IsIntact);
            var shooter = simulation.AddUnit(shooterId, ContentIds.Factions.PlayerExpedition, bridge.Center + new SimVector2(-RtsSimulation.ToWorldRadius(5), 0));
            var under = simulation.AddUnit(ContentIds.Units.Guardian, ContentIds.Factions.PlayerExpedition, bridge.Center);
            var clear = simulation.AddUnit(ContentIds.Units.Guardian, ContentIds.Factions.PlayerExpedition, bridge.Center + new SimVector2(RtsSimulation.ToWorldRadius(4), 0));
            simulation.CommandUnitAttackBridge(shooter.EntityId, bridge.Id);
            while (!bridge.IsDamaged && simulation.ElapsedSeconds < 10) simulation.Step();
            Assert(bridge.IsDamaged, "setup: the bridge is hit");
            Assert(under.HealthRatio < 1 == hurts, $"a {shooterId} firing at a bridge {(hurts ? "hurts" : "does not hurt")} the man standing on that spot");
            Assert(clear.HealthRatio == 1, "nobody outside the blast is hurt");
        }
    }

    private static void ValidateDirectTargetDamage(SmokeTestContext context)
    {
        var simulation = new RtsSimulation(context.Catalog, 1000, []);
        simulation.AddStartingBuilding(ContentIds.Buildings.ColonyHub, new SimVector2(-300, 0));
        var shooter = simulation.AddUnit(ContentIds.Units.Rifleman, ContentIds.Factions.PlayerExpedition, new SimVector2(0, 0));
        var directTarget = simulation.AddUnit(ContentIds.Units.Rifleman, ContentIds.Factions.PrivateMilitary, new SimVector2(90, 0));
        var overlappingNeighbor = simulation.AddUnit(ContentIds.Units.Rifleman, ContentIds.Factions.PrivateMilitary, new SimVector2(90, 0));

        simulation.CommandUnitAttackUnit(shooter.EntityId, directTarget.EntityId);
        TickFor(simulation, 0.2f);

        Assert(directTarget.Health < directTarget.Definition.Health, "non-AOE direct fire damages the requested target");
        Assert(Math.Abs(overlappingNeighbor.Health - overlappingNeighbor.Definition.Health) < 0.01f, "non-AOE direct fire does not damage another unit at the same position");
    }

    private static void ValidateUnitSplashBuildingDestructionUpdatesPower(SmokeTestContext context)
    {
        var simulation = new RtsSimulation(context.Catalog, 1000, []);
        simulation.AddStartingBuilding(ContentIds.Buildings.ColonyHub, new SimVector2(-300, 0));
        simulation.AddStartingBuilding(ContentIds.Buildings.PowerPlant, new SimVector2(0, 0));
        var pylon = simulation.AddStartingBuilding(ContentIds.Buildings.Pylon, new SimVector2(160, 0));
        var barracks = simulation.AddStartingBuilding(ContentIds.Buildings.Barracks, new SimVector2(300, 0));
        Assert(barracks.IsPowered, "test Barracks starts powered through the Pylon");

        var tankTarget = simulation.AddUnit(ContentIds.Units.MediumTank, ContentIds.Factions.PlayerExpedition, pylon.Position + new SimVector2(8, 0));
        var sheller = simulation.AddUnit(ContentIds.Units.Tank, ContentIds.Factions.PrivateMilitary, pylon.Position + new SimVector2(0, -120));
        simulation.CommandUnitAttackUnit(sheller.EntityId, tankTarget.EntityId);

        TickFor(simulation, 8.5f);

        Assert(pylon.IsDestroyed, "unit-vs-unit explosive splash can destroy nearby buildings");
        Assert(!barracks.IsPowered, "building destruction from unit-vs-unit splash recomputes power state");
    }
}
