using Godot;
using Stratezone.Simulation;

namespace Stratezone.Presentation.World3D;

/// <summary>
/// Between the map, which is flat, and what the player sees. The camera looks down at 45 degrees, so ground one meter up
/// is drawn exactly one meter further north. "Canvas" is that drawn position, where the mouse and the flat overlays live.
/// Both are the same on a flat map and in the map editor.
/// </summary>
internal static class GroundLift
{
    private const float PixelsPerMeter = RtsSimulation.ContentUnitScale;
    private const float SearchStep = 4;
    private static HeightField? _ground;
    private static float _highest;

    public static bool IsFlat => _ground is null;
    internal static float MaximumLift => _highest;

    public static void Use(HeightField? ground)
    {
        if (ReferenceEquals(_ground, ground)) return;
        _ground = ground;
        _highest = ground is null ? 0 : ground.Highest * PixelsPerMeter;
    }

    /// <summary>In meters.</summary>
    public static float HeightAt(Vector2 map) => _ground?.HeightAt(new SimVector2(map.X, map.Y)) ?? 0;

    public static Vector2 ToCanvas(Vector2 map) => _ground is null ? map : map + Vector2.Up * HeightAt(map) * PixelsPerMeter;

    public static Vector2 ToCanvas(SimVector2 map) => ToCanvas(new Vector2(map.X, map.Y));

    /// <summary>The ground under the pointer. Where a cliff hides something behind it, that is the cliff.</summary>
    public static Vector2 ToMap(Vector2 canvas)
    {
        if (_ground is null) return canvas;
        // Come from the south, like the view does, and stop at the first ground that covers this spot.
        var south = canvas + Vector2.Down * _highest;
        while (south.Y > canvas.Y)
        {
            var north = south + Vector2.Up * SearchStep;
            if (ToCanvas(north).Y <= canvas.Y)
            {
                for (var i = 0; i < 6; i++)
                {
                    var middle = (north + south) / 2;
                    if (ToCanvas(middle).Y <= canvas.Y) north = middle;
                    else south = middle;
                }
                return north;
            }
            south = north;
        }
        return canvas;
    }

    /// <summary>A straight line over the ground, as the canvas points it runs through.</summary>
    public static Vector2[] Line(Vector2 from, Vector2 to)
    {
        var steps = _ground is null ? 1 : Mathf.Max(1, Mathf.CeilToInt(from.DistanceTo(to) / PixelsPerMeter));
        var points = new Vector2[steps + 1];
        for (var i = 0; i <= steps; i++) points[i] = ToCanvas(from.Lerp(to, i / (float)steps));
        return points;
    }
}
