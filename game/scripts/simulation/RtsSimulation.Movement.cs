namespace Stratezone.Simulation;

public sealed partial class RtsSimulation
{
    private readonly HashSet<(int CrusherId, int TargetId)> _crushContactsThisStep = [];

    public void CommandUnitMove(int unitEntityId, SimVector2 position)
    {
        var unit = FindLiveUnit(unitEntityId);
        if (unit is null)
        {
            return;
        }

        unit.ClearPath();
        unit.ClearCommandTargets(clearAttackPresentation: true);
        SetUnitPathTo(unit, position);
    }

    public void CommandUnitAttackUnit(int unitEntityId, int targetUnitEntityId, SimVector2 formationOffset = default)
    {
        var unit = FindLiveUnit(unitEntityId);
        var target = FindLiveUnit(targetUnitEntityId);
        if (unit is null || target is null || unit.FactionId == target.FactionId)
        {
            return;
        }

        var kneels = unit.IsToldToKneel;
        unit.ClearPath();
        unit.ClearCommandTargets();
        unit.TargetUnitEntityId = target.EntityId;
        unit.TargetFormationOffset = formationOffset;
        unit.IsToldToKneel = kneels && IsOrderedTargetInRange(unit);
    }

    public void CommandUnitAttackBuilding(int unitEntityId, int targetBuildingEntityId, SimVector2 formationOffset = default)
    {
        var unit = FindLiveUnit(unitEntityId);
        var target = FindLiveBuilding(targetBuildingEntityId);
        if (unit is null || target is null || unit.FactionId == target.FactionId)
        {
            return;
        }

        var kneels = unit.IsToldToKneel;
        unit.ClearPath();
        unit.ClearCommandTargets();
        unit.TargetBuildingEntityId = target.EntityId;
        unit.TargetFormationOffset = formationOffset;
        unit.IsToldToKneel = kneels && IsOrderedTargetInRange(unit);
    }

    public void CommandUnitAttackBridge(int unitEntityId, string targetBridgeId, SimVector2 formationOffset = default)
    {
        var unit = FindLiveUnit(unitEntityId);
        var target = FindBridge(targetBridgeId);
        if (unit is null || target is null || !target.IsIntact)
        {
            return;
        }

        var kneels = unit.IsToldToKneel;
        unit.ClearPath();
        unit.ClearCommandTargets();
        unit.TargetBridgeId = target.Id;
        unit.TargetFormationOffset = formationOffset;
        unit.IsToldToKneel = kneels && IsOrderedTargetInRange(unit);
    }

    public bool IsLineBlockedByEnergyWall(SimVector2 start, SimVector2 end)
    {
        return _energyWalls.Any(wall => DoesEnergyWallBlockLine(wall, start, end));
    }

    private void MoveUnitToward(UnitState unit, SimVector2 target, float deltaSeconds)
    {
        if (unit.MoveTarget == target && unit.RequestedMoveTarget is { } requested) target = requested;
        // A blocked unit waits for the map to change, so make sure the grid is current.
        if (unit.IsPathBlocked) GetNavigationGrid();
        var mapChanged = _navigationGrid != null && unit.PathRevision != MapRevisionFor(unit);
        if (!mapChanged && unit.HasAlreadyArrivedFor(target)) return;
        if (mapChanged || NeedsNewPath(unit, target))
        {
            SetUnitPathTo(unit, target);
        }

        if (unit.IsPathBlocked)
        {
            return;
        }

        var remainingDistance = unit.Definition.MovementSpeed * CombatMovementScale * deltaSeconds;
        // Consume a distance budget, including across turns. Reaching a waypoint must
        // not cost an extra simulation step or give a free four-unit position snap.
        while (unit.CurrentWaypoint is { } waypoint)
        {
            var direction = waypoint - unit.Position;
            var distance = direction.Length();
            if (distance <= 0.0001f)
            {
                unit.AdvanceWaypoint();
                continue;
            }
            if (remainingDistance <= 0) break;
            var traveled = MathF.Min(remainingDistance, distance);
            var start = unit.Position;
            var step = traveled >= distance ? waypoint : start + direction.Normalized() * traveled;
            unit.Position = SteerPastAllies(unit, waypoint, step, traveled);
            if (unit.Position == start) break;
            CombatResolver.TryCrushInfantry(unit, start, unit.Position, _units, _crushContactsThisStep);
            remainingDistance -= traveled;
            if (unit.Position == waypoint) unit.AdvanceWaypoint();
            else break;
        }
        if (unit.CurrentWaypoint is null)
        {
            var goal = unit.RequestedMoveTarget;
            unit.ClearPath();
            // Whoever stopped in front of something has to look again from there.
            unit.NoteArrival(unit.IsPathCutShort ? null : goal);
            SpreadArrival(unit);
        }
    }

    private void SetUnitPathTo(UnitState unit, SimVector2 target)
    {
        DebugPathRequestCount++;
        var grid = GetNavigationGrid();
        unit.IsPathCutShort = false;
        PathResult? path = null;
        if (PlansWithWhatItHasSeen(unit))
        {
            var avoid = unit.IsEnemyAttackCommitted && !unit.IsEnemyRetreating && unit.TargetUnitEntityId is null
                ? _attackAdjustment?.Avoid : null;
            var planned = PathfindingSystem.FindPath(GetEnemyKnownGrid(), unit.Position, target, UnitRadius(unit), unit.FactionId, avoid);
            var walkable = PathfindingSystem.FollowUntilBlocked(planned, grid, unit.Position, target, UnitRadius(unit), unit.FactionId);
            unit.IsPathCutShort = walkable.Success && walkable.Destination != planned.Destination;
            // Standing right in front of whatever is in the way, he can see the way round.
            if (walkable.Success) path = walkable;
        }

        path ??= FindUnitPath(unit, target);
        unit.PathRevision = MapRevisionFor(unit);
        if (!path.Success && _energyWalls.Count > 0)
        {
            path = PathfindingSystem.FindPathUpToWall(grid, unit.Position, target, UnitRadius(unit), unit.FactionId);
            unit.IsPathCutShort = path.Success;
        }

        if (path.Success)
        {
            unit.SetPath(target, path.Destination, path.Waypoints);
            unit.IsBlockedByEnergyWall = false;
            return;
        }

        unit.SetPathBlocked(target, path.Message);
        unit.IsBlockedByEnergyWall = FindBlockingEnergyWallForFaction(unit.FactionId, unit.Position, target) is not null;
    }

    // A point outside the building, standOffDistance from the wall nearest to `from`.
    private static SimVector2 GetBuildingApproachPoint(SimVector2 from, BuildingState target, float standOffDistance)
    {
        var nearestWall = target.Footprint.ClosestPoint(from);
        var directionFromWall = (from - nearestWall).Normalized();
        if (directionFromWall.Length() <= 0.0001f)
        {
            directionFromWall = (from - target.Position).Normalized();
        }

        if (directionFromWall.Length() <= 0.0001f)
        {
            directionFromWall = new SimVector2(-1.0f, 0.0f);
        }

        return nearestWall + (directionFromWall * standOffDistance);
    }

    private static bool NeedsNewPath(UnitState unit, SimVector2 target)
    {
        if (unit.MoveTarget is null)
        {
            return true;
        }

        // Searching again from the same spot gives the same answer until the grid changes.
        if (unit.IsPathBlocked)
        {
            return unit.MoveTarget.Value.DistanceTo(target) > 32.0f;
        }

        // Compare against what was requested, not the substituted fallback, so a unit headed
        // for a blocked point does not repath every tick.
        var requested = unit.RequestedMoveTarget ?? unit.MoveTarget.Value;
        return unit.PathWaypoints.Count == 0 || requested.DistanceTo(target) > 32.0f;
    }

    private EnergyWallSegment? FindBlockingEnergyWall(SimVector2 start, SimVector2 end)
    {
        return _energyWalls.FirstOrDefault(wall => DoesEnergyWallBlockLine(wall, start, end));
    }

    private EnergyWallSegment? FindBlockingEnergyWallForFaction(string factionId, SimVector2 start, SimVector2 end)
    {
        return GetBlockingEnergyWallsForFaction(factionId)
            .FirstOrDefault(wall => DoesEnergyWallBlockLine(wall, start, end));
    }

    private bool IsBuildingFootprintBlockedByEnergyWall(BuildingFootprint footprint, bool enemyPlan)
    {
        return _energyWalls.Any(wall =>
            (!enemyPlan || IsWallKnownToEnemy(wall)) &&
            footprint.DistanceToSegment(wall.ExtendedStart, wall.ExtendedEnd) <= EnergyWallSegment.PlacementBuffer);
    }

    private static bool DoesEnergyWallBlockLine(EnergyWallSegment wall, SimVector2 start, SimVector2 end)
    {
        return SimulationGeometry.DistanceSegmentToSegment(start, end, wall.ExtendedStart, wall.ExtendedEnd) <= EnergyWallSegment.BlockingClearance;
    }

    private IReadOnlyList<EnergyWallSegment> GetBlockingEnergyWallsForFaction(string factionId)
    {
        return _energyWalls
            .Where(wall =>
            {
                var startAnchor = FindLiveBuilding(wall.StartAnchorEntityId);
                return startAnchor is not null && startAnchor.FactionId != factionId;
            })
            .ToArray();
    }
}
