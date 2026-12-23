using Stratezone.Simulation.Content;

namespace Stratezone.Simulation;

// How high the ground is, in content units (meters), measured once per map on a 1 m grid.
// The 3D ground, the slopes that block movement and the flat spots for buildings all come from here.
public sealed class HeightField
{
    public const float CellSize = RtsSimulation.ContentUnitScale;

    // The scenery goes on past the edge of the map, so the ground does too.
    public const int Margin = 24;

    private readonly float[] _heights;
    private readonly float _steepest;
    private readonly float _steepestForBuilding;

    private HeightField(PlayableBounds bounds, IReadOnlyList<HeightShapeDefinition> shapes, ElevationRulesDefinition rules)
    {
        Origin = new SimVector2(bounds.MinX - (Margin * CellSize), bounds.MinY - (Margin * CellSize));
        Columns = (int)MathF.Ceiling(bounds.Width / CellSize) + (2 * Margin) + 1;
        Rows = (int)MathF.Ceiling(bounds.Height / CellSize) + (2 * Margin) + 1;
        _heights = new float[Columns * Rows];
        _steepest = RiseOf(rules.MaxWalkableSlopeDegrees);
        _steepestForBuilding = RiseOf(rules.MaxBuildingSlopeDegrees);
        foreach (var shape in shapes) Raise(shape);
        Highest = _heights.Max();
    }

    // Null when the whole map is flat. Nothing else has to be asked then.
    public static HeightField? Create(MapDefinition? map, ElevationRulesDefinition rules) =>
        map is null || map.HeightShapes.Count == 0 ? null : new HeightField(map.PlayableBounds, map.HeightShapes, rules);

    public SimVector2 Origin { get; }
    public int Columns { get; }
    public int Rows { get; }
    public float Highest { get; }

    public float HeightAt(SimVector2 position)
    {
        var x = Math.Clamp((position.X - Origin.X) / CellSize, 0.0f, Columns - 1.001f);
        var y = Math.Clamp((position.Y - Origin.Y) / CellSize, 0.0f, Rows - 1.001f);
        var cell = ((int)y * Columns) + (int)x;
        var (right, down) = (x - (int)x, y - (int)y);
        var north = _heights[cell] + ((_heights[cell + 1] - _heights[cell]) * right);
        var south = _heights[cell + Columns] + ((_heights[cell + Columns + 1] - _heights[cell + Columns]) * right);
        return north + ((south - north) * down);
    }

    // Meters up for every meter across, uphill.
    public float SlopeAt(SimVector2 position)
    {
        const float half = CellSize * 0.5f;
        var across = HeightAt(position + new SimVector2(half, 0)) - HeightAt(position - new SimVector2(half, 0));
        var along = HeightAt(position + new SimVector2(0, half)) - HeightAt(position - new SimVector2(0, half));
        return MathF.Sqrt((across * across) + (along * along));
    }

    public bool IsTooSteepToWalk(SimVector2 position) => SlopeAt(position) > _steepest;

    // A building needs nearly level ground under all of it.
    public bool IsLevelUnder(BuildingFootprint footprint)
    {
        const float step = CellSize * 0.5f;
        var steps = (int)MathF.Ceiling(footprint.BoundingRadius / step);
        for (var y = -steps; y <= steps; y++)
        {
            for (var x = -steps; x <= steps; x++)
            {
                var point = footprint.Origin + new SimVector2(x * step, y * step);
                if (footprint.IsWithin(point, step) && SlopeAt(point) > _steepestForBuilding) return false;
            }
        }

        return true;
    }

    // Shapes never add up. Where two of them meet, the higher one counts.
    private void Raise(HeightShapeDefinition shape)
    {
        for (var row = 0; row < Rows; row++)
        {
            for (var column = 0; column < Columns; column++)
            {
                var cell = (row * Columns) + column;
                _heights[cell] = MathF.Max(_heights[cell], shape.HeightAt(Origin + new SimVector2(column * CellSize, row * CellSize)));
            }
        }
    }

    private static float RiseOf(float degrees) => MathF.Tan(degrees * MathF.PI / 180.0f);
}
