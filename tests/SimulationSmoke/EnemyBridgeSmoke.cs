using Stratezone.Simulation;
using static SmokeTestSupport;

internal static class EnemyBridgeSmoke
{
    private const string Enemy = ContentIds.Factions.PrivateMilitary;
    private const string Player = ContentIds.Factions.PlayerExpedition;
    private const string West = "bridge_central_isle_west";

    public static void Run(SmokeTestContext context)
    {
        PayForWorkDone(context);
        PlanForReturningWorker(context);
        ReconsiderAfterLosingWorker(context);
        LeaveOtherRoutesOpen(context);
        SecureBank(context);
        WithdrawUnderFire(context);
        ReassessIslandClaim(context);
        ReconnectKnownTarget(context);
    }

    // Make each material count. No income, one worker and the mission's ordinary claim and production timers.
    private static (MissionRuntime Run, BridgeState Bridge, UnitState Worker) Start(
        SmokeTestContext context, int materials = 1000, bool attackEarly = false)
    {
        var mission = context.WellsAtTheRidgeMission;
        mission = mission with
        {
            EnemyStartingResources = new Dictionary<string, int> { [ContentIds.Resources.Materials] = materials },
            EnemyAiProfile = mission.EnemyAiProfile with
            {
                FirstRebuildDelaySeconds = 1,
                RebuildCooldownSeconds = 5,
                FirstAttackDelaySeconds = attackEarly ? 1 : mission.EnemyAiProfile.FirstAttackDelaySeconds
            }
        };
        var run = MissionRuntimeFactory.Create(context.Catalog, mission, context.Catalog.GetMap(mission.MapId));
        var sim = run.Simulation;
        sim.ResourceWells.Single(well => well.Position == run.Markers["enemy_well"]).Remaining = 0;
        var bridge = sim.FindBridge(mission.EnemyAiProfile.CentralIslandAttackViaBridgeId)!;
        sim.DebugDamageBridge(bridge.Id, bridge.MaxHealth);
        var worker = sim.AddUnit(ContentIds.Units.Grunt, Enemy, run.Markers["enemy_barracks"] + new SimVector2(120, 0));
        return (run, bridge, worker);
    }

    private static void PlanForReturningWorker(SmokeTestContext context)
    {
        var (run, bridge, worker) = Start(context, materials: 2000);
        var sim = run.Simulation;
        TickFor(sim, 16);
        Assert(worker.RepairTargetBridgeId == bridge.Id && bridge.CurrentHealth > 0, "one Grunt is at work on the bridge");
        sim.AddUnit(ContentIds.Units.Grunt, Enemy, run.Markers["enemy_barracks"] + new SimVector2(120, 0));
        Assert(!sim.ShouldEnemyTrainGuardianRetrofitGrunt(), "the builder at the bridge will fill the second job");
        Assert(!sim.TryStartEnemyGuardianRetrofitIfReady(), "the remote builder cannot staff the retrofit from the bank");
        worker.ApplyDamage(9999, "debug");
        Assert(sim.ShouldEnemyTrainGuardianRetrofitGrunt(), "a dead builder needs replacing");
    }

    private static void PayForWorkDone(SmokeTestContext context)
    {
        var required = (int)(context.Catalog.GetBuilding(ContentIds.Buildings.ExtractorRefinery).Cost +
            context.Catalog.GetBuilding(ContentIds.Buildings.Pylon).Cost + 360);
        var (run, bridge, worker) = Start(context, required);
        var sim = run.Simulation;
        var playerBalance = sim.Materials;
        TickFor(sim, 2);
        Assert(worker.RepairTargetBridgeId == bridge.Id && bridge.CurrentHealth == 0 && sim.EnemyMaterials == required,
            "the Grunt walks to a real work point before spending");
        var steps = 0;
        while (!bridge.IsIntact && sim.ElapsedSeconds < 50 && sim.Step())
        {
            if (worker.ActiveRepair is { IsBridge: true }) steps++;
            Assert(MathF.Abs(required - sim.EnemyMaterials - bridge.CurrentHealth * 0.6f) < 0.02f,
                "only the builder pays for actual health restored");
            Assert(bridge.IsIntact == (bridge.CurrentHealth == bridge.MaxHealth), "the gap stays closed during repair");
        }
        Assert(bridge.IsIntact && Math.Abs(steps - 25 * RtsSimulation.StepsPerSecond) <= 1 &&
            sim.Materials == playerBalance, "repair takes 25 seconds and leaves player funds intact");
        Assert(sim.DrainEvents().Single(item => item.MessageKey == "sim.event.bridge_repair_complete").FactionId == Enemy,
            "only the repairing faction receives the completion event");
        TickFor(sim, 16);
        Assert(worker.RepairTargetBridgeId is null && worker.Position.DistanceTo(run.Markers["enemy_base"]) < 430,
            "the worker returns to base");
        Assert(Well(run).ExtractorEntityId is null, "reopening early does not bypass the mission claim timer");

        var (poor, broken, idle) = Start(context, required - 1);
        TickFor(poor.Simulation, 12);
        Assert(idle.RepairTargetBridgeId is null && broken.CurrentHealth == 0 && poor.Simulation.EnemyMaterials == required - 1,
            "the repair cannot eat the money needed for the Extractor and the power reserve");
    }

    private static ResourceWellState Well(MissionRuntime run) =>
        run.Simulation.ResourceWells.Single(well => well.Position == run.Markers["enemy_extractor"]);

    private static void ReconsiderAfterLosingWorker(SmokeTestContext context)
    {
        var (run, bridge, worker) = Start(context);
        var sim = run.Simulation;
        TickFor(sim, 17);
        var progress = bridge.CurrentHealth;
        Assert(progress > 0 && !bridge.IsIntact, "a worker is partway through the job");
        worker.ApplyDamage(9999, "debug");
        TickFor(sim, 4);
        Assert(bridge.CurrentHealth == progress && !bridge.IsIntact, "the dead worker makes no further progress");
        var replacement = sim.AddUnit(ContentIds.Units.Grunt, Enemy, run.Markers["enemy_rally"]);
        TickFor(sim, 32);
        Assert(bridge.IsIntact && replacement.RepairTargetBridgeId is null && MathF.Abs(sim.EnemyMaterials - 640) < 0.02f,
            "a replacement finishes the same repair without paying twice");
    }

    private static void LeaveOtherRoutesOpen(SmokeTestContext context)
    {
        foreach (var reason in new[] { "claimed", "dry", "low return" })
        {
            var (run, bridge, worker) = Start(context);
            var sim = run.Simulation;
            if (reason == "claimed") sim.AddStartingBuilding(ContentIds.Buildings.ExtractorRefinery, Well(run).Position, Player);
            else Well(run).Remaining = reason == "dry" ? 0 : 500;
            TickFor(sim, 12);
            Assert(worker.RepairTargetBridgeId is null && bridge.CurrentHealth == 0 && sim.EnemyMaterials == 1000,
                $"the enemy saves its materials when it can go around and the island well is {reason}");
        }
    }

    private static void SecureBank(SmokeTestContext context)
    {
        var (run, bridge, worker) = Start(context, attackEarly: true);
        var sim = run.Simulation;
        var defender = sim.AddUnit(ContentIds.Units.Cadet, Player, bridge.Center + new SimVector2(95, -125));
        TickFor(sim, 1.1f);
        Assert(worker.RepairTargetBridgeId is null && EnemyCommandSmoke.Troops(sim).Any(unit => unit.SquadSite is not null),
            "spare troops go first against a beatable defender");
        TickFor(sim, 65);
        Assert(defender.IsDestroyed && bridge.IsIntact && !worker.IsDestroyed, "the bank is cleared and the crossing repaired");
    }

    private static void WithdrawUnderFire(SmokeTestContext context)
    {
        var (run, bridge, worker) = Start(context);
        var sim = run.Simulation;
        TickFor(sim, 16);
        var progress = bridge.CurrentHealth;
        Assert(progress > 0 && !bridge.IsIntact, "the repair has begun");
        sim.AddUnit(ContentIds.Units.MediumTank, Player, worker.Position + new SimVector2(140, -120));
        TickFor(sim, 2);
        Assert(bridge.CurrentHealth == progress && worker.RepairTargetBridgeId is null,
            "the enemy abandons an exposed work point without free repair progress");
    }

    private static void ReassessIslandClaim(SmokeTestContext context)
    {
        var (run, bridge, worker) = Start(context);
        var sim = run.Simulation;
        TickFor(sim, 16);
        var progress = bridge.CurrentHealth;
        var balance = sim.EnemyMaterials;
        var claim = sim.AddStartingBuilding(ContentIds.Buildings.ExtractorRefinery, Well(run).Position, Player);
        TickFor(sim, 14);
        Assert(progress > 0 && bridge.CurrentHealth == progress && balance == sim.EnemyMaterials &&
            worker.RepairTargetBridgeId is null, "a player claim and an open flank remove the reason for continuing");
        claim.ApplyDamage(9999, "debug");
        TickFor(sim, 45);
        Assert(bridge.IsIntact && MathF.Abs(sim.EnemyMaterials - 640) < 0.02f, "a later round sees the opportunity again");
    }

    private static void ReconnectKnownTarget(SmokeTestContext context)
    {
        var (run, bridge, worker) = Start(context);
        var sim = run.Simulation;
        sim.AddStartingBuilding(ContentIds.Buildings.ExtractorRefinery, Well(run).Position, Player);
        var west = sim.FindBridge(West)!;
        sim.DebugDamageBridge(west.Id, west.MaxHealth);
        bool CanReach() => sim.IsReachableForFaction(Enemy, run.Markers["enemy_base"], Well(run).Position);
        Assert(!CanReach(), "with both bridges down the known enemy-held island is cut off");
        TickFor(sim, 2);
        Assert(worker.RepairTargetBridgeId == bridge.Id && !CanReach() && !west.IsIntact,
            "weighing a military crossing does not change the live map");
        TickFor(sim, 44);
        Assert(bridge.IsIntact && !west.IsIntact && CanReach(), "the enemy opens the useful crossing and leaves the other down");
    }
}
