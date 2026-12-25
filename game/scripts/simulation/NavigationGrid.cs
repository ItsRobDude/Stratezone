using Stratezone.Simulation.Content;

namespace Stratezone.Simulation;

// An energy wall segment and the faction that owns it; it blocks every other faction.
internal readonly record struct NavigationWall(EnergyWallSegment Segment, string OwnerFactionId);

// Cached clearance field over the playable bounds (Track A2). Each cell stores the distance
// from its center to the nearest building or blocking terrain, so a cell is passable for a
// unit when that distance is at least the unit's collision radius. Layers rebuild only when
// their inputs change: buildings, energy walls, or terrain and bridge state.
internal sealed partial class NavigationGrid
{
    public const float CellSize = 8.0f;

    // Pass this in place of a faction ID to route as if no energy wall stood.
    public const string IgnoreWalls = "";

    // Clearance is tracked up to this distance; it must exceed the largest unit radius.
    public const float MaxClearance = 64.0f;

    private readonly PlayableBounds _bounds;
    private readonly HeightField? _ground;
    // Slopes and blocking regions as if no bridge stood. They only change with the map.
    private bool[]? _tooSteep;
    private bool[]? _coveredByRegion;
    private readonly float[] _terrainClearance;
    private readonly float[] _buildingClearance;
    private readonly float[] _clearance;
    private readonly Dictionary<string, bool[]> _wallMasksByOwner;
    private readonly Dictionary<(float Radius, string FactionId), int[]> _components = [];
    private readonly Dictionary<(SimVector2 Start, SimVector2 Destination, float Radius, string Faction, BuildingFootprint? Target), bool> _reachability = [];
    private readonly bool _frozen;
    private readonly NavigationGrid? _source;
    private readonly BuildingFootprint? _extraFootprint;
    private readonly List<NavigationWall> _walls = [];
    private readonly bool[] _nearWalls;
    private int[] _reachabilityStamp = [];
    private int _reachabilityGeneration;
    private readonly PriorityQueue<int, float> _reachabilityFrontier = new();

    private readonly List<BuildingFootprint> _footprintKey = [];
    private readonly HashSet<BuildingFootprint> _goneFootprints = [];
    private readonly List<BuildingFootprint> _newFootprints = [];
    private readonly List<(int Start, int End, string Owner)> _wallKey = [];
    private readonly List<(BridgeState Bridge, bool Intact)> _bridgeKey = [];
    private IReadOnlyList<MapRegionDefinition>? _regionKey;
    private bool _terrainBuilt;

    private float[] _searchCost = [];
    private int[] _searchParent = [];
    private int[] _searchStamp = [];
    private int _searchGeneration;

    public NavigationGrid(PlayableBounds bounds, HeightField? ground = null)
    {
        _bounds = bounds;
        _ground = ground;
        Columns = Math.Max(1, (int)MathF.Ceiling(bounds.Width / CellSize));
        Rows = Math.Max(1, (int)MathF.Ceiling(bounds.Height / CellSize));
        _terrainClearance = new float[CellCount];
        _buildingClearance = new float[CellCount];
        _clearance = new float[CellCount];
        _nearWalls = new bool[CellCount];
        _wallMasksByOwner = new Dictionary<string, bool[]>(StringComparer.Ordinal);
        Array.Fill(_terrainClearance, MaxClearance);
        Array.Fill(_buildingClearance, MaxClearance);
        Array.Fill(_clearance, MaxClearance);
    }

    private NavigationGrid(NavigationGrid source, BuildingFootprint extraFootprint)
    {
        _bounds = source._bounds;
        Columns = source.Columns;
        Rows = source.Rows;
        _terrainClearance = source._terrainClearance;
        _buildingClearance = source._buildingClearance;
        _clearance = source._clearance;
        _wallMasksByOwner = source._wallMasksByOwner;
        _nearWalls = source._nearWalls;
        _walls = source._walls;
        _footprintKey = source._footprintKey;
        _regionKey = source._regionKey;
        _source = source;
        _extraFootprint = extraFootprint;
        _frozen = true;
    }

    public int Columns { get; }
    public int Rows { get; }
    public int CellCount => Columns * Rows;
    public int Revision { get; private set; }
    internal int DebugRebuildCount => Revision;
    internal int DebugPathSearchCount { get; private set; }

    public void Refresh(
        IReadOnlyList<BuildingState> buildings,
        IReadOnlyList<NavigationWall> walls,
        IReadOnlyList<MapRegionDefinition> regions,
        IReadOnlyList<BridgeState> bridges,
        NavigationGrid? terrainSource = null)
    {
        if (_frozen)
        {
            throw new InvalidOperationException("A what-if navigation grid cannot be refreshed.");
        }

        var terrainChanged = RefreshTerrainKey(regions, bridges);
        var buildingsChanged = RefreshBuildingKey(buildings);
        var wallsChanged = RefreshWallKey(walls);
        if (!terrainChanged && !buildingsChanged && !wallsChanged)
        {
            return;
        }

        Revision++;
        if (terrainChanged && !TryCopyTerrain(terrainSource))
        {
            RebuildTerrain(regions, bridges);
        }

        if (wallsChanged)
        {
            RebuildWalls(walls);
        }

        if (buildingsChanged)
        {
            RestampChangedFootprints();
        }

        if (terrainChanged)
        {
            CombineLayers(new CellArea(0, 0, Columns - 1, Rows - 1));
        }

        _components.Clear();
        _reachability.Clear();
    }

    // A temporary read-only overlay, consumed before the source grid's next refresh.
    // The candidate changes passability without cloning or relabeling the base layers.
    public NavigationGrid WithExtraFootprint(BuildingFootprint footprint)
    {
        return new NavigationGrid(this, footprint);
    }

    public bool IsPassable(int cell, float radius, string factionId)
    {
        return _clearance[cell] >= radius && !IsWallBlocked(cell, factionId) &&
            (_source is null || _source.IsPassable(cell, radius, factionId)) &&
            IsExtraFootprintClear(CellCenter(cell), radius);
    }

    public float ClearanceAt(int cell)
    {
        return _extraFootprint is null
            ? _clearance[cell]
            : MathF.Min(_source!.ClearanceAt(cell), _extraFootprint.DistanceTo(CellCenter(cell)));
    }

    public bool IsPassableAt(SimVector2 point, float radius, string factionId)
    {
        return _bounds.Contains(point, -radius) && IsPassable(CellIndexAt(point), radius, factionId) &&
            IsGeometrySegmentPassable(point, point, radius, factionId);
    }

    public int CellIndexAt(SimVector2 point)
    {
        var x = Math.Clamp((int)MathF.Floor((point.X - _bounds.MinX) / CellSize), 0, Columns - 1);
        var y = Math.Clamp((int)MathF.Floor((point.Y - _bounds.MinY) / CellSize), 0, Rows - 1);
        return (y * Columns) + x;
    }

    public SimVector2 CellCenter(int cell)
    {
        var x = cell % Columns;
        var y = cell / Columns;
        return new SimVector2(
            _bounds.MinX + (x * CellSize) + (CellSize * 0.5f),
            _bounds.MinY + (y * CellSize) + (CellSize * 0.5f));
    }

    public SimVector2 ClampToBounds(SimVector2 point)
    {
        return new SimVector2(
            Math.Clamp(point.X, _bounds.MinX, _bounds.MaxX),
            Math.Clamp(point.Y, _bounds.MinY, _bounds.MaxY));
    }

    // Connected-region label for a cell (-1 when impassable). Two cells with the same label
    // are mutually reachable for that radius and faction, so reachability is one lookup.
    public int ComponentOf(int cell, float radius, string factionId)
    {
        if (!_components.TryGetValue((radius, factionId), out var labels))
        {
            labels = LabelComponents(radius, factionId);
            _components[(radius, factionId)] = labels;
        }

        return labels[cell];
    }

    public BuildingFootprint? FootprintContaining(SimVector2 point)
    {
        return _footprintKey.FirstOrDefault(footprint => footprint.Contains(point));
    }

    internal bool TryGetReachability(SimVector2 start, SimVector2 destination, float radius, string factionId, BuildingFootprint? target, out bool reachable)
    {
        reachable = false;
        return _source is null && _reachability.TryGetValue((start, destination, radius, factionId, target), out reachable);
    }

    internal void CacheReachability(SimVector2 start, SimVector2 destination, float radius, string factionId, BuildingFootprint? target, bool reachable)
    {
        if (_source is null) _reachability[(start, destination, radius, factionId, target)] = reachable;
    }

    // Base-grid connectivity is a label lookup. A candidate overlay needs only a
    // goal-directed reachability search, using reusable scratch storage on the source.
    public bool AreConnected(int start, int goal, float radius, string factionId)
    {
        if (!IsPassable(start, radius, factionId) || !IsPassable(goal, radius, factionId)) return false;
        if (_source is null)
        {
            var component = ComponentOf(start, radius, factionId);
            return component >= 0 && ComponentOf(goal, radius, factionId) == component;
        }

        var (stamp, generation, frontier) = BeginReachabilitySearch();
        float Priority(int cell)
        {
            var dx = (cell % Columns) - (goal % Columns);
            var dy = (cell / Columns) - (goal / Columns);
            return (dx * dx) + (dy * dy);
        }

        stamp[start] = generation;
        frontier.Enqueue(start, Priority(start));
        Span<int> neighbors = stackalloc int[8];
        while (frontier.TryDequeue(out var cell, out _))
        {
            if (cell == goal) return true;
            var count = GetNeighbors(cell, radius, factionId, neighbors);
            for (var index = 0; index < count; index++)
            {
                var neighbor = neighbors[index];
                if (stamp[neighbor] == generation) continue;
                stamp[neighbor] = generation;
                frontier.Enqueue(neighbor, Priority(neighbor));
            }
        }

        return false;
    }

    private (int[] Stamp, int Generation, PriorityQueue<int, float> Frontier) BeginReachabilitySearch()
    {
        if (_source is not null) return _source.BeginReachabilitySearch();
        if (_reachabilityStamp.Length != CellCount) _reachabilityStamp = new int[CellCount];
        _reachabilityFrontier.Clear();
        return (_reachabilityStamp, ++_reachabilityGeneration, _reachabilityFrontier);
    }

    internal void RecordPathSearch()
    {
        if (_source is not null) _source.RecordPathSearch();
        else DebugPathSearchCount++;
    }

    // The accepted cell nearest to `point`, searching square rings out to `maxRings`; -1 if none.
    public int FindNearestCell(SimVector2 point, int maxRings, Func<int, bool> accept)
    {
        var center = CellIndexAt(point);
        var centerX = center % Columns;
        var centerY = center / Columns;
        var best = -1;
        var bestDistance = float.MaxValue;
        for (var ring = 0; ring <= maxRings; ring++)
        {
            // Every cell in this ring is at least (ring - 1) cells from the point.
            if (best >= 0 && (ring - 1) * CellSize > bestDistance)
            {
                break;
            }

            for (var y = centerY - ring; y <= centerY + ring; y++)
            {
                if (y < 0 || y >= Rows)
                {
                    continue;
                }

                var onEdgeRow = y == centerY - ring || y == centerY + ring;
                for (var x = centerX - ring; x <= centerX + ring; x += onEdgeRow ? 1 : ring * 2)
                {
                    if (x >= 0 && x < Columns)
                    {
                        var cell = (y * Columns) + x;
                        var distance = CellCenter(cell).DistanceTo(point);
                        if (distance < bestDistance && accept(cell))
                        {
                            best = cell;
                            bestDistance = distance;
                        }
                    }

                    if (ring == 0)
                    {
                        break;
                    }
                }
            }
        }

        return best;
    }

    // Reusable A* buffers; generation stamps avoid clearing them between searches.
    internal (float[] Cost, int[] Parent, int[] Stamp, int Generation) BeginSearch()
    {
        if (_source is not null) return _source.BeginSearch();
        if (_searchStamp.Length != CellCount)
        {
            _searchCost = new float[CellCount];
            _searchParent = new int[CellCount];
            _searchStamp = new int[CellCount];
            _searchGeneration = 0;
        }

        _searchGeneration++;
        return (_searchCost, _searchParent, _searchStamp, _searchGeneration);
    }

    private bool IsWallBlocked(int cell, string factionId)
    {
        if (factionId == IgnoreWalls) return false;
        foreach (var (owner, mask) in _wallMasksByOwner)
        {
            if (mask[cell] && !string.Equals(owner, factionId, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    // The scout and the player use the same land. Copy only the terrain layer,
    // never the clearance after buildings and walls have been applied.
    private bool TryCopyTerrain(NavigationGrid? source)
    {
        if (source is null || !source._terrainBuilt || source._bounds != _bounds ||
            !ReferenceEquals(source._ground, _ground) || !ReferenceEquals(source._regionKey, _regionKey) ||
            !source._bridgeKey.SequenceEqual(_bridgeKey)) return false;

        // These two masks never change in place. Each grid owns its bridge-dependent distances.
        _tooSteep = source._tooSteep;
        _coveredByRegion = source._coveredByRegion;
        source._terrainClearance.CopyTo(_terrainClearance, 0);
        return true;
    }

    private bool RefreshTerrainKey(IReadOnlyList<MapRegionDefinition> regions, IReadOnlyList<BridgeState> bridges)
    {
        var changed = !_terrainBuilt || !ReferenceEquals(_regionKey, regions) || _bridgeKey.Count != bridges.Count;
        for (var index = 0; !changed && index < bridges.Count; index++)
        {
            changed = _bridgeKey[index] != (bridges[index], bridges[index].IsIntact);
        }

        if (changed)
        {
            if (!ReferenceEquals(_regionKey, regions)) _coveredByRegion = null;
            _regionKey = regions;
            _bridgeKey.Clear();
            foreach (var bridge in bridges) _bridgeKey.Add((bridge, bridge.IsIntact));
            _terrainBuilt = true;
        }

        return changed;
    }

    private bool RefreshBuildingKey(IReadOnlyList<BuildingState> buildings)
    {
        var index = 0;
        var changed = false;
        foreach (var building in buildings)
        {
            if (building.IsDestroyed)
            {
                continue;
            }

            if (index >= _footprintKey.Count || !ReferenceEquals(_footprintKey[index], building.Footprint))
            {
                changed = true;
                break;
            }

            index++;
        }

        changed |= !changed && index != _footprintKey.Count;
        if (changed)
        {
            _goneFootprints.Clear();
            _goneFootprints.UnionWith(_footprintKey);
            _newFootprints.Clear();
            _footprintKey.Clear();
            foreach (var building in buildings)
            {
                if (building.IsDestroyed) continue;
                _footprintKey.Add(building.Footprint);
                if (!_goneFootprints.Remove(building.Footprint)) _newFootprints.Add(building.Footprint);
            }
        }

        return changed;
    }

    private bool RefreshWallKey(IReadOnlyList<NavigationWall> walls)
    {
        var changed = walls.Count != _wallKey.Count;
        for (var index = 0; !changed && index < walls.Count; index++)
        {
            var wall = walls[index];
            changed = _wallKey[index] != (wall.Segment.StartAnchorEntityId, wall.Segment.EndAnchorEntityId, wall.OwnerFactionId);
        }

        if (changed)
        {
            _wallKey.Clear();
            _wallKey.AddRange(walls.Select(wall => (wall.Segment.StartAnchorEntityId, wall.Segment.EndAnchorEntityId, wall.OwnerFactionId)));
        }

        return changed;
    }

    private void RebuildTerrain(IReadOnlyList<MapRegionDefinition> regions, IReadOnlyList<BridgeState> bridges)
    {
        _tooSteep ??= FindSteepCells();
        _coveredByRegion ??= FindRegionCells(regions);
        var blocked = new bool[CellCount];
        var anyBlocked = false;
        for (var cell = 0; cell < CellCount; cell++)
        {
            // An intact bridge must cover the whole cell before it removes that blocker.
            blocked[cell] = _tooSteep[cell] || (_coveredByRegion[cell] && !IsBridged(cell, bridges));
            anyBlocked |= blocked[cell];
        }

        if (!anyBlocked)
        {
            Array.Fill(_terrainClearance, MaxClearance);
            return;
        }

        var squared = SquaredDistanceTransform(blocked);
        for (var cell = 0; cell < CellCount; cell++)
        {
            var distance = (float)(Math.Sqrt(squared[cell]) * CellSize) - (CellSize * 0.5f);
            _terrainClearance[cell] = blocked[cell] ? 0.0f : Math.Clamp(distance, 0.0f, MaxClearance);
        }
    }

    private bool IsBridged(int cell, IReadOnlyList<BridgeState> bridges)
    {
        foreach (var bridge in bridges)
        {
            if (bridge.IsIntact && BridgeCoversCell(bridge, CellCenter(cell))) return true;
        }

        return false;
    }

    private bool[] FindSteepCells()
    {
        var steep = new bool[CellCount];
        if (_ground is null) return steep;
        for (var cell = 0; cell < CellCount; cell++) steep[cell] = _ground.IsTooSteepToWalk(CellCenter(cell));
        return steep;
    }

    // Every cell that touches blocking terrain, including barriers smaller than a cell.
    private bool[] FindRegionCells(IReadOnlyList<MapRegionDefinition> regions)
    {
        var covered = new bool[CellCount];
        foreach (var region in regions.Where(region => region.BlocksMovement))
        {
            if (region.Outline is { } outline)
            {
                CoverPolygon(outline, covered);
                continue;
            }

            var halfExtent = region.Shape == "circle"
                ? new SimVector2(region.Radius, region.Radius)
                : region.Size * 0.5f;
            ForEachCellIn(region.Center - halfExtent, region.Center + halfExtent, cell =>
            {
                covered[cell] |= RegionOverlapsCell(region, CellCenter(cell));
            });
        }

        return covered;
    }

    // Fills each row between the shores, then adds the cells a shore only cuts through.
    private void CoverPolygon(MapPolygon outline, bool[] covered)
    {
        var crossings = new List<float>();
        var area = AreaBetween(outline.Min, outline.Max);
        for (var y = area.MinY; y <= area.MaxY; y++)
        {
            outline.CrossingsAt(CellCenter(y * Columns).Y, crossings);
            for (var index = 0; index + 1 < crossings.Count; index += 2)
            {
                var first = Math.Max(0, (int)MathF.Ceiling(((crossings[index] - _bounds.MinX) / CellSize) - 0.5f));
                var last = Math.Min(Columns - 1, (int)MathF.Floor(((crossings[index + 1] - _bounds.MinX) / CellSize) - 0.5f));
                for (var x = first; x <= last; x++) covered[(y * Columns) + x] = true;
            }
        }

        foreach (var (start, end) in outline.Edges)
        {
            var min = new SimVector2(MathF.Min(start.X, end.X), MathF.Min(start.Y, end.Y));
            var max = new SimVector2(MathF.Max(start.X, end.X), MathF.Max(start.Y, end.Y));
            ForEachCellIn(min, max, cell =>
            {
                covered[cell] = covered[cell] ||
                    ConvexShape.Rect(CellCenter(cell), new SimVector2(CellSize, CellSize)).DistanceToSegment(start, end) <= 0.0f;
            });
        }
    }

    // One building only changes the clearance around itself, so the rest of the map is left alone.
    // The result is the same as measuring every building again.
    private void RestampChangedFootprints()
    {
        foreach (var gone in _goneFootprints)
        {
            var area = AreaAround(gone);
            ForEachCellIn(area, cell => _buildingClearance[cell] = MaxClearance);
            foreach (var footprint in _footprintKey)
            {
                StampFootprint(footprint, area.Overlap(AreaAround(footprint)));
            }

            CombineLayers(area);
        }

        foreach (var footprint in _newFootprints)
        {
            var area = AreaAround(footprint);
            StampFootprint(footprint, area);
            CombineLayers(area);
        }
    }

    private CellArea AreaAround(BuildingFootprint footprint)
    {
        var reach = new SimVector2(footprint.BoundingRadius + MaxClearance, footprint.BoundingRadius + MaxClearance);
        return AreaBetween(footprint.Origin - reach, footprint.Origin + reach);
    }

    private void StampFootprint(BuildingFootprint footprint, CellArea area)
    {
        ForEachCellIn(area, cell =>
        {
            var distance = footprint.DistanceTo(CellCenter(cell));
            if (distance < _buildingClearance[cell])
            {
                _buildingClearance[cell] = distance;
            }
        });
    }

    private void RebuildWalls(IReadOnlyList<NavigationWall> walls)
    {
        _wallMasksByOwner.Clear();
        _walls.Clear();
        _walls.AddRange(walls);
        Array.Fill(_nearWalls, false);
        var nearWallDistance = EnergyWallSegment.BlockingClearance + (CellSize * 1.41421356f);
        var reach = new SimVector2(nearWallDistance, nearWallDistance);
        foreach (var wall in walls)
        {
            if (!_wallMasksByOwner.TryGetValue(wall.OwnerFactionId, out var mask))
            {
                mask = new bool[CellCount];
                _wallMasksByOwner[wall.OwnerFactionId] = mask;
            }

            var start = wall.Segment.ExtendedStart;
            var end = wall.Segment.ExtendedEnd;
            var min = new SimVector2(MathF.Min(start.X, end.X), MathF.Min(start.Y, end.Y)) - reach;
            var max = new SimVector2(MathF.Max(start.X, end.X), MathF.Max(start.Y, end.Y)) + reach;
            ForEachCellIn(min, max, cell =>
            {
                var distance = SimulationGeometry.DistancePointToSegment(CellCenter(cell), start, end);
                if (distance <= nearWallDistance) _nearWalls[cell] = true;
                if (distance <= EnergyWallSegment.BlockingClearance)
                {
                    mask[cell] = true;
                }
            });
        }
    }

    private void CombineLayers(CellArea area)
    {
        ForEachCellIn(area, cell =>
        {
            var point = CellCenter(cell);
            var border = MathF.Min(MathF.Min(point.X - _bounds.MinX, _bounds.MaxX - point.X),
                MathF.Min(point.Y - _bounds.MinY, _bounds.MaxY - point.Y));
            _clearance[cell] = MathF.Min(border, MathF.Min(_terrainClearance[cell], _buildingClearance[cell]));
        });
    }

    // Both corners included. Empty when a maximum is below its minimum.
    private readonly record struct CellArea(int MinX, int MinY, int MaxX, int MaxY)
    {
        public CellArea Overlap(CellArea other) => new(
            Math.Max(MinX, other.MinX), Math.Max(MinY, other.MinY), Math.Min(MaxX, other.MaxX), Math.Min(MaxY, other.MaxY));
    }

    private CellArea AreaBetween(SimVector2 min, SimVector2 max)
    {
        var minCell = CellIndexAt(min);
        var maxCell = CellIndexAt(max);
        return new CellArea(minCell % Columns, minCell / Columns, maxCell % Columns, maxCell / Columns);
    }

    private void ForEachCellIn(SimVector2 min, SimVector2 max, Action<int> visit) => ForEachCellIn(AreaBetween(min, max), visit);

    private void ForEachCellIn(CellArea area, Action<int> visit)
    {
        for (var y = area.MinY; y <= area.MaxY; y++)
        {
            for (var x = area.MinX; x <= area.MaxX; x++)
            {
                visit((y * Columns) + x);
            }
        }
    }

    // Which cells belong together, by the same moves A* uses: diagonals need both orthogonal neighbors open.
    // A label is the number of one cell in the region. It means nothing by itself, only compare them.
    // This runs for every unit size whenever the map changes, so it looks at each pair of neighbors once,
    // joins open ground first, and asks for exact geometry only where that could still join two regions.
    private int[] LabelComponents(float radius, string factionId)
    {
        var labels = new int[CellCount];
        var isClear = new bool[CellCount];
        var reach = radius + NeighborReach;
        for (var cell = 0; cell < CellCount; cell++)
        {
            labels[cell] = IsPassable(cell, radius, factionId) ? cell : -1;
            isClear[cell] = labels[cell] >= 0 && IsFarFromObstacles(cell, reach);
        }

        int RootOf(int cell)
        {
            while (labels[cell] != cell) cell = labels[cell] = labels[labels[cell]];
            return cell;
        }

        void Join(int cell, int neighbor, bool exact)
        {
            if (exact == (isClear[cell] && isClear[neighbor])) return;
            var first = RootOf(cell);
            var second = RootOf(neighbor);
            if (first == second || (exact && !IsGeometrySegmentPassable(CellCenter(cell), CellCenter(neighbor), radius, factionId))) return;
            labels[Math.Max(first, second)] = Math.Min(first, second);
        }

        foreach (var exact in new[] { false, true })
        {
            for (var y = 0; y < Rows; y++)
            {
                for (var x = 0; x < Columns; x++)
                {
                    var cell = (y * Columns) + x;
                    if (labels[cell] < 0) continue;
                    var west = x > 0 && labels[cell - 1] >= 0;
                    var north = y > 0 && labels[cell - Columns] >= 0;
                    var northWest = west && north && labels[cell - Columns - 1] >= 0;
                    // In the middle of open ground the three of them are joined already.
                    if (!exact && northWest && isClear[cell] && isClear[cell - 1] && isClear[cell - Columns] && isClear[cell - Columns - 1])
                    {
                        labels[cell] = labels[cell - 1];
                        continue;
                    }

                    if (west) Join(cell, cell - 1, exact);
                    if (north) Join(cell, cell - Columns, exact);
                    if (northWest) Join(cell, cell - Columns - 1, exact);
                    // The other diagonal of the same square.
                    if (north && x + 1 < Columns && labels[cell + 1] >= 0 && labels[cell - Columns + 1] >= 0)
                    {
                        Join(cell, cell - Columns + 1, exact);
                    }
                }
            }
        }

        for (var cell = 0; cell < CellCount; cell++)
        {
            if (labels[cell] >= 0) labels[cell] = RootOf(cell);
        }

        return labels;
    }

    // Writes the passable neighbors of `cell` into `output` and returns how many there are.
    internal int GetNeighbors(int cell, float radius, string factionId, Span<int> output)
    {
        var x = cell % Columns;
        var y = cell / Columns;
        var count = 0;
        for (var dy = -1; dy <= 1; dy++)
        {
            for (var dx = -1; dx <= 1; dx++)
            {
                if ((dx == 0 && dy == 0) || !IsOpen(x + dx, y + dy, radius, factionId))
                {
                    continue;
                }

                if (dx != 0 && dy != 0 &&
                    (!IsOpen(x + dx, y, radius, factionId) || !IsOpen(x, y + dy, radius, factionId)))
                {
                    continue;
                }

                var neighbor = ((y + dy) * Columns) + x + dx;
                if (!IsNeighborSegmentPassable(cell, neighbor, radius, factionId)) continue;
                output[count++] = neighbor;
            }
        }

        return count;
    }

    private bool IsOpen(int x, int y, float radius, string factionId)
    {
        return x >= 0 && y >= 0 && x < Columns && y < Rows && IsPassable((y * Columns) + x, radius, factionId);
    }

    // Exact squared Euclidean distance (in cells) to the nearest blocked cell, using
    // Felzenszwalb and Huttenlocher's separable transform.
    private double[] SquaredDistanceTransform(bool[] blocked)
    {
        // Larger than any real squared distance on this grid, yet small enough to keep
        // the parabola intersections precise.
        var unreached = (double)(Columns + Rows) * (Columns + Rows);
        var result = new double[CellCount];
        for (var cell = 0; cell < CellCount; cell++)
        {
            result[cell] = blocked[cell] ? 0.0 : unreached;
        }

        var length = Math.Max(Columns, Rows);
        var line = new double[length];
        var output = new double[length];
        var hulls = new int[length];
        var bounds = new double[length + 1];

        for (var x = 0; x < Columns; x++)
        {
            for (var y = 0; y < Rows; y++)
            {
                line[y] = result[(y * Columns) + x];
            }

            Transform1D(line, Rows, output, hulls, bounds);
            for (var y = 0; y < Rows; y++)
            {
                result[(y * Columns) + x] = output[y];
            }
        }

        for (var y = 0; y < Rows; y++)
        {
            Array.Copy(result, y * Columns, line, 0, Columns);
            Transform1D(line, Columns, output, hulls, bounds);
            Array.Copy(output, 0, result, y * Columns, Columns);
        }

        return result;
    }

    private static void Transform1D(double[] f, int n, double[] d, int[] v, double[] z)
    {
        var k = 0;
        v[0] = 0;
        z[0] = double.NegativeInfinity;
        z[1] = double.PositiveInfinity;
        for (var q = 1; q < n; q++)
        {
            var s = Intersection(f, q, v[k]);
            while (s <= z[k])
            {
                k--;
                s = Intersection(f, q, v[k]);
            }

            k++;
            v[k] = q;
            z[k] = s;
            z[k + 1] = double.PositiveInfinity;
        }

        k = 0;
        for (var q = 0; q < n; q++)
        {
            while (z[k + 1] < q)
            {
                k++;
            }

            var offset = q - v[k];
            d[q] = (offset * offset) + f[v[k]];
        }
    }

    private static double Intersection(double[] f, int q, int p)
    {
        return ((f[q] + ((double)q * q)) - (f[p] + ((double)p * p))) / ((2.0 * q) - (2.0 * p));
    }
}
