using Stratezone.Simulation;
using Stratezone.Simulation.Content;
using Stratezone.Simulation.Tools;
using static SmokeTestSupport;

// Kneeling, cover and the dice with a memory.
internal static class CoverSmoke
{
    private const string Player = ContentIds.Factions.PlayerExpedition;
    private const string Enemy = ContentIds.Factions.PrivateMilitary;
    private static readonly MapRegionDefinition Rock = new("rock", "low_cover", "circle", default, default, Meters(0.75f), true, true, false, ["rocks"], 0.4f);

    public static void Run(SmokeTestContext context)
    {
        ValidateCoverHasASide(context);
        ValidateGroundThatCoversAllAround(context);
        ValidatePlayerKneelsOnOrder(context);
        ValidateEnemyKneelsByItself(context);
        ValidateKneelingManStays(context);
        ValidateChancesAddUp(context);
        ValidateDiceKeepTheirPromise(context);
        ValidateWhatIgnoresCover(context);
        ValidateAMissIsNoticed(context);
        ValidateTowersMissToo(context);
        ValidateEnemyReturnsToHisCover(context);
        ValidateBlockedManKneels(context);
        ValidateSameOrdersSameBattle(context);
        ValidateEditorKeepsCover(context);
        ValidateAuthoredCover(context);
    }

    private static float Meters(float content) => RtsSimulation.ToWorldRadius(content);

    private static SimVector2 At(float x, float y) => new(Meters(x), Meters(y));

    private static RtsSimulation Field(SmokeTestContext context, params MapRegionDefinition[] regions) => Field(context, null, regions);

    private static RtsSimulation Field(SmokeTestContext context, float? kneelDelay, params MapRegionDefinition[] regions)
    {
        var map = context.WellsAtTheRidgeMap with { PlayableBounds = new(-900, 900, -600, 600), TerrainRegions = regions, HeightShapes = [], MapObjects = [] };
        // The enemy has no plans of its own here.
        var profile = EnemyAiProfileDefinition.Default with { FirstAttackDelaySeconds = 9999, FirstPatrolDelaySeconds = 9999 };
        if (kneelDelay is { } delay)
            profile = profile with { Doctrine = context.Catalog.GetEnemyDoctrine(EnemyDoctrineDefinition.BasicId) with { KneelDelaySeconds = delay } };
        var sim = new RtsSimulation(context.Catalog, 0, [], 0, enemyAiProfile: profile, map: map);
        // Both Hubs, far from the action, so the mission goes on.
        sim.AddStartingBuilding(ContentIds.Buildings.ColonyHub, new SimVector2(-750, 450));
        sim.AddStartingBuilding(ContentIds.Buildings.ColonyHub, new SimVector2(750, -450), Enemy);
        return sim;
    }

    private static void ValidateCoverHasASide(SmokeTestContext context)
    {
        var sim = Field(context, Rock);
        var soldier = sim.AddUnit(ContentIds.Units.Guardian, Player, At(-1.4f, 0)); // He never kneels.
        TickFor(sim, 0.2f);
        Assert(soldier.IsInCover, "somebody who stops beside a rock is in cover");
        AssertNear(sim.MissChance(At(4, 0), soldier, out var cover), 0.4f, "a rock between them stops its share of shots");
        Assert(cover is not null, "and he knows which rock it was");
        AssertNear(sim.MissChance(At(-1.4f, 5), soldier, out cover), 0, "from the side the rock is no help");
        Assert(cover is null, "so there is no rock to hit");
        AssertNear(sim.MissChance(At(-6, 0), soldier, out _), 0, "from behind it is no help either");

        var far = sim.AddUnit(ContentIds.Units.Guardian, Player, At(-3, 0));
        TickFor(sim, 0.2f);
        Assert(!far.IsInCover, "two meters from the rock he is not in cover");
        AssertNear(sim.MissChance(At(4, 0), far, out _), 0, "and the rock does not save him");
        AssertNear(sim.MissChance(At(-1.4f, 0), sim.AddUnit(ContentIds.Units.Rifleman, Enemy, At(4, 0)), out _), 0, "who hides behind a rock can still shoot past it");
    }

    private static void ValidateGroundThatCoversAllAround(SmokeTestContext context)
    {
        foreach (var crater in new[]
        {
            Rock with { Id = "crater", BlocksMovement = false, Radius = Meters(2) },
            Rock with { Id = "trench", Shape = "rect", BlocksMovement = false, Size = At(4, 4) }
        })
        {
            var sim = Field(context, crater);
            var soldier = sim.AddUnit(ContentIds.Units.Guardian, Player, default);
            foreach (var from in new[] { At(5, 0), At(0, -5), At(-4, 4), At(1, 0) })
                AssertNear(sim.MissChance(from, soldier, out _), 0.4f, $"a {crater.Id} covers from every side");
        }
    }

    private static readonly string[] Kneelers = [ContentIds.Units.Rifleman, ContentIds.Units.Cadet, ContentIds.Units.Commander];
    private static readonly string[] NeverKneel = [ContentIds.Units.Guardian, ContentIds.Units.Grunt, ContentIds.Units.Rover, ContentIds.Units.MediumTank];

    // Orders go through the same queue as the player's.
    private static bool Order(RtsSimulation sim, SimulationCommand order)
    {
        sim.EnqueueCommand(order);
        sim.Step();
        return sim.DrainCommandReceipts().Single().Outcome.Success;
    }

    private static void ValidatePlayerKneelsOnOrder(SmokeTestContext context)
    {
        var sim = Field(context);
        var soldiers = Kneelers.Select((id, index) => sim.AddUnit(id, Player, At(-10, index * 3))).ToArray();
        var others = NeverKneel.Select((id, index) => sim.AddUnit(id, Player, At(-18, index * 5 - 8))).ToArray();
        TickFor(sim, 10);
        Assert(soldiers.All(unit => !unit.IsKneeling), "the player's men stay up until he tells them");
        Assert(soldiers.All(unit => Order(sim, new KneelUnitCommand(unit.EntityId, true)) && unit.IsKneeling), "told to, they go down at once");
        Assert(others.All(unit => !Order(sim, new KneelUnitCommand(unit.EntityId, true)) && !unit.IsKneeling), "the Guardian, the Grunt and vehicles cannot");
        Assert(Order(sim, new KneelUnitCommand(soldiers[1].EntityId, false)) && !soldiers[1].IsKneeling, "and he can get them up again");

        var walker = soldiers[0];
        var before = walker.Position;
        Order(sim, new MoveUnitCommand(walker.EntityId, At(-6, 0)));
        Assert(!walker.IsKneeling && walker.Position != before, "sent somewhere, he gets up and goes at once");
        TickFor(sim, 6);
        Assert(walker.MoveTarget is null && !walker.IsKneeling, "and stays up where he arrives");

        Order(sim, new MoveUnitCommand(walker.EntityId, At(-12, 0)));
        Assert(Order(sim, new KneelUnitCommand(walker.EntityId, true)), "he can be told on the way");
        for (var step = 0; step < 400 && walker.MoveTarget is not null; step++)
        {
            Assert(!walker.IsKneeling, "nobody walks on his knees");
            sim.Step();
        }
        TickFor(sim, 0.1f);
        Assert(walker.IsKneeling && walker.Position.DistanceTo(At(-12, 0)) < Meters(0.5f), "then he finishes the walk and goes down there");
    }

    private static void ValidateEnemyKneelsByItself(SmokeTestContext context)
    {
        foreach (var delay in new[] { context.Catalog.GetEnemyDoctrine(EnemyDoctrineDefinition.BasicId).KneelDelaySeconds, 5.0f })
        {
            var sim = Field(context, delay);
            var soldiers = Kneelers.Select((id, index) => sim.AddUnit(id, Enemy, At(24, index * 3 - 14))).ToArray();
            var others = NeverKneel.Select((id, index) => sim.AddUnit(id, Enemy, At(30, index * 5 - 14))).ToArray();
            TickFor(sim, delay - 0.2f);
            Assert(soldiers.All(unit => !unit.IsKneeling), "no enemy kneels right away");
            TickFor(sim, 0.4f);
            Assert(soldiers.All(unit => unit.IsKneeling), $"enemies kneel once they have stood still for {delay} s");
            Assert(others.All(unit => !unit.IsKneeling), "their Guardian, Grunt and vehicles stay up");
            Assert(!Order(sim, new KneelUnitCommand(soldiers[0].EntityId, false)) && soldiers[0].IsKneeling, "the player has no say in it");
        }
    }

    // He was put there for a reason, so nothing but an order gets him to leave.
    private static void ValidateKneelingManStays(SmokeTestContext context)
    {
        var sim = Field(context);
        var post = At(0, 0);
        var (rifleman, friend, standing) = (sim.AddUnit(ContentIds.Units.Rifleman, Player, post),
            sim.AddUnit(ContentIds.Units.Rifleman, Player, At(0, 2)), sim.AddUnit(ContentIds.Units.Rifleman, Player, At(0, 4)));
        foreach (var unit in new[] { rifleman, friend }) Order(sim, new KneelUnitCommand(unit.EntityId, true));
        // A Rover has no gun and stays where it is, so it only plays the shooter.
        var sniper = sim.AddUnit(ContentIds.Units.Rover, Enemy, At(8, 0));
        rifleman.RegisterIncomingAttack(sniper.EntityId, sniper.Position);
        sim.Step();
        Assert(standing.MoveTarget is not null, "setup: a standing friend goes to help");
        sim.CommandUnitMove(standing.EntityId, At(-20, 4));
        TickFor(sim, 3);
        Assert(rifleman.Position == post && rifleman.IsKneeling, "shot from beyond his range, he stays down where he is");
        Assert(friend.Position == At(0, 2) && friend.IsKneeling, "and his kneeling friend does not run to help");
        Assert(sniper.Health == sniper.Definition.Health, "setup: nobody could reach him");

        sniper.Position = At(5, 0);
        TickFor(sim, 0.2f);
        Assert(sniper.Health < sniper.Definition.Health && rifleman.IsKneeling, "whoever comes into range gets shot from the knee");

        // An attack order for something in range is no reason to get up.
        Order(sim, new AttackUnitCommand(rifleman.EntityId, sniper.EntityId));
        TickFor(sim, 0.2f);
        Assert(rifleman.IsKneeling && rifleman.TargetUnitEntityId == sniper.EntityId, "he can aim at something else without getting up");
        sniper.RestoreHealth();
        sniper.Position = At(7, 0);
        TickFor(sim, 1);
        Assert(rifleman.IsKneeling && rifleman.Position == post && rifleman.TargetUnitEntityId is null, "if it leaves his range he lets it go");
        Assert(Order(sim, new AttackUnitCommand(rifleman.EntityId, sniper.EntityId)), "setup: he can be sent after it");
        TickFor(sim, 0.2f);
        Assert(!rifleman.IsKneeling && rifleman.Position != post, "told to attack something farther away, he gets up and goes");

        // Kneeling also calls off a chase he started on his own.
        sim.CommandUnitMove(standing.EntityId, standing.Position);
        sim.Step();
        standing.RegisterIncomingAttack(sniper.EntityId, sniper.Position);
        TickFor(sim, 0.3f);
        Assert(standing.Reaction == UnitReaction.Fight && standing.MoveTarget is not null, "setup: he goes after the shooter");
        Order(sim, new KneelUnitCommand(standing.EntityId, true));
        var stop = standing.Position;
        TickFor(sim, 1);
        Assert(standing.IsKneeling && standing.Position == stop, "told to kneel, he stops chasing");
    }

    private static void ValidateChancesAddUp(SmokeTestContext context)
    {
        var sim = Field(context, Rock);
        var open = sim.AddUnit(ContentIds.Units.Rifleman, Player, At(0, 8));
        var behind = sim.AddUnit(ContentIds.Units.Rifleman, Player, At(-1.4f, 0));
        AssertNear(sim.MissChance(At(4, 8), open, out _), 0, "standing in the open every shot hits");
        AssertNear(sim.MissChance(At(4, 0), behind, out _), 0.4f, "standing behind rocks");
        foreach (var soldier in new[] { open, behind }) sim.CommandUnitKneel(soldier.EntityId, true);
        TickFor(sim, 0.1f);
        AssertNear(sim.MissChance(At(4, 8), open, out _), 0.25f, "kneeling in the open");
        AssertNear(sim.MissChance(At(4, 0), behind, out _), 0.5f, "kneeling behind rocks, up to the limit");
    }

    // A target that cannot die, shot at thousands of times.
    private static (float Rate, int LongestMiss, int LongestHit) Shoot(SmokeTestContext context, float cover, float memory, string shooterId)
    {
        var sim = Field(context, Rock with { Cover = cover });
        sim.CombatRules = sim.CombatRules with { MissMemory = memory, MaxMissChance = 1 };
        var target = sim.AddUnit(ContentIds.Units.Guardian, Player, At(-1.4f, 0));
        var shooter = sim.AddUnit(shooterId, Enemy, At(3, 0));
        int shots = 0, misses = 0, missRun = 0, hitRun = 0, longestMiss = 0, longestHit = 0;
        while (shots < 6000)
        {
            var health = target.Health;
            sim.TryUnitAttackUnit(shooter, target);
            shooter.AttackCooldownRemaining = 0;
            shots++;
            var missed = target.Health == health;
            Assert(missed == (shooter.LastShotMiss is not null), "the shooter's record says what happened");
            Assert(!missed || shooter.LastShotMiss!.Value.CoverHit is { } point && point.DistanceTo(default) < Rock.Radius + 2, "a miss behind a rock hits the rock");
            misses += missed ? 1 : 0;
            missRun = missed ? missRun + 1 : 0;
            hitRun = missed ? 0 : hitRun + 1;
            longestMiss = Math.Max(longestMiss, missRun);
            longestHit = Math.Max(longestHit, hitRun);
            target.RestoreHealth();
        }
        return (misses / (float)shots, longestMiss, longestHit);
    }

    private static void ValidateDiceKeepTheirPromise(SmokeTestContext context)
    {
        foreach (var cover in new[] { 0.25f, 0.4f, 0.5f })
        {
            var memory = Shoot(context, cover, context.Catalog.CombatRules.MissMemory, ContentIds.Units.Rifleman);
            Assert(MathF.Abs(memory.Rate - cover) < 0.002f, $"{memory.Rate:P1} of shots missed instead of {cover:P0}");
            Assert(memory.LongestMiss is > 1 and <= 5, $"{memory.LongestMiss} misses in a row at {cover:P0}");
            Assert(memory.LongestHit <= 9, $"{memory.LongestHit} hits in a row at {cover:P0}");

            var plain = Shoot(context, cover, 0, ContentIds.Units.Rifleman);
            Assert(MathF.Abs(plain.Rate - cover) < 0.03f, $"plain dice missed {plain.Rate:P1} instead of {cover:P0}");
            Assert(plain.LongestMiss > memory.LongestMiss, "without a memory luck runs longer");
        }
        Assert(Shoot(context, 0, 0.6f, ContentIds.Units.Rifleman).Rate == 0, "in the open nothing misses");
    }

    private static void ValidateWhatIgnoresCover(SmokeTestContext context)
    {
        Assert(Shoot(context, 0.4f, 0.6f, ContentIds.Units.MediumTank).Rate == 0, "tank shells do not care about cover");
        Assert(Shoot(context, 0.4f, 0.6f, ContentIds.Units.Guardian).Rate > 0.39f, "the energy cannon does");

        var sim = Field(context, Rock);
        var rover = sim.AddUnit(ContentIds.Units.Rover, Player, At(-1.9f, 0));
        TickFor(sim, 2.5f);
        Assert(!rover.IsInCover && sim.MissChance(At(4, 0), rover, out _) == 0, "a small rock does not hide a vehicle");
    }

    private static void ValidateAMissIsNoticed(SmokeTestContext context)
    {
        // Every shot misses.
        var sim = Field(context, Rock with { Cover = 1 });
        sim.CombatRules = sim.CombatRules with { MaxMissChance = 1, MissMemory = 0 };
        var cadet = sim.AddUnit(ContentIds.Units.Cadet, Player, At(-1.4f, 0)); // He shoots 5 m.
        var rifleman = sim.AddUnit(ContentIds.Units.Rifleman, Enemy, At(4.4f, 0)); // He shoots 6 m.
        var wasMissed = false;
        for (var step = 0; step < 60 && cadet.TargetUnitEntityId is null && cadet.MoveTarget is null; step++)
        {
            sim.Step();
            wasMissed |= cadet.LastIncomingMissed;
        }
        Assert(wasMissed && cadet.Health == cadet.Definition.Health, "a miss does no harm");
        Assert(cadet.LastIncomingAttackerId == rifleman.EntityId && cadet.MoveTarget is not null, "but he knows who shot at him and goes after him");
    }

    private static void ValidateTowersMissToo(SmokeTestContext context)
    {
        foreach (var (towerId, isMissed) in new[] { (ContentIds.Buildings.GunTower, true), (ContentIds.Buildings.RocketTower, false) })
        {
            var sim = Field(context, Rock);
            sim.AddStartingBuilding(ContentIds.Buildings.PowerPlant, At(12, 0), Enemy);
            var tower = sim.AddStartingBuilding(towerId, At(4, 0), Enemy);
            Assert(tower.IsPowered, "the tower has power");
            var target = sim.AddUnit(ContentIds.Units.Guardian, Player, At(-1.4f, 0));
            var misses = 0;
            for (var step = 0; step < 20 * 60; step++)
            {
                sim.Step();
                sim.CommandUnitMove(target.EntityId, target.Position); // He holds his fire and his place.
                if (target.LastIncomingAttackerId == tower.EntityId && target.LastIncomingMissed) misses++;
                target.RestoreHealth();
            }
            Assert(misses > 0 == isMissed, $"{towerId}: {misses}");
        }
    }

    // His order cannot be carried out, so he stands still. That counts, whatever he would like to do.
    private static void ValidateBlockedManKneels(SmokeTestContext context)
    {
        var sim = Field(context);
        var rifleman = sim.AddUnit(ContentIds.Units.Rifleman, Player, At(0, 0));
        for (var index = 0; index < 36; index++)
        {
            var (sin, cos) = MathF.SinCos(index * MathF.PI / 18);
            sim.AddStartingBuilding(ContentIds.Buildings.Pylon, At(0, 0) + new SimVector2(cos, sin) * 160, Enemy);
        }

        for (var order = 0; order < 2; order++)
        {
            sim.CommandUnitMove(rifleman.EntityId, At(20, 0));
            TickFor(sim, 12.0f);
        }

        Assert(!rifleman.IsKneeling && sim.CommandUnitKneel(rifleman.EntityId, true), "setup: told to kneel again");
        TickFor(sim, 0.1f);

        Assert(rifleman.IsPathBlocked && rifleman.MoveTarget is not null, "setup: there is no way out");
        Assert(rifleman.IsKneeling, "a man who cannot get anywhere kneels where he is");
    }

    // The player's men stay where the fight left them, cover or not.
    private static void ValidateEnemyReturnsToHisCover(SmokeTestContext context)
    {
        var sim = Field(context, Rock);
        var post = At(-1.6f, 0.9f);
        var rifleman = sim.AddUnit(ContentIds.Units.Rifleman, Enemy, post);
        // Out of his range, so he has to leave the rock, but only by a step or two.
        var guardian = sim.AddUnit(ContentIds.Units.Guardian, Player, At(-1.6f, 7.9f));
        TickFor(sim, 0.2f);
        Assert(rifleman.IsInCover, "he starts in cover");
        rifleman.RegisterIncomingAttack(guardian.EntityId, guardian.Position);
        var farthest = 0.0f;
        for (var step = 0; step < 20 * 60 && (farthest < 1 || rifleman.MoveTarget is not null || rifleman.Reaction != UnitReaction.None); step++)
        {
            sim.Step();
            rifleman.RestoreHealth();
            farthest = MathF.Max(farthest, rifleman.Position.DistanceTo(post));
            if (farthest > Meters(1.0f) && !guardian.IsDestroyed) guardian.ApplyDamage(9999, "debug");
        }
        Assert(farthest < Meters(1.5f) && farthest > Meters(1.0f), $"he should have gone a short way: {farthest / Meters(1):0.0} m");
        TickFor(sim, 0.2f);
        Assert(rifleman.IsInCover, $"and be in cover again afterwards: {rifleman.Position}");
    }

    private static void ValidateSameOrdersSameBattle(SmokeTestContext context)
    {
        string Battle()
        {
            var sim = Field(context, Rock, Rock with { Id = "rock_2", Center = At(1, 4) });
            for (var index = 0; index < 8; index++)
            {
                sim.AddUnit(ContentIds.Units.Rifleman, Player, At(-3, index - 2));
                sim.AddUnit(ContentIds.Units.Cadet, Enemy, At(3, index - 2));
            }
            TickFor(sim, 12);
            return string.Join(" ", sim.Units.Select(unit => $"{unit.Position.X} {unit.Position.Y} {unit.Health} {unit.OwedMisses}"));
        }
        var first = Battle();
        Assert(first == Battle(), "the same orders give the same battle");
    }

    private static void ValidateEditorKeepsCover(SmokeTestContext context)
    {
        var source = context.WellsAtTheRidgeMap with { TerrainRegions = [Rock], HeightShapes = [], MapObjects = [] };
        var session = new MapEditorSession();
        session.Load(context.WellsAtTheRidgeMission, source);
        AssertNear(session.ApplyToMap(source).TerrainRegions.Single().Cover, 0.4f, "the editor keeps cover");
        var added = session.AddRegion("circle", At(5, 5), default, Meters(0.6f));
        AssertNear(added.Cover, 0, "a new region gives none");
        session.SetSelectedRegionType("low_cover");
        Assert(added is { BlocksMovement: true, BlocksBuilding: true, Cover: > 0.39f } && added.Tags.Contains("rocks"), "the preset makes a rock");
        session.MaxCover = context.Catalog.CombatRules.MaxMissChance;
        session.SetSelectedRegionCover(0.8f);
        AssertNear(added.Cover, session.MaxCover, "no more than validation accepts");
        session.SetSelectedRegionCover(0.3f);
        Assert(MapEditorSession.FormatTerrainRegion(added).Contains("\"cover\": 0.3,", StringComparison.Ordinal), "and saves it");
        session.DuplicateSelected();
        AssertNear(session.SelectedRegion!.Cover, 0.3f, "copies keep it");
        session.Undo();
        session.Undo();
        session.Undo();
        AssertNear(session.ApplyToMap(source).TerrainRegions.Last().Cover, 0.4f, "undo brings the old number back");
    }

    private static void ValidateAuthoredCover(SmokeTestContext context)
    {
        foreach (var map in context.Catalog.Maps.Values)
        foreach (var region in map.TerrainRegions)
            Assert(region.Tags.Contains("rocks") == region.Cover > 0, $"{map.Id}: rocks give cover and nothing else does yet ({region.Id})");
    }

    private static void AssertNear(float actual, float expected, string message) =>
        Assert(MathF.Abs(actual - expected) < 0.001f, $"{message}: {actual:0.###} instead of {expected:0.###}");
}
