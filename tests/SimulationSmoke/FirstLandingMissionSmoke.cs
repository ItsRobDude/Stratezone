using Stratezone.Simulation;
using static SmokeTestSupport;

internal static class FirstLandingMissionSmoke
{
    public static void Run(SmokeTestContext context)
    {
        var catalog = context.Catalog;
        var mission = context.FirstLandingMission;
        var missionRuntime = MissionRuntimeFactory.Create(catalog, ContentIds.Missions.FirstLanding);
        var missionMarkers = missionRuntime.Markers;

        Assert(mission.ResourceWellPlacements.Count == 2, "mission data owns resource well placements");
        Assert(mission.StartingEntities.Any(entity => entity.ContentId == ContentIds.Units.Grunt), "mission data owns starting player units");
        Assert(mission.Markers.Any(marker => marker.Id == "enemy_pylon_weak_point"), "mission data exposes an enemy pylon weak-point marker");
        Assert(mission.StartingEntities.Any(entity => entity.ContentId == ContentIds.Buildings.Pylon && entity.MarkerId == "enemy_pylon_weak_point"), "mission starts with a real enemy Pylon weak point");

        var missionStartingBuildings = mission.StartingEntities
            .Where(entity => entity.ContentId.StartsWith("building_", StringComparison.Ordinal))
            .Select(entity => (
                Entity: entity,
                Position: missionMarkers[entity.MarkerId] + entity.Offset,
                Definition: catalog.GetBuilding(entity.ContentId)))
            .ToArray();

        foreach (var left in missionStartingBuildings)
        {
            foreach (var right in missionStartingBuildings)
            {
                if (left.Entity == right.Entity ||
                    string.CompareOrdinal(left.Entity.MarkerId, right.Entity.MarkerId) >= 0)
                {
                    continue;
                }

                var requiredGap = RtsSimulation.ToWorldRadius(MathF.Max(left.Definition.PlacementBuffer, right.Definition.PlacementBuffer));
                var actualGap = BuildingFootprint.Place(left.Definition.Footprint, left.Position)
                    .DistanceTo(BuildingFootprint.Place(right.Definition.Footprint, right.Position));
                Assert(
                    actualGap >= requiredGap,
                    $"mission starting buildings are spaced legally ({left.Entity.ContentId} at {left.Entity.MarkerId}, {right.Entity.ContentId} at {right.Entity.MarkerId})");
            }
        }

        var routeSimulation = MissionRuntimeFactory.Create(catalog, ContentIds.Missions.FirstLanding).Simulation;
        var enemyForwardPylon = routeSimulation.Buildings.Single(building =>
            building.FactionId == ContentIds.Factions.PrivateMilitary &&
            building.Definition.Id == ContentIds.Buildings.Pylon &&
            building.Position.DistanceTo(missionMarkers["enemy_pylon_weak_point"]) < 0.01f);
        Assert(enemyForwardPylon.IsPowered, "enemy pylon weak point starts powered by the enemy base chain");
        Assert(routeSimulation.EnergyWalls.Any(wall =>
        {
            var start = routeSimulation.Buildings.Single(building => building.EntityId == wall.StartAnchorEntityId);
            var end = routeSimulation.Buildings.Single(building => building.EntityId == wall.EndAnchorEntityId);
            return start.FactionId == ContentIds.Factions.PrivateMilitary &&
                end.FactionId == ContentIds.Factions.PrivateMilitary;
        }), "mission starts with a powered enemy tower-wall route");

        TickFor(routeSimulation, mission.EnemyAiProfile.FirstCentralWellRebuildDelaySeconds - 0.5f);
        Assert(!routeSimulation.Buildings.Any(building => building.ResourceWellId == "well_first_landing_central"),
            "the central well stays neutral until the enemy's claim delay is over");
        TickFor(routeSimulation, 1);
        var enemyCentralExtractor = routeSimulation.Buildings.Single(building =>
            building.FactionId == ContentIds.Factions.PrivateMilitary &&
            building.Definition.Id == ContentIds.Buildings.ExtractorRefinery &&
            building.ResourceWellId == "well_first_landing_central");
        Assert(enemyCentralExtractor.IsPowered, "enemy pylon powers the central well Extractor");
        Assert(routeSimulation.IsLineBlockedByEnergyWall(new SimVector2(-300, -140), enemyCentralExtractor.Position), "mission enemy wall blocks the direct player-base route to the central Extractor");
        enemyForwardPylon.ApplyDamage(9999, "explosive");
        TickFor(routeSimulation, 0.1f);
        Assert(routeSimulation.EnemyAiTelemetry.PowerStrikesTaken == 1, "destroying the enemy Pylon counts as internal power-strike telemetry");
        Assert(!enemyCentralExtractor.IsPowered, "destroying the enemy Pylon shuts off the central enemy Extractor");
        Assert(!routeSimulation.EnergyWalls.Any(wall =>
        {
            var start = routeSimulation.Buildings.Single(building => building.EntityId == wall.StartAnchorEntityId);
            var end = routeSimulation.Buildings.Single(building => building.EntityId == wall.EndAnchorEntityId);
            return start.FactionId == ContentIds.Factions.PrivateMilitary &&
                end.FactionId == ContentIds.Factions.PrivateMilitary;
        }), "destroying the enemy Pylon drops the enemy tower-wall route");
        enemyCentralExtractor.ApplyDamage(9999, "explosive");
        Assert(routeSimulation.TryPlaceBuilding(ContentIds.Buildings.PowerPlant, new SimVector2(-135, 25)).Success, "retake route places player power");
        Assert(!routeSimulation.ValidatePlacement(ContentIds.Buildings.Pylon, new SimVector2(500, 30)).IsLegal, "one hop does not carry power from the landing to the choke");
        Assert(routeSimulation.TryPlaceBuilding(ContentIds.Buildings.Pylon, new SimVector2(48, -10)).Success, "retake route places first player Pylon");
        Assert(routeSimulation.TryPlaceBuilding(ContentIds.Buildings.Pylon, new SimVector2(470, 30)).Success, "retake route chains a second Pylon up to the choke");
        Assert(!routeSimulation.ValidatePlacement(ContentIds.Buildings.ExtractorRefinery, missionMarkers["central_well"]).IsLegal, "two Pylons are not enough to power the central well");
        Assert(routeSimulation.TryPlaceBuilding(ContentIds.Buildings.Pylon, new SimVector2(680, 30)).Success, "retake route reaches the central well with a third Pylon");
        var centralRetakeValidation = routeSimulation.ValidatePlacement(ContentIds.Buildings.ExtractorRefinery, missionMarkers["central_well"]);
        Assert(centralRetakeValidation.IsLegal, $"destroyed enemy Extractor releases the central well for player retake ({centralRetakeValidation.MessageKey}: {centralRetakeValidation.Reason})");

        ValidateScale(context);
        ValidateWellRace(context);

        var pacedMissionSimulation = MissionRuntimeFactory.Create(catalog, ContentIds.Missions.FirstLanding).Simulation;

        TickFor(pacedMissionSimulation, 25.0f);
        Assert(pacedMissionSimulation.EnemyOfficer.ScoutDispatched, "mission AI can dispatch a scout before the first attack");
        Assert(pacedMissionSimulation.Units.Any(unit =>
            unit.FactionId == ContentIds.Factions.PrivateMilitary &&
            unit.IsEnemyRoaming &&
            !unit.IsEnemyAttackCommitted), "scouting does not commit the whole enemy base to an attack");
        TickFor(pacedMissionSimulation, mission.EnemyAiProfile.FirstAttackDelaySeconds - 30.0f);
        Assert(!pacedMissionSimulation.Units.Any(unit => unit.FactionId == ContentIds.Factions.PrivateMilitary && unit.TargetBuildingEntityId is not null), "mission AI profile delays first enemy pressure");
        TickFor(pacedMissionSimulation, 20.0f);
        Assert(pacedMissionSimulation.ProductionOrders.Any(order => order.FactionId == ContentIds.Factions.PrivateMilitary) ||
            pacedMissionSimulation.Units.Count(unit => unit.FactionId == ContentIds.Factions.PrivateMilitary && unit.Definition.Id == ContentIds.Units.Rifleman) > 0,
            "mission AI profile starts paced enemy production after delay");
        var committedAttackers = pacedMissionSimulation.Units.Count(unit =>
            unit.FactionId == ContentIds.Factions.PrivateMilitary &&
            unit.Definition.CanAttack &&
            !unit.IsDestroyed &&
            unit.IsEnemyAttackCommitted);
        Assert(committedAttackers > 0, "mission AI commits a small attack group after the first delay");
        Assert(committedAttackers <= mission.EnemyAiProfile.AttackGroupSizes.Max(), "mission AI does not commit the entire enemy base as one attack wave");
        Assert(pacedMissionSimulation.Units.Any(unit =>
            unit.FactionId == ContentIds.Factions.PrivateMilitary &&
            unit.Definition.CanAttack &&
            !unit.IsDestroyed &&
            !unit.IsEnemyAttackCommitted), "mission AI leaves defenders at the enemy base");
    }

    // The distances that set the mission's pace, measured on foot rather than on the map.
    private static void ValidateScale(SmokeTestContext context)
    {
        var runtime = MissionRuntimeFactory.Create(context.Catalog, ContentIds.Missions.FirstLanding);
        var simulation = runtime.Simulation;
        // The wall seals the direct route, so time the walk through the opening it leaves.
        simulation.Step();
        simulation.Buildings.Single(building => building.Position == runtime.Markers["enemy_pylon_weak_point"]).ApplyDamage(9999, "explosive");
        simulation.Step();
        var grid = simulation.GetNavigationGrid();
        var rifleman = context.Catalog.GetUnit(ContentIds.Units.Rifleman);
        SimVector2 Door(string faction) => simulation.Buildings.Single(building =>
            building.FactionId == faction && building.Definition.Id == ContentIds.Buildings.ColonyHub).ExitPoint!.Value;
        var home = Door(ContentIds.Factions.PlayerExpedition);
        float Walk(SimVector2 goal)
        {
            var path = PathfindingSystem.FindPath(grid, home, goal, RtsSimulation.ToWorldRadius(rifleman.CollisionRadius), ContentIds.Factions.PlayerExpedition);
            Assert(path.Success, "a Rifleman can walk the measured route");
            return path.Waypoints.Prepend(home).Zip(path.Waypoints, (from, to) => from.DistanceTo(to)).Sum() / (rifleman.MovementSpeed * 95.0f);
        }

        var hubToHub = Walk(Door(ContentIds.Factions.PrivateMilitary));
        Assert(hubToHub is > 18.0f and < 22.0f, $"a Rifleman walks between the Hubs in about 20 seconds, got {hubToHub:0.0}");
        var toTower = Walk(runtime.Markers["enemy_defense_south"] + new SimVector2(-60, 0));
        Assert(toTower > 7.0f, $"the first enemy tower stands well off the landing, got {toTower:0.0} s");

        // Every enemy Pylon is a real link: lose any one and the wall and the central Extractor go down.
        foreach (var marker in new[] { "enemy_base_pylon", "enemy_wall_power_pylon", "enemy_pylon_weak_point" })
        {
            var cut = MissionRuntimeFactory.Create(context.Catalog, ContentIds.Missions.FirstLanding).Simulation;
            cut.AddStartingBuilding(ContentIds.Buildings.ExtractorRefinery, runtime.Markers["central_well"], ContentIds.Factions.PrivateMilitary);
            cut.Step();
            Assert(cut.PowerLinks.Count == 3 && cut.EnergyWalls.Count == 1, "the enemy starts with one unbroken power chain");
            cut.Buildings.Single(building => building.Position == runtime.Markers[marker]).ApplyDamage(9999, "explosive");
            cut.Step();
            Assert(cut.EnergyWalls.Count == 0 && !cut.Buildings.Single(building =>
                building.Definition.Id == ContentIds.Buildings.ExtractorRefinery).IsPowered, $"losing {marker} cuts the chain");
        }
    }

    // The enemy's claim delay is this player's time plus a few seconds. If this fails, measure again; don't guess.
    private static void ValidateWellRace(SmokeTestContext context)
    {
        const float secondsPerOrder = 5;
        const string player = ContentIds.Factions.PlayerExpedition;
        var runtime = MissionRuntimeFactory.Create(context.Catalog, ContentIds.Missions.FirstLanding);
        var simulation = runtime.Simulation;
        simulation.Step();
        var weakPoint = simulation.Buildings.Single(building => building.Position == runtime.Markers["enemy_pylon_weak_point"]);
        UnitState[] Mine(string id) => simulation.Units.Where(unit => unit.FactionId == player && unit.Definition.Id == id && !unit.IsDestroyed).ToArray();
        // Build only on ground this player has seen.
        Func<bool> Build(string id, SimVector2 at) => () => simulation.IsExploredByFaction(player, at) && simulation.TryPlaceBuilding(id, at).Success;
        Func<bool> Send(string id, SimVector2 at, int count = 1) => () =>
        {
            var units = Mine(id);
            foreach (var unit in units.Take(units.Length >= count ? count : 0)) simulation.CommandUnitMove(unit.EntityId, at);
            return units.Length >= count;
        };
        bool Train() => simulation.TryQueueUnit(ContentIds.Units.Rifleman).Success;
        bool BreakTheWall()
        {
            if (!simulation.IsExploredByFaction(player, weakPoint.Position)) return false;
            foreach (var unit in Mine(ContentIds.Units.Guardian).Concat(Mine(ContentIds.Units.Rifleman))) simulation.CommandUnitAttackBuilding(unit.EntityId, weakPoint.EntityId);
            return true;
        }

        var orders = new Queue<Func<bool>>(
        [
            Build(ContentIds.Buildings.PowerPlant, new(-135, 25)),
            Build(ContentIds.Buildings.ExtractorRefinery, runtime.Markers["player_start_well"]),
            Build(ContentIds.Buildings.Barracks, new(-210, 160)),
            Train,
            Train,
            Send(ContentIds.Units.Rover, new(500, -20)),
            Send(ContentIds.Units.Guardian, new(505, 100)),
            Build(ContentIds.Buildings.Pylon, new(48, -10)),
            Send(ContentIds.Units.Rifleman, new(490, 60), 2),
            BreakTheWall,
            Build(ContentIds.Buildings.Pylon, new(400, 20)),
            () => simulation.EnergyWalls.Count == 0 && Send(ContentIds.Units.Rover, new(800, -160))(),
            Build(ContentIds.Buildings.Pylon, new(720, -10)),
            Build(ContentIds.Buildings.ExtractorRefinery, runtime.Markers["central_well"])
        ]);
        var next = secondsPerOrder;
        while (orders.Count > 0 && simulation.ElapsedSeconds < 150)
        {
            simulation.Step();
            if (simulation.ElapsedSeconds < next || !orders.Peek()()) continue;
            orders.Dequeue();
            next = simulation.ElapsedSeconds + secondsPerOrder;
        }

        var spare = runtime.Mission.EnemyAiProfile.FirstCentralWellRebuildDelaySeconds - simulation.ElapsedSeconds;
        Assert(orders.Count == 0 && spare is >= 3 and <= 10,
            $"an unhurried player can claim the central well just before the enemy does ({orders.Count} orders left at {simulation.ElapsedSeconds:0.0} s, {spare:0.0} s to spare)");
        TickFor(simulation, spare + 2);
        Assert(simulation.Buildings.Single(building => building.ResourceWellId == "well_first_landing_central").FactionId == player,
            "the enemy does not take a well the player already holds");
    }
}
