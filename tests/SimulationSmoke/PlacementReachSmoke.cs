using Stratezone.Simulation;
using static SmokeTestSupport;

// Power passes over a wall, builders do not. Also what a refusal may give away about ground nobody has scouted.
internal static class PlacementReachSmoke
{
    private const string Player = ContentIds.Factions.PlayerExpedition;
    private const string OutOfReach = "sim.placement.out_of_reach";
    private static readonly SimVector2 BehindTheWall = new(660, -10);

    public static void Run(SmokeTestContext context)
    {
        ValidateWallStopsBuilders(context);
        ValidateWellBehindTheWall(context);
        ValidateHiddenReasons(context);
        Assert(!context.Localization.Translate(OutOfReach).StartsWith("[[", StringComparison.Ordinal), "the refusal has a line for the player");
    }

    private static MissionRuntime Chain(SmokeTestContext context)
    {
        var runtime = MissionRuntimeFactory.Create(context.Catalog, ContentIds.Missions.FirstLanding);
        var sim = runtime.Simulation;
        sim.Step();
        Assert(sim.TryPlaceBuilding(ContentIds.Buildings.PowerPlant, new SimVector2(-32, -80)).Success, "setup: a Power Plant at its limit");
        Assert(sim.TryPlaceBuilding(ContentIds.Buildings.Pylon, new SimVector2(195, -20)).Success, "a chain up to the wall is fine");
        return runtime;
    }

    private static void ValidateWallStopsBuilders(SmokeTestContext context)
    {
        var runtime = Chain(context);
        var sim = runtime.Simulation;
        Assert(sim.EnergyWalls.Count == 1, "setup: the enemy wall is up");
        Assert(sim.ValidatePlacement(ContentIds.Buildings.Pylon, BehindTheWall).MessageKey == OutOfReach, "nobody can build behind a standing wall");
        Assert(sim.ValidatePlacement(ContentIds.Buildings.Pylon, new SimVector2(470, 30)).IsLegal, "right up to the wall is allowed");

        // Any of his units over there will do.
        var scout = sim.AddUnit(ContentIds.Units.Rover, Player, new SimVector2(720, 200));
        Assert(sim.ValidatePlacement(ContentIds.Buildings.Pylon, BehindTheWall).IsLegal, "a unit past the wall can build there");
        scout.ApplyDamage(9999, "debug");
        Assert(sim.ValidatePlacement(ContentIds.Buildings.Pylon, BehindTheWall).MessageKey == OutOfReach, "until it dies");

        sim.Buildings.Single(building => building.Position == runtime.Markers["enemy_defense"]).ApplyDamage(9999, "debug");
        sim.Step();
        Assert(sim.EnergyWalls.Count == 0 && sim.ValidatePlacement(ContentIds.Buildings.Pylon, BehindTheWall).IsLegal, "breaking the wall opens the ground behind it");
    }

    // Even with power over there, from a Pylon he built before the wall went up.
    private static void ValidateWellBehindTheWall(SmokeTestContext context)
    {
        var runtime = Chain(context);
        var sim = runtime.Simulation;
        var well = runtime.Markers["central_well"];
        sim.AddStartingBuilding(ContentIds.Buildings.Pylon, BehindTheWall, Player);
        Assert(sim.ValidatePlacement(ContentIds.Buildings.ExtractorRefinery, well).MessageKey == OutOfReach, "nobody can take the well behind a standing wall");
        sim.AddUnit(ContentIds.Units.Rover, Player, new SimVector2(720, 200));
        Assert(sim.ValidatePlacement(ContentIds.Buildings.ExtractorRefinery, well).IsLegal, "somebody over there can");
    }

    private const string ScoutFirst = "ui.placement.blocked_unexplored";

    private static string Told(RtsSimulation sim, string id, SimVector2 at, out SimVector2 spot)
    {
        var validation = sim.ValidatePlacement(id, at, out spot);
        return sim.ExplainPlacement(id, spot, validation).MessageKey;
    }

    private static void ValidateHiddenReasons(SmokeTestContext context)
    {
        ValidateWellKeepsItsSecret(context, scouted: false);
        ValidateWellKeepsItsSecret(context, scouted: true);
    }

    // scouted: a Rover has been close enough to see the ground next to the well, but not the well.
    private static void ValidateWellKeepsItsSecret(SmokeTestContext context, bool scouted)
    {
        var runtime = Chain(context);
        var sim = runtime.Simulation;
        var well = runtime.Markers["central_well"];
        string Look(string id, SimVector2 at)
        {
            var told = Told(sim, id, at, out var spot);
            return $"at {spot}: {told}";
        }

        if (scouted)
        {
            sim.AddStartingBuilding(ContentIds.Buildings.Pylon, new SimVector2(390, 30), Player);
            var rover = sim.AddUnit(ContentIds.Units.Rover, Player, new SimVector2(510, 30));
            sim.Step();
            rover.ApplyDamage(9999, "debug");
            sim.Step();
            var beside = new SimVector2(750, 30);
            Assert(sim.IsExploredByFaction(Player, beside) && !sim.IsExploredByFaction(Player, well), "setup: he knows the ground beside the well only");
            Assert(Told(sim, ContentIds.Buildings.Pylon, beside, out _) == OutOfReach, "ground he has seen gives the reason");
        }

        // Before and after the enemy takes the well, the preview has to look the same all around it: the place it jumps to and the reason.
        var spots = new[] { ContentIds.Buildings.PowerPlant, ContentIds.Buildings.Pylon, ContentIds.Buildings.Barracks, ContentIds.Buildings.ExtractorRefinery, ContentIds.Buildings.DefenseTower }
            .SelectMany(id => Enumerable.Range(0, 81).Select(index => (Id: id, At: well + new SimVector2(index % 9 - 4, index / 9 - 4) * 25))).ToArray();
        var before = spots.Select(spot => Look(spot.Id, spot.At)).ToArray();
        TickFor(sim, 78);
        Assert(sim.Buildings.Any(building => building.ResourceWellId == "well_first_landing_central") && !sim.IsExploredByFaction(Player, well), "setup: the enemy took the well and nobody saw it");
        foreach (var (spot, look) in spots.Zip(before))
        {
            Assert(Look(spot.Id, spot.At) == look, $"the preview gives away who has the well: {spot.Id} was {look}, now {Look(spot.Id, spot.At)}");
        }

        if (scouted) return;

        // Within reach of his power, so only what stands there is in the way.
        var pylon = runtime.Markers["enemy_pylon_weak_point"];
        Assert(!sim.IsExploredByFaction(Player, pylon) && sim.ValidatePlacement(ContentIds.Buildings.Pylon, pylon).MessageKey == "sim.placement.blocked_by_building", "setup: something he has not seen is in the way");
        Assert(Told(sim, ContentIds.Buildings.Pylon, pylon, out _) == ScoutFirst, "an unscouted building is not named");
        var ownPylon = new SimVector2(195, -20);
        Assert(Told(sim, ContentIds.Buildings.Pylon, ownPylon, out _) == "sim.placement.blocked_by_building", "his own ground always gives the reason");
        Assert(Told(sim, ContentIds.Buildings.Pylon, new SimVector2(195, 90), out _) == "sim.placement.legal", "and a legal spot stays legal");

        // A click on the red ghost must not say more than the ghost did.
        var grunt = sim.Units.First(unit => unit.FactionId == Player && unit.Definition.CanConstruct && !unit.IsDestroyed);
        foreach (var at in new[] { pylon, ownPylon })
        {
            sim.DrainCommandReceipts();
            sim.EnqueueCommand(new PlaceBuildingCommand(ContentIds.Buildings.Pylon, at, grunt.EntityId));
            sim.Step();
            var outcome = sim.DrainCommandReceipts().Single().Outcome;
            Assert(!outcome.Success && outcome.MessageKey == Told(sim, ContentIds.Buildings.Pylon, at, out _), $"a click at {at} says {outcome.MessageKey}");
        }
    }
}
