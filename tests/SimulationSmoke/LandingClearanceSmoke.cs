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
            var northA = new SimVector2(-75, -260);
            var northB = new SimVector2(224, -260);
            var southA = new SimVector2(-90, 192);
            var southB = new SimVector2(321, 192);
            foreach (var reverse in new[] { false, true })
            {
                PathResult Route(SimVector2 a, SimVector2 b)
                {
                    if (reverse) (a, b) = (b, a);
                    var result = PathfindingSystem.FindPath(grid, a, b, radius, Player);
                    Assert(grid.IsPassableAt(a, radius, Player) && result.Success && result.Destination == b,
                        $"{id} reaches the exact flank endpoint in both directions");
                    return result;
                }
                var north = Route(northA, northB);
                Assert((north.Waypoints.Count == 1) == (id == ContentIds.Units.Rifleman), "only infantry can take the northern cut");
                var south = Route(southA, southB);
                var wide = id == ContentIds.Units.Tank || id == ContentIds.Units.MediumTank;
                Assert(south.Waypoints.Any(v => v.Y > 380) == wide, "both tanks take the outside route past the southern spur");
                // Compare all sizes at the same lane entrance, one metre beyond the ramp.
                Route(home.ExitPoint!.Value + new SimVector2(0, 24), new(526, 140));
            }
        }
        var raid = PathfindingSystem.FindPath(grid, enemy.ExitPoint!.Value, new(300, 80), 14.4f, Enemy);
        Assert(raid.Success && raid.Destination == new SimVector2(300, 80), "the actual enemy door connects to the rally");
        Assert(sim.TryPlaceBuilding(ContentIds.Buildings.PowerPlant, new(-507, -178)).Success &&
            sim.TryPlaceBuilding(ContentIds.Buildings.Pylon, new(-430, -6)).Success &&
            sim.TryPlaceBuilding(ContentIds.Buildings.Barracks, new(-616, 1)).Success &&
            sim.TryPlaceBuilding(ContentIds.Buildings.ExtractorRefinery, new(-292, 190)).Success,
            "the player clearing fits a powered opening base including the snapped well");
        Assert(sim.GetNavigationGrid().IsPassableAt(home.ExitPoint!.Value, 14.4f, Player), "the developed base leaves a working door");
        ValidateNewObstacle(context);
        ValidatePassing(context);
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
        sim.AddStartingBuilding(ContentIds.Buildings.ColonyHub, new(-500, 0));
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
