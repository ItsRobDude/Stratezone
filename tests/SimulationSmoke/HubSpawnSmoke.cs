using System.Text.Json.Nodes;
using Stratezone.Simulation;
using Stratezone.Simulation.Content;
using static SmokeTestSupport;

internal static class HubSpawnSmoke
{
    private const string Player = ContentIds.Factions.PlayerExpedition;
    private const string Enemy = ContentIds.Factions.PrivateMilitary;

    public static void Run(SmokeTestContext context)
    {
        ValidateProductionUsesDoor(context);
        ValidateAuthoredOffset(context);
        ValidateBlockedDoorFallback(context);
        ValidateSealedPocket(context);
        ValidateNoSafeSpawnWaits(context);
        ValidateMapEdge(context);
        ValidateEnemyGuardUsesDoor(context);
        ValidateMissionExits(context);
        ValidateCrowdedExits(context);
        ValidateSimultaneousOrders(context);
        ValidateRepeatedDepartures(context);
    }

    private static void ValidateRepeatedDepartures(SmokeTestContext context)
    {
        foreach (var id in new[] { ContentIds.Units.Grunt, ContentIds.Units.Rover })
        {
            var sim = ProductionFixture(context.Catalog, Player, id);
            var radius = RtsSimulation.ToWorldRadius(context.Catalog.GetUnit(id).SpawnRadius);
            for (var index = 0; index < 12; index++)
            {
                Queue(sim, Player, id).RemainingSeconds = 0;
                sim.Step();
                Assert(sim.Units.Count == index + 1, "a growing formation leaves the door usable");
                var unit = sim.Units.Last();
                AssertClear(sim, unit);
                Assert(sim.Units.All(other => unit == other || unit.Position.DistanceTo(other.Position) >= 2 * radius - 0.01f),
                    "the next unit has full deployment space");
                TickFor(sim, 2.95f);
            }

            void CheckParked()
            {
                foreach (var a in sim.Units)
                {
                    Assert(a.MoveTarget == null, "the group settles without endless steering");
                    AssertClear(sim, a);
                    foreach (var b in sim.Units.Where(u => u.EntityId < a.EntityId))
                        Assert(a.Position.DistanceTo(b.Position) >= 2 * radius - 0.01f,
                            "parked units leave room for the full vehicle length");
                }
            }
            CheckParked();
            foreach (var unit in sim.Units) sim.CommandUnitMove(unit.EntityId, new(600, 350));
            TickFor(sim, 25);
            CheckParked();
            Assert(sim.Units.All(unit => unit.Position.X > 300), "the whole group crosses to its shared destination");
        }
    }

    private static void ValidateSimultaneousOrders(SmokeTestContext context)
    {
        var sim = ProductionFixture(context.Catalog, Player, ContentIds.Units.Rover);
        sim.AddStartingBuilding(ContentIds.Buildings.Barracks, new(325, -200));
        var rover = Queue(sim, Player, ContentIds.Units.Rover);
        var infantry = Queue(sim, Player, ContentIds.Units.Grunt);
        Assert(rover.ProducerBuildingEntityId != infantry.ProducerBuildingEntityId, "two different Barracks finish together");
        rover.RemainingSeconds = infantry.RemainingSeconds = 0;
        for (var i = 0; i < 60; i++)
        {
            sim.Step();
            Assert(sim.Units.Count == 2, "both paid units appear");
            foreach (var unit in sim.Units) AssertClear(sim, unit);
            var a = sim.Units[0];
            var b = sim.Units[1];
            Assert(a.Position.DistanceTo(b.Position) >= RtsSimulation.UnitRadius(a) + RtsSimulation.UnitRadius(b),
                "simultaneous departures clear one another on every step");
        }
        Assert(sim.Units.All(u => u.MoveTarget == null), "simultaneous departures settle");
        Assert(sim.Events.Count(e => e.MessageKey == "sim.event.training_complete") == 2, "one completion per paid order");

        var tight = ProductionFixture(context.Catalog, Player, ContentIds.Units.Rover);
        AddPocket(tight, 280);
        Queue(tight, Player, ContentIds.Units.Rover).RemainingSeconds = 0;
        tight.Step();
        Assert(tight.Units.Count == 0 && tight.ProductionOrders.Count == 1,
            "a 92 px pocket fits travel width but cannot accept the entire new hull");
    }

    private static void ValidateCrowdedExits(SmokeTestContext context)
    {
        foreach (var side in new[] { Player, Enemy })
        foreach (var id in new[] { ContentIds.Units.Grunt, ContentIds.Units.Rover })
        {
            var sim = ProductionFixture(context.Catalog, side, id);
            var door = sim.Buildings[0].ExitPoint!.Value;
            var parked = sim.AddUnit(ContentIds.Units.Rifleman, side, door);
            var orders = new[] { Queue(sim, side, id), Queue(sim, side, id) };
            for (var i = 0; i < orders.Length; i++)
            {
                orders[i].RemainingSeconds = 0;
                sim.Step();
                Assert(sim.Units.Count == i + 2, "a crowded door has a legal fallback");
                TickFor(sim, 2);
                var next = sim.Units.Last();
                AssertClear(sim, next);
                Assert(sim.Units.Where(u => u != next).All(u => u.Position.DistanceTo(next.Position) >=
                    RtsSimulation.ToWorldRadius(u.Definition.SpawnRadius + next.Definition.SpawnRadius) - 0.001f),
                    "a new departure leaves room for units and vehicle hulls");
            }
            Assert(parked.Position == door, "departures do not displace the guard");
        }

        var blocked = ProductionFixture(context.Catalog, Player, ContentIds.Units.Rover);
        AddPocket(blocked);
        var guard = blocked.AddUnit(ContentIds.Units.Grunt, Player, blocked.Buildings[0].ExitPoint!.Value);
        Queue(blocked, Player, ContentIds.Units.Rover).RemainingSeconds = 0;
        TickFor(blocked, 1);
        Assert(blocked.Units.Count == 1 && blocked.ProductionOrders.Count == 1, "a full pocket holds its paid vehicle");
        var revision = blocked.GetNavigationGrid().Revision;
        guard.ApplyDamage(9999, "explosive");
        TickFor(blocked, 0.4f);
        Assert(blocked.ProductionOrders.Count == 0 && blocked.GetNavigationGrid().Revision == revision,
            "a departed guard releases the queue without a terrain change");
        AssertClear(blocked, blocked.Units.Last());
    }

    private static void ValidateProductionUsesDoor(SmokeTestContext context)
    {
        // Tanks are authored-only today. Give a trainable fixture their radius
        // without unlocking tank production in either mission.
        ContentCatalog TankFixture(string id) => ContentCatalog.LoadFromGameData(new SpawnDataReader(context.GameRoot,
            vehicle: context.Catalog.GetUnit(id)));
        foreach (var faction in new[] { Player, Enemy })
        foreach (var (catalog, unitId) in new[]
        {
            (context.Catalog, ContentIds.Units.Grunt),
            (context.Catalog, ContentIds.Units.Rover),
            (TankFixture(ContentIds.Units.MediumTank), ContentIds.Units.Grunt),
            (TankFixture(ContentIds.Units.Tank), ContentIds.Units.Grunt)
        })
        {
            var simulation = ProductionFixture(catalog, faction, unitId);
            var hub = simulation.Buildings.Single(building => building.Definition.Id == ContentIds.Buildings.ColonyHub);
            var first = Queue(simulation, faction, unitId);
            var second = Queue(simulation, faction, unitId);
            first.RemainingSeconds = 0;
            simulation.Step();
            var unit = simulation.Units.Single();
            Assert(unit.Position.DistanceTo(hub.ExitPoint!.Value) < RtsSimulation.ToWorldRadius(unit.Definition.CollisionRadius),
                "production starts at the authored door for both factions and all current radius classes");
            AssertClear(simulation, unit);
            Assert(hub.Footprint.DistanceTo(unit.Position) >= RtsSimulation.ToWorldRadius(unit.Definition.SpawnRadius),
                "the new unit clears the south wall including the Rover's rear hull");
            TickFor(simulation, 2);
            Assert(unit.Position.Y > hub.ExitPoint.Value.Y + 20 && unit.MoveTarget is null, "both factions step clear of the door");

            second.RemainingSeconds = 0;
            simulation.Step();
            var next = simulation.Units.Last();
            Assert(next.Position.DistanceTo(hub.ExitPoint.Value) < RtsSimulation.ToWorldRadius(next.Definition.CollisionRadius),
                "later production does not move its spawn farther from the Hub as unit count grows");
            AssertClear(simulation, next);
            Assert(simulation.Events.Count(item => item.MessageKey == "sim.event.training_complete") == 2,
                "each produced unit reports training complete once");
        }
    }

    private static void ValidateAuthoredOffset(SmokeTestContext context)
    {
        var catalog = ContentCatalog.LoadFromGameData(new SpawnDataReader(context.GameRoot, exit: new(-6f, 0)));
        var simulation = ProductionFixture(catalog, Player, ContentIds.Units.Grunt, hubPosition: new(-400, 100));
        var hub = simulation.Buildings.Single(building => building.Definition.Id == ContentIds.Buildings.ColonyHub);
        Assert(hub.ExitPoint == new SimVector2(-544, 100), "the loader scales the authored offset and translates it by the building position");
        Queue(simulation, Player, ContentIds.Units.Grunt).RemainingSeconds = 0;
        simulation.Step();
        Assert(simulation.Units.Single().Position.DistanceTo(hub.ExitPoint!.Value) < 14.4f,
            "production uses content coordinates rather than a hard-coded south exit");
    }

    private static void ValidateBlockedDoorFallback(SmokeTestContext context)
    {
        foreach (var unitId in new[] { ContentIds.Units.Grunt, ContentIds.Units.Rover })
        {
            var simulation = ProductionFixture(context.Catalog, Player, unitId);
            var hub = simulation.Buildings.Single(building => building.Definition.Id == ContentIds.Buildings.ColonyHub);
            Assert(simulation.TryPlaceBuilding(ContentIds.Buildings.PowerPlant, new(0, 140)).Success, "a legal placement can cover the player door");
            Queue(simulation, Player, unitId).RemainingSeconds = 0;
            simulation.Step();
            var unit = simulation.Units.Single();
            Assert(unit.Position.DistanceTo(hub.ExitPoint!.Value) > 20, "a blocked door substitutes a nearby free cell");
            Assert(unit.Position.DistanceTo(hub.ExitPoint.Value) < 256, "spawn fallback stays near the door");
            AssertClear(simulation, unit);
        }
    }

    private static void ValidateSealedPocket(SmokeTestContext context)
    {
        var simulation = ProductionFixture(context.Catalog, Player, ContentIds.Units.Rover);
        AddPocket(simulation);
        Queue(simulation, Player, ContentIds.Units.Rover).RemainingSeconds = 0;
        var requests = simulation.DebugPathRequestCount;
        simulation.Step();
        var unit = simulation.Units.Single();
        TickFor(simulation, 2);
        Assert(simulation.DebugPathRequestCount == requests + 1, "a blocked step-clear target keeps its resolved path without tick-by-tick retries");
        AssertClear(simulation, unit);
        Assert(!PathfindingSystem.CanReach(simulation.GetNavigationGrid(), unit.Position, new(0, 400), RtsSimulation.ToWorldRadius(unit.Definition.CollisionRadius), Player),
            "production stays in the sealed pocket instead of spawning outside its walls");
        simulation.CommandUnitMove(unit.EntityId, new(0, 400));
        TickFor(simulation, 3);
        Assert(unit.Position.Y < 226 && MathF.Abs(unit.Position.X) < 78, "a move order cannot free a trapped spawn");
    }

    private static void ValidateNoSafeSpawnWaits(SmokeTestContext context)
    {
        var simulation = ProductionFixture(context.Catalog, Player, ContentIds.Units.Rover);
        AddPocket(simulation);
        var blocker = simulation.TryPlaceBuilding(ContentIds.Buildings.PowerPlant, new(0, 140));
        Assert(blocker.Success, "the filled pocket uses a legally placed blocker");
        var first = Queue(simulation, Player, ContentIds.Units.Rover);
        var second = Queue(simulation, Player, ContentIds.Units.Rover);
        first.RemainingSeconds = 0;
        var materials = simulation.Materials;
        var secondRemaining = second.RemainingSeconds;
        simulation.Step();
        Assert(simulation.Units.Count == 0 && simulation.ProductionOrders.Count == 2 && first.RemainingSeconds == 0,
            "a completed order waits when no spawn fits, keeping the paid unit and queue position");
        var attempts = simulation.DebugSpawnSearchCount;
        TickFor(simulation, 2);
        Assert(simulation.DebugSpawnSearchCount == attempts && second.RemainingSeconds == secondRemaining,
            "blocked production does not search every tick or start the next queued unit");
        Assert(simulation.Materials == materials && !simulation.Events.Any(item => item.MessageKey == "sim.event.training_complete"),
            "waiting neither spends twice nor announces a unit before it appears");
        blocker.Building!.ApplyDamage(10000, "explosive");
        simulation.Step();
        var rover = simulation.Units.Single(unit => unit.Definition.Id == ContentIds.Units.Rover);
        Assert(simulation.ProductionOrders.Count == 1 && simulation.DebugSpawnSearchCount == attempts + 1,
            "an obstacle change retries and completes the waiting order once");
        AssertClear(simulation, rover);
        Assert(simulation.Materials == materials && simulation.Events.Count(item => item.MessageKey == "sim.event.training_complete") == 1,
            "unblocking preserves the paid cost and emits one completion event");
    }

    private static void ValidateMapEdge(SmokeTestContext context)
    {
        var simulation = ProductionFixture(context.Catalog, Player, ContentIds.Units.Grunt, hubPosition: new(0, 624));
        var hub = simulation.Buildings.Single(building => building.Definition.Id == ContentIds.Buildings.ColonyHub);
        Assert(!simulation.PlayableBounds.Contains(hub.ExitPoint!.Value), "the fixture puts the door outside the map while the Hub fits");
        Queue(simulation, Player, ContentIds.Units.Grunt).RemainingSeconds = 0;
        simulation.Step();
        var unit = simulation.Units.Single();
        Assert(simulation.PlayableBounds.Contains(unit.Position, -RtsSimulation.UnitRadius(unit)),
            "map-edge production fits the entire unit inside playable space");
        AssertClear(simulation, unit);
    }

    private static void ValidateEnemyGuardUsesDoor(SmokeTestContext context)
    {
        var markers = EnemyAiMarkers.FirstLanding with { HubPosition = new(0, 0), RallyPosition = new(-350, 0) };
        var simulation = new RtsSimulation(context.Catalog, 4000, [], enemyStartingMaterials: 4000, enemyAiMarkers: markers);
        var hub = simulation.AddStartingBuilding(ContentIds.Buildings.ColonyHub, markers.HubPosition, Enemy);
        var candidate = new SimVector2(0, 140);
        var grid = simulation.GetNavigationGrid();
        var overlay = grid.WithExtraFootprint(BuildingFootprint.Place(context.Catalog.GetBuilding(ContentIds.Buildings.PowerPlant).Footprint, candidate));
        Assert(PathfindingSystem.CanReach(overlay, hub.Position, markers.RallyPosition, 14.4f, Enemy),
            "the old center guard could escape on another side and would accept this blocker");
        Assert(simulation.WouldWallOffEnemyHub(ContentIds.Buildings.PowerPlant, candidate), "the guard protects the authored door itself");
        Assert(!simulation.TryPlaceEnemyBuilding(ContentIds.Buildings.PowerPlant, candidate), "the AI refuses to build across its door");
        Assert(!simulation.WouldWallOffEnemyHub(ContentIds.Buildings.PowerPlant, new(220, 160)), "a candidate away from the door still passes the guard");
        Assert(simulation.TryPlaceBuildingForFaction(Enemy, ContentIds.Buildings.PowerPlant, candidate).Success,
            "the door blocker is an otherwise legal placement");
    }

    private static void ValidateMissionExits(SmokeTestContext context)
    {
        foreach (var missionId in new[] { ContentIds.Missions.FirstLanding, ContentIds.Missions.WellsAtTheRidge })
        {
            var runtime = MissionRuntimeFactory.Create(context.Catalog, missionId);
            var simulation = runtime.Simulation;
            foreach (var unit in simulation.Units) AssertClear(simulation, unit);
            foreach (var origin in simulation.Buildings.Where(b => b.Definition.Id == ContentIds.Buildings.ColonyHub))
            {
                Assert(origin.Footprint.Contains(origin.Position + new SimVector2(99, 0)), "Hub side armor blocks movement");
                Assert(!origin.Footprint.Contains(origin.Position + new SimVector2(99, 93)), "clipped Hub corners leave ground open");
                Assert(!origin.Footprint.Contains(origin.Position + new SimVector2(0, 100)), "the ramp is walkable");
                Assert(origin.Footprint.DistanceTo(origin.ExitPoint!.Value) >=
                    RtsSimulation.ToWorldRadius(context.Catalog.GetUnit(ContentIds.Units.MediumTank).CollisionRadius),
                    "the largest occupant clears the door");
                foreach (var neighbor in simulation.Buildings.Where(b => b != origin))
                    Assert(origin.Footprint.DistanceTo(neighbor.Footprint) >= RtsSimulation.ToWorldRadius(
                        MathF.Max(origin.Definition.PlacementBuffer, neighbor.Definition.PlacementBuffer)),
                        $"{missionId} keeps {neighbor.Definition.Id} clear of the Hub");
            }
            var hub = simulation.Buildings.Single(building => building.FactionId == Enemy && building.Definition.Id == ContentIds.Buildings.ColonyHub);
            var grid = simulation.GetNavigationGrid();
            Assert(grid.IsPassableAt(hub.ExitPoint!.Value, 14.4f, Enemy), "authored enemy bases leave their production door open");
            var markers = EnemyAiMarkers.FromMission(context.Catalog.GetMission(missionId), context.Catalog);
            Assert(PathfindingSystem.CanReach(grid, hub.ExitPoint.Value, markers.RallyPosition, 14.4f, Enemy),
                "both missions connect the enemy door to its internal rally");
        }
    }

    private static RtsSimulation ProductionFixture(ContentCatalog catalog, string faction, string unitId, SimVector2? hubPosition = null)
    {
        var origin = hubPosition ?? new(0, 0);
        var simulation = new RtsSimulation(catalog, 4000, [], enemyStartingMaterials: faction == Enemy ? catalog.GetUnit(unitId).Cost * 2 : 0);
        simulation.AddStartingBuilding(ContentIds.Buildings.ColonyHub, origin, faction);
        simulation.AddStartingBuilding(ContentIds.Buildings.PowerPlant, origin + new SimVector2(180, -160), faction);
        simulation.AddStartingBuilding(ContentIds.Buildings.Barracks, origin + new SimVector2(180, -50), faction);
        simulation.AddStartingBuilding(ContentIds.Buildings.VehicleBay, origin + new SimVector2(303, -50), faction);
        return simulation;
    }

    private static ProductionOrderState Queue(RtsSimulation simulation, string faction, string unitId)
    {
        var result = simulation.TryQueueUnitForFaction(faction, unitId, null, 1);
        Assert(result.Success, $"spawn fixture queues {unitId}: {result.Message}");
        return result.Order!;
    }

    private static void AddPocket(RtsSimulation simulation, int backWall = 320)
    {
        foreach (var x in new[] { -120f, 120f })
        foreach (var y in new[] { 140f, 224f })
            Assert(simulation.TryPlaceBuilding(ContentIds.Buildings.PowerPlant, new(x, y)).Success, "pocket walls use legal six-pixel packing");
        simulation.AddStartingBuilding(ContentIds.Buildings.ColonyHub, new(0, backWall));
    }

    private static void AssertClear(RtsSimulation simulation, UnitState unit)
    {
        var radius = RtsSimulation.ToWorldRadius(unit.Definition.CollisionRadius);
        Assert(simulation.Buildings.Where(building => !building.IsDestroyed).All(building => building.Footprint.DistanceTo(unit.Position) + 0.001f >= radius),
            "the spawned unit's full radius clears every live footprint");
        Assert(simulation.GetNavigationGrid().IsPassableAt(unit.Position, radius, unit.FactionId), "the spawned unit is on passable ground");
    }

    private sealed class SpawnDataReader(string gameRoot, SimVector2? exit = null, UnitDefinition? vehicle = null) : IGameDataReader
    {
        private readonly FileSystemGameDataReader _source = new(gameRoot);
        public bool FileExists(string path) => _source.FileExists(path);
        public IReadOnlyList<string> EnumerateFiles(string directory, string pattern) => _source.EnumerateFiles(directory, pattern);
        public string ReadAllText(string path)
        {
            var text = _source.ReadAllText(path);
            var changeDoor = path == "data/buildings/buildings.json" && exit is not null;
            var changeRadius = path == "data/units/units.json" && vehicle is not null;
            if (!changeDoor && !changeRadius) return text;
            var root = JsonNode.Parse(text)!;
            var id = changeDoor ? ContentIds.Buildings.ColonyHub : ContentIds.Units.Grunt;
            var record = root["records"]!.AsArray().Single(item => item!["id"]!.GetValue<string>() == id)!;
            if (changeDoor) record["exit_point"] = new JsonObject { ["x"] = exit!.Value.X, ["y"] = exit.Value.Y };
            else
            {
                record["collision_radius"] = vehicle!.CollisionRadius;
                record["spawn_radius"] = vehicle.SpawnRadius;
            }
            return root.ToJsonString();
        }
    }
}
