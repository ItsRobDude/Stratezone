namespace Stratezone.Simulation;

// An outline of any shape in world pixels, with holes. A lake is one outline and its island is a hole.
public sealed class MapPolygon
{
    private readonly SimVector2[][] _rings;

    // The first ring is the outside, the rest are holes.
    public MapPolygon(IEnumerable<IReadOnlyList<SimVector2>> rings)
    {
        _rings = rings.Select(ring => ring.ToArray()).ToArray();
        if (_rings.Length == 0 || _rings.Any(ring => ring.Length < 3))
        {
            throw new ArgumentException("Every outline needs at least three points.", nameof(rings));
        }

        Min = new SimVector2(_rings[0].Min(point => point.X), _rings[0].Min(point => point.Y));
        Max = new SimVector2(_rings[0].Max(point => point.X), _rings[0].Max(point => point.Y));
    }

    public IReadOnlyList<IReadOnlyList<SimVector2>> Rings => _rings;
    public SimVector2 Min { get; }
    public SimVector2 Max { get; }

    public IEnumerable<(SimVector2 Start, SimVector2 End)> Edges =>
        _rings.SelectMany(ring => ring.Select((point, index) => (point, ring[(index + 1) % ring.Length])));

    public MapPolygon MovedBy(SimVector2 offset) => new(_rings.Select(ring => ring.Select(point => point + offset).ToArray()));

    public bool Contains(SimVector2 point)
    {
        if (point.X < Min.X || point.X > Max.X || point.Y < Min.Y || point.Y > Max.Y) return false;
        var inside = false;
        foreach (var ring in _rings)
        {
            var previous = ring[^1];
            foreach (var next in ring)
            {
                if (next.Y > point.Y != previous.Y > point.Y && point.X < CrossingX(next, previous, point.Y)) inside = !inside;
                previous = next;
            }
        }

        return inside;
    }

    public bool Contains(SimVector2 point, float padding) =>
        Contains(point) || (padding > 0.0f && IsNear(point, padding) && DistanceToEdge(point) <= padding);

    public float DistanceToEdge(SimVector2 point)
    {
        var best = float.MaxValue;
        foreach (var ring in _rings)
        {
            var previous = ring[^1];
            foreach (var next in ring)
            {
                best = MathF.Min(best, SimulationGeometry.DistancePointToSegment(point, previous, next));
                previous = next;
            }
        }

        return best;
    }

    public bool Overlaps(BuildingFootprint footprint)
    {
        if (!IsNear(footprint.Origin, footprint.BoundingRadius)) return false;
        return Contains(footprint.Origin) || Edges.Any(edge => footprint.DistanceToSegment(edge.Start, edge.End) <= 0.0f);
    }

    // Where a horizontal line goes in and out of the outline, from west to east.
    internal void CrossingsAt(float y, List<float> output)
    {
        output.Clear();
        foreach (var ring in _rings)
        {
            var previous = ring[^1];
            foreach (var next in ring)
            {
                if (next.Y > y != previous.Y > y) output.Add(CrossingX(next, previous, y));
                previous = next;
            }
        }

        output.Sort();
    }

    private bool IsNear(SimVector2 point, float reach) =>
        point.X >= Min.X - reach && point.X <= Max.X + reach && point.Y >= Min.Y - reach && point.Y <= Max.Y + reach;

    private static float CrossingX(SimVector2 from, SimVector2 to, float y) =>
        from.X + ((to.X - from.X) * (y - from.Y) / (to.Y - from.Y));
}
