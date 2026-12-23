using Stratezone.Simulation;
using Stratezone.Simulation.Content;
using static EnemyCommandSmoke;
using static SmokeTestSupport;

// How the Level 1 enemy reacts to a raid: it trains until it can win, spends nothing on the front, and calms down afterwards.
internal static class EnemyRaidSmoke
{
    private const string Player = ContentIds.Factions.PlayerExpedition;
    private const string Enemy = ContentIds.Factions.PrivateMilitary;

    public static void Run(SmokeTestContext context)
    {
        ValidateRaidBringsTroops(context);
        ValidateNobodyLeavesInTheMiddle(context);
        ValidateLookingIsNotARaid(context);
        ValidateItOnlyKnowsWhatItSaw(context);
        ValidateNothingIsBuiltUnderAGun(context);
        ValidateOtherMissionsDoNotReact(context);
    }

    // A loop that waits for something must not hang when the mission ends first.
    private static void Step(RtsSimulation sim) => Assert(sim.Step(), $"setup: the mission is over at {sim.ElapsedSeconds:0} s, {sim.MissionState.Status}");

    // Far enough out that only the wall sees them, and too tough to beat.
    private static UnitState[] Raiders(MissionRuntime runtime, int count) => Enumerable.Range(0, count)
        .Select(index => runtime.Simulation.AddUnit(ContentIds.Units.Tank, Player, runtime.Markers["enemy_defense"] + new SimVector2(-160, index * 45)))
        .ToArray();

    private static int Fighters(RtsSimulation sim) => Troops(sim).Count(unit => unit.Definition.CanAttack && unit.GuardPost is null);

    private static void ValidateRaidBringsTroops(SmokeTestContext context)
    {
        var runtime = Start(context);
        var sim = runtime.Simulation;
        var profile = runtime.Mission.EnemyAiProfile;
        var doctrine = profile.Doctrine!;
        for (var index = 0; index < 8; index++) sim.AddUnit(ContentIds.Units.Guardian, Player, new SimVector2(-60, -110 + index * 40));
        TickFor(sim, 260);
        var raiders = Raiders(runtime, 5);
        var tower = sim.Buildings.Single(building => building.Position == runtime.Markers["enemy_defense"] && !building.IsDestroyed);
        foreach (var raider in raiders) sim.CommandUnitAttackBuilding(raider.EntityId, tower.EntityId);
        // A Pylon of the front falls, away from the raiders. Later the one that powers the Barracks does too.
        void Destroy(string marker) => sim.Buildings.Single(building => building.Position == runtime.Markers[marker] && !building.IsDestroyed).ApplyDamage(9999, "debug");
        bool Stands(string marker) => sim.Buildings.Any(building => building.Position == runtime.Markers[marker] && !building.IsDestroyed);
        Destroy("enemy_wall_power_pylon");
        var from = sim.ElapsedSeconds;
        var orders = new List<(float At, string UnitId)>();
        var known = new HashSet<ProductionOrderState>(sim.ProductionOrders);
        var built = sim.Buildings.Select(building => building.EntityId).ToHashSet();
        var out_ = Troops(sim).Where(unit => unit.IsEnemyAttackCommitted).Select(unit => unit.EntityId).ToHashSet();
        var most = 0;
        var isPowerCut = false;
        while (sim.ElapsedSeconds < from + 100)
        {
            if (sim.ElapsedSeconds >= from + 30 && !isPowerCut)
            {
                Destroy("enemy_base_pylon");
                isPowerCut = true;
            }

            tower.Repair(9999); // The raid lasts as long as the test needs it to.
            Step(sim);
            foreach (var order in sim.ProductionOrders.Where(order => order.FactionId == Enemy && known.Add(order))) orders.Add((sim.ElapsedSeconds, order.UnitId));
            if (!sim.EnemyIsRaided) continue;
            most = Math.Max(most, Fighters(sim));
            Assert(sim.Buildings.Where(building => building.FactionId == Enemy && built.Add(building.EntityId)).All(building => building.Position.X > 1200),
                "during a raid the enemy builds nothing at the front");
            if (sim.EnemyIsLosingRaid)
            {
                Assert(Troops(sim).Where(unit => unit.IsEnemyAttackCommitted).All(unit => !out_.Add(unit.EntityId)), "an enemy that is losing at home sends nobody away");
            }
        }

        Assert(sim.EnemyIsRaided && Stands("enemy_base_pylon"), "the power for the Barracks comes back while the raid is still on");
        Assert(orders.Count >= 4 && orders[0].At <= from + 1, $"the first shots of a raid it would lose bring troops at once, got {string.Join(", ", orders)}");
        Assert(orders.All(order => order.UnitId == ContentIds.Units.Cadet), "it trains the quickest troops it has");
        Assert(doctrine.EmergencyProductionCooldownSeconds >= 12, "Level 1 reacts slowly enough for a first mission");
        Assert(orders.Zip(orders.Skip(1)).All(pair => pair.Second.At - pair.First.At >= doctrine.EmergencyProductionCooldownSeconds - 0.1f),
            $"one every {doctrine.EmergencyProductionCooldownSeconds} s, got {string.Join(", ", orders)}");
        Assert(most > doctrine.ArmyLimit, $"it goes past its usual army of {doctrine.ArmyLimit}, got {most}");

        // They leave. It calms down, repairs the front, and its attacks do not grow.
        foreach (var raider in raiders) raider.ApplyDamage(9999, "debug");
        TickFor(sim, doctrine.AlarmQuietSeconds + 1);
        Assert(!sim.EnemyIsRaided && !sim.EnemyIsLosingRaid, "the raid is over soon after the last shot");
        var before = Fighters(sim);
        Assert(before >= doctrine.ArmyLimit, "setup: it has more than its usual army left");
        from = sim.ElapsedSeconds;
        while (sim.ElapsedSeconds < from + 120)
        {
            Step(sim);
            Assert(Troops(sim).Count(unit => unit.IsEnemyAttackCommitted) <= profile.AttackGroupSizes.Max(), "the troops from the raid do not make attacks bigger");
            Assert(Fighters(sim) <= Math.Max(before, doctrine.ArmyLimit), "nobody is trained past the usual army once it is over");
        }

        Assert(Stands("enemy_wall_power_pylon"), "the front is repaired after the raid");
    }

    // Raiders who step back for a moment do not open the door for an attack that was due anyway.
    private static void ValidateNobodyLeavesInTheMiddle(SmokeTestContext context)
    {
        // Without guards and scouts, or one of them would hold the wall and keep the rest at home by himself.
        var runtime = Start(context, doctrine => doctrine with { ScoutDelaySeconds = 9999 },
            mission => mission with { EnemyAiProfile = mission.EnemyAiProfile with { WallGuardMarkerIds = [], FirstPatrolDelaySeconds = 9999 } });
        var sim = runtime.Simulation;
        bool IsAttacking() => Troops(sim).Any(unit => unit.IsEnemyAttackCommitted);
        TickFor(sim, 100);
        var raiders = Raiders(runtime, 3);
        var tower = sim.Buildings.Single(building => building.Position == runtime.Markers["enemy_defense"]);
        foreach (var raider in raiders) sim.CommandUnitAttackBuilding(raider.EntityId, tower.EntityId);
        while (sim.ElapsedSeconds < runtime.Mission.EnemyAiProfile.FirstAttackDelaySeconds + 5)
        {
            tower.Repair(9999);
            Step(sim);
        }

        Assert(sim.EnemyIsLosingRaid && !IsAttacking(), "setup: the first attack is due, but it is losing a raid");
        foreach (var raider in raiders) raider.Position = runtime.Markers["player_base"];
        while (sim.EnemyIsRaided)
        {
            Step(sim);
            Assert(!sim.EnemyIsRaided || !IsAttacking(), "nobody leaves while it still expects the raiders back");
        }

        var from = sim.ElapsedSeconds;
        while (!IsAttacking() && sim.ElapsedSeconds < from + 60) Step(sim);
        Assert(IsAttacking(), "the attack goes ahead once the raid is over");
    }

    private static void ValidateLookingIsNotARaid(SmokeTestContext context)
    {
        var runtime = Start(context);
        var sim = runtime.Simulation;
        TickFor(sim, 60);
        for (var index = 0; index < 9; index++) sim.AddUnit(ContentIds.Units.Cadet, Player, new SimVector2(360, -100 + index * 25));
        var wasSeen = false;
        while (sim.ElapsedSeconds < 110)
        {
            Step(sim);
            wasSeen |= sim.IsCurrentlyObservedByFaction(Enemy, new SimVector2(360, 0));
            Assert(!sim.EnemyIsRaided, "troops who only stand there are no raid");
        }

        Assert(wasSeen, "setup: the wall sees them");
        Assert(sim.Buildings.Any(building => building.FactionId == Enemy && building.Definition.Id == ContentIds.Buildings.ExtractorRefinery), "it still takes the well on time");
    }

    private static void ValidateItOnlyKnowsWhatItSaw(SmokeTestContext context)
    {
        foreach (var isSeen in new[] { false, true })
        {
            var runtime = Start(context);
            var sim = runtime.Simulation;
            TickFor(sim, 100);
            var raiders = Raiders(runtime, 3);
            var tower = sim.Buildings.Single(building => building.Position == runtime.Markers["enemy_defense"]);
            foreach (var raider in raiders) sim.CommandUnitAttackBuilding(raider.EntityId, tower.EntityId);
            while (!sim.EnemyIsLosingRaid && sim.ElapsedSeconds < 120) Step(sim);
            Assert(sim.EnemyIsLosingRaid, "setup: it is losing");

            // Two of them die. Out of its sight, it has to go on thinking they are around.
            foreach (var raider in raiders)
            {
                if (!isSeen) raider.Position = runtime.Markers["player_base"];
                raider.ApplyDamage(9999, "debug");
            }

            Assert(sim.IsCurrentlyObservedByFaction(Enemy, raiders[0].Position) == isSeen, "setup: whether anybody sees it");
            Step(sim);
            Assert(sim.EnemyIsLosingRaid != isSeen, isSeen ? "it sees them die and stops worrying" : "it does not know about a death nobody saw");
        }
    }

    // A gun tower that outranges the wall would otherwise empty its pockets, one new tower at a time.
    private static void ValidateNothingIsBuiltUnderAGun(SmokeTestContext context)
    {
        var runtime = Start(context, edit: mission => mission with { EnemyStartingResources = new Dictionary<string, int> { ["resource_materials"] = 3000 } });
        var sim = runtime.Simulation;
        var site = runtime.Markers["enemy_defense"];
        TickFor(sim, 60);
        var gun = sim.AddStartingBuilding(ContentIds.Buildings.RocketTower, site + new SimVector2(-RtsSimulation.ToWorldRadius(context.Catalog.GetBuilding(ContentIds.Buildings.RocketTower).AttackRange) + 20, 0));
        sim.AddStartingBuilding(ContentIds.Buildings.PowerPlant, gun.Position + new SimVector2(-120, 0));
        var towers = sim.Buildings.Where(building => building.Position == site).Select(building => building.EntityId).ToHashSet();
        while (sim.Buildings.Any(building => building.Position == site && !building.IsDestroyed) && sim.ElapsedSeconds < 200) Step(sim);
        Assert(sim.IsCoveredByPlayerGun(site), "setup: the gun took the tower down");

        var from = sim.ElapsedSeconds;
        while (sim.ElapsedSeconds < from + 120)
        {
            Step(sim);
            Assert(!sim.Buildings.Any(building => building.Position == site && towers.Add(building.EntityId)), "nothing is rebuilt where a gun shoots it down again");
        }

        gun.ApplyDamage(9999, "debug");
        sim.AddUnit(ContentIds.Units.Cadet, Enemy, gun.Position + new SimVector2(60, 0));
        TickFor(sim, runtime.Mission.EnemyAiProfile.RebuildCooldownSeconds * 2 + 1);
        Assert(sim.Buildings.Any(building => building.Position == site && !building.IsDestroyed), "once it has seen that the gun is gone it rebuilds");
    }

    private static void ValidateOtherMissionsDoNotReact(SmokeTestContext context)
    {
        var mission = context.WellsAtTheRidgeMission;
        var doctrine = mission.EnemyAiProfile.Doctrine!;
        Assert(doctrine.RaidMemorySeconds == 0 && doctrine.EmergencyProductionCooldownSeconds == 8, "Level 2 keeps its older enemy for now");
        var sim = MissionRuntimeFactory.Create(context.Catalog, mission, context.Catalog.GetMap(mission.MapId)).Simulation;
        var target = sim.Buildings.First(building => building.FactionId == Enemy);
        var raider = sim.AddUnit(ContentIds.Units.Tank, Player, target.Position + new SimVector2(-150, 0));
        sim.CommandUnitAttackBuilding(raider.EntityId, target.EntityId);
        TickFor(sim, 20);
        Assert(target.Health < target.Definition.Health, "setup: it is being shot");
        Assert(!sim.EnemyIsRaided && !sim.EnemyIsLosingRaid, "an enemy that remembers no raids does not react to one");
    }
}
