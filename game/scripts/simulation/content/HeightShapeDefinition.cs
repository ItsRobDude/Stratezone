using System.Text.Json;

namespace Stratezone.Simulation.Content;

// One piece of raised ground. docs/content-data-spec.md explains the kinds and every field.
public sealed record HeightShapeDefinition(
    string Id,
    string Kind,
    float Height,
    float Falloff,
    float Width,
    SimVector2 Center,
    SimVector2 Radius,
    IReadOnlyList<(SimVector2 Position, float Height)> Points,
    IReadOnlyList<string> Tags)
{
    private readonly MapPolygon? _outline = Kind == "plateau" ? new MapPolygon([Points.Select(point => point.Position).ToArray()]) : null;

    public float HeightAt(SimVector2 position) => Kind switch
    {
        "hill" => HillHeightAt(position),
        "plateau" => _outline!.Contains(position) ? Height * SmoothStep(_outline.DistanceToEdge(position) / Falloff) : 0.0f,
        "ridge" => RidgeHeightAt(position),
        _ => 0.0f
    };

    private float HillHeightAt(SimVector2 position)
    {
        var offset = position - Center;
        var distance = new SimVector2(offset.X / Radius.X, offset.Y / Radius.Y).Length();
        return distance >= 1.0f ? 0.0f : Height * 0.5f * (1.0f + MathF.Cos(MathF.PI * distance));
    }

    // Flat across its width, then down over the falloff. The top climbs from point to point, which makes it a road up a cliff.
    private float RidgeHeightAt(SimVector2 position)
    {
        var (nearest, total, weights) = (float.MaxValue, 0.0f, 0.0f);
        for (var index = 1; index < Points.Count; index++)
        {
            var (start, end) = (Points[index - 1], Points[index]);
            var closest = SimulationGeometry.ClosestPointOnSegment(position, start.Position, end.Position);
            var distance = closest.DistanceTo(position);
            nearest = MathF.Min(nearest, distance);
            var along = start.Position.DistanceTo(closest) / MathF.Max(0.001f, start.Position.DistanceTo(end.Position));
            // Mostly the nearest stretch decides. In the inside of a bend its neighbor has a say too, or there would be a step.
            var weight = 1.0f / MathF.Pow((distance * distance) + 1.0f, 2.0f);
            total += (start.Height + ((end.Height - start.Height) * along)) * weight;
            weights += weight;
        }

        var outside = nearest - (Width * 0.5f);
        return outside >= Falloff ? 0.0f : total / weights * (1.0f - SmoothStep(outside / Falloff));
    }

    private static float SmoothStep(float value)
    {
        var t = Math.Clamp(value, 0.0f, 1.0f);
        return t * t * (3.0f - (2.0f * t));
    }

    internal static IReadOnlyList<HeightShapeDefinition> LoadAll(JsonElement map) =>
        !map.TryGetProperty("height_shapes", out var shapes) ? [] : shapes.EnumerateArray().Select(Load).ToArray();

    private static HeightShapeDefinition Load(JsonElement shape)
    {
        float Number(string name) => shape.TryGetProperty(name, out var value) ? value.GetSingle() : 0.0f;
        SimVector2 Vector(string name) => shape.TryGetProperty(name, out var value) ? ContentCatalog.LoadVector(value) : default;
        return new HeightShapeDefinition(
            shape.GetProperty("id").GetString()!,
            shape.GetProperty("kind").GetString()!,
            Number("height"),
            Number("falloff"),
            Number("width"),
            Vector("center"),
            Vector("radius"),
            !shape.TryGetProperty("points", out var points) ? [] : points.EnumerateArray()
                .Select(point => (ContentCatalog.LoadVector(point), point.TryGetProperty("height", out var height) ? height.GetSingle() : 0.0f))
                .ToArray(),
            shape.TryGetProperty("tags", out var tags) ? tags.EnumerateArray().Select(tag => tag.GetString()!).ToArray() : []);
    }
}

// Where the ground is worn. For the eye only, nothing walks faster on a road.
public sealed record MapRoadDefinition(string Id, float Width, IReadOnlyList<SimVector2> Points)
{
    internal static IReadOnlyList<MapRoadDefinition> LoadAll(JsonElement map) =>
        !map.TryGetProperty("roads", out var roads) ? [] : roads.EnumerateArray()
            .Select(road => new MapRoadDefinition(
                road.GetProperty("id").GetString()!,
                road.GetProperty("width").GetSingle(),
                road.GetProperty("points").EnumerateArray().Select(ContentCatalog.LoadVector).ToArray()))
            .ToArray();
}

public sealed record ElevationRulesDefinition(float MaxWalkableSlopeDegrees, float MaxBuildingSlopeDegrees)
{
    public static ElevationRulesDefinition Load(IGameDataReader reader, string path)
    {
        using var document = JsonDocument.Parse(reader.ReadAllText(path));
        var record = document.RootElement.GetProperty("records")[0];
        return new ElevationRulesDefinition(
            record.GetProperty("max_walkable_slope_degrees").GetSingle(),
            record.GetProperty("max_building_slope_degrees").GetSingle());
    }
}
