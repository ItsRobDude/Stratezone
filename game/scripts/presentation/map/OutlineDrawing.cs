using Godot;
using Stratezone.Simulation;

/// <summary>Flat drawing of an outline with holes. Godot fills no holes, so every hole is cut open first.</summary>
internal static class OutlineDrawing
{
    /// <summary>The filled area in pieces without holes.</summary>
    public static Vector2[][] Pieces(MapPolygon outline)
    {
        var rings = Rings(outline);
        var holes = rings.Skip(1).ToArray();
        // One upright cut through the middle of every hole leaves no piece with a whole hole inside.
        var cuts = holes.Select(hole => (hole.Min(point => point.X) + hole.Max(point => point.X)) / 2).Order().ToList();
        cuts.Insert(0, outline.Min.X - 1);
        cuts.Add(outline.Max.X + 1);
        var pieces = new List<Vector2[]>();
        for (var i = 1; i < cuts.Count; i++)
        {
            Vector2[] slice = [new(cuts[i - 1], outline.Min.Y - 1), new(cuts[i], outline.Min.Y - 1), new(cuts[i], outline.Max.Y + 1), new(cuts[i - 1], outline.Max.Y + 1)];
            IEnumerable<Vector2[]> parts = Geometry2D.IntersectPolygons(rings[0], slice);
            foreach (var hole in holes) parts = parts.SelectMany(part => Geometry2D.ClipPolygons(part, hole)).ToArray();
            pieces.AddRange(parts);
        }
        return [.. pieces];
    }

    public static Vector2[][] Rings(MapPolygon outline) =>
        outline.Rings.Select(ring => ring.Select(point => new Vector2(point.X, point.Y)).ToArray()).ToArray();

    public static void Draw(CanvasItem canvas, Vector2[][] pieces, Vector2[][] rings, Color fill, Color line, float width)
    {
        foreach (var piece in pieces) canvas.DrawColoredPolygon(piece, fill);
        foreach (var ring in rings) canvas.DrawPolyline([.. ring, ring[0]], line, width);
    }
}
