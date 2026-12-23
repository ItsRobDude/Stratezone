using Stratezone.Simulation;
using Stratezone.Simulation.Content;
using static SmokeTestSupport;

// The shape of the land: outlines of any shape, raised ground, slopes nobody can climb and ground too steep to build on.
internal static class TerrainSmoke
{
    private const string Player = ContentIds.Factions.PlayerExpedition;

    public static void Run(SmokeTestContext context)
    {
        ValidateOutlines();
        ValidateOutlineBlocksItsExactShape();
        ValidateHeights(context);
        ValidateFlatMaps(context);
        ValidateSteepGround(context);
        ValidateRidgeLand(context);
    }

    private static MapPolygon LakeWithIsland() => new(
    [
        [new(-200, -200), new(200, -200), new(200, 200), new(0, 40), new(-200, 200)],
        [new(-60, -120), new(60, -120), new(60, -20), new(-60, -20)]
    ]);

    private static void ValidateOutlines()
    {
        var lake = LakeWithIsland();
        Assert(lake.Contains(new(-150, 0)) && !lake.Contains(new(0, -70)), "a hole is not part of the outline");
        Assert(!lake.Contains(new(0, 150)) && lake.Contains(new(-190, 180)), "a bay that cuts into the outline is outside it");
        Assert(MathF.Abs(lake.DistanceToEdge(new(0, -70)) - 50) < 0.01f, "distance to the nearest shore counts the island's shore");
        Assert(lake.Contains(new(205, 0), 6) && !lake.Contains(new(205, 0), 4), "padding reaches past the shore");
        var moved = lake.MovedBy(new(1000, 0));
        Assert(moved.Contains(new(850, 0)) && !moved.Contains(new(-150, 0)), "an outline moves as one piece");
    }

    private static void ValidateOutlineBlocksItsExactShape()
    {
        var lake = LakeWithIsland();
        var region = new MapRegionDefinition("lake", "water", "polygon", new(0, 0), new(0, 0), 0, true, true, false, []) { Outline = lake };
        var bounds = new PlayableBounds(-400, 400, -400, 400);
        var grid = new NavigationGrid(bounds);
        grid.Refresh([], [], [region], []);
        for (var x = -396.0f; x < 400; x += 8)
        {
            for (var y = -396.0f; y < 400; y += 8)
            {
                var point = new SimVector2(x, y);
                if (lake.Contains(point)) Assert(!grid.IsPassableAt(point, 2, Player), $"water at {point} blocks");
                else if (lake.DistanceToEdge(point) > 2 * NavigationGrid.CellSize) Assert(grid.IsPassableAt(point, 2, Player), $"dry land at {point} is free");
            }
        }
    }

    private static HeightShapeDefinition Plateau(float height, float falloff) => new(
        "plateau", "plateau", height, falloff, 0, default, default,
        [(new(-200, -200), 0), (new(200, -200), 0), (new(200, 200), 0), (new(-200, 200), 0)], []);

    private static HeightField Field(SmokeTestContext context, params HeightShapeDefinition[] shapes) => HeightField.Create(
        context.WellsAtTheRidgeMap with { PlayableBounds = new(-600, 600, -600, 600), HeightShapes = shapes }, context.Catalog.ElevationRules)!;

    private static void ValidateHeights(SmokeTestContext context)
    {
        var plateau = Field(context, Plateau(5, 48));
        Assert(MathF.Abs(plateau.HeightAt(new(0, 0)) - 5) < 0.01f && plateau.HeightAt(new(300, 0)) == 0, "a plateau is flat on top and ends at its outline");
        Assert(plateau.IsTooSteepToWalk(new(176, 0)) && !plateau.IsTooSteepToWalk(new(100, 0)), "its edge is a cliff, its top is not");

        var hill = Field(context, new HeightShapeDefinition("hill", "hill", 2, 0, 0, new(0, 0), new(300, 300), [], []));
        Assert(MathF.Abs(hill.HeightAt(new(0, 0)) - 2) < 0.01f && MathF.Abs(hill.HeightAt(new(150, 0)) - 1) < 0.05f, "a hill is half as high halfway down");
        Assert(!hill.IsTooSteepToWalk(new(150, 0)), "a gentle hill can be walked everywhere");

        var road = new HeightShapeDefinition("road", "ridge", 0, 48, 96, default, default, [(new(-600, 0), 0), (new(-200, 0), 5), (new(0, 0), 5)], []);
        var both = Field(context, Plateau(5, 48), road);
        Assert(MathF.Abs(both.HeightAt(new(0, 0)) - 5) < 0.05f, "two shapes never add up, the higher one counts");
        Assert(MathF.Abs(both.HeightAt(new(-400, 0)) - 2.5f) < 0.1f, "the road climbs evenly between its points");
        for (var x = -588; x < 0; x += 6) Assert(!both.IsTooSteepToWalk(new(x, 0)), $"the road can be walked at {x}");
        Assert(both.IsTooSteepToWalk(new(-176, 120)), "beside the road the cliff is still a cliff");
    }

    private static void ValidateFlatMaps(SmokeTestContext context)
    {
        var first = MissionRuntimeFactory.Create(context.Catalog, ContentIds.Missions.FirstLanding).Simulation;
        Assert(first.Ground is null, "First Landing stays flat");
    }

    private static void ValidateSteepGround(SmokeTestContext context)
    {
        var map = context.WellsAtTheRidgeMap with
        {
            PlayableBounds = new(-600, 600, -600, 600),
            TerrainRegions = [],
            MapObjects = [],
            HeightShapes = [Plateau(5, 48)]
        };
        var sim = new RtsSimulation(context.Catalog, 4000, [], map: map);
        sim.AddStartingBuilding(ContentIds.Buildings.ColonyHub, new(-330, 0));
        Assert(!sim.IsReachableForFaction(Player, new(-330, 200), new(0, 0)), "nobody walks up a cliff");
        var edge = sim.ValidatePlacement(ContentIds.Buildings.PowerPlant, new(-200, 60));
        Assert(!edge.IsLegal && edge.MessageKey == "sim.placement.too_steep", $"no building on a cliff edge: {edge.MessageKey}");

        var stuck = sim.AddUnit(ContentIds.Units.Rifleman, Player, new(0, 178));
        sim.CommandUnitMove(stuck.EntityId, new(0, 300));
        TickFor(sim, 8);
        Assert(stuck.Position.DistanceTo(new(0, 300)) < 30, $"somebody who ends up on a cliff can climb down, he is at {stuck.Position}");
    }

    // What Level 2's land has to allow, wherever its shores and cliffs end up.
    private static void ValidateRidgeLand(SmokeTestContext context)
    {
        var sim = MissionRuntimeFactory.Create(context.Catalog, ContentIds.Missions.WellsAtTheRidge).Simulation;
        var ground = sim.Ground!;
        var grid = sim.GetNavigationGrid();
        var tank = RtsSimulation.ToWorldRadius(context.Catalog.GetUnit(ContentIds.Units.MediumTank).CollisionRadius);
        var top = context.WellsAtTheRidgeMap.HeightShapes.Single(shape => shape.Id == "north_cliffs");
        foreach (var roadId in new[] { "west_cliff_road", "east_cliff_road" })
        {
            var road = context.WellsAtTheRidgeMap.HeightShapes.Single(shape => shape.Id == roadId).Points;
            Assert(ground.HeightAt(road[0].Position) < 0.3f && ground.HeightAt(road[^1].Position) > top.Height - 0.3f, $"{roadId} goes from the plain to the top");
            Assert(PathfindingSystem.CanReach(grid, road[0].Position, road[^1].Position, tank, Player), $"a tank can take {roadId}");
            for (var index = 1; index < road.Count; index++)
            {
                for (var t = 0.0f; t <= 1.0f; t += 0.05f)
                {
                    var point = road[index - 1].Position + (road[index].Position - road[index - 1].Position) * t;
                    Assert(grid.IsPassableAt(point, tank, Player), $"{roadId} is wide enough at {point}");
                }
            }
        }

        // Woods may close a shortcut, but never a road, and nobody gets stuck between the trees.
        var heavy = RtsSimulation.ToWorldRadius(context.Catalog.GetUnit(ContentIds.Units.Tank).CollisionRadius);
        foreach (var road in context.WellsAtTheRidgeMap.Roads)
        {
            foreach (var (from, to) in road.Points.Zip(road.Points.Skip(1)))
            {
                for (var t = 0.0f; t <= 1.0f; t += 0.05f)
                {
                    var point = from + (to - from) * t;
                    if (sim.Buildings.Any(building => building.Position.DistanceTo(point) < 150)) continue;
                    Assert(grid.IsPassableAt(point, heavy, Player), $"a heavy tank fits on {road.Id} at {point}");
                }
            }
        }

        foreach (var radius in new[] { RtsSimulation.ToWorldRadius(context.Catalog.GetUnit(ContentIds.Units.Rifleman).CollisionRadius), tank, heavy })
        {
            var open = Enumerable.Range(0, grid.CellCount).Where(cell => grid.IsPassable(cell, radius, NavigationGrid.IgnoreWalls)).ToArray();
            var areas = open.GroupBy(cell => grid.ComponentOf(cell, radius, NavigationGrid.IgnoreWalls)).OrderByDescending(area => area.Count()).ToArray();
            // A nook of 60 cells is under seven square meters. Nothing fits in there.
            var cutOff = areas.Skip(1).Where(area => area.Count() > 60).Select(area => $"{area.Count()} cells at {grid.CellCenter(area.First())}").ToArray();
            Assert(cutOff.Length == 0, $"all open ground is connected for radius {radius}: {string.Join(", ", cutOff)}");
        }

        foreach (var well in sim.ResourceWells)
            Assert(ground.SlopeAt(well.Position) < 0.02f, $"the well at {well.Position} lies on level ground");
        foreach (var bridge in sim.Bridges)
            Assert(ground.HeightAt(bridge.Center) == 0, $"{bridge.Id} lies on flat ground");
    }
}
