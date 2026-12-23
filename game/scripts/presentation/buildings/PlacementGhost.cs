using Godot;
using Stratezone.Presentation.World3D;
using Stratezone.Simulation;
using Stratezone.Simulation.Content;

public partial class PlacementGhost : Node2D
{
    private static readonly Color Power = new(0.35f, 0.8f, 1.0f);
    private static readonly Color Wall = new(0.58f, 0.95f, 1.0f);
    private static readonly Font? ReasonFont = GD.Load<Font>("res://assets/fonts/inter_or_similar.tres");
    private BuildingDefinition? _definition;
    private Vector2 _center;
    private string? _refusal;
    private PlacementLinks _links = new([], []);
    private (Vector2 Center, float Radius)[] _fields = [];

    /// <param name="refusal">Why the building cannot go here, or null when it can.</param>
    /// <param name="fields">Ground the building may use: live power fields, or the area around the Hub for a Power Plant.</param>
    public void SetPreview(BuildingDefinition definition, Vector2 position, string? refusal, PlacementLinks links,
        (Vector2 Center, float Radius)[] fields)
    {
        _definition = definition;
        _links = links;
        _fields = fields;
        _center = position;
        Position = GroundLift.ToCanvas(position);
        _refusal = refusal;
        Visible = true;
        QueueRedraw();
    }

    public void Clear()
    {
        _definition = null;
        Visible = false;
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_definition is null)
        {
            return;
        }

        var color = _refusal is null
            ? new Color(0.25f, 1.0f, 0.45f, 0.9f)
            : new Color(1.0f, 0.24f, 0.18f, 0.9f);

        foreach (var (center, radius) in _fields)
        {
            var middle = GroundLift.ToCanvas(center) - Position;
            DrawCircle(middle, radius, Power with { A = 0.07f });
            DrawArc(middle, radius, 0, Mathf.Tau, 72, Power with { A = 0.4f }, 1.5f);
        }

        // Rings show this building's own reach; a line is a connection it would really make.
        DrawReach(_definition.PowerRadius, Power with { A = 0.6f });
        DrawReach(_definition.PylonLinkRange, (_links.Power.Count > 0 ? Power : color) with { A = 0.75f });
        DrawReach(_definition.WallLinkRange, Wall with { A = 0.6f });
        foreach (var source in _links.Power)
            DrawDashedLine(GroundLift.ToCanvas(source) - Position, Vector2.Zero, Power with { A = 0.9f }, 3.0f, 14.0f);
        foreach (var tower in _links.Walls)
            EnergyWallView.DrawWall(this, new EnergyWallSegment(0, 0, new SimVector2(_center.X, _center.Y), tower), Position);

        // Solid outline is what blocks; the faint ring is the buffer other buildings keep clear of.
        var footprint = _definition.Footprint;
        FootprintDrawing.DrawFill(this, footprint, Vector2.Zero, color with { A = 0.18f });
        FootprintDrawing.DrawOutline(this, footprint, Vector2.Zero, color, 3.0f);
        FootprintDrawing.DrawOutline(this, footprint, Vector2.Zero, color with { A = 0.35f }, 1.0f, grow: RtsSimulation.ToWorldRadius(_definition.PlacementBuffer));
        if (_refusal is not null) DrawRefusal(_refusal, color);
    }

    // Beside the building, where neither its model nor the command panel covers it. Same size on screen at any zoom.
    private void DrawRefusal(string text, Color color)
    {
        if (ReasonFont is null) return;
        var zoom = GetViewport().GetCamera2D()?.Zoom.X ?? 1.0f;
        var one = MissionUnitLayer.ScreenFactor(GetViewportRect().Size) / zoom;
        var fontSize = Mathf.RoundToInt(UiPalette.FontSizeLabel * one);
        var size = ReasonFont.GetStringSize(text, HorizontalAlignment.Left, -1, fontSize);
        var pad = 6.0f * one;
        var offset = RtsSimulation.ToWorldRadius(_definition!.Footprint.BoundingRadius) + 12.0f * one;
        var right = GetGlobalTransformWithCanvas().Origin.X + (offset + size.X + 2 * pad) * zoom;
        var box = new Rect2(right > GetViewportRect().Size.X ? -offset - size.X - 2 * pad : offset, -size.Y / 2 - pad,
            size.X + 2 * pad, size.Y + 2 * pad);
        DrawSetTransform(Vector2.Zero, 0, MissionUnitLayer.BillboardScale);
        DrawRect(box, UiPalette.PanelBg with { A = 0.85f });
        DrawRect(box, color, false, 1.5f * one);
        DrawString(ReasonFont, box.Position + new Vector2(pad, pad + ReasonFont.GetAscent(fontSize)), text,
            HorizontalAlignment.Left, -1, fontSize, UiPalette.TextPrimary);
        DrawSetTransform(Vector2.Zero);
    }

    private void DrawReach(float range, Color color)
    {
        if (range > 0) DrawArc(Vector2.Zero, RtsSimulation.ToWorldRadius(range), 0, Mathf.Tau, 96, color, 2.0f);
    }
}
