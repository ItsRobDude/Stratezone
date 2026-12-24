using Stratezone.Simulation;
using Stratezone.Simulation.Content;
using static SmokeTestSupport;

// The enemy's decisions in Level 1: how attacks grow, who goes to help, and what happens to lost ground.
internal static class EnemyCommandSmoke
{
    private const string Player = ContentIds.Factions.PlayerExpedition;
    private const string Enemy = ContentIds.Factions.PrivateMilitary;

    public static void Run(SmokeTestContext context)
    {
        ValidateAttacksGrow(context);
        ValidateFlank(context);
        ValidateBothTowersReturn(context);
        ValidateHelpIsSentOnlyToWin(context);
        ValidateLastStand(context);
        ValidateLostGround(context);
        ValidateNothingFreezesTheEnemy(context);
        ValidateAttacksGoOn(context);
        ValidateRebuiltPowerReachesEverything(context);
        ValidateNobodyMovesOutOfReachOfHisPower(context);
        ValidateLooksBeforeItBuilds(context);
        ValidateCornerJam(context);
        ValidateOddsMatchRealFights(context);
        ValidateLastManStaysHome(context);
        ValidateRetakeGroupIsCapped(context);
        ValidateEmergencyOrders(context);
    }

    internal static MissionRuntime Start(SmokeTestContext context, Func<EnemyDoctrineDefinition, EnemyDoctrineDefinition>? change = null, Func<MissionDefinition, MissionDefinition>? edit = null)
    {
        var mission = context.FirstLandingMission;
        if (change is not null) mission = mission with { EnemyAiProfile = mission.EnemyAiProfile with { Doctrine = change(mission.EnemyAiProfile.Doctrine!) } };
        if (edit is not null) mission = edit(mission);
        return MissionRuntimeFactory.Create(context.Catalog, mission, context.Catalog.GetMap(mission.MapId));
    }

    internal static UnitState[] Troops(RtsSimulation sim) => sim.Units.Where(unit => unit.FactionId == Enemy && !unit.IsDestroyed).ToArray();

    // Sent to help, as opposed to a guard or scout who was already there.
    private static UnitState[] Helpers(RtsSimulation sim) =>
        Troops(sim).Where(unit => unit.SquadSite is not null && unit.GuardPost is null && !unit.IsEnemyRoaming).ToArray();

    private static UnitState[] Raid(MissionRuntime runtime, string target, params string[] force)
    {
        var sim = runtime.Simulation;
        var building = sim.Buildings.Single(candidate => candidate.Position == runtime.Markers[target]);
        var raiders = force.Select((id, index) => sim.AddUnit(id, Player, building.Position + new SimVector2(-120, (index - (force.Length - 1) / 2f) * 30))).ToArray();
        foreach (var raider in raiders) sim.CommandUnitAttackBuilding(raider.EntityId, building.EntityId);
        return raiders;
    }

    private static RtsSimulation GuardedApproach(SmokeTestContext context)
    {
        var sim = Start(context).Simulation;
        for (var index = 0; index < 8; index++) sim.AddUnit(ContentIds.Units.Guardian, Player, new SimVector2(-60, -110 + index * 40));
        return sim;
    }

    private static void ValidateFlank(SmokeTestContext context)
    {
        var sim = GuardedApproach(context);
        var flanked = false;
        while (sim.ElapsedSeconds < 700 && sim.Step())
        {
            if (sim.EnemyOfficer.Losses.Response is not { } loss) continue;
            var radius = RtsSimulation.ToWorldRadius(sim.EnemyDoctrine.Adaptation.LossRadius);
            flanked |= Troops(sim).Any(unit => unit.IsEnemyAttackCommitted &&
                MathF.Abs(unit.Position.X - loss.Position.X) < 20 && MathF.Abs(unit.Position.Y - loss.Position.Y) > radius);
        }
        Assert(flanked && sim.EnemyAiTelemetry.AttackGroupsLost >= 2, "repeated losses lead to a flank around the guarded approach");
    }

    private static void ValidateAttacksGrow(SmokeTestContext context)
    {
        var sim = GuardedApproach(context);
        var profile = context.FirstLandingMission.EnemyAiProfile;
        // A flank can now reach the exposed Commander before wave five. Order him back to keep measuring.
        var commander = sim.Units.Single(unit => unit.Definition.Id == ContentIds.Units.Commander);
        sim.CommandUnitMove(commander.EntityId, new SimVector2(-480, 340));

        var sizes = new List<int>();
        var known = new HashSet<int>();
        var quietSince = 0f;
        while (sizes.Count < 5 && sim.ElapsedSeconds < 700 && sim.MissionState.Status == MissionStatus.Active)
        {
            sim.Step();
            var attackers = Troops(sim).Where(unit => unit.IsEnemyAttackCommitted).ToArray();
            var fresh = attackers.Count(unit => known.Add(unit.EntityId));
            Assert(attackers.Length <= 3, "Level 1 never sends more than three");
            if (fresh > 0)
            {
                Assert(fresh == attackers.Length, "a new group leaves only after the last one is finished");
                Assert(sizes.Count == 0 ? sim.ElapsedSeconds >= profile.FirstAttackDelaySeconds : sim.ElapsedSeconds >= quietSince + profile.Doctrine!.RegroupSeconds - 0.1f,
                    $"the enemy rests between attacks (attack at {sim.ElapsedSeconds:0} s, quiet since {quietSince:0} s)");
                sizes.Add(fresh);
            }

            if (attackers.Length > 0) quietSince = sim.ElapsedSeconds;
            if (attackers.Length > 1 && attackers.All(unit => unit.HealthRatio == 1) && attackers.Min(unit => unit.Position.X) is < 300 and > 200)
            {
                var spread = attackers.Max(left => attackers.Max(right => left.Position.DistanceTo(right.Position)));
                Assert(spread < RtsSimulation.ToWorldRadius(5), $"a group arrives together, got {spread / RtsSimulation.ContentUnitScale:0.0} m");
            }
        }

        Assert(sizes.SequenceEqual([1, 2, 2, 3, 3]), $"attacks grow as the mission says, got {string.Join(", ", sizes)}");
    }

    private static void ValidateBothTowersReturn(SmokeTestContext context)
    {
        foreach (var tower in new[] { "enemy_defense", "enemy_defense_south" })
        {
            var runtime = Start(context);
            var sim = runtime.Simulation;
            TickFor(sim, 60);
            sim.Buildings.Single(building => building.Position == runtime.Markers[tower]).ApplyDamage(9999, "debug");
            sim.Step();
            Assert(sim.EnergyWalls.Count == 0, "setup: the wall is down");
            // Two rounds: it has just paid for the well, and a tower may not use the money kept for a Pylon.
            TickFor(sim, runtime.Mission.EnemyAiProfile.RebuildCooldownSeconds * 2 + 1);
            Assert(sim.EnergyWalls.Count == 1, $"the enemy rebuilds {tower} and its wall");
        }
    }

    private static void ValidateHelpIsSentOnlyToWin(SmokeTestContext context)
    {
        // One Cadet is a fight worth taking.
        var runtime = Start(context);
        var sim = runtime.Simulation;
        TickFor(sim, 100);
        var cadet = Raid(runtime, "enemy_wall_power_pylon", ContentIds.Units.Cadet)[0];
        TickFor(sim, runtime.Mission.EnemyAiProfile.Doctrine!.ReactionSeconds - 1);
        Assert(Helpers(sim).Length == 0, "the enemy takes a moment to react");
        TickFor(sim, 3);
        Assert(Helpers(sim).Length is 1 or 2, "a raid it can beat gets help from home");
        Assert(Troops(sim).Any(unit => unit.SquadSite is null && unit.GuardPost is null && !unit.IsEnemyRoaming), "somebody stays home");
        TickFor(sim, 45);
        Assert(cadet.IsDestroyed && sim.Buildings.Any(building => building.Position == runtime.Markers["enemy_wall_power_pylon"] && !building.IsDestroyed), "the help saves the Pylon");
        Assert(Troops(sim).All(unit => unit.SquadSite is null), "the help goes home afterwards");

        // Three Guardians are not.
        runtime = Start(context);
        sim = runtime.Simulation;
        TickFor(sim, 100);
        var pylon = sim.Buildings.Single(building => building.Position == runtime.Markers["enemy_wall_power_pylon"]);
        Raid(runtime, "enemy_wall_power_pylon", ContentIds.Units.Guardian, ContentIds.Units.Guardian, ContentIds.Units.Guardian);
        var calledForTroops = false;
        while (!pylon.IsDestroyed && sim.ElapsedSeconds < 160)
        {
            sim.Step();
            calledForTroops |= sim.EnemyCallsForTroops;
            Assert(Helpers(sim).Length == 0, "nobody is sent into a fight the enemy cannot win");
        }

        Assert(pylon.IsDestroyed && calledForTroops, "an outnumbered enemy trains more troops instead");

        // A building that falls before anyone can get there is let go.
        runtime = Start(context);
        sim = runtime.Simulation;
        TickFor(sim, 100);
        pylon = sim.Buildings.Single(building => building.Position == runtime.Markers["enemy_wall_power_pylon"]);
        pylon.ApplyDamage(pylon.Health * 0.7f, "debug");
        Raid(runtime, "enemy_wall_power_pylon", ContentIds.Units.Cadet);
        while (!pylon.IsDestroyed && sim.ElapsedSeconds < 130)
        {
            sim.Step();
            Assert(Helpers(sim).Length == 0, "nobody is sent when it is already too late");
        }

        Assert(sim.EnemyDecisions.Entries.Any(entry => entry.Reason.Contains("letting it go")), "the enemy knows it is too late");
    }

    private static void ValidateLastStand(SmokeTestContext context)
    {
        foreach (var recall in new[] { EnemyRecall.Never, EnemyRecall.Home })
        {
            var runtime = Start(context, doctrine => doctrine with { RecallAttackers = recall });
            var sim = runtime.Simulation;
            while (!Troops(sim).Any(unit => unit.IsEnemyAttackCommitted) && sim.ElapsedSeconds < 150) sim.Step();
            var attacker = Troops(sim).Single(unit => unit.IsEnemyAttackCommitted);
            var guards = Troops(sim).Where(unit => unit.GuardPost is not null).ToArray();
            for (var index = 0; index < 5; index++) sim.AddUnit(ContentIds.Units.Guardian, Player, runtime.Markers["enemy_base"] + new SimVector2(-250, -80 + index * 40));
            TickFor(sim, 0.2f);
            Assert(guards.Length == 2 && Troops(sim).Where(unit => unit != attacker && !unit.IsEnemyAttackCommitted).All(unit => unit.TargetUnitEntityId is not null),
                "everyone fights for the Hub, whatever the odds");
            Assert(attacker.IsEnemyAttackCommitted == (recall == EnemyRecall.Never), "the mission decides whether attackers come back");
            Assert(sim.EnemyDecisions.Goal == EnemyGoal.Defend, "defending home is the goal");
        }
    }

    private static void ValidateLostGround(SmokeTestContext context)
    {
        var runtime = Start(context);
        var sim = runtime.Simulation;
        var profile = runtime.Mission.EnemyAiProfile;
        var site = runtime.Markers["enemy_pylon_weak_point"];
        // Somebody may be standing on the exact spot, so close by counts.
        bool Stands() => sim.Buildings.Any(building => building.FactionId == Enemy && building.Definition.Id == ContentIds.Buildings.Pylon &&
            !building.IsDestroyed && building.Position.DistanceTo(site) <= RtsSimulation.ToWorldRadius(6));
        TickFor(sim, 95);
        foreach (var unit in Troops(sim).Where(unit => unit.IsEnemyRoaming)) unit.ApplyDamage(9999, "debug");
        sim.Buildings.Single(building => building.Position == site).ApplyDamage(9999, "debug");
        var holders = Enumerable.Range(0, 2).Select(index => sim.AddUnit(ContentIds.Units.Cadet, Player, site + new SimVector2(-150, index * 40))).ToArray();
        var lostAt = sim.ElapsedSeconds;
        while (!Troops(sim).Any(unit => unit.SquadSite is not null) && sim.ElapsedSeconds < 260)
        {
            sim.Step();
            Assert(!Stands(), "nothing is rebuilt under the player's guns");
        }

        Assert(sim.ElapsedSeconds >= MathF.Max(profile.FirstAttackDelaySeconds, lostAt + profile.Doctrine!.RetakeDelaySeconds) - 0.1f, "lost ground is taken back later, not at once");
        var squad = Helpers(sim);
        Assert(squad.Length > 1 && EnemyOdds.Estimate(squad, holders, []) >= profile.Doctrine.Confidence, "the group sent to take it back is big enough to win");
        while (squad.Concat(holders).All(unit => unit.HealthRatio == 1) && sim.ElapsedSeconds < 300) sim.Step();
        var spread = squad.Max(left => squad.Max(right => left.Position.DistanceTo(right.Position)));
        Assert(spread < RtsSimulation.ToWorldRadius(3), $"the group reaches the fight together, got {spread / RtsSimulation.ContentUnitScale:0.0} m");
        TickFor(sim, 45);
        Assert(holders.All(unit => unit.IsDestroyed) && Stands(), "the enemy wins its ground back and rebuilds");
        Assert(sim.EnergyWalls.Count == 1, "and the new Pylon powers the wall again");

        // Its own man may be standing on the spot. A Pylon beside him only counts if it does the same job.
        foreach (var beaten in new[] { 1, 2, 3 })
        {
            runtime = Start(context);
            sim = runtime.Simulation;
            TickFor(sim, 95);
            foreach (var unit in Troops(sim).Where(unit => unit.IsEnemyRoaming)) unit.ApplyDamage(9999, "debug");
            sim.Buildings.Single(building => building.Position == site).ApplyDamage(9999, "debug");
            for (var index = 0; index < beaten; index++) sim.AddUnit(ContentIds.Units.Cadet, Player, site + new SimVector2(-150, index * 40));
            while (!Stands() && sim.ElapsedSeconds < 300) sim.Step();
            TickFor(sim, 1);
            Assert(Stands() && sim.EnergyWalls.Count == 1, $"the wall is back as soon as the Pylon is, after beating {beaten}");
        }

        // Somebody who will not move only makes it wait. The savings stay, or it could not pay once he has gone.
        runtime = Start(context);
        sim = runtime.Simulation;
        TickFor(sim, 95);
        sim.Buildings.Single(building => building.Position == site).ApplyDamage(9999, "debug");
        sim.AddUnit(ContentIds.Units.Rifleman, Enemy, site);
        Assert(sim.CouldEnemyBuildAt(ContentIds.Buildings.Pylon, site), "a soldier on the spot does not end the savings");
    }

    // The enemy does one thing at a time, so one group that gets nowhere must never stop the rest.
    private static void ValidateNothingFreezesTheEnemy(SmokeTestContext context)
    {
        // The player closes a ring of Pylons around his Hub.
        var runtime = Start(context);
        var sim = runtime.Simulation;
        var hub = sim.Buildings.Single(building => building.FactionId == Player && building.Definition.Id == ContentIds.Buildings.ColonyHub).Position;
        var ring = Enumerable.Range(0, 72)
            .Select(index => hub + new SimVector2(MathF.Cos(index * MathF.PI / 36), MathF.Sin(index * MathF.PI / 36)) * 330)
            .Select(at => sim.AddStartingBuilding(ContentIds.Buildings.Pylon, at, Player)).ToArray();
        Assert(!sim.IsReachableForFaction(Enemy, runtime.Markers["enemy_base"], hub), "setup: the Hub is walled in");
        TickFor(sim, 240);
        Assert(ring.Any(pylon => pylon.IsDestroyed), "attackers break a wall that is in the way");

        // A Cadet the enemy can see but never reach, next to a site it wants back.
        runtime = Start(context, doctrine => doctrine with { RetakeDelaySeconds = 5 });
        sim = runtime.Simulation;
        var site = runtime.Markers["enemy_pylon_weak_point"];
        TickFor(sim, 95);
        sim.Buildings.Single(building => building.Position == site).ApplyDamage(9999, "debug");
        var bait = sim.AddUnit(ContentIds.Units.Cadet, Player, site + new SimVector2(-200, 0));
        while (!Troops(sim).Any(unit => unit.SquadSite is not null && !unit.IsEnemyRoaming) && sim.ElapsedSeconds < 260) sim.Step();
        Assert(Helpers(sim).Length > 0, "setup: a group sets out");
        var stuck = Helpers(sim);
        var stuckAt = stuck.Select(unit => unit.Position).ToArray();
        while (Helpers(sim).Length > 0 && sim.ElapsedSeconds < 400)
        {
            for (var index = 0; index < stuck.Length; index++) stuck[index].Position = stuckAt[index];
            sim.Step();
        }

        Assert(Helpers(sim).Length == 0 && !bait.IsDestroyed, "a group that gets nowhere gives up");
        while (!Troops(sim).Any(unit => unit.IsEnemyAttackCommitted) && sim.ElapsedSeconds < 520) sim.Step();
        Assert(Troops(sim).Any(unit => unit.IsEnemyAttackCommitted), "and the enemy goes on with its next attack");

        // Five Guardians took the wall and killed everyone who saw it. The enemy remembers they are there.
        runtime = Start(context);
        sim = runtime.Simulation;
        TickFor(sim, 95);
        site = runtime.Markers["enemy_defense"];
        for (var index = 0; index < 5; index++) sim.AddUnit(ContentIds.Units.Guardian, Player, site + new SimVector2(-90, -60 + index * 30));
        TickFor(sim, 1);
        foreach (var unit in Troops(sim).Where(unit => unit.Position.DistanceTo(site) < 400)) unit.ApplyDamage(9999, "debug");
        sim.Buildings.Single(building => building.Position == site).ApplyDamage(9999, "debug");
        var limit = runtime.Mission.EnemyAiProfile.Doctrine!.ArmyLimit;
        while (sim.CountFitEnemyTroops() < limit && sim.ElapsedSeconds < 300)
        {
            sim.Step();
            Assert(!Troops(sim).Any(unit => unit.IsEnemyAttackCommitted), "nobody marches into a stronger group the enemy knows about while more troops are coming");
        }

        while (!Troops(sim).Any(unit => unit.IsEnemyAttackCommitted) && sim.ElapsedSeconds < 400) sim.Step();
        Assert(Troops(sim).Count(unit => unit.IsEnemyAttackCommitted) == runtime.Mission.EnemyAiProfile.AttackGroupSizes.Max(), "then they go as strong as the mission allows");

        // A badly hurt scout does not stand in the open for the rest of the game.
        runtime = Start(context);
        sim = runtime.Simulation;
        TickFor(sim, 60);
        var scout = Troops(sim).Single(unit => unit.IsEnemyRoaming);
        scout.ApplyDamage(scout.Health * 0.8f, "debug");
        TickFor(sim, 60);
        Assert(!scout.IsEnemyRoaming && scout.Position.DistanceTo(runtime.Markers["enemy_base"]) < RtsSimulation.ToWorldRadius(18), "a badly hurt scout goes home");
    }

    // Trouble the enemy can do nothing about must not end its attacks for the rest of the mission.
    private static void ValidateAttacksGoOn(SmokeTestContext context)
    {
        void Expect(string trouble, float within, Action<MissionRuntime> start)
        {
            var runtime = EnemyKnowledgeSmoke.Quiet(context);
            var sim = runtime.Simulation;
            TickFor(sim, 114);
            start(runtime);
            var from = sim.ElapsedSeconds;
            while (!Troops(sim).Any(unit => unit.IsEnemyAttackCommitted) && sim.ElapsedSeconds < from + within && sim.Step()) { }
            Assert(Troops(sim).Any(unit => unit.IsEnemyAttackCommitted), $"{trouble}: an attack leaves within {within} s, last said {sim.EnemyDecisions.Entries[^1].Reason}");
        }

        // It reaches the wall tower but not the guards, so they rightly stay where they are.
        Expect("a Rocket Tower wears the wall down", 180, runtime =>
        {
            var sim = runtime.Simulation;
            sim.AddStartingBuilding(ContentIds.Buildings.PowerPlant, new SimVector2(330, 200), Player);
            Assert(sim.AddStartingBuilding(ContentIds.Buildings.RocketTower, new SimVector2(350, 120), Player).IsPowered, "setup: the tower works");
        });

        // Unarmed, so nobody fights it, and no Pylon fits under it.
        Expect("a Rover is parked on a Pylon site and the Barracks is gone", 120, runtime =>
        {
            var sim = runtime.Simulation;
            var site = runtime.Markers["enemy_pylon_weak_point"];
            foreach (var building in sim.Buildings.Where(building => building.FactionId == Enemy && !building.IsDestroyed &&
                (building.Position == site || building.Definition.Id == ContentIds.Buildings.Barracks || building.Definition.ProvidesResourceExtraction)).ToArray()) building.ApplyDamage(9999, "debug");
            sim.Step();
            foreach (var unit in Troops(sim).Where(unit => unit.Position.X < 1100)) unit.ApplyDamage(9999, "debug");
            for (var index = 0; index < 4; index++) sim.AddUnit(ContentIds.Units.Rifleman, Enemy, runtime.Markers["enemy_base"] + new SimVector2(-150, -60 + index * 40));
            typeof(RtsSimulation).GetProperty(nameof(RtsSimulation.EnemyMaterials))!.SetValue(sim, 200.0f); // Enough for the Pylon, not for a Barracks.
            sim.AddUnit(ContentIds.Units.Rover, Player, site);
        });
    }

    // Moved to one side, a power building has to reach what really stands there, on the rebuild list or not.
    private static void ValidateRebuiltPowerReachesEverything(SmokeTestContext context)
    {
        var ridge = MissionRuntimeFactory.Create(context.Catalog, ContentIds.Missions.WellsAtTheRidge);
        var sim = ridge.Simulation;
        var site = ridge.Markers["enemy_base_pylon"];
        TickFor(sim, 62);
        sim.Buildings.Single(building => building.Position == site).ApplyDamage(9999, "debug");
        sim.Step();
        foreach (var unit in Troops(sim)) unit.ApplyDamage(9999, "debug");
        var tank = sim.AddUnit(ContentIds.Units.MediumTank, Player, site);
        while (sim.ElapsedSeconds < 130 && sim.Step()) tank.Position = site;
        tank.ApplyDamage(9999, "debug");
        TickFor(sim, 60);
        var dark = sim.Buildings.Where(building => building.FactionId == Enemy && !building.IsDestroyed && !building.IsPowered).Select(building => building.Definition.Id).ToArray();
        Assert(dark.Length == 0, $"a Pylon put back beside its old spot leaves nothing dark, but {string.Join(", ", dark)}");

        // The Barracks came back beside its site. The next Power Plant has to reach it there.
        var landing = EnemyKnowledgeSmoke.Quiet(context);
        sim = landing.Simulation;
        var plant = new EnemyBuildSite(ContentIds.Buildings.PowerPlant, landing.Markers["enemy_power"]);
        var aside = plant.Position + new SimVector2(-64, 64);
        Assert(sim.DoesSameJobAt(plant, aside, [plant]), "setup: that spot reaches the Barracks on its site");
        sim.Buildings.Single(building => building.FactionId == Enemy && building.Definition.Id == ContentIds.Buildings.Barracks).ApplyDamage(9999, "debug");
        sim.AddStartingBuilding(ContentIds.Buildings.Barracks, landing.Markers["enemy_barracks"] + new SimVector2(112, 0), Enemy);
        Assert(!sim.DoesSameJobAt(plant, aside, [plant]), "but not the one that stands beside it");

        // Level 2: both have moved, and the Power Plant is lost again. It comes back to its old place, too far from the Barracks.
        ridge = MissionRuntimeFactory.Create(context.Catalog, ContentIds.Missions.WellsAtTheRidge);
        sim = ridge.Simulation;
        var sites = EnemyAiMarkers.FromMission(ridge.Mission, context.Catalog).RebuildSites;
        plant = sites.First(rebuilt => rebuilt.BuildingId == ContentIds.Buildings.PowerPlant);
        var barracks = sites.First(rebuilt => rebuilt.BuildingId == ContentIds.Buildings.Barracks);
        foreach (var building in sim.Buildings.Where(building => building.Position == plant.Position || building.Position == barracks.Position).ToArray()) building.ApplyDamage(9999, "debug");
        var moved = sim.AddStartingBuilding(plant.BuildingId, plant.Position + new SimVector2(0, 64), Enemy);
        var far = sim.AddStartingBuilding(barracks.BuildingId, barracks.Position + new SimVector2(0, -112), Enemy);
        sim.Step();
        Assert(far.IsPowered, "setup: the moved Plant feeds the moved Barracks");
        moved.ApplyDamage(9999, "debug");
        sim.AddStartingBuilding(plant.BuildingId, plant.Position, Enemy);
        sim.Step();
        Assert(!far.IsPowered, "setup: from its old place it does not");
        Assert(!sim.DoesSameJobAt(barracks, far.Position, sites) && sim.DoesSameJobAt(barracks, barracks.Position + new SimVector2(0, 112), sites), "so the Barracks only moves where its power will still reach it");
    }

    // Whatever is lost comes back to its own site. So wherever one building may be moved to, it has to work with all the
    // others at home. A Pylon further down the line is no help to the one that feeds it.
    private static void ValidateNobodyMovesOutOfReachOfHisPower(SmokeTestContext context)
    {
        var offsets = new[] { 0f, 64f, -64f, 112f, -112f };
        foreach (var missionId in new[] { ContentIds.Missions.FirstLanding, ContentIds.Missions.WellsAtTheRidge })
        {
            var mission = context.Catalog.GetMission(missionId);
            var sites = EnemyAiMarkers.FromMission(mission, context.Catalog).RebuildSites;
            var moved = 0;
            foreach (var site in sites)
            foreach (var offset in offsets.SelectMany(x => offsets.Select(y => new SimVector2(x, y))))
            {
                var sim = MissionRuntimeFactory.Create(context.Catalog, missionId).Simulation;
                foreach (var missing in sites.Where(other => EnemyAiSystem.IsMissing(sim, other)).ToArray()) sim.AddStartingBuilding(missing.BuildingId, missing.Position, Enemy);
                sim.Step();
                var walls = sim.EnergyWalls.Count;
                foreach (var building in sim.Buildings.Where(building => building.FactionId == Enemy && building.Position == site.Position).ToArray()) building.ApplyDamage(9999, "debug");
                if (!sim.DoesSameJobAt(site, site.Position + offset, sites)) continue;
                sim.AddStartingBuilding(site.BuildingId, site.Position + offset, Enemy);
                sim.Step();
                var dark = sim.Buildings.Where(building => building.FactionId == Enemy && !building.IsDestroyed && !building.IsPowered).Select(building => $"{building.Definition.Id} at {building.Position}").ToArray();
                Assert(dark.Length == 0 && sim.EnergyWalls.Count == walls, $"{missionId}: {site.BuildingId} moved from {site.Position} by {offset} leaves {string.Join(", ", dark)} without power, {sim.EnergyWalls.Count} of {walls} walls");
                if (offset != default) moved++;
            }

            Assert(moved > 0, "setup: some buildings may move");
        }
    }

    // A soldier who steps up just before a rebuild round is seen first. The new building would only be shot down again.
    private static void ValidateLooksBeforeItBuilds(SmokeTestContext context)
    {
        var runtime = EnemyKnowledgeSmoke.Quiet(context);
        var sim = runtime.Simulation;
        var site = runtime.Markers["enemy_pylon_weak_point"];
        bool Stands() => sim.Buildings.Any(building => building.Position == site && !building.IsDestroyed);
        TickFor(sim, 80);
        sim.Buildings.Single(building => building.Position == site).ApplyDamage(9999, "debug");
        while (!Stands() && sim.Step()) { }
        var round = sim.ElapsedSeconds;

        runtime = EnemyKnowledgeSmoke.Quiet(context);
        sim = runtime.Simulation;
        TickFor(sim, 80);
        sim.Buildings.Single(building => building.Position == site).ApplyDamage(9999, "debug");
        while (sim.ElapsedSeconds < round - 0.06f) sim.Step();
        sim.AddUnit(ContentIds.Units.Rifleman, Player, site + new SimVector2(-285, 0));
        sim.Step();
        Assert(sim.IsGroundHeldByPlayer(site) && !Stands(), "the enemy looks at a site before it pays for it");

        // The Pylon comes back first and shows it a Guardian on the next site. That one has to wait.
        runtime = EnemyKnowledgeSmoke.Quiet(context);
        sim = runtime.Simulation;
        TickFor(sim, 95);
        var tower = runtime.Markers["enemy_defense_south"];
        foreach (var at in new[] { site, tower, runtime.Markers["enemy_extractor"] })
            sim.Buildings.FirstOrDefault(building => building.Position == at && !building.IsDestroyed)?.ApplyDamage(9999, "debug");
        foreach (var unit in Troops(sim)) unit.ApplyDamage(9999, "debug");
        sim.Step();
        var hidden = sim.AddUnit(ContentIds.Units.Guardian, Player, new SimVector2(675, 200));
        for (var until = sim.ElapsedSeconds + 90; !Stands() && sim.ElapsedSeconds < until;)
        {
            typeof(RtsSimulation).GetProperty(nameof(RtsSimulation.EnemyMaterials))!.SetValue(sim, 3000.0f);
            foreach (var unit in Troops(sim)) unit.ApplyDamage(9999, "debug");
            hidden.Position = new SimVector2(675, 200);
            Assert(!sim.IsCurrentlyObservedByFaction(Enemy, hidden.Position), "setup: nobody sees him yet");
            sim.Step();
        }

        Assert(Stands() && sim.IsCurrentlyObservedByFaction(Enemy, hidden.Position), "setup: the new Pylon sees him");
        Assert(!sim.Buildings.Any(building => building.Position == tower && !building.IsDestroyed), "nothing is built next to somebody the last building just showed it");
    }

    // Two men who meet at the same corner from opposite sides used to wait for each other forever.
    private static void ValidateCornerJam(SmokeTestContext context)
    {
        var empty = Start(context, edit: mission => mission with
        {
            EnemyStartingResources = new Dictionary<string, int>(),
            StartingEntities = mission.StartingEntities.Where(entity => entity.FactionId != Enemy || !entity.ContentId.StartsWith("unit_", StringComparison.Ordinal)).ToArray()
        }).Mission;
        var goal = new SimVector2(900, 120);
        var ids = new[] { ContentIds.Units.Cadet, ContentIds.Units.Rifleman, ContentIds.Units.Cadet, ContentIds.Units.Rifleman };
        for (var x = 1600; x <= 1700; x += 20)
        for (var y = 270; y <= 310; y += 20)
        {
            var sim = MissionRuntimeFactory.Create(context.Catalog, empty, context.Catalog.GetMap(empty.MapId)).Simulation;
            var men = ids.Select((id, index) => sim.AddUnit(id, Player, new SimVector2(x + index % 2 * 26, y + index / 2 * 26))).Take(3 + (x / 20 % 2)).ToArray();
            foreach (var man in men) sim.CommandUnitMove(man.EntityId, goal);
            TickFor(sim, 30);
            Assert(men.All(man => man.Position.DistanceTo(goal) < 120), $"nobody is left behind at the corner, group from {x},{y}");
        }
    }

    // Once nobody can be trained, a man on his own is worth more at home.
    private static void ValidateLastManStaysHome(SmokeTestContext context)
    {
        foreach (var spare in new[] { 1, 2 })
        {
            var runtime = Start(context, edit: mission => mission with
            {
                EnemyStartingResources = new Dictionary<string, int>(),
                EnemyAiProfile = mission.EnemyAiProfile with { AttackGroupSizes = [2] }
            });
            var sim = runtime.Simulation;
            sim.Buildings.Single(building => building.FactionId == Enemy && building.Definition.Id == ContentIds.Buildings.PowerPlant).ApplyDamage(9999, "debug");
            sim.Step(); // The Cadet inside it comes out first.
            foreach (var unit in Troops(sim)) unit.ApplyDamage(9999, "debug");
            for (var index = 0; index < runtime.Mission.EnemyAiProfile.Doctrine!.HomeDefenders + spare; index++)
                sim.AddUnit(ContentIds.Units.Rifleman, Enemy, runtime.Markers["enemy_base"] + new SimVector2(-150, -40 + index * 40));
            var went = 0;
            while (sim.ElapsedSeconds < 200 && sim.Step()) went = Math.Max(went, Troops(sim).Count(unit => unit.IsEnemyAttackCommitted));
            Assert(went == (spare == 1 ? 0 : 2), $"{spare} to spare and no more coming sends {(spare == 1 ? "nobody" : "both")}, not {went}");
        }
    }

    private static void ValidateRetakeGroupIsCapped(SmokeTestContext context)
    {
        var runtime = Start(context,
            doctrine => doctrine with { RetakeSize = 2, RetakeDelaySeconds = 5 },
            mission => mission with { EnemyAiProfile = mission.EnemyAiProfile with { AttackGroupSizes = [3] } });
        var sim = runtime.Simulation;
        TickFor(sim, 95);
        var site = runtime.Markers["enemy_pylon_weak_point"];
        foreach (var unit in Troops(sim).Where(unit => unit.IsEnemyRoaming)) unit.ApplyDamage(9999, "debug");
        sim.Buildings.Single(building => building.Position == site).ApplyDamage(9999, "debug");
        sim.AddUnit(ContentIds.Units.Cadet, Player, site + new SimVector2(-150, 0));
        var sent = 0;
        while (sim.ElapsedSeconds < 260 && sim.Step()) sent = Math.Max(sent, Helpers(sim).Length);
        Assert(sent is 1 or 2, $"retake_size is a limit even when attacks are bigger, sent {sent}");
    }

    // A raid on the base: troops at once, then at the emergency pace, and never with the money for a Pylon.
    private static void ValidateEmergencyOrders(SmokeTestContext context)
    {
        var runtime = Start(context);
        var sim = runtime.Simulation;
        var doctrine = runtime.Mission.EnemyAiProfile.Doctrine!;
        var pylonCost = sim.BuildingCost(ContentIds.Buildings.Pylon);
        TickFor(sim, 60);
        var raiders = Enumerable.Range(0, 6).Select(index => sim.AddUnit(ContentIds.Units.Tank, Player, runtime.Markers["enemy_base"] + new SimVector2(-330, -100 + index * 40))).ToArray();
        var from = sim.ElapsedSeconds;
        var orders = new List<float>();
        var hadOrder = false;
        var least = sim.EnemyMaterials;
        while (sim.ElapsedSeconds < from + 60 && sim.Step())
        {
            var hasOrder = sim.ProductionOrders.Any(order => order.FactionId == Enemy);
            if (hasOrder && !hadOrder) orders.Add(sim.ElapsedSeconds);
            hadOrder = hasOrder;
            if (sim.EnemyProductionOnline) least = MathF.Min(least, sim.EnemyMaterials);
        }

        Assert(orders.Count >= 2 && orders[0] <= from + 1, "an attack on the base gets troops at once");
        Assert(orders.Zip(orders.Skip(1)).All(pair => pair.Second - pair.First >= doctrine.EmergencyProductionCooldownSeconds - 0.1f), $"then one every {doctrine.EmergencyProductionCooldownSeconds} s, got {string.Join(", ", orders)}");
        Assert(doctrine.PylonReserve == 1 && least >= pylonCost, $"the money for a Pylon is never spent on troops, down to {least}");

        // Broke, and the player cuts the line that carries its income.
        runtime = Start(context, edit: mission => mission with { EnemyStartingResources = new Dictionary<string, int> { ["resource_materials"] = (int)pylonCost + 40 } });
        sim = runtime.Simulation;
        sim.Buildings.Single(building => building.Position == runtime.Markers["enemy_wall_power_pylon"]).ApplyDamage(9999, "debug");
        while (sim.ElapsedSeconds < 200 && sim.Step())
        {
            if (sim.Buildings.Any(building => building.Position == runtime.Markers["enemy_wall_power_pylon"] && !building.IsDestroyed)) break;
        }

        Assert(sim.Buildings.Any(building => building.Position == runtime.Markers["enemy_wall_power_pylon"] && building.IsPowered), "a poor enemy can still put its Pylon back");
    }

    // The estimate decides who lives, so hold it to what the combat rules really do.
    private static void ValidateOddsMatchRealFights(SmokeTestContext context)
    {
        var units = new[] { ContentIds.Units.Cadet, ContentIds.Units.Rifleman, ContentIds.Units.Guardian }.Select(context.Catalog.GetUnit).ToArray();
        UnitState[] Group(UnitDefinition unit, int count, string faction) =>
            Enumerable.Range(1, count).Select(id => new UnitState(id, unit, faction, new SimVector2(0, 0))).ToArray();
        var confidence = context.FirstLandingMission.EnemyAiProfile.Doctrine!.Confidence;
        var (sure, wrong) = (0, new List<string>());
        foreach (var ours in units)
        foreach (var theirs in units)
        for (var ourCount = 1; ourCount <= 3; ourCount++)
        for (var theirCount = 1; theirCount <= 3; theirCount++)
        {
            var odds = EnemyOdds.Estimate(Group(theirs, theirCount, Enemy), Group(ours, ourCount, Player), []);
            if (odds < confidence && odds > 1 / confidence) continue; // Too close to call.
            sure++;
            var enemyWon = RosterReport.Fight(context, ours, theirs, ourCount, theirCount) < 0;
            if (enemyWon != odds >= confidence) wrong.Add($"{theirCount} {theirs.Id} against {ourCount} {ours.Id} at {odds:0.00}");
        }

        Assert(sure > 50 && wrong.Count <= sure / 20, $"the odds call at least 95% of clear fights, wrong {wrong.Count} of {sure}: {string.Join("; ", wrong)}");
    }
}
