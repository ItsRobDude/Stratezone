using Stratezone.Simulation.Content;

namespace Stratezone.Simulation;

// Opening patrols and the search for an opponent who settled elsewhere.
public sealed partial class RtsSimulation
{
    private UnitState? _searchScout;
    private float _nextSearchAt;

    // A mission that asks for any known building can run out of leads. Keep one spare soldier
    // looking around the approaches. The only inputs are the mission, our own fog and known roads.
    private bool SearchBeyondEnemyApproaches()
    {
        if (_enemyAi.FocusPositions.Count == 0 ||
            !EnemyDoctrine.AttackFocus.Contains(EnemyDoctrineDefinition.AnyKnownBuilding)) return false;
        return SendSearchScout(null);
    }

    // The mission can give a location to check. Only a visit tells us whether anyone is working it.
    internal void ScoutEnemyWellApproach()
    {
        foreach (var spot in _enemyAi.FocusPositions.Values)
        {
            if (!_enemyFog.IsExplored(spot) && _resourceWells.Any(well => well.Position == spot) &&
                SendSearchScout(spot)) return;
        }
    }

    private bool SendSearchScout(SimVector2? well)
    {
        if (_searchScout is { IsDestroyed: false, IsEnemyRoaming: true, IsPathBlocked: false, MoveTarget: not null }) return true;
        if (_elapsedSeconds < _nextSearchAt) return false;
        _nextSearchAt = _elapsedSeconds + EnemyDoctrine.ScoutDelaySeconds;
        var scout = SpareEnemyTroops(_enemyAi.HubPosition, forAttack: true)
            .OrderByDescending(unit => unit == _searchScout)
            .ThenByDescending(unit => unit.Definition.MovementSpeed)
            .FirstOrDefault();
        if (scout is null) return false;

        var grid = GetEnemyKnownGrid();
        var radius = UnitRadius(scout);
        var origin = well ?? _enemyAi.FocusPositions[EnemyDoctrine.AttackFocus.First(_enemyAi.FocusPositions.ContainsKey)];
        IEnumerable<SimVector2> spots = well.HasValue ? [origin] : _enemyFog.GetUnexploredCells().Select(cell => cell.Center)
            .OrderBy(spot => spot.DistanceTo(origin) + spot.DistanceTo(scout.Position));
        foreach (var spot in spots)
        {
            if (!grid.IsPassableAt(spot, radius, scout.FactionId) ||
                !PathfindingSystem.CanReach(grid, scout.Position, spot, radius, scout.FactionId)) continue;
            _searchScout = scout;
            scout.IsEnemyRoaming = true;
            SetUnitPathTo(scout, spot);
            if (!scout.IsPathBlocked) _nextSearchAt = _elapsedSeconds;
            return true;
        }
        return false;
    }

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

        var scout = SpareEnemyTroops(_enemyAi.HubPosition, forAttack: true)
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
        if (_enemyTelemetry.PatrolAreasVisited < _enemyPatrolDestinationIndexes.Count)
        {
            _enemyTelemetry.PatrolAreasVisited = _enemyPatrolDestinationIndexes.Count(index =>
                IsExploredByFaction(ContentIds.Factions.PrivateMilitary, _enemyAi.PatrolPositions[index]));
        }

        if (_enemyAi.PatrolPositions.Count == 0 ||
            _enemyAi.Profile.MaxPatrolDispatches <= 0 ||
            _enemyPatrolDispatches >= _enemyAi.Profile.MaxPatrolDispatches ||
            _elapsedSeconds < _nextEnemyPatrolDispatchSeconds ||
            _elapsedSeconds >= _enemyAi.Profile.FirstAttackDelaySeconds)
        {
            return;
        }

        var patrolGroupSize = Math.Max(1, _enemyAi.Profile.PatrolGroupSize);
        // Reuse a scout who has returned to the rally point before taking another defender.
        var idleCombatUnits = SpareEnemyTroops(_enemyAi.HubPosition, forAttack: true)
            .Where(unit => !unit.IsEnemyRoaming || unit.MoveTarget is null)
            .OrderByDescending(unit => unit.IsEnemyRoaming)
            .Take(patrolGroupSize)
            .ToArray();
        if (idleCombatUnits.Length == 0)
        {
            _nextEnemyPatrolDispatchSeconds = _elapsedSeconds + Math.Max(1.0f, _enemyAi.Profile.PatrolIntervalSeconds);
            return;
        }

        var destinationIndex = SelectEnemyPatrolDestinationIndex();
        if (destinationIndex < 0)
        {
            _nextEnemyPatrolDispatchSeconds = _elapsedSeconds + Math.Max(1.0f, _enemyAi.Profile.PatrolIntervalSeconds);
            return;
        }

        var destination = _enemyAi.PatrolPositions[destinationIndex];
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

        var first = (_enemyPatrolDispatches + _enemyPatrolDestinationOffset) % positions.Count;
        var repeat = -1;
        for (var offset = 0; offset < positions.Count; offset++)
        {
            var index = (first + offset) % positions.Count;
            if (!EnemyKnowsRoadTo(positions[index])) continue;
            if (!_enemyPatrolDestinationIndexes.Contains(index)) return index;
            if (repeat < 0) repeat = index;
        }
        return repeat;
    }

    private void TickEnemyScout(UnitState unit, float deltaSeconds)
    {
        if (unit == _searchScout)
        {
            // Let the next search start here, without a round trip to the rally point.
            if (!unit.IsPathBlocked && unit.RequestedMoveTarget is { } spot)
                MoveUnitToward(unit, spot, deltaSeconds);
            else
            {
                unit.IsEnemyRoaming = false;
                StandDownEnemy(unit);
                _searchScout = null;
            }
            return;
        }
        var isAlmostThere = unit.MoveTarget is not { } next || unit.Position.DistanceTo(next) < 24.0f;
        MoveUnitToward(unit, isAlmostThere ? _enemyAi.RallyPosition : unit.MoveTarget!.Value, deltaSeconds);
    }
}
