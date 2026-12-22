namespace Stratezone.Simulation;

public sealed partial class RtsSimulation
{
    // Rebuild lazily on the first move of each step. A bucket spans two maximum
    // radii plus a tick's travel. Neighbor lists hold live positions as units move.
    private const float TrafficCell = 144;
    private readonly Dictionary<(int, int), List<UnitState>> _traffic = [];
    private readonly List<UnitState> _nearby = [];
    private long _trafficStep = -1;

    private static (int, int) TrafficKey(SimVector2 p) =>
        ((int)MathF.Floor(p.X / TrafficCell), (int)MathF.Floor(p.Y / TrafficCell));

    private void GatherTraffic(UnitState mover, float distance)
    {
        if (_trafficStep != StepIndex)
        {
            _trafficStep = StepIndex;
            foreach (var bucket in _traffic.Values) bucket.Clear();
            foreach (var unit in _units)
            {
                if (unit.IsDestroyed) continue;
                var key = TrafficKey(unit.Position);
                if (!_traffic.TryGetValue(key, out var bucket)) _traffic[key] = bucket = [];
                bucket.Add(unit);
            }
        }

        _nearby.Clear();
        var (x, y) = TrafficKey(mover.Position);
        for (var row = y - 1; row <= y + 1; row++)
        for (var column = x - 1; column <= x + 1; column++)
        {
            if (!_traffic.TryGetValue((column, row), out var bucket)) continue;
            foreach (var other in bucket)
                if (other != mover && !other.IsDestroyed && other.FactionId == mover.FactionId &&
                    other.Position.DistanceTo(mover.Position) < UnitRadius(mover) + UnitRadius(other) + distance)
                    _nearby.Add(other);
        }
    }

    private static bool CanSpread(UnitState unit) =>
        unit.TargetBuildingEntityId == null && unit.TargetUnitEntityId == null && unit.TargetBridgeId == null &&
        unit.RepairTargetBuildingEntityId == null && unit.RepairTargetBridgeId == null &&
        !unit.IsEnemyAttackCommitted && !unit.IsEnemyRoaming;

    private SimVector2 SteerPastAllies(UnitState unit, SimVector2 waypoint, SimVector2 step, float distance)
    {
        if (_navigationGrid == null || _units.Count < 2) return step;
        GatherTraffic(unit, distance);
        if (_nearby.Count == 0) return step;
        var start = unit.Position;
        var radius = UnitRadius(unit);
        bool Clear(SimVector2 point)
        {
            foreach (var other in _nearby)
            {
                var gap = MathF.Min(radius + UnitRadius(other), other.Position.DistanceTo(start));
                if (SimulationGeometry.DistancePointToSegment(other.Position, start, point) + 0.001f < gap) return false;
            }
            return true;
        }

        if (Clear(step)) return step;

        // Pushed past a corner he still has to touch, while an ally comes for the same corner from the other side:
        // both would wait forever. If the next stretch is open from here, the corner no longer matters.
        if (unit.CurrentWaypointIndex + 1 < unit.PathWaypoints.Count &&
            _navigationGrid.HasLineOfSight(start, unit.PathWaypoints[unit.CurrentWaypointIndex + 1], radius, unit.FactionId))
        {
            unit.AdvanceWaypoint();
            return start;
        }

        foreach (var other in _nearby)
        {
            if (other.MoveTarget != null || other.Position.DistanceTo(waypoint) >= radius + UnitRadius(other)) continue;
            // A parked ally occupies the requested endpoint. Stop alongside it.
            // An intermediate corner cannot be claimed by a stationary unit.
            if (waypoint == unit.MoveTarget && CanSpread(unit))
            {
                unit.ClearPath();
                return start;
            }
            return step;
        }

        // Use the distance budget for the sidestep. The existing waypoint must
        // remain reachable in a straight line, including at a clipped corner.
        var forward = (waypoint - start).Normalized();
        var side = new SimVector2(-forward.Y, forward.X);
        ReadOnlySpan<float> angles = [25, -25, 50, -50, 70, -70, 90, -90];
        foreach (var angle in angles)
        {
            var radians = angle * MathF.PI / 180;
            var next = start + (forward * MathF.Cos(radians) + side * MathF.Sin(radians)) * distance;
            if (Clear(next) && _navigationGrid.HasLineOfSight(start, next, radius, unit.FactionId) &&
                _navigationGrid.HasLineOfSight(next, waypoint, radius, unit.FactionId)) return next;
        }

        // Friendly bodies are soft in a choke. Buildings, walls and terrain remain solid.
        return step;
    }

    private void SpreadArrival(UnitState unit)
    {
        if (!CanSpread(unit)) return;

        var radius = ToWorldRadius(unit.Definition.SpawnRadius);
        bool Occupied(SimVector2 point) => _units.Any(other =>
            other != unit && !other.IsDestroyed && other.FactionId == unit.FactionId &&
            (other.MoveTarget == null || other.ReservingStop) &&
            point.DistanceTo(other.MoveTarget ?? other.Position) < radius + ToWorldRadius(other.Definition.SpawnRadius));
        if (!Occupied(unit.Position)) return;

        var grid = GetNavigationGrid();
        var cell = grid.FindNearestCell(unit.Position, 24, index =>
        {
            var stop = grid.CellCenter(index);
            return grid.IsPassableAt(stop, radius, unit.FactionId) && !Occupied(stop) &&
                grid.HasLineOfSight(unit.Position, stop, UnitRadius(unit), unit.FactionId);
        });
        if (cell < 0) return;
        var destination = grid.CellCenter(cell);
        unit.SetPath(destination, [destination]);
        unit.ReservingStop = true;
        unit.PathRevision = grid.Revision;
    }
}
