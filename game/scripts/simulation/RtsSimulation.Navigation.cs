namespace Stratezone.Simulation;

public sealed partial class RtsSimulation
{
    private NavigationGrid? _navigationGrid;
    private NavigationGrid? _enemyKnownGrid;
    private float? _smallestUnitRadius;

    internal int DebugNavigationRebuildCount => _navigationGrid?.DebugRebuildCount ?? 0;

    // Reachability questions ("can anyone walk there?") use the smallest unit.
    private float SmallestUnitRadius => _smallestUnitRadius ??= ToWorldRadius(_catalog.Units.Values.Min(unit => unit.CollisionRadius));

    public bool IsReachableForFaction(string factionId, SimVector2 start, SimVector2 destination)
    {
        var grid = GetNavigationGrid();
        return PathfindingSystem.CanReach(grid, start, destination, SmallestUnitRadius, factionId, grid.FootprintContaining(destination));
    }

    internal static float UnitRadius(UnitState unit)
    {
        return ToWorldRadius(unit.Definition.CollisionRadius);
    }

    // The cached clearance field. It rebuilds only when buildings, walls, or bridges changed.
    internal NavigationGrid GetNavigationGrid()
    {
        _navigationGrid ??= new NavigationGrid(_playableBounds, Ground);
        _navigationGrid.Refresh(_buildings, GetNavigationWalls(), _map?.TerrainRegions ?? [], _bridges);
        return _navigationGrid;
    }

    // The same map with every player building the enemy has never seen left out. Its plans use this one,
    // so it finds out about a wall by walking up to it.
    private NavigationGrid GetEnemyKnownGrid()
    {
        _enemyKnownGrid ??= new NavigationGrid(_playableBounds, Ground);
        _enemyKnownGrid.Refresh(
            _buildings.Where(IsBuildingKnownToEnemy).ToArray(),
            GetNavigationWalls(IsWallKnownToEnemy),
            _map?.TerrainRegions ?? [],
            _bridges,
            terrainSource: _navigationGrid);
        return _enemyKnownGrid;
    }

    // Expeditions take the road they know about and walk up to whatever turns out to be in the way.
    private static bool PlansWithWhatItHasSeen(UnitState unit) =>
        unit.IsEnemyAttackCommitted || unit.IsEnemyRoaming || unit.SquadSite is not null ||
        (unit.FactionId == ContentIds.Factions.PrivateMilitary && unit.RepairTargetBridgeId is not null);

    // Keep the two revisions distinct when a soldier changes jobs. A hidden placement
    // must not cause a new route or a new firing spot on the expedition's map.
    private int MapRevisionFor(UnitState unit) =>
        PlansWithWhatItHasSeen(unit) ? -(_enemyKnownGrid?.Revision ?? 0) : _navigationGrid!.Revision;

    private bool IsBuildingKnownToEnemy(BuildingState building) =>
        building.FactionId == ContentIds.Factions.PrivateMilitary ||
        IsVisibleToFaction(ContentIds.Factions.PrivateMilitary, building.Position);

    private bool IsWallKnownToEnemy(EnergyWallSegment wall) =>
        (FindLiveBuilding(wall.StartAnchorEntityId) is { } start && IsBuildingKnownToEnemy(start)) ||
        (FindLiveBuilding(wall.EndAnchorEntityId) is { } end && IsBuildingKnownToEnemy(end));

    private PathResult FindUnitPath(UnitState unit, SimVector2 target)
    {
        return PathfindingSystem.FindPath(GetNavigationGrid(), unit.Position, target, UnitRadius(unit), unit.FactionId);
    }

    internal List<NavigationWall> GetNavigationWalls(Func<EnergyWallSegment, bool>? include = null)
    {
        var walls = new List<NavigationWall>(_energyWalls.Count);
        foreach (var wall in _energyWalls)
        {
            if (include?.Invoke(wall) == false) continue;
            var owner = FindLiveBuilding(wall.StartAnchorEntityId);
            if (owner is not null)
            {
                walls.Add(new NavigationWall(wall, owner.FactionId));
            }
        }

        return walls;
    }
}
