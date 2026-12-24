using Stratezone.Simulation;
using static SmokeTestSupport;

// The enemy plays with what it has seen: no hidden targets, no chasing through the dark, no reading the player's health.
internal static class EnemyKnowledgeSmoke
{
    private const string Player = ContentIds.Factions.PlayerExpedition;
    private const string Enemy = ContentIds.Factions.PrivateMilitary;

    public static void Run(SmokeTestContext context)
    {
        ValidateTargetsAreSeenFirst(context);
        Assert(context.Catalog.Units.Values.Select(unit => unit.AttackCooldown).Concat(context.Catalog.Buildings.Values.Select(building => building.AttackCooldown)).Max() < RtsSimulation.ShotGivesAwaySeconds,
            "somebody who keeps shooting is never lost between two shots");
        ValidateNobodyIsChasedThroughTheDark(context);
        ValidateMemoryIsASnapshot(context);
        ValidateGroundInSightStaysHeld(context);
        ValidateGuardsLeaveATowerTheyCannotBeat(context);
        ValidateGuardsFollowNobodyUnderATower(context);
        ValidateUnseenWallTowerIsNoTarget(context);
        ValidateNobodyWalksAroundWhatHeHasNotSeen(context, buildDuringMarch: false);
        ValidateNobodyWalksAroundWhatHeHasNotSeen(context, buildDuringMarch: true);
        ValidateAlarmForgetsAShooterWhoGotAway(context);
        ValidateScoutSettlesDown(context);
    }

    // Only his Commander, so nothing of the player's gets in the way.
    internal static MissionRuntime Quiet(SmokeTestContext context) => EnemyCommandSmoke.Start(context, edit: mission => mission with
    {
        StartingEntities = mission.StartingEntities.Where(entity =>
            entity.FactionId != Player || !entity.ContentId.StartsWith("unit_", StringComparison.Ordinal) || entity.ContentId == ContentIds.Units.Commander).ToArray()
    });

    private static void ValidateTargetsAreSeenFirst(SmokeTestContext context)
    {
        var attacked = 0;
        foreach (var at in new SimVector2[] { new(250, 60), new(300, -200), new(200, 200), new(400, -300) })
        foreach (var knowsTheRing in new[] { false, true })
        {
            var sim = Quiet(context).Simulation;
            var hub = sim.Buildings.Single(building => building.FactionId == Player && building.Definition.Id == ContentIds.Buildings.ColonyHub);
            for (var index = 0; index < 72; index++)
            {
                var (sin, cos) = MathF.SinCos(index * MathF.PI / 36);
                sim.AddStartingBuilding(ContentIds.Buildings.Pylon, hub.Position + new SimVector2(cos, sin) * 330, Player);
            }

            // Closer than the ring, but nobody has been there.
            sim.AddStartingBuilding(ContentIds.Buildings.Pylon, at, Player);
            if (knowsTheRing)
            {
                var scouts = Enumerable.Range(0, 12).Select(index => MathF.SinCos(index * MathF.PI / 6))
                    .Select(turn => sim.AddUnit(ContentIds.Units.Grunt, Enemy, hub.Position + new SimVector2(turn.Cos, turn.Sin) * 270)).ToArray();
                sim.Step();
                foreach (var scout in scouts) scout.ApplyDamage(9999, "debug");
                Assert(!sim.IsVisibleToFaction(Enemy, at), "setup: it has seen the ring but not the Pylon in front");
            }

            while (sim.ElapsedSeconds < 200 && sim.Step())
            {
                foreach (var attacker in EnemyCommandSmoke.Troops(sim).Where(unit => unit.IsEnemyAttackCommitted && unit.TargetBuildingEntityId is not null))
                {
                    var target = sim.Buildings.Single(building => building.EntityId == attacker.TargetBuildingEntityId);
                    Assert(sim.IsVisibleToFaction(Enemy, target.Position), $"attackers only aim at buildings they have seen, not {target.Definition.Id} at {target.Position}");
                }
            }

            if (sim.Buildings.Any(building => building.FactionId == Player && building.Health < building.Definition.Health)) attacked++;
        }

        Assert(attacked == 8, $"a ring is attacked once they walk up to it, whether they knew about it or not, {attacked} of 8");
    }

    private static void ValidateNobodyIsChasedThroughTheDark(SmokeTestContext context)
    {
        var runtime = Quiet(context);
        var sim = runtime.Simulation;
        TickFor(sim, 100);
        var site = runtime.Markers["enemy_pylon_weak_point"];
        var raider = sim.AddUnit(ContentIds.Units.Cadet, Player, site + new SimVector2(-120, 0));
        sim.CommandUnitAttackBuilding(raider.EntityId, sim.Buildings.Single(building => building.Position == site).EntityId);
        float? hiddenAt = null;
        var quiet = 0;
        for (var step = 0; step < 20 * 60 && !raider.IsDestroyed && sim.Step(); step++)
        {
            var squad = EnemyCommandSmoke.Troops(sim).Where(unit => unit.SquadSite is not null).ToArray();
            var chaser = squad.FirstOrDefault(unit => unit.TargetUnitEntityId == raider.EntityId);
            if (hiddenAt is { } since && sim.ElapsedSeconds > since + RtsSimulation.ShotGivesAwaySeconds + 0.1f)
            {
                quiet++;
                Assert(chaser is null, "nobody follows a raider they have lost sight of");
                if (quiet == 20) break;
            }

            // He has done his shooting. Now he stays just out of sight, but near enough to run after.
            chaser ??= hiddenAt is null ? null : squad.MinBy(unit => unit.Position.DistanceTo(raider.Position));
            if (chaser is null) continue;
            var hidden = Enumerable.Range(0, 48).Select(index => MathF.SinCos(index * MathF.PI / 24))
                .Select(turn => chaser.Position + new SimVector2(turn.Cos, turn.Sin) * RtsSimulation.ToWorldRadius(8.9f))
                .Where(at => !sim.IsCurrentlyObservedByFaction(Enemy, at)).ToArray();
            if (hidden.Length == 0) { if (hiddenAt is null) continue; else break; }
            hiddenAt ??= sim.ElapsedSeconds;
            raider.Position = hidden.MinBy(at => at.DistanceTo(raider.Position));
            sim.CommandUnitMove(raider.EntityId, raider.Position);
        }

        Assert(quiet == 20, $"setup: a helper loses sight of the raider he was after, hidden at {hiddenAt}, {quiet} quiet steps");
    }
    private static void ValidateMemoryIsASnapshot(SmokeTestContext context)
    {
        var runtime = Quiet(context);
        var sim = runtime.Simulation;
        TickFor(sim, 95);
        var site = runtime.Markers["enemy_defense"];
        var raiders = Enumerable.Range(0, 3).Select(index => sim.AddUnit(ContentIds.Units.Guardian, Player, site + new SimVector2(-90, -30 + index * 30))).ToArray();
        TickFor(sim, 0.5f);
        foreach (var unit in EnemyCommandSmoke.Troops(sim).Where(unit => unit.Position.DistanceTo(site) < 400)) unit.ApplyDamage(9999, "debug");
        foreach (var tower in sim.Buildings.Where(building => building.FactionId == Enemy && building.Position.DistanceTo(site) < 300)) tower.ApplyDamage(9999, "debug");
        sim.Step();
        Assert(!sim.IsCurrentlyObservedByFaction(Enemy, site) && sim.IsGroundHeldByPlayer(site), "setup: it remembers raiders it can no longer see");

        var remembered = sim.KnownThreatAt(site).Sum(raider => raider.Health);
        Assert(sim.KnownThreatAt(site).Length == 3 && remembered > 0, "setup: it remembers all three");
        foreach (var raider in raiders) raider.ApplyDamage(60, "debug");
        sim.Step();
        Assert(sim.KnownThreatAt(site).Sum(raider => raider.Health) == remembered, "it does not know they have been hurt since");
        raiders[0].ApplyDamage(9999, "debug");
        sim.Step();
        Assert(sim.KnownThreatAt(site).Length == 3, "or that one has died");

        // Seen somewhere else, so he is not at the site any more.
        raiders[1].Position = runtime.Markers["enemy_base"] + new SimVector2(-200, 0);
        sim.Step();
        Assert(sim.KnownThreatAt(site).Length == 2, "a raider seen somewhere else is struck off");
        sim.AddUnit(ContentIds.Units.Rifleman, Enemy, site + new SimVector2(60, 0));
        raiders[2].Position = new SimVector2(-200, 90);
        sim.Step();
        Assert(!sim.IsGroundHeldByPlayer(site), "and one look at the empty site settles it");
    }

    private static void ValidateGroundInSightStaysHeld(SmokeTestContext context)
    {
        var runtime = Quiet(context);
        var sim = runtime.Simulation;
        TickFor(sim, 60);
        var site = runtime.Markers["enemy_barracks"];
        sim.Buildings.Single(building => building.Position == site).ApplyDamage(9999, "debug");
        sim.Step();
        foreach (var unit in EnemyCommandSmoke.Troops(sim)) unit.ApplyDamage(9999, "debug");
        var post = site + new SimVector2(-110, 0);
        for (var index = 0; index < 3; index++) sim.AddUnit(ContentIds.Units.Rifleman, Player, post + new SimVector2(0, -40 + index * 40));
        sim.Step();
        Assert(sim.IsCurrentlyObservedByFaction(Enemy, post), "setup: the Hub can see them");
        for (var step = 0; step < 20 * 40 && sim.Step(); step++)
        {
            Assert(sim.IsGroundHeldByPlayer(site), "with nobody left it still counts the soldiers it can see");
        }
    }

    // The wall's guards do not stand under a tower until they are dead, and do not run from one that cannot hit them.
    private static void ValidateGuardsLeaveATowerTheyCannotBeat(SmokeTestContext context)
    {
        (RtsSimulation Sim, UnitState[] Guards, BuildingState Tower) Under(string towerId, float x, float health = 1)
        {
            var sim = Quiet(context).Simulation;
            while (sim.Units.Count(unit => unit.GuardPost is { } post && unit.Position.DistanceTo(post) < 30) < 2 && sim.ElapsedSeconds < 200) sim.Step();
            var guards = sim.Units.Where(unit => unit.GuardPost is not null).ToArray();
            Assert(guards.Length == 2, "setup: both posts are filled");
            sim.AddStartingBuilding(ContentIds.Buildings.PowerPlant, new SimVector2(330, 162), Player);
            var tower = sim.AddStartingBuilding(towerId, new SimVector2(x, 62), Player);
            tower.ApplyDamage(tower.Health * (1 - health), "debug");
            Assert(tower.IsPowered, "setup: the tower has power");
            return (sim, guards, tower);
        }

        bool Covers(BuildingState tower, SimVector2 point) =>
            tower.Footprint.DistanceTo(point) <= RtsSimulation.ToWorldRadius(tower.Definition.AttackRange);

        foreach (var (towerId, losses) in new[] { (ContentIds.Buildings.GunTower, 0), (ContentIds.Buildings.RocketTower, 1) })
        {
            var (sim, guards, tower) = Under(towerId, 420);
            TickFor(sim, 20);
            // One rocket kills a Rifleman, so the first one cannot be helped.
            Assert(guards.Count(guard => guard.IsDestroyed) <= losses, $"the guards get out from under a {towerId}, lost {guards.Count(guard => guard.IsDestroyed)}");
            Assert(guards.All(guard => guard.IsDestroyed || !Covers(tower, guard.Position)), $"and stay out of its range ({towerId})");
            Assert(EnemyCommandSmoke.Troops(sim).All(unit => unit.GuardPost is null), "nobody is sent to an empty post under a tower");
            tower.ApplyDamage(9999, "debug");
            while (EnemyCommandSmoke.Troops(sim).All(unit => unit.GuardPost is null) && sim.ElapsedSeconds < 330) sim.Step();
            Assert(EnemyCommandSmoke.Troops(sim).Any(unit => unit.GuardPost is not null), "once the tower is gone the posts are filled again");
        }

        var (far, holding, _) = Under(ContentIds.Buildings.RocketTower, 350);
        TickFor(far, 15);
        Assert(holding.All(guard => !guard.IsDestroyed && guard.GuardPost is { } post && guard.Position.DistanceTo(post) < 50), "a tower that only reaches the wall does not move them");

        var (weak, fighting, wreck) = Under(ContentIds.Buildings.GunTower, 420, health: 0.05f);
        TickFor(weak, 20);
        Assert(wreck.IsDestroyed && fighting.Any(guard => !guard.IsDestroyed), "a tower they can beat is attacked");
    }

    // A Guardian in front of the tower used to draw them in, and both died.
    private static void ValidateGuardsFollowNobodyUnderATower(SmokeTestContext context)
    {
        var sim = Quiet(context).Simulation;
        while (sim.Units.Count(unit => unit.GuardPost is { } post && unit.Position.DistanceTo(post) < 30) < 2 && sim.ElapsedSeconds < 200) sim.Step();
        var guards = sim.Units.Where(unit => unit.GuardPost is not null).ToArray();
        Assert(guards.Length == 2, "setup: both posts are filled");
        sim.AddStartingBuilding(ContentIds.Buildings.PowerPlant, new SimVector2(330, 162), Player);
        sim.AddStartingBuilding(ContentIds.Buildings.GunTower, new SimVector2(420, 62), Player);
        sim.AddUnit(ContentIds.Units.Guardian, Player, new SimVector2(368, 62));
        TickFor(sim, 20);
        Assert(guards.All(guard => !guard.IsDestroyed), $"the guards leave the tower alone even with a soldier in front of it, lost {guards.Count(guard => guard.IsDestroyed)}");
    }

    // It has seen one end of the player's wall. The other end is nearer, but nobody has been there.
    private static void ValidateUnseenWallTowerIsNoTarget(SmokeTestContext context)
    {
        var sim = Quiet(context).Simulation;
        TickFor(sim, 5);
        sim.AddStartingBuilding(ContentIds.Buildings.PowerPlant, new SimVector2(-32, -80), Player);
        sim.AddStartingBuilding(ContentIds.Buildings.Pylon, new SimVector2(160, 10), Player);
        var seen = sim.AddStartingBuilding(ContentIds.Buildings.DefenseTower, new SimVector2(289, -77), Player);
        var unseen = sim.AddStartingBuilding(ContentIds.Buildings.DefenseTower, new SimVector2(287, 120), Player);
        sim.Step();
        Assert(sim.EnergyWalls.Any(wall => wall.StartAnchorEntityId == unseen.EntityId || wall.EndAnchorEntityId == unseen.EntityId), "setup: the two towers make a wall");
        Assert(sim.IsVisibleToFaction(Enemy, seen.Position) && !sim.IsVisibleToFaction(Enemy, unseen.Position), "setup: it has seen one of them");
        var steps = 0;
        while (sim.ElapsedSeconds < 220 && sim.Step())
        {
            if (sim.IsVisibleToFaction(Enemy, unseen.Position)) break;
            steps += EnemyCommandSmoke.Troops(sim).Count(unit => unit.IsEnemyAttackCommitted);
            Assert(EnemyCommandSmoke.Troops(sim).All(unit => unit.TargetBuildingEntityId != unseen.EntityId), "nobody aims at a wall tower the enemy has never seen");
        }

        Assert(steps > 0, "setup: attackers were on their way before the second tower was found");
    }

    // The same attack twice, once with a row of buildings across the road that nobody has seen.
    // Until somebody has, both have to look exactly the same.
    private static void ValidateNobodyWalksAroundWhatHeHasNotSeen(SmokeTestContext context, bool buildDuringMarch)
    {
        var open = Quiet(context).Simulation;
        var closed = Quiet(context).Simulation;
        var row = Enumerable.Range(0, 19).Select(index => new SimVector2(130, -250 + index * 28)).ToArray();
        void BlockRoad()
        {
            foreach (var at in row) closed.AddStartingBuilding(ContentIds.Buildings.Pylon, at, Player);
        }
        if (!buildDuringMarch) BlockRoad();
        var hub = closed.Buildings.Single(building => building.FactionId == Player && building.Definition.Id == ContentIds.Buildings.ColonyHub);
        var marched = 0;
        while (closed.ElapsedSeconds < 300 && !row.Any(at => closed.IsVisibleToFaction(Enemy, at)))
        {
            open.Step();
            closed.Step();
            if (row.Any(at => closed.IsVisibleToFaction(Enemy, at))) break;
            var left = EnemyCommandSmoke.Troops(open);
            var right = EnemyCommandSmoke.Troops(closed);
            marched += right.Count(unit => unit.IsEnemyAttackCommitted);
            if (buildDuringMarch && marched == 1) BlockRoad();
            Assert(left.Select(unit => unit.Position).SequenceEqual(right.Select(unit => unit.Position)),
                $"at {closed.ElapsedSeconds:0.0} s the enemy moves differently because of buildings it has never seen");
            Assert(left.Zip(right).All(pair =>
                pair.First.PathWaypoints.SequenceEqual(pair.Second.PathWaypoints)),
                $"at {closed.ElapsedSeconds:0.0} s an unseen obstacle has changed the planned route");
        }

        Assert(marched > 0, "setup: attackers walked towards the row before they saw it");
        Assert(closed.ElapsedSeconds < 300, "setup: they found it");

        // And then they get past it, or shoot their way through.
        while (closed.ElapsedSeconds < 300 && closed.Step() && closed.Buildings.All(building => building.FactionId != Player || building.Health >= building.Definition.Health)) { }
        Assert(closed.Buildings.Any(building => building.FactionId == Player && building.Health < building.Definition.Health), $"finding something in the way does not stop them, the Hub is at {hub.Position}");
    }

    // The alarm lasts 8 seconds. Whoever raised it is only known for as long as his last shot gives him away.
    private static void ValidateAlarmForgetsAShooterWhoGotAway(SmokeTestContext context)
    {
        var runtime = Quiet(context);
        var sim = runtime.Simulation;
        TickFor(sim, 60);
        var pylon = sim.Buildings.Single(building => building.Position == runtime.Markers["enemy_pylon_weak_point"]);
        foreach (var unit in EnemyCommandSmoke.Troops(sim)) unit.ApplyDamage(9999, "debug"); // Nobody to send, so it can only wait and train.
        var raider = sim.AddUnit(ContentIds.Units.Cadet, Player, pylon.Position + new SimVector2(-100, 0));
        sim.CommandUnitAttackBuilding(raider.EntityId, pylon.EntityId);
        var health = pylon.Health;
        while (pylon.Health == health && sim.ElapsedSeconds < 70) sim.Step();
        Assert(pylon.Health < health, "setup: the Pylon is hit");
        var hitAt = sim.ElapsedSeconds;
        var hiding = new SimVector2(-200, 90);
        raider.Position = hiding;
        sim.CommandUnitMove(raider.EntityId, hiding);
        var called = false;
        while (sim.ElapsedSeconds < hitAt + 7.5f)
        {
            sim.Step();
            Assert(!sim.IsCurrentlyObservedByFaction(Enemy, raider.Position), "setup: he is out of sight");
            if (sim.ElapsedSeconds <= hitAt + RtsSimulation.ShotGivesAwaySeconds) called |= sim.EnemyCallsForTroops;
            else if (sim.ElapsedSeconds > hitAt + RtsSimulation.ShotGivesAwaySeconds + 0.15f) Assert(!sim.EnemyCallsForTroops, "nobody trains troops against a raider who is gone");
        }

        Assert(called, "setup: it called for troops while it knew about him");
    }

    // At the end of his walk he waits. He used to look for the same route 20 times a second.
    private static void ValidateScoutSettlesDown(SmokeTestContext context)
    {
        var sim = Quiet(context).Simulation;
        TickFor(sim, 55);
        Assert(EnemyCommandSmoke.Troops(sim).Any(unit => unit.IsEnemyRoaming && unit.MoveTarget is null), "setup: a scout has arrived");
        var searches = sim.DebugPathRequestCount;
        TickFor(sim, 5);
        Assert(sim.DebugPathRequestCount - searches <= 2, $"a scout who has arrived does not look for a route on every step, {sim.DebugPathRequestCount - searches} in 5 s");
    }
}
