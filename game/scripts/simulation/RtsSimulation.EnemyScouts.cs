namespace Stratezone.Simulation;

// Early looks at the map, before the first attack.
public sealed partial class RtsSimulation
{
    private void DispatchEnemyScout()
    {
        if (_enemyAi.PatrolPositions.Count > 0)
        {
            return;
        }

        if (_enemyOfficer.ScoutDispatched ||
            _elapsedSeconds < EnemyDoctrine.ScoutDelaySeconds ||
            _elapsedSeconds >= _enemyAi.Profile.FirstAttackDelaySeconds)
        {
            return;
        }

        var scout = _units
            .Where(unit => IsIdleEnemyTroop(unit) && IsFitEnemyTroop(unit) && unit.Reaction == UnitReaction.None)
            .OrderByDescending(unit => unit.Definition.MovementSpeed)
            .ThenBy(unit => unit.Position.DistanceTo(_enemyAi.HubPosition))
            .FirstOrDefault();
        if (scout is null)
        {
            return;
        }

        scout.IsEnemyRoaming = true;
        _enemyOfficer.ScoutDispatched = true;
        SetUnitPathTo(scout, _enemyAi.RallyPosition);
    }

    private void DispatchEnemyPatrol()
    {
        if (_enemyAi.PatrolPositions.Count == 0 ||
            _enemyAi.Profile.MaxPatrolDispatches <= 0 ||
            _enemyPatrolDispatches >= _enemyAi.Profile.MaxPatrolDispatches ||
            _elapsedSeconds < _nextEnemyPatrolDispatchSeconds ||
            _elapsedSeconds >= _enemyAi.Profile.FirstAttackDelaySeconds)
        {
            return;
        }

        var patrolGroupSize = Math.Max(1, _enemyAi.Profile.PatrolGroupSize);
        var idleCombatUnits = _units
            .Where(unit => IsIdleEnemyTroop(unit) && IsFitEnemyTroop(unit) && !unit.IsEnemyRoaming && unit.Reaction == UnitReaction.None)
            .OrderBy(unit => unit.Position.DistanceTo(_enemyAi.HubPosition))
            .Take(patrolGroupSize)
            .ToArray();
        if (idleCombatUnits.Length == 0)
        {
            _nextEnemyPatrolDispatchSeconds = _elapsedSeconds + Math.Max(1.0f, _enemyAi.Profile.PatrolIntervalSeconds);
            return;
        }

        var destinationIndex = SelectEnemyPatrolDestinationIndex();
        var destination = _enemyAi.PatrolPositions[destinationIndex];
        if (!IsReachableForFaction(ContentIds.Factions.PrivateMilitary, _enemyAi.HubPosition, destination))
        {
            _nextEnemyPatrolDispatchSeconds = _elapsedSeconds + Math.Max(1.0f, _enemyAi.Profile.PatrolIntervalSeconds);
            return;
        }

        foreach (var unit in idleCombatUnits)
        {
            unit.IsEnemyRoaming = true;
            unit.IsEnemyRetreating = false;
            unit.TargetUnitEntityId = null;
            unit.TargetBuildingEntityId = null;
            unit.TargetBridgeId = null;
            SetUnitPathTo(unit, destination);
        }

        _enemyPatrolDestinationIndexes.Add(destinationIndex);
        _enemyPatrolDispatches++;
        _enemyTelemetry.PatrolDispatches = _enemyPatrolDispatches;
        _enemyTelemetry.PatrolAreasVisited = _enemyPatrolDestinationIndexes.Count;
        _nextEnemyPatrolDispatchSeconds = _elapsedSeconds + Math.Max(1.0f, _enemyAi.Profile.PatrolIntervalSeconds);
    }

    private int SelectEnemyPatrolDestinationIndex()
    {
        var positions = _enemyAi.PatrolPositions;
        if (positions.Count == 0)
        {
            return 0;
        }

        if (_enemyPatrolDestinationOffset < 0)
        {
            _enemyPatrolDestinationOffset = _enemyPatrolRandom.Next(positions.Count);
        }

        return (_enemyPatrolDispatches + _enemyPatrolDestinationOffset) % positions.Count;
    }

    private void TickEnemyScout(UnitState unit, float deltaSeconds)
    {
        var isAlmostThere = unit.MoveTarget is not { } next || unit.Position.DistanceTo(next) < 24.0f;
        MoveUnitToward(unit, isAlmostThere ? _enemyAi.RallyPosition : unit.MoveTarget!.Value, deltaSeconds);
    }
}
