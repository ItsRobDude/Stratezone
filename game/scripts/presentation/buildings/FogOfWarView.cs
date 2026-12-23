using Godot;
using Stratezone.Presentation.World3D;
using Stratezone.Simulation;

public partial class FogOfWarView : Node2D
{
    // As fine as the ground's own grid.
    private const float HillStep = HeightField.CellSize;
    private const float RockHeight = 24;
    private const float EdgeOverlap = 2;
    private static readonly Color[] BlackCorners = [Colors.Black, Colors.Black, Colors.Black, Colors.Black];
    private static readonly Vector2[] NoTexture = [];
    private FogOfWarState? _fog;
    private Rect2? _visibleWorldBounds;
    private readonly List<FogCell> _unexploredCellCache = [];
    private int _lastExploredRevision = -1;
    private bool _lastEditorReveal;
    private Rect2? _lastVisibleWorldBounds;

    public void UpdateFromState(FogOfWarState fog, Rect2 visibleWorldBounds)
    {
        // Mission re-init swaps in a new fog instance, and the F5 editor toggles reveal without exploring cells.
        var fogChanged = !ReferenceEquals(fog, _fog) ||
            fog.ExploredRevision != _lastExploredRevision ||
            fog.EditorReveal != _lastEditorReveal;
        var boundsChanged = _lastVisibleWorldBounds is null ||
            BoundsChangedMeaningfully(_lastVisibleWorldBounds.Value, visibleWorldBounds);

        _fog = fog;
        if (fogChanged)
        {
            _lastExploredRevision = fog.ExploredRevision;
            _lastEditorReveal = fog.EditorReveal;
            _unexploredCellCache.Clear();
            foreach (var cell in fog.GetUnexploredCells())
            {
                _unexploredCellCache.Add(cell);
            }
        }

        if (fogChanged || boundsChanged)
        {
            _visibleWorldBounds = visibleWorldBounds;
            _lastVisibleWorldBounds = visibleWorldBounds;
            QueueRedraw();
        }
    }

    public override void _Draw()
    {
        if (_fog is null || _fog.EditorReveal)
        {
            return;
        }

        // At minimum zoom the viewport can extend well past the last fog cell.
        // Keep the scenery outside playable space behind the same black mask.
        if (_visibleWorldBounds is { } view)
        {
            var map = new Rect2(_fog.MinX, _fog.MinY, _fog.MaxX - _fog.MinX, _fog.MaxY - _fog.MinY);
            if (!GroundLift.IsFlat)
            {
                DrawOutsideOfHills(view, map);
                foreach (var cell in _unexploredCellCache) DrawCellOnHills(cell, view);
                return;
            }

            var inside = view.Intersection(map);
            if (!inside.HasArea())
            {
                DrawRect(view, Colors.Black);
                return;
            }
            DrawRect(new Rect2(view.Position, new Vector2(view.Size.X, inside.Position.Y - view.Position.Y)), Colors.Black);
            DrawRect(new Rect2(view.Position.X, inside.End.Y, view.Size.X, view.End.Y - inside.End.Y), Colors.Black);
            DrawRect(new Rect2(view.Position.X, inside.Position.Y, inside.Position.X - view.Position.X, inside.Size.Y), Colors.Black);
            DrawRect(new Rect2(inside.End.X, inside.Position.Y, view.End.X - inside.End.X, inside.Size.Y), Colors.Black);
        }

        foreach (var cell in _unexploredCellCache)
        {
            var half = cell.Size * 0.5f;
            var rect = new Rect2(
                new Vector2(cell.Center.X - half, cell.Center.Y - half),
                new Vector2(cell.Size, cell.Size));
            if (_visibleWorldBounds is not null && !_visibleWorldBounds.Value.Intersects(rect))
            {
                continue;
            }

            DrawRect(rect, Colors.Black);
        }
    }

    // The north and south edges of the map follow the ground up and down. Height doesn't move anything east or west.
    private void DrawOutsideOfHills(Rect2 view, Rect2 map)
    {
        DrawRect(new Rect2(view.Position, new Vector2(Math.Max(0, map.Position.X - view.Position.X), view.Size.Y)), Colors.Black);
        DrawRect(new Rect2(map.End.X, view.Position.Y, Math.Max(0, view.End.X - map.End.X), view.Size.Y), Colors.Black);
        var from = Math.Max(view.Position.X, map.Position.X);
        var to = Math.Min(view.End.X, map.End.X);
        for (var x = from; x < to; x += HillStep)
        {
            var next = Math.Min(x + HillStep, to);
            var (northWest, northEast) = (GroundLift.ToCanvas(new Vector2(x, map.Position.Y)), GroundLift.ToCanvas(new Vector2(next, map.Position.Y)));
            var (southWest, southEast) = (GroundLift.ToCanvas(new Vector2(x, map.End.Y)), GroundLift.ToCanvas(new Vector2(next, map.End.Y)));
            // A little over the edge, so no hairline of ground is left between this and the cells.
            northWest.Y += EdgeOverlap;
            northEast.Y += EdgeOverlap;
            southWest.Y -= EdgeOverlap;
            southEast.Y -= EdgeOverlap;
            FillBlack(northWest with { Y = Math.Min(view.Position.Y, northWest.Y) }, northEast with { Y = Math.Min(view.Position.Y, northEast.Y) }, northEast, northWest);
            FillBlack(southWest, southEast, southEast with { Y = Math.Max(view.End.Y, southEast.Y) }, southWest with { Y = Math.Max(view.End.Y, southWest.Y) });
        }
    }

    private void DrawCellOnHills(FogCell cell, Rect2 view)
    {
        var corner = new Vector2(cell.Center.X - cell.Size * 0.5f, cell.Center.Y - cell.Size * 0.5f);
        var steps = Mathf.CeilToInt(cell.Size / HillStep);
        var step = cell.Size / steps;
        var lifted = false;
        var points = new Vector2[(steps + 1) * (steps + 1)];
        for (var i = 0; i < points.Length; i++)
        {
            var point = corner + new Vector2(i % (steps + 1), i / (steps + 1)) * step;
            points[i] = GroundLift.ToCanvas(point);
            lifted |= points[i] != point;
        }

        if (!lifted)
        {
            var rect = new Rect2(corner, Vector2.One * cell.Size);
            if (view.Intersects(rect)) DrawRect(rect, Colors.Black);
            return;
        }

        if (points[0].X > view.End.X || points[^1].X < view.Position.X || points.Min(point => point.Y) > view.End.Y ||
            points.Max(point => point.Y) < view.Position.Y) return;
        var north = new SimVector2(cell.Center.X, cell.Center.Y - cell.Size);
        var northIsBlack = north.Y < _fog!.MinY || !_fog.IsExplored(north);
        for (var y = 0; y < steps; y++)
            for (var x = 0; x < steps; x++)
            {
                var i = y * (steps + 1) + x;
                FillBlack(points[i], points[i + 1], points[i + steps + 2], points[i + steps + 1]);
                // The rocks on a cliff stand up to a meter out of the ground and would peek over the top.
                var steepest = Math.Max(Math.Abs(points[i + steps + 1].Y - points[i].Y - step), Math.Abs(points[i + 1].Y - points[i].Y));
                if (steepest > step * 0.25f && (y > 0 || northIsBlack))
                    FillBlack(points[i] + Vector2.Up * RockHeight, points[i + 1] + Vector2.Up * RockHeight, points[i + 1], points[i]);
            }
    }

    private void FillBlack(Vector2 a, Vector2 b, Vector2 c, Vector2 d) => DrawPrimitive([a, b, c, d], BlackCorners, NoTexture);

    private static bool BoundsChangedMeaningfully(Rect2 previous, Rect2 next)
    {
        return previous.Position.DistanceTo(next.Position) > 32.0f ||
            Math.Abs(previous.Size.X - next.Size.X) > 16.0f ||
            Math.Abs(previous.Size.Y - next.Size.Y) > 16.0f;
    }
}
