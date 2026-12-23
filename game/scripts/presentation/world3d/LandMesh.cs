using Godot;
using Stratezone.Simulation;
using Stratezone.Simulation.Content;
using static Stratezone.Presentation.World3D.MissionTerrain;

namespace Stratezone.Presentation.World3D;

/// <summary>
/// Turns the map's ground into meshes. land.gdshader and lake.gdshader read the vertex colors:
/// red is the distance to the middle of the nearest road (0 to 8 m), green is how far into the water it is
/// (-4 to 8 m, so a third is the shoreline) and blue is the shade of a wood. Alpha is the distance to the road again, but
/// with a side (-4 to 4 m), because only that stays exact between two points on both sides of the middle.
/// </summary>
internal sealed class LandMesh
{
    private const float Step = 0.5f;
    private const int ChunkCells = 48;
    private const float RoadReach = 8;
    private const float SideReach = 4;
    private const float DryReach = 4;
    private const float WetReach = 8;
    private readonly Vector2 _origin;
    private readonly int _columns;
    private readonly int _rows;
    private readonly float[] _heights;
    private readonly float[] _road;
    private readonly float[] _side;
    private readonly float[] _shore;
    private readonly float[] _shade;

    public LandMesh(MapDefinition map, HeightField? ground)
    {
        var bounds = map.PlayableBounds;
        var margin = Vector2.One * HeightField.Margin;
        _origin = new Vector2(bounds.MinX, bounds.MinY) / ScaleFactor - margin;
        var size = new Vector2(bounds.Width, bounds.Height) / ScaleFactor + margin * 2;
        _columns = Mathf.CeilToInt(size.X / Step) + 1;
        _rows = Mathf.CeilToInt(size.Y / Step) + 1;
        _heights = new float[_columns * _rows];
        _road = Filled(RoadReach);
        _side = Filled(SideReach);
        _shore = Filled(-DryReach);
        _shade = new float[_columns * _rows];

        foreach (var road in map.Roads)
            for (var i = 1; i < road.Points.Count; i++)
                MeasureRoad(Meters(road.Points[i - 1]), Meters(road.Points[i]));
        foreach (var lake in map.TerrainRegions) if (IsWater(lake)) MeasureLake(lake.Outline!);
        foreach (var wood in map.TerrainRegions) if (wood.Tags.Contains("forest") && wood.Shape == "circle") Shade(Meters(wood.Center), wood.Radius / ScaleFactor);
        for (var i = 0; i < _heights.Length; i++)
        {
            var at = At(i);
            _heights[i] = (ground?.HeightAt(new SimVector2(at.X * ScaleFactor, at.Y * ScaleFactor)) ?? 0) - Depth(_shore[i]);
        }
    }

    internal static bool IsWater(MapRegionDefinition region) => region.Outline is not null && region.RegionType == "water";

    /// <summary>A low bank, a shelf to wade on, and then the deep.</summary>
    private static float Depth(float shore) => 0.6f * Mathf.SmoothStep(-0.1f, 0.9f, shore) + 1.8f * Mathf.SmoothStep(1, 6, shore);

    public IEnumerable<ArrayMesh> Ground() => Chunks(_heights, _ => true);

    /// <summary>One flat sheet a little below the bank. The land hides its edge.</summary>
    public IEnumerable<ArrayMesh> Water(float level)
    {
        var sheet = new float[_heights.Length];
        Array.Fill(sheet, level);
        return Chunks(sheet, i => _shore[i] > -Step);
    }

    /// <summary>Only the shape of the ground, for shadows to fall on.</summary>
    public static ArrayMesh Plain(HeightField ground)
    {
        var points = new Vector3[ground.Columns * ground.Rows];
        for (var i = 0; i < points.Length; i++)
        {
            var at = ground.Origin + new SimVector2(i % ground.Columns, i / ground.Columns) * HeightField.CellSize;
            points[i] = new Vector3(at.X / ScaleFactor, ground.HeightAt(at), at.Y / ScaleFactor);
        }
        var normals = new Vector3[points.Length];
        Array.Fill(normals, Vector3.Up);
        return Commit(points, normals, null, Triangles(ground.Columns, ground.Rows));
    }

    private float[] Filled(float value)
    {
        var values = new float[_columns * _rows];
        Array.Fill(values, value);
        return values;
    }

    private Vector2 At(int i) => _origin + new Vector2(i % _columns, i / _columns) * Step;

    private void Visit(Vector2 min, Vector2 max, Action<int, Vector2> visit)
    {
        var from = (min - _origin) / Step;
        var to = (max - _origin) / Step;
        for (var y = Math.Max(0, Mathf.CeilToInt(from.Y)); y <= Math.Min(_rows - 1, Mathf.FloorToInt(to.Y)); y++)
            for (var x = Math.Max(0, Mathf.CeilToInt(from.X)); x <= Math.Min(_columns - 1, Mathf.FloorToInt(to.X)); x++)
                visit(y * _columns + x, _origin + new Vector2(x, y) * Step);
    }

    // Keeps the smallest distance to any line measured so far.
    private void Measure(float[] distances, Vector2 a, Vector2 b, float reach)
    {
        Visit(a.Min(b) - Vector2.One * reach, a.Max(b) + Vector2.One * reach, (i, at) =>
            distances[i] = Mathf.Min(distances[i], at.DistanceTo(Geometry2D.GetClosestPointToSegment(at, a, b))));
    }

    private void MeasureRoad(Vector2 a, Vector2 b)
    {
        Visit(a.Min(b) - Vector2.One * RoadReach, a.Max(b) + Vector2.One * RoadReach, (i, at) =>
        {
            var distance = at.DistanceTo(Geometry2D.GetClosestPointToSegment(at, a, b));
            if (distance >= _road[i]) return;
            _road[i] = distance;
            _side[i] = Mathf.Min(distance, SideReach) * ((b - a).Cross(at - a) < 0 ? -1 : 1);
        });
    }

    private void MeasureLake(MapPolygon lake)
    {
        var edge = Filled(WetReach);
        foreach (var (start, end) in lake.Edges) Measure(edge, Meters(start), Meters(end), WetReach);
        var crossings = new List<float>();
        for (var y = 0; y < _rows; y++)
        {
            lake.CrossingsAt((_origin.Y + y * Step) * ScaleFactor, crossings);
            var next = 0;
            for (var x = 0; x < _columns; x++)
            {
                while (next < crossings.Count && crossings[next] < (_origin.X + x * Step) * ScaleFactor) next++;
                var i = y * _columns + x;
                _shore[i] = Mathf.Max(_shore[i], next % 2 == 1 ? edge[i] : -Mathf.Min(edge[i], DryReach));
            }
        }
    }

    private void Shade(Vector2 center, float radius)
    {
        var reach = radius + 1.5f;
        Visit(center - Vector2.One * reach, center + Vector2.One * reach, (i, at) =>
            _shade[i] = Mathf.Max(_shade[i], 1 - Mathf.SmoothStep(radius * 0.6f, reach, at.DistanceTo(center))));
    }

    private Vector3 NormalAt(float[] heights, int x, int y)
    {
        float Height(int column, int row) => heights[Math.Clamp(row, 0, _rows - 1) * _columns + Math.Clamp(column, 0, _columns - 1)];
        return new Vector3(Height(x - 1, y) - Height(x + 1, y), 2 * Step, Height(x, y - 1) - Height(x, y + 1)).Normalized();
    }

    // In pieces, so the camera only draws the ones it sees.
    private IEnumerable<ArrayMesh> Chunks(float[] heights, Func<int, bool> wanted)
    {
        for (var top = 0; top < _rows - 1; top += ChunkCells)
            for (var left = 0; left < _columns - 1; left += ChunkCells)
            {
                var width = Math.Min(ChunkCells, _columns - 1 - left) + 1;
                var height = Math.Min(ChunkCells, _rows - 1 - top) + 1;
                var points = new Vector3[width * height];
                var normals = new Vector3[points.Length];
                var colors = new Color[points.Length];
                var any = false;
                for (var k = 0; k < points.Length; k++)
                {
                    var (x, y) = (left + k % width, top + k / width);
                    var i = y * _columns + x;
                    var at = At(i);
                    any |= wanted(i);
                    points[k] = new Vector3(at.X, heights[i], at.Y);
                    normals[k] = NormalAt(heights, x, y);
                    colors[k] = new Color(_road[i] / RoadReach, (_shore[i] + DryReach) / (DryReach + WetReach), _shade[i],
                        0.5f + _side[i] / (2 * SideReach));
                }
                if (any) yield return Commit(points, normals, colors, Triangles(width, height));
            }
    }

    private static int[] Triangles(int columns, int rows)
    {
        var indices = new int[(columns - 1) * (rows - 1) * 6];
        var next = 0;
        for (var y = 0; y < rows - 1; y++)
            for (var x = 0; x < columns - 1; x++)
            {
                var i = y * columns + x;
                foreach (var corner in new[] { i, i + 1, i + columns, i + 1, i + columns + 1, i + columns }) indices[next++] = corner;
            }
        return indices;
    }

    private static ArrayMesh Commit(Vector3[] points, Vector3[] normals, Color[]? colors, int[] indices)
    {
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = points;
        arrays[(int)Mesh.ArrayType.Normal] = normals;
        if (colors != null) arrays[(int)Mesh.ArrayType.Color] = colors;
        arrays[(int)Mesh.ArrayType.Index] = indices;
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }
}
