using Stratezone.Simulation.Content;

namespace Stratezone.Simulation;

// Attack groups: who goes, what they are after, and when a hurt attacker gives up.
public sealed partial class RtsSimulation
{
    private readonly record struct EnemyFocus(SimVector2 Position, BuildingState? Building, UnitState? Unit);

    private const float EnemyPatienceSeconds = 20.0f;
    private float _enemyAttackGivesUpAt = float.MaxValue;
    private readonly HashSet<SimVector2> _searchedEnemyPositions = [];

    // The enemy does one thing at a time, so a group that gets nowhere must not hold up everything else.
    // It has three times a straight walk to get there. Each fight on the way adds more time.
    private float EnemyGivesUpAt(UnitState[] group, SimVector2 goal)
    {
        var speed = group.Min(unit => unit.Definition.MovementSpeed) * CombatMovementScale * MathF.Max(0.1f, _enemyAi.Profile.PressureSlowdownMultiplier);
        return _elapsedSeconds + EnemyPatienceSeconds + (3.0f * group.Max(unit => unit.Position.DistanceTo(goal)) / MathF.Max(1.0f, speed));
    }

    // Not in waves: top the group up whenever it is short and a full top-up is waiting.
    private void CommitSteadyEnemyAttack()
    {
        if (_elapsedSeconds < _enemyAi.Profile.FirstAttackDelaySeconds ||
            _elapsedSeconds < _enemyOfficer.NextAttackAllowedSeconds ||
            EnemyAttackers().Count() >= EnemyAttackSize() ||
            ResolveEnemyFocus(_enemyAi.HubPosition) is not { } goal)
        {
            return;
        }

        CommitIdleEnemyAttackers(goal, EnemyAttackSize(), requireFullGroup: true);
    }

    internal int CommitMissionTriggerEnemyPressure(int groupSize)
    {
        if (_elapsedSeconds < _enemyOfficer.NextAttackAllowedSeconds ||
            IsEnemyBaseUnderThreat() || EnemyIsLosingRaid || _enemySquad is not null ||
            EnemyAttackers().Any() || ResolveEnemyFocus(_enemyAi.HubPosition) is not { } goal)
        {
            return 0;
        }

        return CommitIdleEnemyAttackers(goal, Math.Max(1, groupSize), requireFullGroup: false);
    }

    private int CommitIdleEnemyAttackers(EnemyFocus goal, int groupSize, bool requireFullGroup)
    {
        var wanted = groupSize - EnemyAttackers().Count(unit => unit.Definition.CanAttack);
        if (wanted <= 0) return 0;
        var adjustment = _knownCommittedEnemyIds.Count == 0 ? PlanAttackAdjustment() : _attackAdjustment;
        // A patrol can be on the other side of a collapse or trapped behind its own walls.
        var spare = SpareEnemyTroops(_enemyAi.HubPosition, forAttack: true);
        UnitState[] PickGroup(SimVector2 destination)
        {
            var ready = spare.Where(unit => EnemyKnowsRoadTo(destination, unit));
            if (PreferredGuardians == 0) return ready.Take(wanted).ToArray();
            var available = ready.ToArray();
            var specialists = available.Where(unit => unit.Definition.Id == ContentIds.Units.Guardian).Take(PreferredGuardians);
            return specialists.Union(available).Take(wanted).ToArray();
        }

        var needed = requireFullGroup ? wanted : 1;
        var destination = adjustment?.Supply is { IsDestroyed: false, IsPowered: true } supply ? supply.Position : goal.Position;
        var group = PickGroup(destination);
        // A road open to a scout can be too narrow for the troops we have.
        if (group.Length < needed && adjustment?.Supply is not null)
        {
            adjustment = adjustment with { Supply = null };
            destination = goal.Position;
            group = PickGroup(destination);
        }
        if (group.Length < needed) return 0;
        _attackAdjustment = adjustment;
        if (adjustment is not null)
            _enemyDecisions.Note(_elapsedSeconds, EnemyGoal.Attack, DescribeAttackAdjustment(adjustment, group));
        _enemyAttackGivesUpAt = EnemyGivesUpAt(group, destination);
        foreach (var unit in group)
        {
            unit.IsEnemyAttackCommitted = true;
            unit.IsEnemyRoaming = false;
            unit.IsEnemyRetreating = false;
            _knownCommittedEnemyIds.Add(unit.EntityId);
        }

        return group.Length;
    }

    // Bridges are part of the route. Losing an island crossing leaves the mainland roads open.
    private bool EnemyKnowsRoadTo(SimVector2 position, UnitState? troop = null)
    {
        var grid = GetEnemyKnownGrid();
        return PathfindingSystem.CanReach(
            grid, troop?.Position ?? _enemyAi.HubPosition, position, troop is null ? SmallestUnitRadius : UnitRadius(troop),
            ContentIds.Factions.PrivateMilitary, grid.FootprintContaining(position));
    }

    // An ID sets a priority, never a location. Mission markers are places to investigate.
    private EnemyFocus? ResolveEnemyFocus(SimVector2 from)
    {
        foreach (var entry in EnemyDoctrine.AttackFocus)
        {
            if (_enemyAi.FocusPositions.TryGetValue(entry, out var marker))
            {
                if (!_searchedEnemyPositions.Contains(marker) && EnemyKnowsRoadTo(marker))
                    return new EnemyFocus(marker, null, null);
                continue;
            }
            var building = _buildings
                .Where(candidate =>
                    candidate.FactionId == ContentIds.Factions.PlayerExpedition &&
                    !candidate.IsDestroyed &&
                    (candidate.Definition.Id == entry || entry == EnemyDoctrineDefinition.AnyKnownBuilding) &&
                    IsBuildingKnownToEnemy(candidate))
                .MinBy(candidate => candidate.Position.DistanceTo(from));
            if (building is not null && ReachableTarget(building, from) is { } reachable)
                return new EnemyFocus(reachable.Position, reachable, null);

            var unit = _units
                .Where(candidate =>
                    candidate.FactionId == ContentIds.Factions.PlayerExpedition &&
                    !candidate.IsDestroyed &&
                    (candidate.Definition.Id == entry || entry == EnemyDoctrineDefinition.AnyKnownUnit) &&
                    IsCurrentlyObservedByFaction(ContentIds.Factions.PrivateMilitary, candidate.Position))
                .OrderBy(candidate => candidate.Position.DistanceTo(from))
                .FirstOrDefault(candidate => EnemyKnowsRoadTo(candidate.Position));
            if (unit is not null) return new EnemyFocus(unit.Position, null, unit);
        }

        return null;
    }

    // Walled off? Then the nearest building they have seen and can get at is the target, usually the wall itself.
    // Until they have seen what is in the way, they set out for what they really want.
    private BuildingState? ReachableTarget(BuildingState wanted, SimVector2 from)
    {
        if (EnemyKnowsRoadTo(wanted.Position)) return wanted;
        return _buildings
            .Where(building => building.FactionId == ContentIds.Factions.PlayerExpedition && !building.IsDestroyed && IsBuildingKnownToEnemy(building))
            .OrderBy(building => building.Position.DistanceTo(from))
            .FirstOrDefault(building => EnemyKnowsRoadTo(building.Position));
    }

    // A wave marches at its slowest man's pace, so nobody arrives alone.
    private float EnemyWaveSpeed() => EnemyDoctrine.AttackInWaves
        ? EnemyAttackers().Where(unit => !unit.IsEnemyRetreating).Select(unit => unit.Definition.MovementSpeed).DefaultIfEmpty(0.0f).Min()
        : 0.0f;

    private void TickEnemyUnit(UnitState unit, float deltaSeconds)
    {
        if (ShouldEnemyRetreat(unit))
        {
            TickEnemyRetreat(unit, deltaSeconds);
            return;
        }

        var targetUnit = FindEnemyPriorityUnit(unit, ToWorldRadius(EnemyDoctrine.PursuitRange)) ?? FindVisibleEnemyPrey();
        var focus = targetUnit is null ? ResolveEnemyFocus(unit.Position) : null;
        var target = targetUnit is null ? GetEnemyTargetBuilding(unit, focus) : null;
        if (target is null) targetUnit ??= focus?.Unit;
        unit.TargetUnitEntityId = targetUnit?.EntityId;
        unit.TargetBuildingEntityId = target?.EntityId;
        unit.TargetBridgeId = null;
        if (targetUnit is not null)
        {
            TickUnitAttackTarget(unit, targetUnit, deltaSeconds);
        }
        else if (target is not null)
        {
            TickUnitAttackTarget(unit, target, deltaSeconds);
        }
        else if (focus is { } point)
        {
            MoveUnitToward(unit, point.Position, deltaSeconds);
            if (unit.MoveTarget is null || unit.IsPathBlocked)
            {
                if (IsVisibleToFaction(unit.FactionId, point.Position)) _searchedEnemyPositions.Add(point.Position);
                StandDownEnemy(unit);
            }
        }
        else StandDownEnemy(unit);

        var range = ToWorldRadius(unit.Definition.AttackRange);
        if (unit.WasShot || targetUnit?.Position.DistanceTo(unit.Position) <= range || target?.Footprint.DistanceTo(unit.Position) <= range)
        {
            _enemyAttackGivesUpAt = MathF.Max(_enemyAttackGivesUpAt, _elapsedSeconds + EnemyPatienceSeconds);
        }
    }

    private bool ShouldEnemyRetreat(UnitState unit)
    {
        if (!HasLiveBuilding(ContentIds.Factions.PrivateMilitary, ContentIds.Buildings.ColonyHub))
        {
            return false;
        }

        if (unit.IsEnemyRetreating)
        {
            return unit.HealthRatio < EnemyDoctrine.RecoverHealthRatio &&
                !IsWithinEnemyRetreatDistance(unit, 0.0f);
        }

        return unit.HealthRatio > 0.0f &&
            unit.HealthRatio <= EnemyDoctrine.RetreatHealthRatio &&
            !IsWithinEnemyRetreatDistance(unit, 2.0f);
    }

    private void TickEnemyRetreat(UnitState unit, float deltaSeconds)
    {
        if (!unit.IsEnemyRetreating)
        {
            _enemyTelemetry.RetreatsOrdered++;
        }

        unit.IsEnemyRetreating = true;
        unit.TargetUnitEntityId = null;
        unit.TargetBuildingEntityId = null;
        unit.TargetBridgeId = null;
        MoveUnitToward(unit, _enemyAi.HubPosition, deltaSeconds);
        // The Hub itself is blocked space, so finishing the path means the unit got as close
        // as it can. Standing down also ends commitment, so retreat cannot re-trigger here.
        var reachedPathEnd = unit.MoveTarget is null;
        if (reachedPathEnd || IsWithinEnemyRetreatDistance(unit, 0.0f))
        {
            unit.IsEnemyRetreating = false;
            unit.IsEnemyAttackCommitted = false;
            unit.ClearPath();
        }
    }

    // Home is within one unit of the enemy Hub's outline, or two units of its marker once the
    // Hub is gone. The margin widens the band that triggers a retreat.
    private bool IsWithinEnemyRetreatDistance(UnitState unit, float marginContentUnits)
    {
        var hub = _buildings.FirstOrDefault(building =>
            building.FactionId == ContentIds.Factions.PrivateMilitary &&
            building.Definition.Id == ContentIds.Buildings.ColonyHub &&
            !building.IsDestroyed);
        return hub is null
            ? unit.Position.DistanceTo(_enemyAi.HubPosition) <= ToWorldRadius(2.0f + marginContentUnits)
            : hub.Footprint.IsWithin(unit.Position, ToWorldRadius(1.0f + marginContentUnits));
    }

    private BuildingState? GetEnemyTargetBuilding(UnitState unit, EnemyFocus? focus)
    {
        if (focus is null)
        {
            unit.IsBlockedByEnergyWall = false;
            return null;
        }

        var target = _attackAdjustment?.Supply is { IsDestroyed: false, IsPowered: true } supply &&
            EnemyKnowsRoadTo(supply.Position, unit) ? supply : FindEnemyPriorityBuilding(unit) ?? focus.Value.Building;
        var goal = target?.Position ?? focus.Value.Position;
        var blockingWall = GetBlockingEnergyWallsForFaction(unit.FactionId).FirstOrDefault(wall =>
            DoesEnergyWallBlockLine(wall, unit.Position, goal) && IsWallKnownToEnemy(wall));
        unit.IsBlockedByEnergyWall = blockingWall is not null;
        if (blockingWall is null)
        {
            return target;
        }

        if (_knownWallBlockedEnemyIds.Add(unit.EntityId))
        {
            _enemyTelemetry.WallBlocksEncountered++;
        }
        var startAnchor = FindLiveBuilding(blockingWall.StartAnchorEntityId);
        var endAnchor = FindLiveBuilding(blockingWall.EndAnchorEntityId);
        return new[] { startAnchor, endAnchor }
            .Where(anchor => anchor is not null && IsBuildingKnownToEnemy(anchor))
            .OrderBy(anchor => anchor!.Position.DistanceTo(unit.Position))
            .FirstOrDefault();
    }

    private UnitState? FindEnemyPriorityUnit(UnitState unit, float pursuitRange)
    {
        if (!unit.Definition.CanAttack || unit.Definition.AttackRange <= 0.0f)
        {
            return null;
        }

        return _units
            .Where(candidate =>
                candidate.FactionId == ContentIds.Factions.PlayerExpedition &&
                !candidate.IsDestroyed &&
                IsCurrentlyObservedByFaction(ContentIds.Factions.PrivateMilitary, candidate.Position) &&
                candidate.Position.DistanceTo(unit.Position) <= pursuitRange)
            .OrderBy(candidate => IsEnemyPrey(candidate) ? 0 : 1)
            .ThenBy(candidate => candidate.Position.DistanceTo(unit.Position))
            .FirstOrDefault();
    }

    // Units the mission makes worth chasing wherever they are seen, such as the Commander.
    internal bool IsEnemyPrey(UnitState unit) => EnemyDoctrine.HuntUnitIds.Contains(unit.Definition.Id, StringComparer.Ordinal);

    private UnitState? FindVisibleEnemyPrey()
    {
        return _units.FirstOrDefault(candidate =>
            candidate.FactionId == ContentIds.Factions.PlayerExpedition &&
            IsEnemyPrey(candidate) &&
            !candidate.IsDestroyed &&
            IsCurrentlyObservedByFaction(ContentIds.Factions.PrivateMilitary, candidate.Position));
    }

    private BuildingState? FindEnemyPriorityBuilding(UnitState unit)
    {
        return _buildings
            .Where(building =>
                building.FactionId == ContentIds.Factions.PlayerExpedition &&
                !building.IsDestroyed &&
                (EnemyDoctrine.RemembersBuildings
                    ? IsVisibleToFaction(ContentIds.Factions.PrivateMilitary, building.Position)
                    : IsCurrentlyObservedByFaction(ContentIds.Factions.PrivateMilitary, building.Position)))
            .OrderBy(building => EnemyDoctrineDefinition.RankOf(EnemyDoctrine.AttackTargets, building.Definition.Id))
            .ThenBy(building => building.Position.DistanceTo(unit.Position))
            .FirstOrDefault(building => EnemyKnowsRoadTo(building.Position));
    }
}
