using Stratezone.Simulation;

namespace Stratezone.Simulation.Content;

public sealed record PlayableBounds(float MinX, float MaxX, float MinY, float MaxY)
{
    public static readonly PlayableBounds Default = new(-1120.0f, 1320.0f, -760.0f, 700.0f);

    public float Width => MaxX - MinX;
    public float Height => MaxY - MinY;

    public bool Contains(SimVector2 point, float padding = 0.0f)
    {
        return point.X >= MinX - padding &&
            point.X <= MaxX + padding &&
            point.Y >= MinY - padding &&
            point.Y <= MaxY + padding;
    }
}

public sealed record MapDefinition(
    string Id,
    string DisplayName,
    string Biome,
    string TargetSize,
    bool RequiresBuildableRegions,
    IReadOnlyList<string> RequiredFeatures,
    IReadOnlyList<MapRegionDefinition> TerrainRegions,
    IReadOnlyList<MapObjectDefinition> MapObjects,
    IReadOnlyList<string> Tags,
    PlayableBounds PlayableBounds)
{
    // Raised ground, and where it is worn by traffic.
    public IReadOnlyList<HeightShapeDefinition> HeightShapes { get; init; } = [];
    public IReadOnlyList<MapRoadDefinition> Roads { get; init; } = [];

    public bool HasBuildableClearings => TerrainRegions.Any(region => region.AllowsBuilding);
    public bool UsesRestrictedBuildRegions => RequiresBuildableRegions && HasBuildableClearings;

    public bool BlocksMovementAt(SimVector2 position, float radius)
    {
        return TerrainRegions.Any(region => region.BlocksMovement && region.Contains(position, radius));
    }

    public bool BlocksBuildingAt(BuildingFootprint footprint)
    {
        return TerrainRegions.Any(region => region.BlocksBuilding && region.Overlaps(footprint));
    }

    public bool AllowsBuildingAt(BuildingFootprint footprint)
    {
        return !UsesRestrictedBuildRegions ||
            TerrainRegions.Any(region => region.AllowsBuilding && region.Overlaps(footprint));
    }
}

public sealed record MapObjectDefinition(
    string Id,
    string ObjectType,
    string Shape,
    SimVector2 Center,
    SimVector2 Size,
    float Radius,
    float MaxHealth,
    bool StartsIntact,
    bool BlocksMovementWhenBroken,
    IReadOnlyList<string> Tags)
{
    public bool IsBridge => string.Equals(ObjectType, "bridge", StringComparison.Ordinal);
    public float BoundingRadius => MathF.Max(Radius, Size.Length() / 2.0f);

    public bool Contains(SimVector2 position, float padding = 0.0f)
    {
        return Shape switch
        {
            "rect" => IsInsideRect(position, padding),
            "circle" => Center.DistanceTo(position) <= Radius + padding,
            _ => false
        };
    }

    public float DistanceTo(SimVector2 position)
    {
        if (Contains(position))
        {
            return 0.0f;
        }

        return Shape switch
        {
            "rect" => DistanceToRect(position),
            "circle" => MathF.Max(0.0f, Center.DistanceTo(position) - Radius),
            _ => Center.DistanceTo(position)
        };
    }

    public SimVector2 ClosestPoint(SimVector2 position)
    {
        return Shape switch
        {
            "rect" => ConvexShape.Rect(Center, Size).ClosestPoint(position),
            "circle" => ConvexShape.Circle(Center, Radius).ClosestPoint(position),
            _ => Center
        };
    }

    private bool IsInsideRect(SimVector2 position, float padding)
    {
        var halfWidth = (Size.X * 0.5f) + padding;
        var halfHeight = (Size.Y * 0.5f) + padding;
        return MathF.Abs(position.X - Center.X) <= halfWidth &&
            MathF.Abs(position.Y - Center.Y) <= halfHeight;
    }

    private float DistanceToRect(SimVector2 position)
    {
        var dx = MathF.Max(MathF.Abs(position.X - Center.X) - (Size.X * 0.5f), 0.0f);
        var dy = MathF.Max(MathF.Abs(position.Y - Center.Y) - (Size.Y * 0.5f), 0.0f);
        return MathF.Sqrt((dx * dx) + (dy * dy));
    }
}

public sealed record MapRegionDefinition(
    string Id,
    string RegionType,
    string Shape,
    SimVector2 Center,
    SimVector2 Size,
    float Radius,
    bool BlocksMovement,
    bool BlocksBuilding,
    bool AllowsBuilding,
    IReadOnlyList<string> Tags,
    float Cover = 0.0f)
{
    // Only for the shape "polygon", in map coordinates.
    public MapPolygon? Outline { get; init; }

    public bool Contains(SimVector2 position, float padding = 0.0f)
    {
        return Shape switch
        {
            "rect" => IsInsideRect(position, padding),
            "circle" => Center.DistanceTo(position) <= Radius + padding,
            "polygon" => Outline?.Contains(position, padding) == true,
            _ => false
        };
    }

    // Null for a polygon, which can have any outline.
    public ConvexShape? ToShape()
    {
        return Shape switch
        {
            "rect" => ConvexShape.Rect(Center, Size),
            "circle" => ConvexShape.Circle(Center, Radius),
            _ => null
        };
    }

    public bool Overlaps(BuildingFootprint footprint)
    {
        return Outline?.Overlaps(footprint) ?? (ToShape() is { } shape && footprint.DistanceTo(shape) <= 0.0f);
    }

    private bool IsInsideRect(SimVector2 position, float padding)
    {
        var halfWidth = (Size.X * 0.5f) + padding;
        var halfHeight = (Size.Y * 0.5f) + padding;
        return MathF.Abs(position.X - Center.X) <= halfWidth &&
            MathF.Abs(position.Y - Center.Y) <= halfHeight;
    }
}
