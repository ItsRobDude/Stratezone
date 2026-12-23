using Godot;
using Stratezone.Simulation;
using Stratezone.Simulation.Content;
using static Stratezone.Presentation.World3D.MissionTerrain;

namespace Stratezone.Presentation.World3D;

/// <summary>
/// Upright blocks of broken rock, packed side by side over every slope that is too steep to climb. Each one is a flat-topped
/// column as high as the ground under it, so a cliff comes out as a wall with ledges. The crags are piled up the same way.
/// cliff.gdshader reads the vertex colors: red runs from the buried foot to the top, green is a tint of the whole block.
/// </summary>
internal sealed class CliffRocks(HeightField ground, Crags crags, MapDefinition map)
{
    private const float Spacing = 1.05f;
    private const float Reach = 0.95f;
    private const int ChunkMeters = 24;
    private readonly Random _random = new(5107);
    private readonly List<Vector3> _points = [];
    private readonly List<Vector3> _normals = [];
    private readonly List<Color> _colors = [];

    private float Range(float min, float max) => Mathf.Lerp(min, max, _random.NextSingle());

    private float HeightAt(Vector2 at) => ground.HeightAt(OnMap(at));

    private static SimVector2 OnMap(Vector2 meters) => new(meters.X * ScaleFactor, meters.Y * ScaleFactor);

    public IEnumerable<ArrayMesh> Build()
    {
        var middles = Middles();
        // In pieces, so the camera only draws the ones it sees.
        foreach (var piece in middles.GroupBy(block => new Vector2I(Mathf.FloorToInt(block.At.X / ChunkMeters), Mathf.FloorToInt(block.At.Y / ChunkMeters))))
        {
            _points.Clear();
            _normals.Clear();
            _colors.Clear();
            foreach (var (at, reach) in piece) Block(at, reach, middles);
            var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = _points.ToArray();
            arrays[(int)Mesh.ArrayType.Normal] = _normals.ToArray();
            arrays[(int)Mesh.ArrayType.Color] = _colors.ToArray();
            var mesh = new ArrayMesh();
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            yield return mesh;
        }
    }

    private List<(Vector2 At, float Reach)> Middles()
    {
        var origin = Meters(ground.Origin);
        var middles = new List<(Vector2 At, float Reach)>();
        for (var y = 1f; y < ground.Rows - 2; y += Spacing)
            for (var x = 1f; x < ground.Columns - 2; x += Spacing)
            {
                var at = origin + new Vector2(x + Range(-0.4f, 0.4f), y + Range(-0.4f, 0.4f));
                if (ground.IsTooSteepToWalk(OnMap(at))) middles.Add((at, Reach));
            }
        // Every crag has a block in the middle, however small it is.
        var near = Crags.BlockReach * 1.1f;
        foreach (var center in crags.Centers) middles.Add((center, Crags.BlockReach));
        for (var y = 1f; y < ground.Rows - 2; y += near)
            for (var x = 1f; x < ground.Columns - 2; x += near)
            {
                var at = origin + new Vector2(x + Range(-0.3f, 0.3f), y + Range(-0.3f, 0.3f));
                if (crags.Holds(at) && !middles.Any(other => other.At.DistanceTo(at) < 0.4f)) middles.Add((at, Crags.BlockReach));
            }
        return middles;
    }

    private void Block(Vector2 at, float reach, List<(Vector2 At, float Reach)> middles)
    {
        // The ground nearer to this block than to any other, but not further than it can reach.
        var sides = _random.Next(6, 9);
        var turn = Range(0, Mathf.Tau);
        Vector2[] outline = [.. Enumerable.Range(0, sides).Select(i => at + Vector2.FromAngle(turn + Mathf.Tau * i / sides) * reach)];
        foreach (var (other, otherReach) in middles)
        {
            if (other == at || other.DistanceTo(at) > reach + otherReach) continue;
            outline = Cut(outline, (at + other) / 2, (other - at).Normalized());
            if (outline.Length < 3) return;
        }

        var crag = crags.Rise(at);
        // Squeezed between its neighbors it would stick out like a needle.
        if (crag > 0 && outline.Average(corner => corner.DistanceTo(at)) < 0.3f) return;
        var top = HeightAt(at) + crag * Range(0.6f, 1.1f) + Range(0.05f, crag > 0 ? 0.3f : 0.75f);
        // Down to the bed of the lake.
        var isWet = crag > 0 && map.TerrainRegions.Any(lake => LandMesh.IsWater(lake) && lake.Contains(OnMap(at), Reach * ScaleFactor));
        var foot = outline.Min(HeightAt) - (isWet ? 3 : 0.6f);
        var tilt = new Vector2(Range(-0.16f, 0.16f), Range(-0.05f, 0.2f)); // Mostly towards the camera, where the ledges show.
        var tint = Range(0, 1);
        var center = outline.Aggregate((a, b) => a + b) / outline.Length;
        Vector3 Point(Vector2 corner, float shrink, float height) =>
            new(Mathf.Lerp(corner.X, center.X, shrink), height - tilt.Dot(corner - center), Mathf.Lerp(corner.Y, center.Y, shrink));

        var bevel = Range(0.12f, 0.3f);
        for (var i = 0; i < outline.Length; i++)
        {
            var (a, b) = (outline[i], outline[(i + 1) % outline.Length]);
            var (bottomA, bottomB) = (Point(a, 0, foot), Point(b, 0, foot));
            var (shoulderA, shoulderB) = (Point(a, 0.06f, top - bevel), Point(b, 0.06f, top - bevel));
            var (rimA, rimB) = (Point(a, 0.24f, top), Point(b, 0.24f, top));
            Quad(bottomA, bottomB, shoulderB, shoulderA, 0, 0.8f, tint);
            Quad(shoulderA, shoulderB, rimB, rimA, 0.8f, 1, tint);
            Triangle(rimA, rimB, new Vector3(center.X, top, center.Y), 1, 1, 1, tint);
        }
    }

    // Keeps the part of the outline on the near side of a line.
    private static Vector2[] Cut(Vector2[] outline, Vector2 on, Vector2 away)
    {
        var kept = new List<Vector2>();
        for (var i = 0; i < outline.Length; i++)
        {
            var (a, b) = (outline[i], outline[(i + 1) % outline.Length]);
            var (sideA, sideB) = ((a - on).Dot(away), (b - on).Dot(away));
            if (sideA <= 0) kept.Add(a);
            if (sideA < 0 != sideB < 0 && sideA != sideB) kept.Add(a.Lerp(b, sideA / (sideA - sideB)));
        }
        return [.. kept];
    }

    private void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float low, float high, float tint)
    {
        Triangle(a, b, c, low, low, high, tint);
        Triangle(a, c, d, low, high, high, tint);
    }

    private void Triangle(Vector3 a, Vector3 b, Vector3 c, float riseA, float riseB, float riseC, float tint)
    {
        var normal = (b - a).Cross(c - a).Normalized();
        if (normal == Vector3.Zero) return;
        _points.AddRange([a, b, c]);
        _normals.AddRange([-normal, -normal, -normal]);
        _colors.AddRange([new Color(riseA, tint, 0), new Color(riseB, tint, 0), new Color(riseC, tint, 0)]);
    }
}
