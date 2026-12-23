using Stratezone.Simulation;
using static SmokeTestSupport;

// The simulation takes shortcuts to stay fast with hundreds of units. Each one has to give exactly the
// answer of the slow and obvious way, which is written out here.
internal static class ShortcutSmoke
{
    private const string Player = ContentIds.Factions.PlayerExpedition;
    private const string Enemy = ContentIds.Factions.PrivateMilitary;

    private static readonly string[] Troops =
        [ContentIds.Units.Rifleman, ContentIds.Units.Cadet, ContentIds.Units.Guardian, ContentIds.Units.Rover, ContentIds.Units.MediumTank];

    public static void Run(SmokeTestContext context)
    {
        ValidateSearchesNearAUnit(context);
        ValidateMapAroundAChangedBuilding(context);
        ValidateTightGaps(context);
        ValidateFog();
        ValidateGroupFindsRoomToStop(context);
    }

    // The nearest foe, the intruder in the enemy's base and a unit by its number, in the middle of a fight.
    private static void ValidateSearchesNearAUnit(SmokeTestContext context)
    {
        var sim = EnemyCommandSmoke.Start(context).Simulation;
        var random = new Random(7);
        var hub = sim.Buildings.First(building => building.FactionId == Enemy && building.Definition.Id == ContentIds.Buildings.ColonyHub).Position;
        for (var index = 0; index < 70; index++)
        {
            sim.AddUnit(Troops[index % Troops.Length], index % 2 == 0 ? Player : Enemy, hub + new SimVector2(random.Next(-420, 160), random.Next(-260, 260)));
        }

        var foes = 0;
        var intruders = 0;
        for (var step = 0; step < 160 && sim.MissionState.Status == MissionStatus.Active; step++)
        {
            if (step % 40 == 0)
            {
                foreach (var unit in sim.Units.Where(unit => unit.FactionId == Player && !unit.IsDestroyed).ToArray())
                    sim.CommandUnitMove(unit.EntityId, hub + new SimVector2(random.Next(-420, 160), random.Next(-260, 260)));
            }

            var before = sim.Units.Select(unit => unit.Position).ToArray();
            sim.Step();
            for (var index = 0; index < before.Length; index++)
            {
                Assert(before[index].DistanceTo(sim.Units[index].Position) < RtsSimulation.StepTravel, "nobody walks further in a step than the searches allow for");
            }

            // Units moved since the simulation noted where they stand, just as they do in the middle of a step.
            foreach (var unit in sim.Units.Where(unit => !unit.IsDestroyed && unit.Definition.CanAttack))
            {
                var range = RtsSimulation.ToWorldRadius(unit.Definition.AttackRange);
                var expected = sim.Units
                    .Where(other => other.FactionId != unit.FactionId && !other.IsDestroyed && other.Position.DistanceTo(unit.Position) <= range &&
                        (unit.FactionId == Enemy || sim.IsVisibleToFaction(Player, other.Position)))
                    .OrderBy(other => other.Position.DistanceTo(unit.Position))
                    .FirstOrDefault();
                Assert(sim.FindNearestFoe(unit.Position, range, unit.FactionId) == expected, "the nearest foe is the one a look at everybody finds");
                if (expected is not null) foes++;
                if (unit.FactionId != Enemy) continue;

                var intruder = sim.Units
                    .Where(other => RtsSimulation.IsArmedPlayerTroop(other) && sim.IsInsideEnemyHome(other))
                    .OrderBy(other => sim.IsEnemyPrey(other) ? 0 : 1)
                    .ThenBy(other => other.Position.DistanceTo(unit.Position))
                    .FirstOrDefault();
                Assert(sim.FindEnemyBaseIntruder(unit) == intruder, "the intruder is the one a look at everybody finds");
                if (intruder is not null) intruders++;
            }

            foreach (var unit in sim.Units)
                Assert(sim.FindLiveUnit(unit.EntityId) == (unit.IsDestroyed ? null : unit), "a number finds its own unit, and only while he lives");
        }

        Assert(foes > 500 && intruders > 500 && sim.Units.Any(unit => unit.IsDestroyed), "the fight tests something");

        // Somebody who appears after the units were noted is found as well.
        var late = sim.AddUnit(ContentIds.Units.Rifleman, Enemy, new SimVector2(-500, 0));
        Assert(sim.FindNearestFoe(late.Position, 1.0f, Player) == late, "a new unit is found right away");
        var twin = sim.AddUnit(ContentIds.Units.Rifleman, Enemy, late.Position);
        Assert(sim.FindNearestFoe(twin.Position, 1.0f, Player) == late, "of two at the same distance the first one counts");
    }

    // After every building that goes up or comes down, the map must be what measuring all of it again gives.
    private static void ValidateMapAroundAChangedBuilding(SmokeTestContext context)
    {
        foreach (var mission in new[] { context.FirstLandingMission, context.WellsAtTheRidgeMission })
        {
            var map = context.Catalog.GetMap(mission.MapId);
            var sim = MissionRuntimeFactory.Create(context.Catalog, mission, map).Simulation;
            var bounds = sim.PlayableBounds;
            var random = new Random(3);
            string[] kinds = [ContentIds.Buildings.DefenseTower, ContentIds.Buildings.Barracks, ContentIds.Buildings.Pylon, ContentIds.Buildings.DefenseTower];
            var walls = 0;
            for (var change = 0; change < 24; change++)
            {
                var standing = sim.Buildings.Where(building => !building.IsDestroyed && building.Definition.Id != ContentIds.Buildings.ColonyHub).ToArray();
                if (change % 3 == 2)
                {
                    standing[random.Next(standing.Length)].ApplyDamage(100000, "explosive");
                }
                else
                {
                    // Close together and across the edge of the map as well: their surroundings overlap.
                    var near = change % 8 == 0 ? new SimVector2(bounds.MaxX, bounds.MinY) : standing[random.Next(standing.Length)].Position;
                    sim.AddStartingBuilding(kinds[change % kinds.Length], near + new SimVector2(random.Next(-110, 110), random.Next(-110, 110)), change % 2 == 0 ? Player : Enemy);
                }

                sim.Step();
                var grid = sim.GetNavigationGrid();
                var fresh = new NavigationGrid(bounds, sim.Ground);
                fresh.Refresh(sim.Buildings, sim.GetNavigationWalls(), map.TerrainRegions, sim.Bridges);
                walls += sim.EnergyWalls.Count;
                for (var cell = 0; cell < grid.CellCount; cell++)
                    Assert(grid.ClearanceAt(cell) == fresh.ClearanceAt(cell), "the ground around a changed building is measured like the whole map");

                foreach (var size in new[] { ContentIds.Units.Rifleman, ContentIds.Units.MediumTank })
                foreach (var faction in new[] { Player, Enemy })
                    AssertSameRegions(grid, RtsSimulation.ToWorldRadius(context.Catalog.GetUnit(size).CollisionRadius), faction);
            }

            Assert(walls > 0, "energy walls are part of this");
        }
    }

    // A fence of Pylons with one gap that just fits or just doesn't, moved across the cells and past the exact width.
    private static void ValidateTightGaps(SmokeTestContext context)
    {
        var map = context.WellsAtTheRidgeMap with { PlayableBounds = new(-120, 120, -120, 120), TerrainRegions = [], MapObjects = [] };
        var radius = RtsSimulation.ToWorldRadius(context.Catalog.GetUnit(ContentIds.Units.Rifleman).CollisionRadius);
        var pylon = BuildingFootprint.Place(context.Catalog.GetBuilding(ContentIds.Buildings.Pylon).Footprint, default);
        var half = -pylon.DistanceTo(new SimVector2(1000, 0)) + 1000;
        var open = 0;
        var shut = 0;
        for (var width = (2 * radius) - 0.8f; width <= (2 * radius) + 6.4f; width += 0.4f)
        for (var offset = 0; offset < 32; offset++)
        {
            var middle = new SimVector2(offset % 8, offset / 8 * 2);
            var sim = new RtsSimulation(context.Catalog, 0, [], map: map);
            for (var x = half + (width / 2); x < 150; x += 24)
            {
                sim.AddStartingBuilding(ContentIds.Buildings.Pylon, middle + new SimVector2(x, 0));
                sim.AddStartingBuilding(ContentIds.Buildings.Pylon, middle - new SimVector2(x, 0));
            }

            var grid = sim.GetNavigationGrid();
            AssertSameRegions(grid, radius, Player);
            if (grid.AreConnected(grid.CellIndexAt(new(0, -90)), grid.CellIndexAt(new(0, 90)), radius, Player)) open++;
            else shut++;
        }

        Assert(open > 20 && shut > 20, $"some of the gaps fit and some don't ({open} and {shut})");
    }

    // Walks from cell to cell with the moves the pathfinder uses.
    private static void AssertSameRegions(NavigationGrid grid, float radius, string faction)
    {
        var labels = new int[grid.CellCount];
        Array.Fill(labels, -1);
        var queue = new Queue<int>();
        var labelOfRegion = new Dictionary<int, int>();
        Span<int> neighbors = stackalloc int[8];
        for (var seed = 0; seed < grid.CellCount; seed++)
        {
            var region = grid.ComponentOf(seed, radius, faction);
            Assert(grid.IsPassable(seed, radius, faction) == (region >= 0), "every cell he can stand on belongs to a region");
            if (region < 0 || labels[seed] >= 0) continue;
            Assert(labelOfRegion.TryAdd(region, seed), "two places without a way between them are different regions");
            labels[seed] = seed;
            queue.Enqueue(seed);
            while (queue.TryDequeue(out var cell))
            {
                Assert(grid.ComponentOf(cell, radius, faction) == region, "places with a way between them are one region");
                var count = grid.GetNeighbors(cell, radius, faction, neighbors);
                for (var index = 0; index < count; index++)
                {
                    if (labels[neighbors[index]] >= 0) continue;
                    labels[neighbors[index]] = seed;
                    queue.Enqueue(neighbors[index]);
                }
            }
        }
    }

    private static void ValidateFog()
    {
        const float cell = 64;
        var fog = new FogOfWarState(-500, 700, -300, 340, cell);
        var explored = new HashSet<(int, int)>();
        var random = new Random(11);
        (int X, int Y) CellOf(SimVector2 point) => ((int)MathF.Floor((point.X + 500) / cell), (int)MathF.Floor((point.Y + 300) / cell));
        for (var update = 0; update < 40; update++)
        {
            fog.BeginVisibilityUpdate();
            var visible = new HashSet<(int, int)>();
            for (var viewer = 0; viewer < 3; viewer++)
            {
                var position = new SimVector2(random.Next(-520, 720), random.Next(-320, 360));
                var radius = random.Next(40, 280);
                fog.Reveal(position, radius);
                var first = CellOf(position - new SimVector2(radius, radius));
                var last = CellOf(position + new SimVector2(radius, radius));
                for (var x = first.X; x <= last.X; x++)
                for (var y = first.Y; y <= last.Y; y++)
                {
                    var center = new SimVector2(-500 + (x * cell) + (cell * 0.5f), -300 + (y * cell) + (cell * 0.5f));
                    if (center.DistanceTo(position) <= radius + (cell * 0.75f)) visible.Add((x, y));
                }
            }

            explored.UnionWith(visible);
            for (var x = -900; x <= 1100; x += 31)
            for (var y = -700; y <= 740; y += 31)
            {
                var point = new SimVector2(x, y);
                Assert(fog.IsVisible(point) == visible.Contains(CellOf(point)), "fog shows what somebody sees right now");
                Assert(fog.IsExplored(point) == explored.Contains(CellOf(point)), "fog remembers what somebody saw");
            }

            Assert(fog.ExploredRevision == explored.Count, "every newly explored cell counts once");
        }

        fog.Reveal(new SimVector2(100000, -100000), 200);
        Assert(!fog.IsVisible(new SimVector2(100000, -100000)) && !fog.IsExplored(new SimVector2(-100000, 0)), "far outside the map there is nothing to see");
        Assert(fog.GetUnexploredCells().All(unexplored => !explored.Contains((unexplored.X, unexplored.Y))), "black fog is what nobody has explored");
    }

    // Everybody is sent to the same point. They stop beside each other, not inside each other.
    private static void ValidateGroupFindsRoomToStop(SmokeTestContext context)
    {
        var sim = new RtsSimulation(context.Catalog, 0, []);
        for (var index = 0; index < 45; index++)
        {
            var unit = sim.AddUnit(Troops[index % 3], Player, new SimVector2(-420 + (index % 9 * 32), -80 + (index / 9 * 32)));
            sim.CommandUnitMove(unit.EntityId, new SimVector2(260, 0));
        }

        for (var step = 0; step < 900 && sim.Units.Any(unit => unit.MoveTarget is not null); step++) sim.Step();
        Assert(sim.Units.All(unit => unit.MoveTarget is null), "the whole group comes to rest");
        foreach (var unit in sim.Units)
        foreach (var other in sim.Units)
        {
            if (other.EntityId <= unit.EntityId) continue;
            var room = RtsSimulation.ToWorldRadius(unit.Definition.SpawnRadius) + RtsSimulation.ToWorldRadius(other.Definition.SpawnRadius);
            Assert(unit.Position.DistanceTo(other.Position) >= room - 0.01f, "nobody stops where somebody else already stands");
        }
    }
}
