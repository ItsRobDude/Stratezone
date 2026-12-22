namespace Stratezone.Simulation;

public sealed partial class RtsSimulation
{
    // Who stands where, so nobody has to look at every unit on the map. Rebuild lazily on the first
    // use in each step. A bucket spans two maximum radii plus a tick's travel. Units keep moving
    // during the step, so always check their live position and look StepTravel further.
    private const float TrafficCell = 144;
    internal const float StepTravel = 24;
    private readonly Dictionary<(int, int), List<UnitState>> _traffic = [];
    private readonly Dictionary<(int, int), List<(SimVector2 Spot, float Radius)>> _claimedSpots = [];
    private readonly List<UnitState> _nearEnemyHome = [];
    private readonly List<UnitState> _nearby = [];
    private long _trafficStep = -1;

    private static (int, int) TrafficKey(SimVector2 p) =>
        ((int)MathF.Floor(p.X / TrafficCell), (int)MathF.Floor(p.Y / TrafficCell));

    private static void PutInBucket<T>(Dictionary<(int, int), List<T>> buckets, SimVector2 point, T item)
    {
        var key = TrafficKey(point);
        if (!buckets.TryGetValue(key, out var bucket)) buckets[key] = bucket = [];
        bucket.Add(item);
    }

    private void EnsureTraffic()
    {
        if (_trafficStep == StepIndex) return;
        _trafficStep = StepIndex;
        foreach (var bucket in _traffic.Values) bucket.Clear();
        _nearEnemyHome.Clear();
        var home = ToWorldRadius(EnemyDoctrine.HomeRadius) + StepTravel;
        foreach (var unit in _units)
        {
            if (unit.IsDestroyed) continue;
            PutInBucket(_traffic, unit.Position, unit);
            if (IsArmedPlayerTroop(unit) && unit.Position.DistanceTo(_enemyAi.HubPosition) <= home) _nearEnemyHome.Add(unit);
        }
    }

    // Of two at the same distance, the one who came first.
    internal UnitState? FindNearestFoe(SimVector2 from, float range, string factionId)
    {
        EnsureTraffic();
        var needsExploredGround = factionId == ContentIds.Factions.PlayerExpedition;
        var reach = new SimVector2(range + StepTravel, range + StepTravel);
        var (firstColumn, firstRow) = TrafficKey(from - reach);
        var (lastColumn, lastRow) = TrafficKey(from + reach);
        UnitState? nearest = null;
        var nearestDistance = range;
        for (var row = firstRow; row <= lastRow; row++)
        for (var column = firstColumn; column <= lastColumn; column++)
        {
            if (!_traffic.TryGetValue((column, row), out var bucket)) continue;
            foreach (var candidate in bucket)
            {
                if (candidate.IsDestroyed || candidate.FactionId == factionId) continue;
                var distance = candidate.Position.DistanceTo(from);
                if (!(distance < nearestDistance ||
                    (distance == nearestDistance && (nearest is null || candidate.EntityId < nearest.EntityId)))) continue;
                if (needsExploredGround && !IsVisibleToFaction(factionId, candidate.Position)) continue;
                nearest = candidate;
                nearestDistance = distance;
            }
        }

        return nearest;
    }

    private void GatherTraffic(UnitState mover, float distance)
    {
        EnsureTraffic();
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
        foreach (var bucket in _claimedSpots.Values) bucket.Clear();
        foreach (var other in _units)
        {
            if (other == unit || other.IsDestroyed || other.FactionId != unit.FactionId ||
                (other.MoveTarget != null && !other.ReservingStop)) continue;
            var spot = other.MoveTarget ?? other.Position;
            PutInBucket(_claimedSpots, spot, (spot, ToWorldRadius(other.Definition.SpawnRadius)));
        }

        bool Occupied(SimVector2 point)
        {
            var (x, y) = TrafficKey(point);
            for (var row = y - 1; row <= y + 1; row++)
            for (var column = x - 1; column <= x + 1; column++)
            {
                if (!_claimedSpots.TryGetValue((column, row), out var bucket)) continue;
                foreach (var claim in bucket)
                    if (point.DistanceTo(claim.Spot) < radius + claim.Radius) return true;
            }
            return false;
        }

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
