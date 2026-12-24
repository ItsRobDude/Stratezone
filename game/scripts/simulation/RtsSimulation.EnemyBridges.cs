using Stratezone.Simulation.Content;

namespace Stratezone.Simulation;

public sealed partial class RtsSimulation
{
    // A job is either for the island well or a specific, known building on the far side.
    private sealed record BridgeWork(BridgeState Bridge, SimVector2 Bank, BuildingState? AttackTarget, float SetupCost,
        UnitState? Worker, int FirstRecruitId, float Deadline);

    private BridgeWork? _enemyBridgeWork;

    internal bool NeedsEnemyBridgeGrunt => _enemyBridgeWork is { Worker: null };
    internal float EnemyBridgeSavings => _enemyBridgeWork is { } work ? RepairBalance(work.Bridge) + work.SetupCost : 0;

    private static float RepairBalance(BridgeState bridge) =>
        (bridge.MaxHealth - bridge.CurrentHealth) * GetBridgeRepairMaterialCostPerHealth(bridge);

    internal void UpdateEnemyBridgeWork(bool rebuildRound, bool defendingHome)
    {
        if (_bridges.Count == 0) return;
        if (defendingHome)
        {
            CancelEnemyBridgeWork();
            return;
        }

        if (_enemyBridgeWork is { } work)
        {
            var worker = work.Worker;
            var stillUseful = work.AttackTarget is { } target
                ? !target.IsDestroyed && !(rebuildRound && EnemyKnowsRoadTo(target.Position))
                : _enemyAi.WantsCentralWell(this);
            if (work.Bridge.IsIntact || !stillUseful ||
                EnemyMaterials + 0.01f < EnemyBridgeSavings + _enemyAi.PylonReserve(this) ||
                _elapsedSeconds > work.Deadline || SeenThreatNear(work.Bank).Count > 0 ||
                worker is not null && (worker.IsDestroyed || worker.IsPathBlocked || worker.WasShot ||
                    worker.RepairTargetBridgeId != work.Bridge.Id || SeenThreatNear(worker.Position).Count > 0))
            {
                CancelEnemyBridgeWork();
                return;
            }
            if (worker is not null) return;
            // Recheck the bank when the recruit actually leaves the Hub.
            if (!rebuildRound && !_units.Any(unit => unit.EntityId >= work.FirstRecruitId && AvailableBridgeGrunt(unit))) return;
            _enemyBridgeWork = null;
        }
        else if (!rebuildRound) return;

        foreach (var bridge in _bridges.Where(item => !item.IsIntact && _enemyFog.IsExplored(item.Center))
            .OrderByDescending(item => item.Id == _enemyAi.Profile.CentralIslandAttackViaBridgeId))
        {
            if (PlanEnemyCrossing(bridge)) break;
        }
    }

    private bool AvailableBridgeGrunt(UnitState unit) =>
        unit.FactionId == ContentIds.Factions.PrivateMilitary && unit.Definition.Id == ContentIds.Units.Grunt &&
        !unit.IsDestroyed && unit.HealthRatio > FleeHealthRatio && IsFitEnemyTroop(unit) &&
        unit.Reaction == UnitReaction.None && !unit.WasShot && !unit.IsEnemyRetreating &&
        unit.RepairTargetBuildingEntityId is null && unit.RepairTargetBridgeId is null;

    private bool PlanEnemyCrossing(BridgeState bridge)
    {
        const string enemy = ContentIds.Factions.PrivateMilitary;
        var shape = BridgeWorkShape(bridge);
        var range = ToWorldRadius(BridgeInteractionRange);
        var grid = GetEnemyKnownGrid();
        var worker = _units.Where(AvailableBridgeGrunt).OrderBy(unit => bridge.DistanceTo(unit.Position))
            .FirstOrDefault(unit => PathfindingSystem.CanReachRange(grid, unit.Position, shape, range, UnitRadius(unit), enemy));
        var grunt = _catalog.GetUnit(ContentIds.Units.Grunt);
        var training = _productionOrders.Any(order => order.FactionId == enemy && order.UnitId == grunt.Id);
        var recruit = worker is null && !training;
        if (recruit && (!IsExplicitlyTrainableInMission(grunt.Id) || !EnemyProductionOnline)) return false;
        var cost = RepairBalance(bridge) + (recruit ? grunt.Cost : 0);
        var available = EnemyMaterials - _enemyAi.BuildingReserve(this);
        if (available < cost) return false;

        var setup = 0f;
        var forWell = false;
        if (bridge.Id == _enemyAi.Profile.CentralIslandAttackViaBridgeId && _enemyAi.WantsCentralWell(this) &&
            ExploredWellAt(_enemyAi.ExtractorPosition) is { } well)
        {
            setup = _enemyAi.RebuildSites.Where(site => (site.OnlyForWell ||
                (site.Position == _enemyAi.ExtractorPosition && site.BuildingId == ContentIds.Buildings.ExtractorRefinery)) &&
                EnemyAiSystem.IsMissing(this, site)).Sum(site => BuildingCost(site.BuildingId));
            forWell = available >= cost + setup && well.Remaining * EnemyDoctrine.IncomeMultiplier > cost + setup;
        }
        var target = forWell ? null : TargetAcrossBridge(bridge);
        if (!forWell && target is null) return false;

        var start = worker?.Position ?? _buildings.First(building => building.FactionId == enemy &&
            !building.IsDestroyed && building.Definition.Id == ContentIds.Buildings.ColonyHub).ExitPoint!.Value;
        if (PathfindingSystem.ReachablePointInRange(grid, start, shape, range, ToWorldRadius(grunt.CollisionRadius), enemy)
            is not { } bank || !_enemyFog.IsExplored(bank)) return false;
        var threat = SeenThreatNear(bank);
        if (threat.Count > 0)
        {
            SecureEnemyBank(bank, threat);
            return true;
        }

        if (worker is not null && !CommandUnitRepairBridge(worker.EntityId, bridge.Id).Success) return false;
        var travel = start.DistanceTo(bank) / (grunt.MovementSpeed * CombatMovementScale);
        var repair = (bridge.MaxHealth - bridge.CurrentHealth) / GruntRepairRatePerSecond;
        _enemyBridgeWork = new BridgeWork(bridge, bank, target, forWell ? setup : 0, worker, _nextEntityId,
            _elapsedSeconds + EnemyPatienceSeconds + 3 * travel + repair);
        return true;
    }

    // Attacks already use any open flank. Only pay for a military crossing if it really connects
    // a known target. Try the repair on a separate map without ever opening the live bridge.
    private BuildingState? TargetAcrossBridge(BridgeState bridge)
    {
        var cutOff = _buildings.Where(building => building.FactionId == ContentIds.Factions.PlayerExpedition &&
            !building.IsDestroyed && IsBuildingKnownToEnemy(building) &&
            (EnemyDoctrine.AttackFocus.Contains(building.Definition.Id) ||
                EnemyDoctrine.AttackFocus.Contains(EnemyDoctrineDefinition.AnyKnownBuilding)) &&
            !EnemyKnowsRoadTo(building.Position)).ToArray();
        if (cutOff.Length == 0) return null;
        var repaired = new BridgeState(bridge.Definition with { StartsIntact = true });
        var grid = new NavigationGrid(_playableBounds, Ground);
        grid.Refresh(_buildings.Where(IsBuildingKnownToEnemy).ToArray(), GetNavigationWalls(IsWallKnownToEnemy),
            _map?.TerrainRegions ?? [], _bridges.Select(item => item == bridge ? repaired : item).ToArray());
        return cutOff.FirstOrDefault(target => PathfindingSystem.CanReach(grid, _enemyAi.HubPosition, target.Position,
            SmallestUnitRadius, ContentIds.Factions.PrivateMilitary, target.Footprint));
    }

    private void SecureEnemyBank(SimVector2 bank, SeenThreat threat)
    {
        if (_enemySquad is not null || _elapsedSeconds < _enemyAi.Profile.FirstAttackDelaySeconds ||
            _elapsedSeconds < _enemyOfficer.NextAttackAllowedSeconds) return;
        var spare = SpareEnemyTroops(bank, forAttack: true).Where(unit => EnemyKnowsRoadTo(bank, unit))
            .Take(EnemyDoctrine.HelpSize).ToArray();
        for (var size = 1; size <= spare.Length; size++)
        {
            var group = spare.Take(size).ToArray();
            if (EnemyOdds.Estimate(group, threat.Troops, threat.Guns) < EnemyDoctrine.Confidence) continue;
            _enemySquad = new EnemySquad("bridge", bank, isRetake: false, _elapsedSeconds + EnemyPatienceSeconds)
            {
                CoversBridge = true
            };
            SendToEnemySquad(group);
            return;
        }
    }

    internal void CancelEnemyBridgeWork()
    {
        var work = _enemyBridgeWork;
        _enemyBridgeWork = null;
        if (work?.Worker is not { IsDestroyed: false } worker || worker.Reaction == UnitReaction.Flee) return;
        worker.RepairTargetBridgeId = null;
        worker.ClearPath();
        worker.IsEnemyRetreating = true;
    }
}
