using Stratezone.Simulation.Content;

namespace Stratezone.Simulation;

// The one place that decides what the enemy is trying to do. EnemyAiSystem spends its materials,
// EnemyAttack and EnemyDefense carry out the orders given here. Every number comes from the doctrine.
public sealed partial class RtsSimulation
{
    private readonly record struct EnemyPlan(EnemyGoal Goal, string Reason);

    private readonly EnemyDecisionLog _enemyDecisions = new();
    private readonly Dictionary<EnemyBuildSite, float> _enemyLostSince = [];
    private readonly Dictionary<SimVector2, EnemyOdds.Fighter[]> _enemyHeldSites = [];
    private readonly HashSet<SimVector2> _enemyGaveUpSites = [];
    private EnemySquad? _enemySquad;
    private int _enemyAttacksLaunched;
    private float? _enemyProductionLostAt;

    public EnemyDecisionLog EnemyDecisions => _enemyDecisions;
    internal EnemyDoctrineDefinition EnemyDoctrine => _enemyAi.Doctrine;

    // Defenders are outnumbered somewhere, so train the quickest troops there are.
    internal bool EnemyCallsForTroops { get; private set; }

    private void TickEnemyCommand()
    {
        NoteEnemyAlarms();
        WatchRaiders();
        if (EnemyProductionOnline) _enemyProductionLostAt = null;
        else _enemyProductionLostAt ??= _elapsedSeconds;
        EnemyCallsForTroops = false;

        var plan = DefendEnemyHome();
        if (plan is null)
        {
            var squadPlan = TickEnemySquad();
            // A detail covering the work bank leaves the rest of the army free to take a detour.
            var coveringBridge = _enemySquad is { CoversBridge: true };
            plan = AnswerEnemyAlarm() ?? (coveringBridge ? null : squadPlan) ?? RecoverEnemy() ??
                (coveringBridge ? null : ContestLostGround()) ?? PressEnemyAttack() ?? squadPlan;
        }

        var (goal, reason) = plan ?? new EnemyPlan(EnemyGoal.BuildUp, "saving and training");
        _enemyDecisions.Note(_elapsedSeconds, goal, reason);
    }

    private EnemyPlan? DefendEnemyHome()
    {
        if (!IsEnemyBaseUnderThreat())
        {
            if (EnemyDoctrine.RecallAttackers == EnemyRecall.Always && _enemyAlarms.Count > 0) RecallEnemyAttackers();
            return null;
        }

        if (_enemySquad is not null) ReleaseEnemySquad();
        if (EnemyDoctrine.RecallAttackers != EnemyRecall.Never) RecallEnemyAttackers();
        return new EnemyPlan(EnemyGoal.Defend, "home is under attack, everyone fights");
    }

    // After a fight, or without a working Barracks, get back on its feet before starting anything new.
    // Three rounds of rebuilding is long enough. Something parked on a site must not keep its troops at home for good.
    private EnemyPlan? RecoverEnemy()
    {
        if (!EnemyDoctrine.AttackInWaves) return null;
        if (_elapsedSeconds < _enemyOfficer.NextAttackAllowedSeconds)
        {
            return new EnemyPlan(EnemyGoal.Recover, "regrouping");
        }

        return _enemyProductionLostAt is { } since &&
            _elapsedSeconds < since + (3.0f * _enemyAi.Profile.RebuildCooldownSeconds) &&
            CanEnemyRebuildSomething()
            ? new EnemyPlan(EnemyGoal.Recover, "no powered Barracks, rebuilding first")
            : null;
    }

    // Take back the first site on the list that the player is sitting on.
    private EnemyPlan? ContestLostGround()
    {
        if (EnemyDoctrine.RetakeSize <= 0) return null;
        if (_elapsedSeconds < _enemyAi.Profile.FirstAttackDelaySeconds || EnemyAttackers().Any()) return null;
        var lost = _enemyAi.RebuildSites.FirstOrDefault(site =>
            _enemyLostSince.ContainsKey(site) &&
            !_enemyGaveUpSites.Contains(site.Position) &&
            (IsGroundHeldByPlayer(site.Position) || FindPlayerExtractorOn(site) is not null) &&
            EnemyKnowsRoadTo(site.Position));
        if (lost is null) return null;

        var name = _catalog.GetBuilding(lost.BuildingId).DisplayName;
        if (_elapsedSeconds < _enemyLostSince[lost] + EnemyDoctrine.RetakeDelaySeconds)
        {
            return new EnemyPlan(EnemyGoal.Contest, $"{name} site lost, getting ready to take it back");
        }

        var threat = KnownThreatAt(lost.Position);
        var spare = SpareEnemyTroops(lost.Position, forAttack: true);
        var largest = EnemyDoctrine.RetakeSize;
        var smallest = Math.Min(EnemyAttackSize(), largest);
        for (var size = smallest; size <= Math.Min(largest, spare.Length); size++)
        {
            var group = spare.Take(size).ToArray();
            if (EnemyOdds.Estimate(group, threat) < EnemyDoctrine.Confidence) continue;
            _enemySquad = new EnemySquad(name, lost.Position, isRetake: true, _elapsedSeconds + EnemyPatienceSeconds);
            SendToEnemySquad(group);
            _enemyAttacksLaunched++;
            return new EnemyPlan(EnemyGoal.Contest, $"sent {size} against {threat.Length} to take back the {name} site");
        }

        // Wait for a bigger group while more can come. If the biggest would still lose, hit something else instead.
        return spare.Length < largest && CanEnemyTrainMore()
            ? new EnemyPlan(EnemyGoal.Contest, $"{name} site lost, {spare.Length} against {threat.Length}, gathering")
            : null;
    }

    private EnemyPlan? PressEnemyAttack()
    {
        if (!EnemyDoctrine.AttackInWaves) CommitSteadyEnemyAttack();
        if (EnemyAttackers().Any())
        {
            if (_elapsedSeconds <= _enemyAttackGivesUpAt) return new EnemyPlan(EnemyGoal.Attack, "attack under way");
            RecallEnemyAttackers();
            StartEnemyRegroup();
            return new EnemyPlan(EnemyGoal.Recover, "attack got nowhere, going home");
        }

        if (!EnemyDoctrine.AttackInWaves || _elapsedSeconds < _enemyAi.Profile.FirstAttackDelaySeconds) return null;
        if (EnemyIsLosingRaid && CanEnemyTrainMore()) return new EnemyPlan(EnemyGoal.BuildUp, $"raided by {_raiders.Count}, everyone stays home");
        if (ResolveEnemyFocus(_enemyAi.HubPosition) is not { } goal)
        {
            return SearchBeyondEnemyApproaches()
                ? new EnemyPlan(EnemyGoal.BuildUp, "scouting unexplored ground")
                : new EnemyPlan(EnemyGoal.BuildUp, "nothing it can reach to attack");
        }

        var size = EnemyAttackSize();
        var spare = SpareEnemyTroops(_enemyAi.HubPosition, forAttack: true);
        var moreAreComing = CanEnemyTrainMore();
        if (moreAreComing && spare.Length < size) return new EnemyPlan(EnemyGoal.BuildUp, $"{spare.Length} of {size} ready for the next attack");
        var raiders = KnownRaiders();
        if (EnemyOdds.Estimate(spare.Take(size), raiders) < EnemyDoctrine.Confidence)
        {
            if (moreAreComing) return new EnemyPlan(EnemyGoal.BuildUp, $"{raiders.Length} raiders about, too many for {size}, gathering");
            // Nobody else is coming, so go as strong as this mission allows. Meant to be so for the first attack too:
            // a player who parks armed troops at the enemy's buildings asked for it.
            size = _enemyAi.Profile.AttackGroupSizes.Max();
        }

        // The last man left over does more good at home than walking into the player's base alone.
        if (spare.Length < Math.Min(size, 2)) return new EnemyPlan(EnemyGoal.BuildUp, $"{spare.Length} to spare and nobody else coming, staying home");
        var sent = CommitIdleEnemyAttackers(goal, size, requireFullGroup: false);
        if (sent == 0) return null;
        _enemyAttacksLaunched++;
        return new EnemyPlan(EnemyGoal.Attack, $"sent {sent}");
    }

    private int EnemyAttackSize()
    {
        var sizes = _enemyAi.Profile.AttackGroupSizes;
        return Math.Max(1, sizes[Math.Min(_enemyAttacksLaunched, sizes.Count - 1)]);
    }

    private IEnumerable<UnitState> EnemyAttackers() =>
        _units.Where(unit => unit.FactionId == ContentIds.Factions.PrivateMilitary && !unit.IsDestroyed && unit.IsEnemyAttackCommitted);

    // At home or scouting, with no job yet.
    private static bool IsIdleEnemyTroop(UnitState unit) =>
        unit.FactionId == ContentIds.Factions.PrivateMilitary &&
        !unit.IsDestroyed &&
        unit.Definition.CanAttack &&
        !unit.IsEnemyAttackCommitted &&
        !unit.IsEnemyRetreating &&
        unit.GuardPost is null &&
        unit.SquadSite is null;

    private bool IsFitEnemyTroop(UnitState unit) => unit.HealthRatio >= EnemyDoctrine.RecoverHealthRatio;

    // Everyone who can be sent, nearest first. Somebody stays home, and a wounded man will do for that.
    // Something new starts with men who are free. Whoever is shooting at somebody carries on, and whoever was lured out
    // finds his way back first. Neither counts as the one who stays home. Help for a building under attack takes anyone.
    private UnitState[] SpareEnemyTroops(SimVector2 destination, bool forAttack)
    {
        var idle = _units.Where(unit => IsIdleEnemyTroop(unit) && (!forAttack || (unit.Reaction == UnitReaction.None && FindNearestEnemyUnitInRange(unit) is null))).ToArray();
        // A guard at the far well is a poor substitute for someone already beside the Hub.
        var home = _enemyAi.HubPosition;
        var radius = ToWorldRadius(EnemyDoctrine.HomeRadius);
        var reserve = idle.Where(unit => !unit.IsEnemyRoaming)
            .OrderBy(unit => unit.Position.DistanceTo(home) > radius)
            .ThenBy(IsFitEnemyTroop)
            .ThenByDescending(unit => unit.Position.DistanceTo(destination))
            .Take(EnemyDoctrine.HomeDefenders).ToArray();
        return idle.Where(unit => IsFitEnemyTroop(unit) && !reserve.Contains(unit))
            .OrderBy(unit => unit.Position.DistanceTo(destination)).ToArray();
    }

    // Wall guards are not counted. They are paid for once and never join an attack.
    internal int CountFitEnemyTroops() =>
        _units.Count(unit =>
            unit.FactionId == ContentIds.Factions.PrivateMilitary &&
            !unit.IsDestroyed &&
            unit.Definition.CanAttack &&
            unit.GuardPost is null &&
            IsFitEnemyTroop(unit)) +
        _productionOrders.Count(order => order.FactionId == ContentIds.Factions.PrivateMilitary);

    internal bool EnemyEarns => _buildings.Any(building =>
        building.FactionId == ContentIds.Factions.PrivateMilitary &&
        !building.IsDestroyed &&
        building.IsPowered &&
        building.ResourceWellId is { } wellId &&
        _resourceWells.Any(well => well.Definition.Id == wellId && !well.IsDepleted));

    private bool CanEnemyTrainMore()
    {
        if (!EnemyProductionOnline || IsEnemyArmyFull)
        {
            return _productionOrders.Any(order => order.FactionId == ContentIds.Factions.PrivateMilitary);
        }

        return EnemyEarns || EnemyMaterials - _enemyAi.SavingsForBuildings(this) >= CheapestEnemyTroopCost();
    }

    private bool CanEnemyRebuildSomething() =>
        HasLiveBuilding(ContentIds.Factions.PrivateMilitary, ContentIds.Buildings.ColonyHub) &&
        _enemyAi.RebuildSites.Any(site =>
            EnemyAiSystem.IsMissing(this, site) &&
            !IsGroundHeldByPlayer(site.Position) &&
            !IsCoveredByPlayerGun(site.Position) &&
            (EnemyEarns || _enemyAi.CanPayFor(this, site)) &&
            CouldEnemyBuildAt(site.BuildingId, site.Position));

    // The player's armed troops were standing here the last time anyone looked.
    internal bool IsGroundHeldByPlayer(SimVector2 position) => _enemyHeldSites.ContainsKey(position);

    private void RememberLostGround()
    {
        if (EnemyDoctrine.HeldGroundRadius <= 0.0f) return;
        foreach (var site in _enemyAi.RebuildSites)
        {
            if (IsLostEnemySite(site)) _enemyLostSince.TryAdd(site, _elapsedSeconds);
            else if (_enemyLostSince.Remove(site)) _enemyGaveUpSites.Remove(site.Position);

            var threat = SeenThreatNear(site.Position);
            if (threat.Troops.Length > 0) _enemyHeldSites[site.Position] = threat.Troops.Select(EnemyOdds.ToFighter).ToArray();
            else if (IsCurrentlyObservedByFaction(ContentIds.Factions.PrivateMilitary, site.Position)) _enemyHeldSites.Remove(site.Position);
            else if (_enemyHeldSites.TryGetValue(site.Position, out var remembered))
            {
                // It keeps what it last saw, wounds and all, until it sees one of them somewhere else, dead or alive.
                var still = remembered.Where(raider => !_units.Any(unit =>
                    unit.EntityId == raider.EntityId && IsCurrentlyObservedByFaction(ContentIds.Factions.PrivateMilitary, unit.Position))).ToArray();
                if (still.Length == 0) _enemyHeldSites.Remove(site.Position);
                else _enemyHeldSites[site.Position] = still;
            }
        }

        // Nobody left to go and look, so take the chance that they have moved on. Not where it can still see them.
        if (_enemyHeldSites.Count > 0 && !_units.Any(IsIdleEnemyTroop) && !CanEnemyTrainMore())
        {
            foreach (var site in _enemyHeldSites.Keys.Where(site => SeenThreatNear(site).Troops.Length == 0).ToArray()) _enemyHeldSites.Remove(site);
        }
    }

    internal EnemyOdds.Fighter[] KnownThreatAt(SimVector2 position)
    {
        var seen = SeenThreatNear(position);
        var troops = seen.Troops.Length == 0 && _enemyHeldSites.TryGetValue(position, out var remembered)
            ? remembered
            : seen.Troops.Select(EnemyOdds.ToFighter);
        return troops.Concat(seen.Guns.Select(EnemyOdds.ToFighter)).ToArray();
    }

    private bool IsLostEnemySite(EnemyBuildSite site) =>
        FindPlayerExtractorOn(site) is not null || EnemyAiSystem.IsMissing(this, site);

    private BuildingState? FindPlayerExtractorOn(EnemyBuildSite site)
    {
        if (site.BuildingId != ContentIds.Buildings.ExtractorRefinery) return null;
        return _buildings.FirstOrDefault(building =>
            building.FactionId == ContentIds.Factions.PlayerExpedition &&
            !building.IsDestroyed &&
            building.ResourceWellId is not null &&
            building.Position.DistanceTo(site.Position) <= ToWorldRadius(2.0f) &&
            IsVisibleToFaction(ContentIds.Factions.PrivateMilitary, building.Position));
    }

    private void RecallEnemyAttackers()
    {
        foreach (var unit in EnemyAttackers().ToArray()) StandDownEnemy(unit);
    }

    // Armed player troops around the enemy's own buildings, seen now or last seen holding a site.
    // An attack has to get past them first.
    private EnemyOdds.Fighter[] KnownRaiders()
    {
        var radius = ToWorldRadius(EnemyDoctrine.HeldGroundRadius);
        return _units
            .Where(unit => IsArmedPlayerTroop(unit) && IsKnownToEnemy(unit) &&
                _buildings.Any(building => building.FactionId == ContentIds.Factions.PrivateMilitary &&
                    !building.IsDestroyed &&
                    building.Position.DistanceTo(unit.Position) <= radius))
            .Select(EnemyOdds.ToFighter)
            .Concat(_enemyHeldSites.Values.SelectMany(held => held))
            .DistinctBy(raider => raider.EntityId)
            .ToArray();
    }

    // Off duty: back to the guard post, or home.
    private void StandDownEnemy(UnitState unit)
    {
        unit.IsEnemyAttackCommitted = false;
        unit.IsEnemyRetreating = false;
        unit.SquadSite = null;
        unit.TargetUnitEntityId = null;
        unit.TargetBuildingEntityId = null;
        unit.TargetBridgeId = null;
        SetUnitPathTo(unit, unit.GuardPost ?? _enemyAi.HubPosition);
    }
}
