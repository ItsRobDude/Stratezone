using Stratezone.Simulation;
using Stratezone.Simulation.Content;
using static SmokeTestSupport;
using Buildings = Stratezone.Simulation.ContentIds.Buildings;
using Units = Stratezone.Simulation.ContentIds.Units;

internal static class EnemyAdaptationSmoke
{
    private const string Player = ContentIds.Factions.PlayerExpedition;
    private const string Enemy = ContentIds.Factions.PrivateMilitary;

    public static void Run(SmokeTestContext context)
    {
        TowerResponse(context);
        HiddenSupply(context);
        RedundantSupply(context);
        GroupLosses(context);
        ArmorSight(context);
        MemoryWindow(context);
        GuardianResponse(context);
        ForcedCrossing(context);
    }

    // A defended approach to a Hub, with the exposed end of its power line off to one side.
    // Dispatch on demand through the ordinary pressure order so the tests can vary just the learning settings.
    private sealed record Battle(RtsSimulation Sim, BuildingState Hub, BuildingState Tower, BuildingState Link, BuildingState Plant);

    private static Battle Start(SmokeTestContext context, EnemyAdaptationSettings settings, bool scoutSupply = true,
        bool guardians = false)
    {
        var mission = guardians ? context.WellsAtTheRidgeMission : context.FirstLandingMission;
        var profile = mission.EnemyAiProfile with
        {
            FirstAttackDelaySeconds = 9999,
            FirstRebuildDelaySeconds = 9999,
            FirstPatrolDelaySeconds = 9999,
            Doctrine = mission.EnemyAiProfile.Doctrine! with
            {
                Adaptation = settings, RegroupSeconds = 1, ScoutDelaySeconds = 9999,
                AttackFocus = [Buildings.ColonyHub], AttackTargets = [[Buildings.ColonyHub]],
                TroopMix = new Dictionary<string, float> { [Units.Rifleman] = 1 }
            }
        };
        var sim = new RtsSimulation(context.Catalog, 1000, [], 2000,
            EnemyAiMarkers.FirstLanding with { RebuildSites = [] }, profile, mission.AvailableUnitIds);
        sim.AddStartingBuilding(Buildings.ColonyHub, EnemyAiMarkers.FirstLanding.HubPosition, Enemy);
        sim.AddStartingBuilding(Buildings.PowerPlant, new SimVector2(500, -220), Enemy);
        sim.AddStartingBuilding(Buildings.Barracks, new SimVector2(650, -90), Enemy);
        var hub = sim.AddStartingBuilding(Buildings.ColonyHub, new SimVector2(-480, 0));
        var plant = sim.AddStartingBuilding(Buildings.PowerPlant, new SimVector2(-490, 250));
        var link = sim.AddStartingBuilding(Buildings.Pylon, new SimVector2(-270, 320));
        sim.AddStartingBuilding(Buildings.Pylon, new SimVector2(0, 132));
        var tower = sim.AddStartingBuilding(Buildings.RocketTower, default);
        void Scout(SimVector2 location) => sim.AddUnit(Units.Grunt, Enemy, location).ApplyDamage(9999, "debug");
        Scout(hub.Position);
        Scout(tower.Position);
        if (scoutSupply)
        {
            Scout(plant.Position);
            Scout(link.Position);
            Scout(new SimVector2(0, 132));
        }
        sim.AddUnit(Units.Rifleman, Enemy, new SimVector2(730, 290));
        Assert(tower.IsPowered && sim.IsExploredByFaction(Enemy, tower.Position), "setup: a known, working tower");
        return new Battle(sim, hub, tower, link, plant);
    }

    private static UnitState Send(Battle battle)
    {
        var sim = battle.Sim;
        sim.AddUnit(Units.Cadet, Enemy, new SimVector2(420, 0));
        Assert(sim.CommitMissionTriggerEnemyPressure(1) == 1, "one attacker available after keeping a defender");
        sim.Step();
        return sim.Units.Single(unit => unit.IsEnemyAttackCommitted && !unit.IsDestroyed);
    }

    private static void LoseToTower(Battle battle)
    {
        var sim = battle.Sim;
        var soldier = Send(battle);
        var until = sim.ElapsedSeconds + 30;
        Assert(soldier.TargetBuildingEntityId == battle.Hub.EntityId, "the usual target before learning is the Hub");
        while (!soldier.IsDestroyed && sim.ElapsedSeconds < until && sim.Step()) { }
        Assert(soldier.KilledBy == battle.Tower.EntityId, "a live tower shot killed the attacker");
        Assert(sim.CommitMissionTriggerEnemyPressure(1) == 0, "learning never skips the regroup delay");
        TickFor(sim, 1.1f);
    }

    private static void TowerResponse(SmokeTestContext context)
    {
        var settings = context.FirstLandingMission.EnemyAiProfile.Doctrine!.Adaptation;
        var battle = Start(context, settings);
        var sim = battle.Sim;
        LoseToTower(battle);
        Assert(sim.EnemyOfficer.Losses.Response is null, "the opening enemy needs a repeated loss");
        LoseToTower(battle);
        var attacker = Send(battle);
        Assert(attacker.TargetBuildingEntityId == battle.Link.EntityId, "the next group aims at the exposed feeder");
        Assert(sim.EnemyDecisions.Entries.Any(entry => entry.Reason.Contains($"target {Buildings.Pylon} #{battle.Link.EntityId}")),
            "the officer's debug log explains the change of objective");
        Assert(sim.SelectEnemyProductionUnit(false)?.Id == Units.Rifleman, "First Landing keeps its normal training mix");
        var until = sim.ElapsedSeconds + 30;
        while (battle.Link.Health == battle.Link.Definition.Health && sim.ElapsedSeconds < until && sim.Step()) { }
        Assert(battle.Link.Health < battle.Link.Definition.Health && !attacker.IsDestroyed,
            "the new approach gets a soldier to the supply line alive");
        battle.Link.ApplyDamage(9999, "debug");
        TickFor(sim, 0.2f);
        Assert(!battle.Tower.IsPowered && sim.EnemyOfficer.Losses.Response is null &&
            attacker.TargetBuildingEntityId == battle.Hub.EntityId, "cutting the power ends the response");
        Assert(Start(context, settings).Sim.EnemyOfficer.Losses.Response is null, "a restart starts with a fresh officer");
    }

    private static void HiddenSupply(SmokeTestContext context)
    {
        var settings = context.FirstLandingMission.EnemyAiProfile.Doctrine!.Adaptation with { AfterLostGroups = 1 };
        foreach (var reveal in new[] { false, true })
        {
            var battle = Start(context, settings with { CutPower = !reveal }, scoutSupply: reveal);
            LoseToTower(battle);
            var sim = battle.Sim;
            Assert(sim.IsExploredByFaction(Enemy, battle.Link.Position) == reveal, "setup: supply visibility");
            var soldier = Send(battle);
            Assert(soldier.TargetBuildingEntityId == battle.Hub.EntityId, "no strike on hidden power or with that tactic disabled");
            var until = sim.ElapsedSeconds + 30;
            while (soldier.Position.X > -210 && sim.ElapsedSeconds < until && sim.Step()) { }
            Assert(!soldier.IsDestroyed && soldier.Position.X <= -210,
                "the enemy can still bypass the gun and keep going towards the Hub");
        }
    }

    private static void RedundantSupply(SmokeTestContext context)
    {
        var settings = context.FirstLandingMission.EnemyAiProfile.Doctrine!.Adaptation with { AfterLostGroups = 1 };
        var battle = Start(context, settings);
        var sim = battle.Sim;
        var backup = sim.AddStartingBuilding(Buildings.Pylon, new SimVector2(-305, 170));
        sim.AddUnit(Units.Grunt, Enemy, backup.Position).ApplyDamage(9999, "debug");
        LoseToTower(battle);
        Assert(Send(battle).TargetBuildingEntityId == battle.Plant.EntityId,
            "with two parallel feeds the only exposed cut is the plant");
        battle.Link.ApplyDamage(9999, "debug");
        TickFor(sim, 0.2f);
        Assert(battle.Tower.IsPowered && backup.IsPowered, "the backup really keeps the tower online");
    }

    private static void GroupLosses(SmokeTestContext context)
    {
        var settings = context.FirstLandingMission.EnemyAiProfile.Doctrine!.Adaptation;
        var battle = Start(context, settings);
        var sim = battle.Sim;
        sim.AddUnit(Units.Cadet, Enemy, new SimVector2(420, 0));
        sim.AddUnit(Units.Cadet, Enemy, new SimVector2(420, 35));
        Assert(sim.CommitMissionTriggerEnemyPressure(2) == 2, "two attackers in one order");
        foreach (var unit in sim.Units.Where(unit => unit.IsEnemyAttackCommitted))
            unit.ApplyDamage(9999, "debug", battle.Tower.EntityId);
        TickFor(sim, 1.1f);
        Assert(sim.EnemyOfficer.Losses.HasObservations && sim.EnemyOfficer.Losses.Response is null,
            "one lost group counts once even if multiple soldiers die");
        var soldier = Send(battle);
        soldier.RegisterIncomingAttack(battle.Tower.EntityId, battle.Tower.Position);
        soldier.ApplyDamage(9999, "debug");
        TickFor(sim, 1.1f);
        Assert(sim.EnemyOfficer.Losses.Response is null, "a previous shooter gets no credit for an unrelated death");
        LoseToTower(battle);
        Assert(sim.EnemyOfficer.Losses.Response?.TowerId == battle.Tower.EntityId, "two distinct combat losses qualify");
    }

    private static void ArmorSight(SmokeTestContext context)
    {
        var settings = context.WellsAtTheRidgeMission.EnemyAiProfile.Doctrine!.Adaptation with { AfterLostGroups = 1 };
        foreach (var visible in new[] { true, false })
        {
            var battle = Start(context, settings, guardians: true);
            var sim = battle.Sim;
            battle.Tower.ApplyDamage(9999, "debug");
            var soldier = Send(battle);
            while (soldier.Position.X > 155 && sim.ElapsedSeconds < 15 && sim.Step()) { }
            // Both positions are in gun range. The far one is across a fog cell boundary.
            var offset = new SimVector2(visible ? -100 : -190, 0);
            var tank = sim.AddUnit(Units.Tank, Player, soldier.Position + offset);
            Assert(sim.IsCurrentlyObservedByFaction(Enemy, tank.Position) == visible,
                $"setup: armor sight {visible} from {soldier.Definition.Id} at {soldier.Position} to {tank.Position}");
            sim.Step();
            Assert(soldier.KilledBy == tank.EntityId && sim.EnemyOfficer.Losses.Response?.Armor == visible,
                $"armor sight {visible}, hp {soldier.Health}, killer {soldier.KilledBy}, response {sim.EnemyOfficer.Losses.Response}");
        }
    }

    private static void MemoryWindow(SmokeTestContext context)
    {
        var settings = context.FirstLandingMission.EnemyAiProfile.Doctrine!.Adaptation with { MemorySeconds = 20 };
        var memory = new EnemyAttackMemory();
        void Loss(float time, float x)
        {
            memory.Pending = new AttackLoss(time, new SimVector2(x, 0), null, false);
            memory.FinishGroup(settings, time);
        }
        Loss(1, 0);
        Loss(2, 600);
        Assert(memory.Response is null, "unrelated losses on opposite flanks do not combine");
        Loss(5, 610);
        Assert(memory.Response is not null, "two nearby groups lost within the window");
        memory.Expire(settings, 22, _ => true);
        Assert(memory.Response is null, "an expired observation stops counting even while the newer one remains");
        var disabled = Start(context, settings with { AfterLostGroups = 0 });
        LoseToTower(disabled);
        LoseToTower(disabled);
        Assert(disabled.Sim.EnemyOfficer.Losses.Response is null, "zero disables learning");
    }

    private static void GuardianResponse(SmokeTestContext context)
    {
        var settings = context.WellsAtTheRidgeMission.EnemyAiProfile.Doctrine!.Adaptation with { AfterLostGroups = 1 };
        var battle = Start(context, settings, guardians: true);
        var sim = battle.Sim;
        LoseToTower(battle);
        Assert(sim.SelectEnemyProductionUnit(false)?.Id == Units.Rifleman, "a remembered tower cannot unlock a Guardian");
        sim.AddUnit(Units.Grunt, Enemy, new SimVector2(620, 35));
        sim.AddUnit(Units.Grunt, Enemy, new SimVector2(700, 35));
        var retrofit = context.Catalog.GetBarracksUpgrade(ContentIds.BarracksUpgrades.GuardianRetrofit);
        var before = sim.EnemyMaterials;
        TickFor(sim, retrofit.DurationSeconds + 1);
        Assert(sim.EnemyMaterials == before - retrofit.Cost && sim.SelectEnemyProductionUnit(false)?.Id == Units.Guardian,
            "after a real paid retrofit a Guardian takes priority over the usual mix");
        Assert(sim.SelectEnemyProductionUnit(true)?.Id != Units.Guardian, "emergency defense still comes first");
        var result = sim.TryQueueUnitForFaction(Enemy, Units.Guardian, null, 1);
        Assert(result.Success && sim.SelectEnemyProductionUnit(false)?.Id == Units.Rifleman,
            "one queued specialist satisfies the configured preference");
        TickFor(sim, context.Catalog.GetUnit(Units.Guardian).TrainTimeSeconds + 1);
        Assert(Send(battle).Definition.Id == Units.Guardian, "a ready specialist can lead the same size group");
    }

    private static void ForcedCrossing(SmokeTestContext context)
    {
        var sim = Start(context, context.FirstLandingMission.EnemyAiProfile.Doctrine!.Adaptation).Sim;
        var grid = sim.GetNavigationGrid();
        var start = new SimVector2(350, -100);
        var end = new SimVector2(-350, -100);
        var barrier = BuildingFootprint.Place(new FootprintDefinition([FootprintPartDefinition.Rect(default, new SimVector2(2, 1000))]), default);
        var path = PathfindingSystem.FindPath(grid, start, end, 10, Enemy, barrier);
        Assert(path.Success && path.Destination == end, "when avoiding danger would seal the map the real path still works");
    }
}
