using Godot;
using Stratezone.Simulation;

namespace Stratezone.Presentation.World3D;

/// <summary>Cache the left/right roof and wall limits at each projected row once per static mesh.
/// The sim footprint handles ground clicks. Low ramps and aprons stay available for move orders.</summary>
internal sealed class BuildingSilhouette
{
    private readonly Dictionary<int, (float Left, float Right)> _rows = [];
    public int Top { get; private set; }

    public BuildingSilhouette(Node3D root, MeshInstance3D[] meshes)
    {
        var inverse = root.GlobalTransform.AffineInverse();
        foreach (var mesh in meshes)
        {
            var transform = inverse * mesh.GlobalTransform;
            var vertices = mesh.Mesh.GetFaces();
            for (var i = 0; i < vertices.Length; i += 3)
            {
                var a = transform * vertices[i];
                var b = transform * vertices[i + 1];
                var c = transform * vertices[i + 2];
                // Both ramps slope up to thresholds at or below 0.52 m.
                if (Mathf.Max(a.Y, Mathf.Max(b.Y, c.Y)) < 0.65f) continue;
                AddEdge(Project(a), Project(b));
                AddEdge(Project(b), Project(c));
                AddEdge(Project(c), Project(a));
            }
        }
    }

    // At 45 degrees, one meter of height projects one meter north on the ground.
    private static Vector2 Project(Vector3 p) => new Vector2(p.X, p.Z - p.Y) * RtsSimulation.ContentUnitScale;

    private void AddEdge(Vector2 a, Vector2 b)
    {
        if (b.Y < a.Y) (a, b) = (b, a);
        for (int y = Mathf.CeilToInt(a.Y); y < b.Y; y++)
        {
            float x = Mathf.Lerp(a.X, b.X, (y - a.Y) / (b.Y - a.Y));
            Top = Math.Min(y, Top);
            _rows[y] = _rows.TryGetValue(y, out var limits)
                ? (Mathf.Min(x, limits.Left), Mathf.Max(x, limits.Right)) : (x, x);
        }
    }

    public float RowDistance(Vector2 point)
    {
        return _rows.TryGetValue(Mathf.RoundToInt(point.Y), out var limits)
            ? Mathf.Abs(point.X - Mathf.Clamp(point.X, limits.Left, limits.Right)) : float.MaxValue;
    }
}
