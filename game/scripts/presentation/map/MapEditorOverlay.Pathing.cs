using Godot;
using Stratezone.Simulation;
using Stratezone.Simulation.Content;
using Stratezone.Simulation.Tools;

public partial class MapEditorOverlay
{
    private static readonly Color OpenGround = new("35574c");
    private static readonly Color FootGap = new("bf8740");
    private static readonly Color RoverGap = new("347994");
    private static readonly Color MediumGap = new("527d44");
    private static readonly Color Obstructed = new("712f39");
    private ContentCatalog? _pathingCatalog;
    private MapEditorPathing? _preview;
    private int _previewRevision = -1;
    private bool _enemySide;
    private SimVector2? _start;
    private SimVector2? _end;
    private IReadOnlyList<EditorRoute> _routes = [];
    private Transform2D _legendTransform;
    public float LegendLeft { get; set; } = 90;
    public float LegendScale { get; set; } = 1;

    private void ResetPathingPreview()
    {
        _enemySide = false;
        _start = _end = null;
        _preview = null;
        _previewRevision = -1;
        _routes = [];
    }

    public void SwitchPathingSide()
    {
        _enemySide = !_enemySide;
        _previewRevision = -1;
        QueueRedraw();
    }

    public void ProbePathing(Vector2 position)
    {
        if (_start is null || _end is not null)
        {
            _start = ToSim(position);
            _end = null;
        }
        else _end = ToSim(position);
        UpdateRoutes();
        QueueRedraw();
    }

    private void UpdateRoutes()
    {
        _routes = _preview != null && _start is { } a && _end is { } b ? _preview.Probe(a, b) : [];
    }

    public override void _Process(double delta)
    {
        if (EditorEnabled && _legendTransform != GetViewportTransform()) QueueRedraw();
    }

    private void DrawPathingDebugLayer()
    {
        // Defer expensive component searches to mouse release. Never show the
        // previous route as proof of a new draft during a resize or drag.
        if (IsDragging || _pathingCatalog == null) return;
        if (_previewRevision != Revision)
        {
            _previewRevision = Revision;
            _preview = _session.BuildPathingPreview(_pathingCatalog,
                _enemySide ? ContentIds.Factions.PrivateMilitary : ContentIds.Factions.PlayerExpedition);
            UpdateRoutes();
        }

        if (_preview == null) return;
        var bounds = _preview.Bounds;
        DrawRect(new Rect2(bounds.MinX, bounds.MinY, bounds.Width, bounds.Height), OpenGround);
        foreach (var span in _preview.Spans)
        {
            var color = span.Access switch
            {
                MapAccess.Blocked => Obstructed,
                MapAccess.Infantry => FootGap,
                MapAccess.Infantry | MapAccess.Rover => RoverGap,
                MapAccess.Infantry | MapAccess.Rover | MapAccess.MediumTank => MediumGap,
                _ => Colors.Magenta
            };
            DrawRect(new Rect2(span.Corner.X, span.Corner.Y, span.Width, span.Height), color);
        }
    }

    private void DrawPathingObjects()
    {
        foreach (var obj in _session.Objects)
        {
            var color = obj == SelectedObject ? Colors.Yellow : new Color("dec798");
            if (obj.Shape == "circle")
                DrawArc(ToGodot(obj.Center), obj.Radius, 0, Mathf.Tau, 48, color, 2);
            else
                DrawRect(new Rect2(ToGodot(obj.Center - obj.Size * 0.5f), ToGodot(obj.Size)), color, false, 2);
        }
    }

    private static Color RouteColor(MapAccess unit) => unit switch
    {
        MapAccess.Infantry => new Color("ffda80"),
        MapAccess.Rover => new Color("70e5ff"),
        MapAccess.MediumTank => new Color("b7f889"),
        _ => new Color("f2f5ff")
    };

    private void DrawRoutes()
    {
        if (_start is not { } a || IsDragging || _preview == null) return;
        var scale = 1.0f / _legendTransform.Scale.X;
        // Nest coincident paths without displacing the simulated centerlines.
        foreach (var route in _routes.Reverse())
        {
            var width = route.Unit switch { MapAccess.Infantry => 2.5f, MapAccess.Rover => 6, MapAccess.MediumTank => 10, _ => 14 };
            var previous = ToGodot(a);
            foreach (var waypoint in route.Waypoints)
            {
                var point = ToGodot(waypoint);
                if (point != previous) DrawLine(previous, point, RouteColor(route.Unit), width * scale, true);
                previous = point;
            }
        }

        Pin(a, "A");
        if (_end is { } b) Pin(b, "B");

        void Pin(SimVector2 location, string text)
        {
            var point = ToGodot(location);
            DrawCircle(point, 12 * scale, new Color("101b24"));
            DrawArc(point, 12 * scale, 0, Mathf.Tau, 28, Colors.White, 1.6f * scale, true);
            DrawString(ThemeDB.FallbackFont, point + new Vector2(-5, 5) * scale, text,
                HorizontalAlignment.Left, -1, Mathf.RoundToInt(14 * scale), Colors.White);
        }
    }

    private void DrawPathingLegend()
    {
        DrawSetTransformMatrix(_legendTransform.AffineInverse().ScaledLocal(Vector2.One * LegendScale));
        var origin = new Vector2(LegendLeft / LegendScale, 15);
        DrawRect(new Rect2(origin, new Vector2(318, _routes.Count > 0 && !IsDragging ? 286 : 199)),
            new Color("101921f6"));
        var text = new Color("e1ecee");
        var side = _enemySide ? "Enemy" : "Player";
        Line(0, $"STARTING LAYOUT    /    {side}", Colors.White);
        Line(1, "P  Close      Shift + P  Switch faction", new Color("b4c7d0"));
        Swatch(2, Obstructed, "Blocked for all");
        Swatch(3, FootGap, "Infantry only");
        Swatch(4, RoverGap, "Infantry and Rover");
        Swatch(5, MediumGap, "All except Heavy Tank");
        Swatch(6, OpenGround, "All four sizes");
        Swatch(7, new Color("ad82ef"), "Violet overlay    No foundations");
        Line(8, IsDragging ? "Release to recalculate routes" :
            _preview == null ? "Fix map errors to preview paths" :
            _end != null ? "Shift-click to start a new route" :
            _start == null ? "Shift-click to set start A" : "Shift-click to set destination B", text);
        if (!IsDragging)
        {
            for (var i = 0; i < _routes.Count; i++)
            {
                var route = _routes[i];
                var status = route.Status switch
                {
                    RouteStatus.StartBlocked => "A blocked",
                    RouteStatus.EndBlocked => "B blocked",
                    RouteStatus.Disconnected => "No route",
                    RouteStatus.Direct => "Direct",
                    _ => "Detour"
                };
                Line(9 + i, route.Unit.ToString().Replace("Tank", " Tank"), RouteColor(route.Unit));
                Line(9 + i, status, text, 136);
            }
        }
        DrawSetTransformMatrix(Transform2D.Identity);

        void Line(int i, string s, Color c, float x = 14) =>
            DrawString(ThemeDB.FallbackFont, origin + new Vector2(x, 21 + i * 21), s,
                HorizontalAlignment.Left, -1, 14, c);

        void Swatch(int i, Color color, string name)
        {
            DrawRect(new Rect2(origin + new Vector2(14, 10 + i * 21), new Vector2(19, 11)), color);
            Line(i, name, text, 43);
        }
    }
}
