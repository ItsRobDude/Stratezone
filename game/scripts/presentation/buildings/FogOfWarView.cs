using Godot;
using Stratezone.Simulation;

public partial class FogOfWarView : Node2D
{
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

    private static bool BoundsChangedMeaningfully(Rect2 previous, Rect2 next)
    {
        return previous.Position.DistanceTo(next.Position) > 32.0f ||
            Math.Abs(previous.Size.X - next.Size.X) > 16.0f ||
            Math.Abs(previous.Size.Y - next.Size.Y) > 16.0f;
    }
}
