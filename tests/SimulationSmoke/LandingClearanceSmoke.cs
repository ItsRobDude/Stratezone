using Stratezone.Simulation;
using static SmokeTestSupport;

internal static class LandingClearanceSmoke
{
    private const string Player = ContentIds.Factions.PlayerExpedition;
    private const string Enemy = ContentIds.Factions.PrivateMilitary;

    public static void Run(SmokeTestContext context)
    {
        var sim = MissionRuntimeFactory.Create(context.Catalog, ContentIds.Missions.FirstLanding).Simulation;
        sim.Step(); // Include the enemy's first construction decisions.
        var grid = sim.GetNavigationGrid();
        var home = sim.Buildings.Single(b => b.FactionId == Player && b.Definition.Id == ContentIds.Buildings.ColonyHub);
        var enemy = sim.Buildings.Single(b => b.FactionId == Enemy && b.Definition.Id == ContentIds.Buildings.ColonyHub);
        foreach (var building in sim.Buildings)
            Assert(!sim.Map!.BlocksBuildingAt(building.Footprint), "all starting foundations clear terrain");
        foreach (var region in sim.Map!.TerrainRegions.Where(r => r.BlocksMovement))
        {
            Assert(!grid.IsPassableAt(region.Center, 14.4f, Player), $"{region.Id} blocks walking");
            Assert(sim.ValidatePlacement(ContentIds.Buildings.PowerPlant, region.Center).MessageKey ==
                "sim.placement.blocked_by_terrain", $"{region.Id} blocks foundations");
        }
        foreach (var id in new[] { ContentIds.Units.Rifleman, ContentIds.Units.Rover, ContentIds.Units.MediumTank, ContentIds.Units.Tank })
        {
            var radius = RtsSimulation.ToWorldRadius(context.Catalog.GetUnit(id).CollisionRadius);
            // One metre beyond the ramp, so every size starts on open ground.
            var near = home.ExitPoint!.Value + new SimVector2(0, 24);
            var far = new SimVector2(1470, 140);
            Assert(grid.IsPassableAt(near, radius, Player) && grid.IsPassableAt(far, radius, Player), $"{id} fits at both ends");
            Assert(!PathfindingSystem.CanReach(grid, near, far, radius, Player), $"{id} finds no way round the enemy wall");
            Assert(PathfindingSystem.CanReach(grid, far, near, radius, Enemy), $"{id} walks through its own wall");
            // Either answer opens the way: cut the power, or knock out one end.
            foreach (var target in new[] { "enemy_pylon_weak_point", "enemy_defense", "enemy_defense_south" })
            {
                var opened = MissionRuntimeFactory.Create(context.Catalog, ContentIds.Missions.FirstLanding);
                opened.Simulation.Step();
                opened.Simulation.Buildings.Single(b => b.Position == opened.Markers[target]).ApplyDamage(9999, "explosive");
                opened.Simulation.Step();
                Assert(PathfindingSystem.CanReach(opened.Simulation.GetNavigationGrid(), near, far, radius, Player), $"{id} gets through once {target} is gone");
            }
        }
        ValidateOrdersAtTheWall(context);
        var raid = PathfindingSystem.FindPath(grid, enemy.ExitPoint!.Value, new(748, 80), 14.4f, Enemy);
        Assert(raid.Success && raid.Destination == new SimVector2(748, 80), "the actual enemy door connects to the rally");
        Assert(sim.TryPlaceBuilding(ContentIds.Buildings.PowerPlant, new(-507, -178)).Success &&
            sim.TryPlaceBuilding(ContentIds.Buildings.Pylon, new(-430, -6)).Success &&
            sim.TryPlaceBuilding(ContentIds.Buildings.Barracks, new(-616, 1)).Success &&
            sim.TryPlaceBuilding(ContentIds.Buildings.ExtractorRefinery, new(-292, 190)).Success,
            "the player clearing fits a powered opening base including the snapped well");
        Assert(sim.GetNavigationGrid().IsPassableAt(home.ExitPoint!.Value, 14.4f, Player), "the developed base leaves a working door");
        ValidateNewObstacle(context);
        ValidatePassing(context);
    }

    // Orders past the wall must take troops to it, and any infantry must be able to open it.
    private static void ValidateOrdersAtTheWall(SmokeTestContext context)
    {
        foreach (var id in new[] { ContentIds.Units.Cadet, ContentIds.Units.Rifleman, ContentIds.Units.Guardian })
        {
            var runtime = MissionRuntimeFactory.Create(context.Catalog, ContentIds.Missions.FirstLanding);
            var sim = runtime.Simulation;
            var pylon = sim.Buildings.Single(b => b.Position == runtime.Markers["enemy_pylon_weak_point"]);
            var shooter = sim.AddUnit(id, Player, new(380, 30));
            sim.CommandUnitAttackBuilding(shooter.EntityId, pylon.EntityId);
            for (var step = 0; step < 40 * RtsSimulation.StepsPerSecond; step++)
            {
                // The enemy defends its Pylons. This check is only about where the shooter can stand.
                foreach (var defender in sim.Units.Where(unit => unit.FactionId == Enemy)) defender.ApplyDamage(9999, "debug");
                sim.Step();
            }
            Assert(pylon.IsDestroyed && shooter.Position.X < 540, $"{id} hits the forward Pylon from the near side of the wall");
        }

        var mission = MissionRuntimeFactory.Create(context.Catalog, ContentIds.Missions.FirstLanding);
        var simulation = mission.Simulation;
        var hub = simulation.Buildings.Single(b => b.FactionId == Enemy && b.Definition.Id == ContentIds.Buildings.ColonyHub);
        var walker = simulation.AddUnit(ContentIds.Units.Rifleman, Player, new(200, 30));
        var attacker = simulation.AddUnit(ContentIds.Units.Rifleman, Player, new(200, 90));
        simulation.CommandUnitMove(walker.EntityId, new(1200, 60));
        simulation.CommandUnitAttackBuilding(attacker.EntityId, hub.EntityId);
        TickFor(simulation, 8);
        foreach (var unit in new[] { walker, attacker })
            Assert(unit.Position.X is > 500 and < 540, $"an order past the wall stops at the wall, got {unit.Position}");
        var searches = simulation.GetNavigationGrid().DebugPathSearchCount;
        TickFor(simulation, 2);
        Assert(simulation.GetNavigationGrid().DebugPathSearchCount - searches < 5, "a unit held at the wall does not search every step");
        simulation.Buildings.Single(b => b.Position == mission.Markers["enemy_pylon_weak_point"]).ApplyDamage(9999, "explosive");
        TickFor(simulation, 3);
        Assert(attacker.Position.X > 600, "an attack order carries on when the wall falls");
    }

    private static void ValidatePassing(SmokeTestContext context)
    {
        var sim = new RtsSimulation(context.Catalog, 0, []);
        var guard = sim.AddUnit(ContentIds.Units.Rifleman, Player, new(0, 0));
        var rover = sim.AddUnit(ContentIds.Units.Rover, Player, new(-170, 0));
        var goal = new SimVector2(170, 0);
        sim.CommandUnitMove(rover.EntityId, goal);
        for (var i = 0; i < 100; i++)
        {
            var previous = rover.Position;
            sim.Step();
            Assert(SimulationGeometry.DistancePointToSegment(guard.Position, previous, rover.Position) >=
                RtsSimulation.UnitRadius(rover) + RtsSimulation.UnitRadius(guard) - 0.01f, "Rover steers around its guard");
        }
        Assert(guard.Position == new SimVector2(0, 0) && rover.Position == goal,
            "the guard holds its post and the driver resumes the original course");
    }

    private static void ValidateNewObstacle(SmokeTestContext context)
    {
        var sim = new RtsSimulation(context.Catalog, 4000, []);
        sim.AddStartingBuilding(ContentIds.Buildings.ColonyHub, new(-300, -250));
        var rover = sim.AddUnit(ContentIds.Units.Rover, Player, new(-220, 0));
        var startMaterials = sim.Materials;
        Assert(!sim.TryPlaceBuilding(ContentIds.Buildings.PowerPlant, rover.Position).Success &&
            !sim.TryPlaceBuilding(ContentIds.Buildings.PowerPlant, rover.Position + new SimVector2(0, 85)).Success &&
            !sim.TryPlaceBuilding(ContentIds.Buildings.PowerPlant, new(1319, 0)).Success && sim.Materials == startMaterials,
            "reject occupied and partly off-map foundations without charging");
        var target = new SimVector2(250, 0);
        sim.CommandUnitMove(rover.EntityId, target);
        sim.Step();
        var wall = sim.TryPlaceBuilding(ContentIds.Buildings.PowerPlant, new(0, 0)).Building!;
        for (var i = 0; i < 160; i++)
        {
            var previous = rover.Position;
            sim.Step();
            Assert(wall.Footprint.DistanceToSegment(previous, rover.Position) >= RtsSimulation.UnitRadius(rover) - 0.001f,
                "a new structure invalidates a stale path before movement");
        }
        Assert(rover.Position == target, "the redirected Rover reaches its original goal");
        var guard = sim.AddUnit(ContentIds.Units.Rifleman, Player, new(380, 0));
        sim.CommandUnitMove(guard.EntityId, target);
        TickFor(sim, 4);
        Assert(guard.MoveTarget == null && guard.Position.DistanceTo(rover.Position) >=
            RtsSimulation.UnitRadius(guard) + RtsSimulation.UnitRadius(rover), "a shared arrival leaves room for the parked Rover");
    }
}
