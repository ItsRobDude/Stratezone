using Stratezone.Simulation.Content;

namespace Stratezone.Simulation;

public sealed partial class RtsSimulation
{
    private const int SpawnFallbackRings = 32;
    internal int DebugSpawnSearchCount { get; private set; }

    // A hull needs room to appear at rest, even when its travel width is smaller.
    // Treat other departures as reservations, including ones earlier in this tick.
    private bool IsSpawnSpaceFree(SimVector2 point, float radius, UnitState? except = null)
    {
        foreach (var other in _units)
        {
            if (other == except || other.IsDestroyed) continue;
            var separation = radius + ToWorldRadius(other.Definition.SpawnRadius);
            if (point.DistanceTo(other.Position) < separation ||
                (other.ReservingStop && other.MoveTarget is { } stop && point.DistanceTo(stop) < separation))
                return false;
        }
        return true;
    }

    private bool TryFindSpawnPoint(NavigationGrid grid, SimVector2 origin, SimVector2 preferred, UnitDefinition definition,
        string faction, out SimVector2 point, out bool crowded)
    {
        var radius = ToWorldRadius(definition.SpawnRadius);
        var width = ToWorldRadius(definition.CollisionRadius);
        var occupied = false;
        bool Fits(SimVector2 candidate)
        {
            if (!grid.IsPassableAt(candidate, radius, faction) ||
                !grid.CanEscapeTo(origin, candidate, width, faction)) return false;
            if (IsSpawnSpaceFree(candidate, radius)) return true;
            occupied = true;
            return false;
        }

        origin = grid.ClampToBounds(origin);
        if (Fits(preferred) && grid.HasLineOfSight(preferred, grid.CellCenter(grid.CellIndexAt(preferred)), width, faction))
        {
            point = preferred;
            crowded = false;
            return true;
        }

        var cell = grid.FindNearestCell(origin, SpawnFallbackRings, index => Fits(grid.CellCenter(index)));
        point = cell < 0 ? origin : grid.CellCenter(cell);
        crowded = occupied;
        return cell >= 0;
    }

    private void StepUnitClearOfHub(NavigationGrid grid, UnitState unit, BuildingState hub)
    {
        DebugPathRequestCount++;
        var forward = (hub.ExitPoint!.Value - hub.Position).Normalized();
        var across = new SimVector2(forward.Y, -forward.X);
        var radius = ToWorldRadius(unit.Definition.SpawnRadius);
        var stride = 2 * radius + 4;
        // Only short, unobstructed segments. If the pocket has no room to step,
        // keep the already legal spawn rather than pathing around a wall.
        ReadOnlySpan<float> angles = [0, -65, 65, -90, 90, -30, 30];
        foreach (var degrees in angles)
        {
            var radians = degrees * MathF.PI / 180;
            var heading = forward * MathF.Cos(radians) + across * MathF.Sin(radians);
            var stop = unit.Position + heading * stride;
            if (!grid.IsPassableAt(stop, radius, unit.FactionId) ||
                !IsSpawnSpaceFree(stop, radius, unit) ||
                !grid.HasLineOfSight(unit.Position, stop, UnitRadius(unit), unit.FactionId)) continue;
            if (_units.Any(other => other != unit && !other.IsDestroyed &&
                SimulationGeometry.DistancePointToSegment(other.Position, unit.Position, stop) <
                UnitRadius(unit) + UnitRadius(other))) continue;

            unit.SetPath(stop, [stop]);
            unit.ReservingStop = true;
            unit.PathRevision = grid.Revision;
            return;
        }
    }
}
