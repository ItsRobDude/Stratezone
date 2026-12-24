using Stratezone.Simulation;
using static SmokeTestSupport;

internal static class EnemyConstructionSmoke
{
    private const string Enemy = ContentIds.Factions.PrivateMilitary;
    private const string Player = ContentIds.Factions.PlayerExpedition;
    private const string Pylon = ContentIds.Buildings.Pylon;
    private const string Extractor = ContentIds.Buildings.ExtractorRefinery;

    public static void Run(SmokeTestContext context)
    {
        Assert(!context.FirstLandingMission.EnemyAiProfile.ExpandAfterHomeWellDepletion &&
            context.WellsAtTheRidgeMission.EnemyAiProfile.ExpandAfterHomeWellDepletion, "the wider well race starts in Level 2");
        Relocation(context);
        Reroute(context);
        Expansion(context);
        StopSpending(context);
        ScoutAndExpandAtMissionPace(context);
    }

    // Run the same map with short construction rounds, before patrols, production or attacks depart.
    private static MissionRuntime Start(SmokeTestContext context, int materials = 1000)
    {
        var mission = context.WellsAtTheRidgeMission;
        mission = mission with
        {
            EnemyStartingResources = new Dictionary<string, int> { [ContentIds.Resources.Materials] = materials },
            EnemyAiProfile = mission.EnemyAiProfile with
            {
                FirstRebuildDelaySeconds = 1,
                RebuildCooldownSeconds = 2,
                FirstCentralWellRebuildDelaySeconds = 1
            }
        };
        var runtime = MissionRuntimeFactory.Create(context.Catalog, mission, context.Catalog.GetMap(mission.MapId));
        var sim = runtime.Simulation;
        foreach (var unit in sim.Units.Where(unit => unit.FactionId == Player)) unit.Position += new SimVector2(-380, -460);
        Well(runtime, "enemy_extractor").Remaining = 0;
        return runtime;
    }

    private static ResourceWellState Well(MissionRuntime runtime, string marker) =>
        runtime.Simulation.ResourceWells.Single(well => well.Position == runtime.Markers[marker]);

    private static BuildingState[] Standing(RtsSimulation sim, string id) => sim.Buildings.Where(building =>
        building.FactionId == Enemy && building.Definition.Id == id && !building.IsDestroyed).ToArray();

    private static void Relocation(SmokeTestContext context)
    {
        foreach (var id in new[] { ContentIds.Buildings.Barracks, ContentIds.Buildings.PowerPlant })
        {
            var sim = Start(context).Simulation;
            var old = Standing(sim, id).Single();
            old.ApplyDamage(9999, "debug");
            sim.AddStartingBuilding(ContentIds.Buildings.ColonyHub, old.Position, Player);
            TickFor(sim, 1.1f);
            var moved = Standing(sim, id).Single();
            Assert(moved.Position.DistanceTo(old.Position) > RtsSimulation.ToWorldRadius(6) && moved.IsPowered,
                $"{id} finds a working home beyond the nearby offsets");
            TickFor(sim, 8);
            Assert(Standing(sim, id).Single() == moved && Standing(sim, ContentIds.Buildings.Barracks).Single().IsPowered,
                "the replacement counts on later rounds and the base has power");
            Assert(Standing(sim, ContentIds.Buildings.DefenseTower).All(tower => tower.IsPowered) && sim.EnergyWalls.Count == 1,
                "the wall stays at the crossing");
        }
    }

    private static void Reroute(SmokeTestContext context)
    {
        var runtime = Start(context);
        var sim = runtime.Simulation;
        var old = runtime.Markers["enemy_well_pylon"];
        Standing(sim, Pylon).Single(link => link.Position == old).ApplyDamage(9999, "debug");
        var original = Standing(sim, Pylon);
        var obstacle = sim.AddUnit(ContentIds.Units.Rover, Player, old);
        TickFor(sim, 0.5f);
        Assert(!Standing(sim, Extractor).Single().IsPowered, "the cut stops the income");
        TickFor(sim, 7);
        Assert(Standing(sim, Extractor).Single().IsPowered && Standing(sim, ContentIds.Buildings.Barracks).Single().IsPowered,
            "a new route restores both consumers around the obstruction");
        var links = Standing(sim, Pylon);
        Assert(!obstacle.IsDestroyed && links.All(link => link.Position != old && link.IsPowered) &&
            links.Except(original).Any(link => link.Position.DistanceTo(old) > RtsSimulation.ToWorldRadius(6)),
            "the Rover is still there and a working link is outside the old site's fallback radius");
        obstacle.ApplyDamage(9999, "debug");
        TickFor(sim, 3);
        Assert(Standing(sim, Pylon).Length == links.Length, "clearing the old site does not cause a redundant purchase");
    }

    private static void ScoutWest(MissionRuntime runtime)
    {
        var sim = runtime.Simulation;
        var scouts = new List<UnitState>();
        for (var x = 0; x >= -900; x -= 180)
            scouts.Add(sim.AddUnit(ContentIds.Units.Grunt, Enemy, new SimVector2(x, -x * 0.4f)));
        sim.Step();
        foreach (var scout in scouts) scout.ApplyDamage(9999, "debug");
        sim.Step();
        Assert(sim.IsExploredByFaction(Enemy, runtime.Markers["player_start_well"]), "the scouts saw the open well");
    }

    private static void Expansion(SmokeTestContext context)
    {
        var runtime = Start(context);
        var sim = runtime.Simulation;
        var original = Standing(sim, Pylon);
        var home = Well(runtime, "enemy_well");
        var west = Well(runtime, "player_start_well");
        ScoutWest(runtime);
        TickFor(sim, 2);
        Assert(Standing(sim, Pylon).Length == original.Length, "the opening belongs to the authored wells");
        home.Remaining = 0;
        var before = sim.EnemyMaterials;
        TickFor(sim, 1);
        Assert(Standing(sim, Pylon).Length == original.Length + 1 && sim.EnemyMaterials == before - sim.BuildingCost(Pylon),
            "one paid link in the first round after the home well runs dry");
        while (west.ExtractorEntityId is null && sim.ElapsedSeconds < 20 && sim.Step()) { }
        var line = Standing(sim, Pylon).Except(original).ToArray();
        Assert(line.Length >= 2 && line.All(link => link.IsPowered) &&
            Standing(sim, Extractor).Any(building => building.IsPowered && building.Position == west.Position),
            "a chain reaches the scouted western well without any rebuild markers there");
        var paid = before - line.Length * sim.BuildingCost(Pylon) - sim.BuildingCost(Extractor);
        Assert(MathF.Abs(sim.EnemyMaterials - paid - (west.Definition.Capacity - west.Remaining) *
            runtime.Mission.EnemyAiProfile.Doctrine!.IncomeMultiplier) < 0.01f, "the whole line and Extractor are paid for");
        var balance = sim.EnemyMaterials;
        TickFor(sim, 4);
        Assert(sim.EnemyMaterials > balance && Standing(sim, Pylon).Length == original.Length + line.Length,
            "the new well earns income without needless links");

        line[0].ApplyDamage(9999, "debug");
        sim.Step();
        Assert(!sim.EnemyEarns, "a cut on the new route stops mining");
        TickFor(sim, 4);
        Assert(sim.EnemyEarns && Standing(sim, Pylon).Length == original.Length + line.Length,
            "one new link can reconnect the existing dark line");
    }

    private static void StopSpending(SmokeTestContext context)
    {
        foreach (var reason in new[] { "unseen", "poor", "unprofitable", "claimed", "dry" })
        {
            var runtime = Start(context, reason == "poor" ? 350 : 1000);
            var sim = runtime.Simulation;
            Well(runtime, "enemy_well").Remaining = 0;
            var west = Well(runtime, "player_start_well");
            if (reason != "unseen") ScoutWest(runtime);
            if (reason == "unprofitable") west.Remaining = 350;
            if (reason is "claimed" or "dry")
            {
                TickFor(sim, 1);
                Assert(sim.EnemyMaterials == 1000 - sim.BuildingCost(Pylon), "one link before the situation changes");
                if (reason == "claimed") sim.AddStartingBuilding(Extractor, west.Position, Player);
                else west.Remaining = 0;
            }
            var before = sim.EnemyMaterials;
            TickFor(sim, 6);
            Assert(sim.EnemyMaterials == before, $"no spending on an unsuitable well or route ({reason})");
        }
    }

    // Leave the landing zone and its well undefended. No edits to the map, timing, fog or enemy orders.
    private static void ScoutAndExpandAtMissionPace(SmokeTestContext context)
    {
        var runtime = MissionRuntimeFactory.Create(context.Catalog, ContentIds.Missions.WellsAtTheRidge);
        var sim = runtime.Simulation;
        Assert(sim.TryPlaceBuilding(ContentIds.Buildings.ColonyHub, runtime.Markers["player_landing_zone"]).Success,
            "the player deploys normally");
        foreach (var unit in sim.Units.Where(unit => unit.FactionId == Player))
            sim.CommandUnitMove(unit.EntityId, new SimVector2(-1300, -450));
        var west = Well(runtime, "player_start_well");
        var home = Well(runtime, "enemy_well");
        var links = Standing(sim, Pylon).Length;
        var lastLink = 0f;
        var sentScout = false;
        while (west.ExtractorEntityId is null && sim.ElapsedSeconds < 600 && sim.Step())
        {
            sentScout |= sim.Units.Any(unit => unit.FactionId == Enemy && unit.IsEnemyRoaming && unit.MoveTarget == west.Position);
            var built = sim.Buildings.Count(building => building.Definition.Id == Pylon && building.FactionId == Enemy);
            if (built == links) continue;
            Assert(home.IsDepleted && sim.IsExploredByFaction(Enemy, west.Position), "no blind expansion or early rush");
            Assert(built == links + 1 && sim.ElapsedSeconds - lastLink >= runtime.Mission.EnemyAiProfile.RebuildCooldownSeconds,
                "each new link is a separate construction round");
            links = built;
            lastLink = sim.ElapsedSeconds;
        }
        Assert(sentScout && west.Remaining < west.Definition.Capacity &&
            Standing(sim, Extractor).Any(building => building.Position == west.Position && building.IsPowered),
            "a spare soldier discovers the well and the enemy starts mining it on normal mission timers");
    }
}
