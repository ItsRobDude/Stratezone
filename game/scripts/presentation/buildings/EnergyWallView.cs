using Godot;
using Stratezone.Simulation;

public partial class EnergyWallView : Node2D
{
    private EnergyWallSegment[] _segments = [];

    public void UpdateSegments(IReadOnlyList<EnergyWallSegment> segments)
    {
        _segments = [.. segments];
        QueueRedraw();
    }

    public override void _Draw()
    {
        foreach (var segment in _segments) DrawWall(this, segment, Vector2.Zero);
    }

    // The field also blocks a short way past each tower. Fade it out there so the closed ground is visible.
    internal static void DrawWall(CanvasItem canvas, EnergyWallSegment wall, Vector2 origin)
    {
        var glow = new Color(0.12f, 0.75f, 1.0f, 0.24f);
        var (start, end) = (ToGodot(wall.Start) - origin, ToGodot(wall.End) - origin);
        canvas.DrawLine(start, end, glow, 14.0f);
        canvas.DrawLine(start, end, new Color(0.58f, 0.95f, 1.0f, 0.86f), 4.0f);
        foreach (var (tower, tip) in new[] { (start, ToGodot(wall.ExtendedStart) - origin), (end, ToGodot(wall.ExtendedEnd) - origin) })
        {
            canvas.DrawPolylineColors([tower, tip], [glow with { A = 0.5f }, glow with { A = 0.12f }], 14.0f);
            canvas.DrawDashedLine(tower, tip, new Color(0.58f, 0.95f, 1.0f, 0.6f), 3.0f, 10.0f);
        }
    }

    private static Vector2 ToGodot(SimVector2 vector)
    {
        return new Vector2(vector.X, vector.Y);
    }
}
