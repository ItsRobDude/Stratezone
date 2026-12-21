using Stratezone.Simulation.Content;

namespace Stratezone.Simulation.Tools;

[Flags]
internal enum MapAccess
{
    Blocked = 0,
    Infantry = 1,
    Rover = 2,
    MediumTank = 4,
    HeavyTank = 8,
    All = Infantry | Rover | MediumTank | HeavyTank
}

internal enum RouteStatus { Direct, Detour, StartBlocked, EndBlocked, Disconnected }

internal readonly record struct ClearanceSpan(SimVector2 Corner, float Width, float Height, MapAccess Access);
internal sealed record EditorRoute(MapAccess Unit, RouteStatus Status, IReadOnlyList<SimVector2> Waypoints);

// One snapshot of the *edited* starting layout. This uses the mission factory so moved
// buildings, power links and mission-specific bridge overrides match play from F5.
internal sealed class MapEditorPathing
{
    private readonly NavigationGrid _grid;
    private readonly string _faction;
    private readonly (MapAccess Unit, float Radius)[] _profiles;

    public PlayableBounds Bounds { get; }
    public IReadOnlyList<ClearanceSpan> Spans { get; }

    public MapEditorPathing(ContentCatalog catalog, RtsSimulation simulation, string faction)
    {
        _grid = simulation.GetNavigationGrid();
        _faction = faction;
        Bounds = simulation.PlayableBounds;
        _profiles =
        [
            (MapAccess.Infantry, Radius(ContentIds.Units.Rifleman)),
            (MapAccess.Rover, Radius(ContentIds.Units.Rover)),
            (MapAccess.MediumTank, Radius(ContentIds.Units.MediumTank)),
            (MapAccess.HeavyTank, Radius(ContentIds.Units.Tank))
        ];
        Spans = BuildSpans();

        float Radius(string id) => RtsSimulation.ToWorldRadius(catalog.GetUnit(id).CollisionRadius);
    }

    // A span represents adjacent cell centers with identical clearance for these units.
    // Keep all the small openings while avoiding a draw command per cell.
    private IReadOnlyList<ClearanceSpan> BuildSpans()
    {
        var result = new List<ClearanceSpan>();
        const float size = NavigationGrid.CellSize;
        for (var row = 0; row < _grid.Rows; row++)
        {
            var y = Bounds.MinY + row * size;
            var first = 0;
            var previous = MapAccess.All;
            for (var col = 0; col <= _grid.Columns; col++)
            {
                var current = col == _grid.Columns ? MapAccess.All : CellAccess(row * _grid.Columns + col);
                if (current == previous) continue;
                if (previous != MapAccess.All)
                {
                    var x = Bounds.MinX + first * size;
                    result.Add(new ClearanceSpan(new SimVector2(x, y),
                        MathF.Min((col - first) * size, Bounds.MaxX - x),
                        MathF.Min(size, Bounds.MaxY - y), previous));
                }

                first = col;
                previous = current;
            }
        }
        return result;
    }

    private MapAccess CellAccess(int cell)
    {
        var access = MapAccess.Blocked;
        foreach (var (unit, radius) in _profiles)
        {
            if (_grid.IsPassable(cell, radius, _faction)) access |= unit;
        }
        return access;
    }

    public IReadOnlyList<EditorRoute> Probe(SimVector2 start, SimVector2 end)
    {
        var routes = new List<EditorRoute>();
        foreach (var (unit, radius) in _profiles)
        {
            // Normal orders can escape an obstructed start or stop near a target.
            // Neither proves that a designer's exact pair of endpoints is usable.
            if (!_grid.IsPassableAt(start, radius, _faction))
                routes.Add(new(unit, RouteStatus.StartBlocked, []));
            else if (!_grid.IsPassableAt(end, radius, _faction))
                routes.Add(new(unit, RouteStatus.EndBlocked, []));
            else
            {
                var path = PathfindingSystem.FindPath(_grid, start, end, radius, _faction);
                routes.Add(path.Success && path.Destination == end
                    ? new(unit, path.Waypoints.Count <= 1 ? RouteStatus.Direct : RouteStatus.Detour, path.Waypoints)
                    : new(unit, RouteStatus.Disconnected, []));
            }
        }
        return routes;
    }
}

public sealed partial class MapEditorSession
{
    internal MapEditorPathing? BuildPathingPreview(ContentCatalog catalog, string faction)
    {
        if (_sourceMission is null || _sourceMap is null ||
            ValidateContent().Any(issue => issue.Severity == MapEditorValidationSeverity.Error)) return null;

        var runtime = MissionRuntimeFactory.Create(catalog, ApplyToMission(_sourceMission), ApplyToMap(_sourceMap));
        return new MapEditorPathing(catalog, runtime.Simulation, faction);
    }
}
