namespace Stratezone.Simulation;

public sealed partial class RtsSimulation
{
    private const int SpawnFallbackRings = 32;
    internal int DebugSpawnSearchCount { get; private set; }

    private bool TryFindHubSpawnPoint(NavigationGrid grid, BuildingState hub, float radius, out SimVector2 point)
    {
        DebugSpawnSearchCount++;
        var exit = hub.ExitPoint ?? throw new InvalidOperationException("A spawning building needs an exit point.");
        if (grid.IsPassableAt(exit, radius, hub.FactionId) &&
            grid.HasLineOfSight(exit, grid.CellCenter(grid.CellIndexAt(exit)), radius, hub.FactionId))
        {
            point = exit;
            return true;
        }

        // At the map edge, search inward from its boundary. Otherwise the escape
        // starts at the door and cannot jump a wall into another pocket.
        var origin = grid.ClampToBounds(exit);
        var cell = grid.FindNearestCell(origin, SpawnFallbackRings, candidate =>
            grid.IsPassable(candidate, radius, hub.FactionId) &&
            grid.CanEscapeTo(origin, grid.CellCenter(candidate), radius, hub.FactionId));
        point = cell < 0 ? exit : grid.CellCenter(cell);
        return cell >= 0;
    }

    private void StepUnitClearOfHub(UnitState unit, BuildingState hub)
    {
        var outward = (hub.ExitPoint!.Value - hub.Position).Normalized();
        var target = unit.Position + outward * MathF.Max(ContentUnitScale, UnitRadius(unit) * 2.0f);
        DebugPathRequestCount++;
        var path = FindUnitPath(unit, target);
        if (path.Success && path.Destination.DistanceTo(unit.Position) > 0.001f)
        {
            // Follow the resolved point so a blocked step-out does not repath
            // toward its original, unreachable target every simulation tick.
            unit.SetPath(path.Destination, path.Waypoints);
        }
    }
}
