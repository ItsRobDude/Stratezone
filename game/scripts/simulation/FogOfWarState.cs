namespace Stratezone.Simulation;

public sealed class FogOfWarState
{
    // Units may look a little past the edge of the map. Nothing further out is kept.
    private const int Margin = 8;

    // One entry per cell. A cell is visible when it was seen since the last BeginVisibilityUpdate.
    private readonly int _columns;
    private readonly int _rows;
    private readonly int[] _lastSeen;
    private readonly bool[] _explored;
    private int _update = 1;

    public FogOfWarState(float minX, float maxX, float minY, float maxY, float cellSize)
    {
        MinX = minX;
        MaxX = maxX;
        MinY = minY;
        MaxY = maxY;
        CellSize = cellSize;
        _columns = ToCellX(maxX) + 1 + (2 * Margin);
        _rows = ToCellY(maxY) + 1 + (2 * Margin);
        _lastSeen = new int[_columns * _rows];
        _explored = new bool[_columns * _rows];
    }

    public float MinX { get; }
    public float MaxX { get; }
    public float MinY { get; }
    public float MaxY { get; }
    public float CellSize { get; }
    public bool EditorReveal { get; set; }
    public int ExploredRevision { get; private set; }

    public void BeginVisibilityUpdate()
    {
        _update++;
    }

    public void Reveal(SimVector2 position, float radius)
    {
        var minCellX = Math.Max(-Margin, ToCellX(position.X - radius));
        var maxCellX = Math.Min(_columns - Margin - 1, ToCellX(position.X + radius));
        var minCellY = Math.Max(-Margin, ToCellY(position.Y - radius));
        var maxCellY = Math.Min(_rows - Margin - 1, ToCellY(position.Y + radius));

        for (var cellX = minCellX; cellX <= maxCellX; cellX++)
        {
            for (var cellY = minCellY; cellY <= maxCellY; cellY++)
            {
                var center = ToCenter(cellX, cellY);
                if (center.DistanceTo(position) > radius + (CellSize * 0.75f))
                {
                    continue;
                }

                var index = IndexOf(cellX, cellY);
                _lastSeen[index] = _update;
                if (_explored[index]) continue;
                _explored[index] = true;
                ExploredRevision++;
            }
        }
    }

    public bool IsVisible(SimVector2 position)
    {
        if (EditorReveal)
        {
            return true;
        }

        var index = IndexOf(position);
        return index >= 0 && _lastSeen[index] == _update;
    }

    public bool IsExplored(SimVector2 position)
    {
        if (EditorReveal)
        {
            return true;
        }

        var index = IndexOf(position);
        return index >= 0 && _explored[index];
    }

    public IEnumerable<FogCell> GetUnexploredCells()
    {
        if (EditorReveal)
        {
            yield break;
        }

        var minCellX = ToCellX(MinX);
        var maxCellX = ToCellX(MaxX);
        var minCellY = ToCellY(MinY);
        var maxCellY = ToCellY(MaxY);

        for (var cellX = minCellX; cellX <= maxCellX; cellX++)
        {
            for (var cellY = minCellY; cellY <= maxCellY; cellY++)
            {
                if (_explored[IndexOf(cellX, cellY)])
                {
                    continue;
                }

                yield return new FogCell(cellX, cellY, ToCenter(cellX, cellY), CellSize);
            }
        }
    }

    private int IndexOf(int cellX, int cellY)
    {
        return ((cellY + Margin) * _columns) + cellX + Margin;
    }

    // -1 when the point is too far outside the map.
    private int IndexOf(SimVector2 position)
    {
        var cellX = ToCellX(position.X);
        var cellY = ToCellY(position.Y);
        return cellX < -Margin || cellY < -Margin || cellX >= _columns - Margin || cellY >= _rows - Margin
            ? -1
            : IndexOf(cellX, cellY);
    }

    private int ToCellX(float value)
    {
        return (int)MathF.Floor((value - MinX) / CellSize);
    }

    private int ToCellY(float value)
    {
        return (int)MathF.Floor((value - MinY) / CellSize);
    }

    private SimVector2 ToCenter(int cellX, int cellY)
    {
        return new SimVector2(
            MinX + (cellX * CellSize) + (CellSize * 0.5f),
            MinY + (cellY * CellSize) + (CellSize * 0.5f));
    }
}
