using Stratezone.Simulation;
using static SmokeTestSupport;

internal static class WellsAtTheRidgeSmoke
{
    public static void Run(SmokeTestContext context)
    {
        var runtime = MissionRuntimeFactory.Create(context.Catalog, ContentIds.Missions.WellsAtTheRidge);
        var simulation = runtime.Simulation;

        Assert(!simulation.Buildings.Any(building =>
            building.FactionId == ContentIds.Factions.PlayerExpedition &&
            building.Definition.Id == ContentIds.Buildings.ColonyHub), "Level 2 runtime starts without a player Colony Hub");
        var beforeHubPowerPlant = simulation.ValidatePlacement(ContentIds.Buildings.PowerPlant, runtime.Markers["player_landing_zone"] + new SimVector2(-260, -120));
        Assert(!beforeHubPowerPlant.IsLegal, "Level 2 requires Colony Hub deployment before other player structures");
        Assert(beforeHubPowerPlant.MessageKey == "sim.placement.requires_colony_hub", "pre-Hub structure placement returns a stable message key");

        var hubPlacement = simulation.TryPlaceBuilding(ContentIds.Buildings.ColonyHub, runtime.Markers["player_landing_zone"]);
        Assert(hubPlacement.Success, $"Level 2 lets the player deploy the Colony Hub from mission data ({hubPlacement.MessageKey}: {hubPlacement.Message})");
        foreach (var unit in simulation.Units.Where(unit => unit.FactionId == ContentIds.Factions.PlayerExpedition))
        {
            var radius = RtsSimulation.ToWorldRadius(unit.Definition.CollisionRadius);
            Assert(hubPlacement.Building!.Footprint.DistanceTo(unit.Position) >= radius,
                $"{unit.Definition.Id} clears the Hub at the landing marker");
            Assert(hubPlacement.Building.ExitPoint!.Value.DistanceTo(unit.Position) >= radius * 2,
                $"{unit.Definition.Id} leaves the Hub exit open");
        }
        Assert(!simulation.ValidatePlacement(ContentIds.Buildings.ColonyHub, runtime.Markers["player_landing_zone"] + new SimVector2(150, 0)).IsLegal, "Level 2 rejects a second player Colony Hub");
        var afterHubPowerPlant = simulation.TryPlaceBuilding(ContentIds.Buildings.PowerPlant, runtime.Markers["player_landing_zone"] + new SimVector2(-260, -120));
        Assert(afterHubPowerPlant.Success, $"Level 2 allows normal building after the Colony Hub is deployed ({afterHubPowerPlant.MessageKey}: {afterHubPowerPlant.Message})");

        var lake = runtime.Map.TerrainRegions.Single(region => region.Id == "island_lake");
        var blockedTerrainPlacement = simulation.ValidatePlacement(ContentIds.Buildings.PowerPlant, new SimVector2(-440, 200));
        Assert(!blockedTerrainPlacement.IsLegal, "Level 2 water channel rejects building placement");
        Assert(blockedTerrainPlacement.MessageKey == "sim.placement.blocked_by_terrain", "blocked terrain placement returns a stable message key");
        var firstPylonPlacement = simulation.ValidatePlacement(ContentIds.Buildings.Pylon, new SimVector2(-1340, 60));
        Assert(firstPylonPlacement.IsLegal, $"Level 2 allows a first Pylon to extend power from the Power Plant ({firstPylonPlacement.MessageKey}: {firstPylonPlacement.Reason})");

        Assert(simulation.Bridges.Count == 2, "Level 2 runtime creates bridge state from map objects");
        Assert(simulation.Bridges.All(bridge => bridge.IsIntact), "Level 2 bridges start intact");
        ValidateBridgePassabilityAndRepair(context);
        ValidateBridgeFallTakesTroops(context);

        Assert(simulation.Buildings.Any(building =>
            building.FactionId == ContentIds.Factions.PrivateMilitary &&
            building.Definition.Id == ContentIds.Buildings.ExtractorRefinery &&
            building.ResourceWellId == "well_wells_ridge_enemy" &&
            building.IsPowered), "Level 2 starts the enemy entrenched on its own powered well");
        Assert(simulation.EnergyWalls.Any(wall =>
        {
            var start = simulation.Buildings.Single(building => building.EntityId == wall.StartAnchorEntityId);
            var end = simulation.Buildings.Single(building => building.EntityId == wall.EndAnchorEntityId);
            return start.FactionId == ContentIds.Factions.PrivateMilitary &&
                end.FactionId == ContentIds.Factions.PrivateMilitary;
        }), "Level 2 starts with a real powered enemy defense wall segment");
        Assert(simulation.Buildings.Any(building =>
            building.FactionId == ContentIds.Factions.PrivateMilitary &&
            building.Definition.Id == ContentIds.Buildings.Pylon &&
            building.Position.DistanceTo(runtime.Markers["enemy_pylon_weak_point"]) < 0.01f &&
            building.IsPowered), "Level 2 enemy forward Pylon starts powered enough to contest the island well");

        TickFor(simulation, 0.1f);
        Assert(!simulation.Buildings.Any(building =>
            building.FactionId == ContentIds.Factions.PrivateMilitary &&
            building.Definition.Id == ContentIds.Buildings.ExtractorRefinery &&
            building.ResourceWellId == "well_wells_ridge_contested"), "Level 2 enemy does not instantly own the island well");
        TickFor(simulation, runtime.Mission.EnemyAiProfile.FirstCentralWellRebuildDelaySeconds + 0.2f);
        Assert(simulation.Buildings.Any(building =>
            building.FactionId == ContentIds.Factions.PrivateMilitary &&
            building.Definition.Id == ContentIds.Buildings.ExtractorRefinery &&
            building.ResourceWellId == "well_wells_ridge_contested"), "Level 2 enemy AI can race for the island well when the bridge route is intact");

        ValidateEnemyBridgeAwareDeferral(context);
        ValidateRecovery(context);
        ValidateSearchAndRetarget(context);
        ValidateOffRouteBase(context);
        ValidateBaseBreachRebuildPriority(context);
        ValidateEnemyBaseDefenseResponse(context);
        ValidateEnemyPatrolsExploreFlanks(context);
        ValidateWallDoesNotBlockFire(context);
        ValidateNaturalPlayerPylonRoute(context);
        ValidateDirectPylonRoute(context);
        ValidatePlayerGuardianRoute(context);

        Assert(simulation.MissionState.PrimaryTextKey == "mission.objective.destroy_enemy_colony_hub", "Level 2 objective text targets the enemy Colony Hub");
        var enemyHub = simulation.Buildings.Single(building =>
            building.FactionId == ContentIds.Factions.PrivateMilitary &&
            building.Definition.Id == ContentIds.Buildings.ColonyHub &&
            !building.IsDestroyed);
        enemyHub.ApplyDamage(9999, "explosive");
        TickFor(simulation, 0.1f);
        var releasedHubTank = simulation.Units.Single(unit =>
            unit.FactionId == ContentIds.Factions.PrivateMilitary &&
            unit.Definition.Id == ContentIds.Units.MediumTank &&
            unit.IsColonyHubOccupant &&
            !unit.IsDestroyed);
        Assert(simulation.MissionState.Status == MissionStatus.Active, "destroying the Level 2 enemy Colony Hub releases a tank that must be killed before victory");
        releasedHubTank.ApplyDamage(9999, "explosive");
        TickFor(simulation, 0.1f);
        Assert(simulation.MissionState.Status == MissionStatus.Won, "Level 2 wins after the enemy Colony Hub and its released tank occupant are destroyed");
    }

    private static void ValidateBridgePassabilityAndRepair(SmokeTestContext context)
    {
        var runtime = MissionRuntimeFactory.Create(context.Catalog, ContentIds.Missions.WellsAtTheRidge);
        var simulation = runtime.Simulation;
        var bridge = simulation.FindBridge("bridge_central_isle_west")!;

        var pathProbe = simulation.AddUnit(ContentIds.Units.Rifleman, ContentIds.Factions.PlayerExpedition, new SimVector2(-650, 0));
        simulation.CommandUnitMove(pathProbe.EntityId, runtime.Markers["central_island_well"]);
        Assert(pathProbe.PathWaypoints.Count > 0 && !pathProbe.IsPathBlocked, "Level 2 intact west bridge allows pathing to the island well");
        Assert(pathProbe.PathWaypoints.All(point => MathF.Abs(point.Y) < 200), "Level 2 intact west bridge gives the direct route through the bridge corridor");
        pathProbe.ApplyDamage(9999, "debug");

        simulation.DebugDamageBridge(bridge.Id, bridge.MaxHealth + 1.0f);
        Assert(!bridge.IsIntact, "Level 2 bridge damage can collapse an intact bridge");
        var detourProbe = simulation.AddUnit(ContentIds.Units.Rifleman, ContentIds.Factions.PlayerExpedition, new SimVector2(-650, 0));
        simulation.CommandUnitMove(detourProbe.EntityId, runtime.Markers["central_island_well"]);
        Assert(!detourProbe.IsPathBlocked, "Level 2 collapsed west bridge does not soft-lock the island - an N/S lane detour exists");
        Assert(detourProbe.PathWaypoints.Any(point => MathF.Abs(point.Y) > 360), "Level 2 collapsed west bridge forces the path to detour around the water channel via an N or S lane");
        detourProbe.ApplyDamage(9999, "debug");

        var grunt = simulation.Units.First(unit =>
            unit.FactionId == ContentIds.Factions.PlayerExpedition &&
            unit.Definition.Id == ContentIds.Units.Grunt &&
            !unit.IsDestroyed);
        var repair = simulation.CommandUnitRepairBridge(grunt.EntityId, bridge.Id);
        Assert(repair.Success, $"Level 2 Grunt can start bridge repair ({repair.MessageKey}: {repair.Message})");
        var materialsBeforeRepair = simulation.Materials;
        while (bridge.CurrentHealth < bridge.MaxHealth * 0.9f && simulation.ElapsedSeconds < 60) TickFor(simulation, 0.1f);
        Assert(bridge.CurrentHealth >= bridge.MaxHealth * 0.9f, "setup: the bridge is almost repaired");
        Assert(!bridge.IsIntact && !simulation.IsBridgeIntact(bridge.Id), "Level 2 collapsed bridge stays closed until it is fully repaired");
        TickFor(simulation, 10.0f);
        Assert(bridge.IsIntact && !bridge.IsDamaged, "Level 2 Grunt repair restores the collapsed bridge");
        Assert(Math.Abs((materialsBeforeRepair - simulation.Materials) - (bridge.MaxHealth * 0.6f)) < 0.1f, "Level 2 full bridge repair costs 60 percent of bridge max health in materials");

        var restoredProbe = simulation.AddUnit(ContentIds.Units.Rifleman, ContentIds.Factions.PlayerExpedition, new SimVector2(-650, 0));
        simulation.CommandUnitMove(restoredProbe.EntityId, runtime.Markers["central_island_well"]);
        Assert(!restoredProbe.IsPathBlocked, "Level 2 restored bridge reopens island pathing without mission restart");
        Assert(restoredProbe.PathWaypoints.All(point => MathF.Abs(point.Y) < 200), "Level 2 restored bridge reclaims the direct route instead of forcing the detour");
    }

    // Both sides and vehicles too. The ends of the bridge lie on the bank and stay.
    private static void ValidateBridgeFallTakesTroops(SmokeTestContext context)
    {
        var simulation = MissionRuntimeFactory.Create(context.Catalog, ContentIds.Missions.WellsAtTheRidge).Simulation;
        var bridge = simulation.FindBridge("bridge_central_isle_west")!;
        UnitState Add(string unit, string faction, float x, float y) => simulation.AddUnit(unit, faction, bridge.Center + new SimVector2(x, y));
        var lost = new[]
        {
            Add(ContentIds.Units.Rifleman, ContentIds.Factions.PlayerExpedition, 0, 0),
            Add(ContentIds.Units.Cadet, ContentIds.Factions.PrivateMilitary, 60, 30),
            Add(ContentIds.Units.MediumTank, ContentIds.Factions.PlayerExpedition, -50, -40)
        };
        var safe = new[]
        {
            Add(ContentIds.Units.Rifleman, ContentIds.Factions.PlayerExpedition, -122, 0),
            Add(ContentIds.Units.Rifleman, ContentIds.Factions.PlayerExpedition, -160, 0)
        };
        simulation.DebugDamageBridge(bridge.Id, bridge.MaxHealth - 1);
        Assert(lost.All(unit => !unit.IsDestroyed), "a damaged bridge still carries troops");
        simulation.DebugDamageBridge(bridge.Id, 1);
        Assert(lost.All(unit => unit.IsDestroyed && simulation.IsOverGap(unit.Position)), "a falling bridge takes everybody on it down");
        Assert(safe.All(unit => !unit.IsDestroyed && !simulation.IsOverGap(unit.Position)), "nobody on the bank dies when a bridge falls");
        TickFor(simulation, 1.0f);
        Assert(simulation.FindBridge("bridge_central_isle_east")!.IsIntact, "the other bridge stands");
    }

    private static void ValidateEnemyBridgeAwareDeferral(SmokeTestContext context)
    {
        var runtime = MissionRuntimeFactory.Create(context.Catalog, ContentIds.Missions.WellsAtTheRidge);
        var simulation = runtime.Simulation;
        Assert(simulation.TryPlaceBuilding(ContentIds.Buildings.ColonyHub, runtime.Markers["player_landing_zone"]).Success, "bridge deferral route deploys player Hub");
        var enemyBridge = simulation.FindBridge("bridge_central_isle_east")!;
        simulation.DebugDamageBridge(enemyBridge.Id, enemyBridge.MaxHealth + 1.0f);

        Assert(simulation.IsReachableForFaction(ContentIds.Factions.PrivateMilitary, runtime.Markers["enemy_base"], runtime.Markers["player_landing_zone"]),
            "setup: the mainland is still connected");
        var attacked = false;
        var flanked = false;
        var sawWorker = false;
        var sawTraining = false;
        var well = simulation.ResourceWells.Single(item => item.Definition.Id == "well_wells_ridge_contested");
        var hub = simulation.Buildings.Single(b => b.FactionId == ContentIds.Factions.PlayerExpedition);
        var end = runtime.Mission.EnemyAiProfile.FirstCentralWellRebuildDelaySeconds + runtime.Mission.EnemyAiProfile.CentralWellRebuildCooldownSeconds + 0.2f;
        while (simulation.ElapsedSeconds < end && simulation.Step())
        {
            sawTraining |= simulation.ProductionOrders.Any(order =>
                order.FactionId == ContentIds.Factions.PrivateMilitary && order.UnitId == ContentIds.Units.Grunt);
            if (!enemyBridge.IsIntact)
            {
                Assert(well.ExtractorEntityId is null, "the island well stays unclaimed throughout the collapse and partial repair");
                if (enemyBridge.CurrentHealth > 0)
                {
                    var worker = EnemyCommandSmoke.Troops(simulation).Single(unit => unit.RepairTargetBridgeId == enemyBridge.Id);
                    Assert(sawTraining && worker.Definition.Id == ContentIds.Units.Grunt &&
                        enemyBridge.DistanceTo(worker.Position) <= RtsSimulation.ToWorldRadius(1.5f),
                        "a trained enemy Grunt works on the bank");
                    sawWorker = true;
                }
            }
            foreach (var unit in EnemyCommandSmoke.Troops(simulation).Where(u => u.IsEnemyAttackCommitted))
            {
                flanked |= !enemyBridge.IsIntact && MathF.Abs(unit.Position.X) < 100 && MathF.Abs(unit.Position.Y) > 360;
                if (unit.TargetBuildingEntityId == hub.EntityId)
                    Assert(simulation.IsExploredByFaction(unit.FactionId, hub.Position), "the attack must discover the Hub");
                attacked |= unit.Position.X < -600;
            }
        }
        Assert(sawWorker && enemyBridge.IsIntact && simulation.Buildings.Any(building =>
            building.FactionId == ContentIds.Factions.PrivateMilitary &&
            building.Definition.Id == ContentIds.Buildings.ExtractorRefinery &&
            building.ResourceWellId == "well_wells_ridge_contested" &&
            !building.IsDestroyed), "the enemy restores access and mines the island after reopening the bridge");

        Assert(attacked && flanked, "losing the island crossing leaves a usable attack route around the lake");
        Assert(EnemyCommandSmoke.Troops(simulation).Count(unit => unit.Definition.Id == ContentIds.Units.Grunt) == 2 &&
            EnemyCommandSmoke.Troops(simulation).Any(unit => unit.Definition.Id == ContentIds.Units.Guardian),
            "the returning worker helps unlock the Guardian without training a redundant third Grunt");
    }

    private static void ValidateRecovery(SmokeTestContext context)
    {
        const string red = ContentIds.Factions.PrivateMilitary;
        foreach (var marker in new[] { "enemy_well_pylon", "enemy_well", "enemy_defense_south" })
        {
            var run = MissionRuntimeFactory.Create(context.Catalog, ContentIds.Missions.WellsAtTheRidge);
            var sim = run.Simulation;
            var old = sim.Buildings.Single(b => b.Position == run.Markers[marker]);
            old.ApplyDamage(9999, "debug");
            sim.Step();
            if (marker == "enemy_well_pylon") Assert(!sim.EnemyEarns && !sim.EnemyProductionOnline, "losing the link hurts");
            TickFor(sim, run.Mission.EnemyAiProfile.FirstRebuildDelaySeconds - 0.1f);
            var before = sim.EnemyMaterials;
            sim.Step();
            Assert(sim.Buildings.Any(b => !b.IsDestroyed && b.FactionId == red && b.Position == old.Position && b.IsPowered) &&
                sim.EnemyProductionOnline && sim.EnemyEarns && sim.EnergyWalls.Count == 1, $"the enemy restores {marker} and its function");
            Assert(Math.Abs(before - sim.EnemyMaterials - old.Definition.Cost) < 1, $"the enemy pays for {marker} within one income tick");
        }
    }

    private static void ValidateSearchAndRetarget(SmokeTestContext context)
    {
        const string red = ContentIds.Factions.PrivateMilitary;
        var run = MissionRuntimeFactory.Create(context.Catalog, ContentIds.Missions.WellsAtTheRidge);
        var sim = run.Simulation;
        var hub = sim.TryPlaceBuilding(ContentIds.Buildings.ColonyHub, run.Markers["player_landing_zone"]).Building!;
        TickFor(sim, run.Mission.EnemyAiProfile.FirstAttackDelaySeconds + 0.1f);
        var attackers = EnemyCommandSmoke.Troops(sim).Where(u => u.IsEnemyAttackCommitted).ToArray();
        Assert(!sim.IsVisibleToFaction(red, hub.Position) && attackers.Length > 0, "a group scouts west before it knows the base");
        Assert(attackers.All(u => u.TargetBuildingEntityId is null && u.MoveTarget is not null), "advance without targeting an unseen Hub");
        var other = sim.AddStartingBuilding(ContentIds.Buildings.PowerPlant, new SimVector2(-1300, -120));
        var scout = sim.AddUnit(ContentIds.Units.Grunt, red, new SimVector2(-1200, -110));
        sim.Step();
        Assert(attackers.Any(u => u.TargetBuildingEntityId == other.EntityId), "the attackers pick up a discovered power source");
        scout.ApplyDamage(9999, "debug");
        other.ApplyDamage(9999, "debug");
        sim.Step();
        Assert(attackers.Any(u => u.TargetBuildingEntityId == hub.EntityId), "the known Hub is the next target");
        hub.ApplyDamage(9999, "debug");
        TickFor(sim, 2);
        Assert(sim.MissionState.Status == MissionStatus.Active && attackers.All(u => !u.IsEnemyAttackCommitted ||
            u.MoveTarget is not null || u.TargetUnitEntityId is not null), "no idle commitments after losing the target");
    }

    private static void ValidateOffRouteBase(SmokeTestContext context)
    {
        const string enemy = ContentIds.Factions.PrivateMilitary;
        var run = MissionRuntimeFactory.Create(context.Catalog, ContentIds.Missions.WellsAtTheRidge);
        var sim = run.Simulation;
        var site = new SimVector2(-1300, -450);
        var hub = sim.TryPlaceBuilding(ContentIds.Buildings.ColonyHub, site).Building!;
        foreach (var unit in sim.Units.Where(u => u.FactionId != enemy)) sim.CommandUnitMove(unit.EntityId, site);
        TickFor(sim, run.Mission.EnemyAiProfile.FirstAttackDelaySeconds + 40);
        Assert(!sim.IsExploredByFaction(enemy, site), "setup: the player settled away from the opening patrol and attack");
        while (!sim.IsExploredByFaction(enemy, site) && sim.ElapsedSeconds < 600 && sim.Step())
        {
            Assert(sim.Units.All(u => u.TargetBuildingEntityId != hub.EntityId), "a hidden base draws no fire");
        }
        Assert(sim.IsExploredByFaction(enemy, site), "the enemy keeps looking after the usual approaches turn up empty");
        while (sim.ElapsedSeconds < 700 && sim.Step() && hub.Health == hub.Definition.Health) { }
        Assert(hub.Health < hub.Definition.Health || sim.MissionState.Status == MissionStatus.Lost,
            "enemy pressure resumes after finding the base");
    }

    private static void ValidateBaseBreachRebuildPriority(SmokeTestContext context)
    {
        var runtime = MissionRuntimeFactory.Create(context.Catalog, ContentIds.Missions.WellsAtTheRidge);
        var simulation = runtime.Simulation;
        var basePylon = simulation.Buildings.Single(building =>
            building.FactionId == ContentIds.Factions.PrivateMilitary &&
            building.Definition.Id == ContentIds.Buildings.Pylon &&
            building.Position.DistanceTo(runtime.Markers["enemy_base_pylon"]) < 0.01f &&
            !building.IsDestroyed);
        var defenseTower = simulation.Buildings.Single(building =>
            building.FactionId == ContentIds.Factions.PrivateMilitary &&
            building.Definition.Id == ContentIds.Buildings.DefenseTower &&
            building.Position.DistanceTo(runtime.Markers["enemy_defense"]) < 0.01f &&
            !building.IsDestroyed);
        var wallPowerPylon = simulation.Buildings.Single(building =>
            building.FactionId == ContentIds.Factions.PrivateMilitary &&
            building.Definition.Id == ContentIds.Buildings.Pylon &&
            building.Position.DistanceTo(runtime.Markers["enemy_wall_power_pylon"]) < 0.01f &&
            !building.IsDestroyed);
        var forwardPylon = simulation.Buildings.Single(building =>
            building.FactionId == ContentIds.Factions.PrivateMilitary &&
            building.Definition.Id == ContentIds.Buildings.Pylon &&
            building.Position.DistanceTo(runtime.Markers["enemy_pylon_weak_point"]) < 0.01f &&
            !building.IsDestroyed);
        basePylon.ApplyDamage(9999, "explosive");
        wallPowerPylon.ApplyDamage(9999, "explosive");
        forwardPylon.ApplyDamage(9999, "explosive");
        defenseTower.ApplyDamage(9999, "explosive");
        var tank = simulation.AddUnit(ContentIds.Units.Tank, ContentIds.Factions.PlayerExpedition, runtime.Markers["enemy_base"] + new SimVector2(-90, 0));

        TickFor(simulation, runtime.Mission.EnemyAiProfile.FirstRebuildDelaySeconds + 0.2f);
        Assert(simulation.IsGroundHeldByPlayer(basePylon.Position) && !simulation.Buildings.Any(b =>
            b.Position == basePylon.Position && !b.IsDestroyed), "a tank covering the link denies rebuilding there");
        // Still inside the home alarm, but no longer covering the Pylon.
        tank.Position = runtime.Markers["enemy_base"] + new SimVector2(150, 0);
        TickFor(simulation, runtime.Mission.EnemyAiProfile.RebuildCooldownSeconds);
        Assert(simulation.IsEnemyBaseUnderThreat(), "the breach is still in progress");

        Assert(simulation.Buildings.Any(building =>
            building.FactionId == ContentIds.Factions.PrivateMilitary &&
            building.Definition.Id == ContentIds.Buildings.Pylon &&
            building.Position.DistanceTo(runtime.Markers["enemy_base_pylon"]) < 0.01f &&
            !building.IsDestroyed), "Level 2 enemy rebuilds the defensive power spine during a base breach when the wall route depends on it");
        Assert(!simulation.Buildings.Any(building =>
            building.FactionId == ContentIds.Factions.PrivateMilitary &&
            building.Definition.Id == ContentIds.Buildings.Pylon &&
            building.Position.DistanceTo(runtime.Markers["enemy_pylon_weak_point"]) < RtsSimulation.ToWorldRadius(6.0f) &&
            !building.IsDestroyed), "Level 2 enemy skips forward expansion Pylon rebuilds during a base breach");
        Assert(simulation.Buildings.Any(building =>
            building.FactionId == ContentIds.Factions.PrivateMilitary &&
            building.Definition.Id == ContentIds.Buildings.DefenseTower &&
            building.Position.DistanceTo(runtime.Markers["enemy_defense"]) < 0.01f &&
            !building.IsDestroyed), "Level 2 enemy prioritizes rebuilding a defensive tower during a base breach");
        Assert(simulation.Buildings.Any(building =>
            building.FactionId == ContentIds.Factions.PrivateMilitary &&
            building.Definition.Id == ContentIds.Buildings.Pylon &&
            building.Position.DistanceTo(runtime.Markers["enemy_wall_power_pylon"]) < RtsSimulation.ToWorldRadius(6.0f) &&
            !building.IsDestroyed), "Level 2 enemy rebuilds defensive wall power instead of expansion power during a base breach");
    }

    private static void ValidateEnemyBaseDefenseResponse(SmokeTestContext context)
    {
        var runtime = MissionRuntimeFactory.Create(context.Catalog, ContentIds.Missions.WellsAtTheRidge);
        var simulation = runtime.Simulation;
        var raider = simulation.AddUnit(ContentIds.Units.Rifleman, ContentIds.Factions.PlayerExpedition, runtime.Markers["enemy_base"] + new SimVector2(-260, 0));

        TickFor(simulation, 0.2f);

        Assert(simulation.Units.Any(unit =>
            unit.FactionId == ContentIds.Factions.PrivateMilitary &&
            !unit.IsDestroyed &&
            unit.TargetUnitEntityId == raider.EntityId), "Level 2 idle enemy defenders pursue a base intruder before the scheduled attack timer");
        Assert(simulation.ProductionOrders.Any(order =>
            order.FactionId == ContentIds.Factions.PrivateMilitary &&
            order.UnitId != ContentIds.Units.Grunt), "Level 2 enemy queues combat production immediately during a base breach");
    }

    private static void ValidateEnemyPatrolsExploreFlanks(SmokeTestContext context)
    {
        var runtime = MissionRuntimeFactory.Create(context.Catalog, ContentIds.Missions.WellsAtTheRidge);
        var simulation = runtime.Simulation;
        var patrolPositions = runtime.Mission.EnemyAiProfile.PatrolMarkerIds
            .Select(markerId => runtime.Markers[markerId])
            .ToArray();

        Assert(runtime.Mission.EnemyAiProfile.MaxPatrolDispatches == 3, "Level 2 enemy profile dispatches a few early patrols instead of a single lane scout");
        Assert(patrolPositions.Length == 3, "Level 2 enemy profile has three authored patrol areas for top/bottom exploration pressure");
        TickFor(simulation, runtime.Mission.EnemyAiProfile.FirstPatrolDelaySeconds + 0.2f);
        Assert(simulation.EnemyAiTelemetry.PatrolDispatches == 1, "Level 2 sends its first patrol to an authored exploration marker before the main attack timer");
        Assert(EnemyPatrolsAtAuthoredDestinations(simulation, patrolPositions).Count >= 1, "Level 2 first patrol uses an authored exploration destination");
        TickFor(simulation, runtime.Mission.EnemyAiProfile.PatrolIntervalSeconds + 0.2f);
        Assert(simulation.EnemyAiTelemetry.PatrolDispatches == 2, "Level 2 sends a second early patrol instead of collapsing all pressure into the bridge lane");
        TickFor(simulation, runtime.Mission.EnemyAiProfile.PatrolIntervalSeconds + 0.2f);
        Assert(simulation.EnemyAiTelemetry.PatrolDispatches == 3, "Level 2 sends a third early patrol before normal attack pressure starts");
        Assert(EnemyCommandSmoke.Troops(simulation).Any(unit => unit.Definition.CanAttack && !unit.IsEnemyRoaming &&
            !unit.IsEnemyAttackCommitted && unit.Position.DistanceTo(runtime.Markers["enemy_base"]) <= RtsSimulation.ToWorldRadius(simulation.EnemyDoctrine.HomeRadius)),
            "scouts leave a defender near the Hub");
        Assert(simulation.EnemyAiTelemetry.PatrolAreasVisited == 2, "an order to scout the third area is not a visit");
        TickFor(simulation, runtime.Mission.EnemyAiProfile.FirstAttackDelaySeconds - simulation.ElapsedSeconds + 0.1f);
        Assert(simulation.EnemyAiTelemetry.PatrolAreasVisited == 3 && patrolPositions.All(p =>
            simulation.IsExploredByFaction(ContentIds.Factions.PrivateMilitary, p)), "Level 2 patrols scout all three authored areas");
        Assert(EnemyCommandSmoke.Troops(simulation).Any(unit => unit.Definition.CanAttack && !unit.IsEnemyRoaming &&
            !unit.IsEnemyAttackCommitted && unit.Position.DistanceTo(runtime.Markers["enemy_base"]) <= RtsSimulation.ToWorldRadius(simulation.EnemyDoctrine.HomeRadius)),
            "the opening attack also leaves a defender near the Hub");
    }

    private static void ValidateWallDoesNotBlockFire(SmokeTestContext context)
    {
        var runtime = MissionRuntimeFactory.Create(context.Catalog, ContentIds.Missions.WellsAtTheRidge);
        var simulation = runtime.Simulation;
        var wallPowerPylon = simulation.Buildings.Single(building =>
            building.FactionId == ContentIds.Factions.PrivateMilitary &&
            building.Definition.Id == ContentIds.Buildings.Pylon &&
            building.Position.DistanceTo(runtime.Markers["enemy_wall_power_pylon"]) < 0.01f &&
            !building.IsDestroyed);
        var rifleman = simulation.AddUnit(
            ContentIds.Units.Rifleman,
            ContentIds.Factions.PlayerExpedition,
            runtime.Markers["enemy_wall_power_pylon"] + new SimVector2(-190, 0));

        simulation.CommandUnitAttackBuilding(rifleman.EntityId, wallPowerPylon.EntityId);
        TickFor(simulation, 4.0f);

        Assert(wallPowerPylon.Health < wallPowerPylon.Definition.Health, "Level 2 energy walls block movement but not rifle fire at a power Pylon behind the wall");
        Assert(rifleman.Position.X < runtime.Markers["enemy_defense"].X, "Level 2 rifleman shoots the wall-power Pylon from the near side instead of pathing around the wall");
        Assert(!rifleman.IsBlockedByEnergyWall, "Level 2 rifleman attacks a through-wall Pylon from a reachable firing point instead of getting stuck on the wall");
    }

    private static List<int> EnemyPatrolsAtAuthoredDestinations(RtsSimulation simulation, IReadOnlyList<SimVector2> patrolPositions)
    {
        return simulation.Units
            .Where(unit =>
                unit.FactionId == ContentIds.Factions.PrivateMilitary &&
                !unit.IsDestroyed &&
                unit.IsEnemyRoaming &&
                unit.MoveTarget is not null)
            .Select(unit => Array.FindIndex(patrolPositions.ToArray(), position => position.DistanceTo(unit.MoveTarget!.Value) < 0.01f))
            .Where(index => index >= 0)
            .ToList();
    }

    private static void ValidateNaturalPlayerPylonRoute(SmokeTestContext context)
    {
        var runtime = MissionRuntimeFactory.Create(context.Catalog, ContentIds.Missions.WellsAtTheRidge);
        var simulation = runtime.Simulation;
        var landingZone = runtime.Markers["player_landing_zone"];

        Assert(simulation.TryPlaceBuilding(ContentIds.Buildings.ColonyHub, landingZone).Success, "Level 2 natural route deploys the Colony Hub at the landing marker");
        Assert(simulation.TryPlaceBuilding(ContentIds.Buildings.PowerPlant, landingZone + new SimVector2(-260, -120)).Success, "Level 2 natural route places a Power Plant from the landing marker");
        Assert(simulation.TryPlaceBuilding(ContentIds.Buildings.Pylon, new SimVector2(-1340, 60)).Success, "Level 2 natural route can start a Pylon chain from base");
        Assert(simulation.TryPlaceBuilding(ContentIds.Buildings.Pylon, new SimVector2(-960, 190)).Success, "Level 2 natural route relays past the Hub");
        Assert(simulation.TryPlaceBuilding(ContentIds.Buildings.Pylon, new SimVector2(-750, 380)).Success, "Level 2 natural route can power the player well approach");
        Assert(simulation.TryPlaceBuilding(ContentIds.Buildings.Pylon, new SimVector2(-300, 500)).Success, "Level 2 natural route can route Pylons south around the water channel");
        Assert(simulation.TryPlaceBuilding(ContentIds.Buildings.Pylon, new SimVector2(-150, 60)).Success, "Level 2 natural route can extend power onto the island");
        var contestedWellPlacement = simulation.TryPlaceBuilding(ContentIds.Buildings.ExtractorRefinery, runtime.Markers["central_island_well"]);
        Assert(contestedWellPlacement.Success, $"Level 2 natural route can power the island Extractor without exact designer-only coordinates ({contestedWellPlacement.MessageKey}: {contestedWellPlacement.Message})");
        var enemyForwardPylon = simulation.Buildings.Single(building =>
            building.FactionId == ContentIds.Factions.PrivateMilitary &&
            building.Definition.Id == ContentIds.Buildings.Pylon &&
            building.Position.DistanceTo(runtime.Markers["enemy_pylon_weak_point"]) < 0.01f &&
            !building.IsDestroyed);
        enemyForwardPylon.ApplyDamage(9999, "explosive");
        TickFor(simulation, runtime.Mission.EnemyAiProfile.FirstRebuildDelaySeconds + runtime.Mission.EnemyAiProfile.RebuildCooldownSeconds + 0.2f);
        Assert(!simulation.Buildings.Any(building =>
            building.FactionId == ContentIds.Factions.PrivateMilitary &&
            building.Definition.Id == ContentIds.Buildings.Pylon &&
            building.Position.DistanceTo(runtime.Markers["enemy_pylon_weak_point"]) < 0.01f &&
            !building.IsDestroyed), "Level 2 enemy does not rebuild the forward Pylon after the player owns the island well");
    }

    // The way most players will try first: straight along the bridge. Rounded spots, so nobody needs exact ones.
    private static void ValidateDirectPylonRoute(SmokeTestContext context)
    {
        var runtime = MissionRuntimeFactory.Create(context.Catalog, ContentIds.Missions.WellsAtTheRidge);
        var simulation = runtime.Simulation;
        void Build(string building, SimVector2 at)
        {
            var answer = simulation.TryPlaceBuilding(building, at);
            Assert(answer.Success, $"Level 2 lets the player build {building} at {at} on the direct way to the island ({answer.MessageKey})");
        }
        Build(ContentIds.Buildings.ColonyHub, runtime.Markers["player_landing_zone"]);
        Build(ContentIds.Buildings.PowerPlant, new SimVector2(-1100, -220));
        Build(ContentIds.Buildings.Pylon, new SimVector2(-1020, -240));
        Build(ContentIds.Buildings.Pylon, new SimVector2(-620, -120));
        Build(ContentIds.Buildings.Pylon, new SimVector2(-180, -20));
        Build(ContentIds.Buildings.ExtractorRefinery, runtime.Markers["central_island_well"]);
        Assert(simulation.Buildings.Single(building => building.FactionId == ContentIds.Factions.PlayerExpedition &&
            building.Definition.Id == ContentIds.Buildings.ExtractorRefinery).IsPowered, "Three Pylons along the west bridge power the island Extractor");
    }

    private static void ValidatePlayerGuardianRoute(SmokeTestContext context)
    {
        var runtime = MissionRuntimeFactory.Create(context.Catalog, ContentIds.Missions.WellsAtTheRidge);
        var simulation = runtime.Simulation;
        var hubPosition = runtime.Markers["player_landing_zone"];
        var playerWell = runtime.Markers["player_start_well"];

        Assert(simulation.TryPlaceBuilding(ContentIds.Buildings.ColonyHub, hubPosition).Success, "Level 2 route starts with player-deployed Colony Hub");
        Assert(simulation.TryPlaceBuilding(ContentIds.Buildings.PowerPlant, hubPosition + new SimVector2(-260, -120)).Success, "Level 2 route places Power Plant inside landing clearing");
        var barracks = simulation.TryPlaceBuilding(ContentIds.Buildings.Barracks, hubPosition + new SimVector2(-180, -260));
        Assert(barracks.Success, $"Level 2 route places Barracks ({barracks.MessageKey}: {barracks.Message})");
        Assert(simulation.TryPlaceBuilding(ContentIds.Buildings.Pylon, new SimVector2(-1340, 60)).Success, "Level 2 route can start a Pylon chain toward the player well");
        Assert(simulation.TryPlaceBuilding(ContentIds.Buildings.Pylon, new SimVector2(-960, 190)).Success, "Level 2 route relays past the Hub");
        Assert(simulation.TryPlaceBuilding(ContentIds.Buildings.Pylon, new SimVector2(-750, 380)).Success, "Level 2 route can power the player well approach");
        var startWellPlacement = simulation.TryPlaceBuilding(ContentIds.Buildings.ExtractorRefinery, playerWell);
        Assert(startWellPlacement.Success, $"Level 2 route captures the safe start well ({startWellPlacement.MessageKey}: {startWellPlacement.Message})");
        Assert(simulation.TryPlaceBuilding(ContentIds.Buildings.Pylon, new SimVector2(-300, 500)).Success, "Level 2 route can route Pylons south around the water channel");
        Assert(simulation.TryPlaceBuilding(ContentIds.Buildings.Pylon, new SimVector2(-150, 60)).Success, "Level 2 route can continue Pylon power onto the island without blocking the well");
        var contestedWellPlacement = simulation.ValidatePlacement(ContentIds.Buildings.ExtractorRefinery, runtime.Markers["central_island_well"]);
        Assert(contestedWellPlacement.IsLegal, $"Level 2 route can legally power an Extractor at the island well ({contestedWellPlacement.MessageKey}: {contestedWellPlacement.Reason})");
        Assert(simulation.TryQueueUnit(ContentIds.Units.Grunt, barracks.Building!.EntityId).Success, "Level 2 route trains the second Grunt needed for retrofit staffing");

        TickFor(simulation, context.Catalog.GetUnit(ContentIds.Units.Grunt).TrainTimeSeconds + 0.2f);
        Assert(simulation.Units.Count(unit =>
            unit.FactionId == ContentIds.Factions.PlayerExpedition &&
            unit.Definition.Id == ContentIds.Units.Grunt &&
            !unit.IsDestroyed) >= 2, "Level 2 route has two live Grunts after training");

        var retrofit = simulation.TryStartGuardianRetrofit(barracks.Building.EntityId);
        Assert(retrofit.Success, $"Level 2 route starts Guardian Retrofit ({retrofit.MessageKey}: {retrofit.Message})");
        TickFor(simulation, context.Catalog.GetBarracksUpgrade(ContentIds.BarracksUpgrades.GuardianRetrofit).DurationSeconds + 0.2f);
        Assert(barracks.Building.HasBarracksUpgrade(ContentIds.BarracksUpgrades.GuardianRetrofit), "Level 2 route completes Guardian Retrofit");
        Assert(simulation.TryQueueUnit(ContentIds.Units.Guardian, barracks.Building.EntityId).Success, "Level 2 route can queue Guardian after retrofit");
        TickFor(simulation, context.Catalog.GetUnit(ContentIds.Units.Guardian).TrainTimeSeconds + 0.2f);
        Assert(simulation.Units.Any(unit =>
            unit.FactionId == ContentIds.Factions.PlayerExpedition &&
            unit.Definition.Id == ContentIds.Units.Guardian &&
            !unit.IsDestroyed), "Level 2 route produces a Guardian as the specialist unlock");
    }
}
