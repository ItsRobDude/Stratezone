using Godot;

namespace Stratezone.Presentation.World3D;

/// <summary>Draws glows, flames and streaks that face the camera into one mesh, which is built anew every frame.</summary>
internal sealed class GlowBrush
{
    private static readonly StandardMaterial3D Material = new()
    {
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        VertexColorUseAsAlbedo = true,
        CullMode = BaseMaterial3D.CullModeEnum.Disabled
    };
    private Basis _camera;

    public ImmediateMesh Mesh { get; } = new();

    /// <summary>Something has to be drawn before End, or Godot complains.</summary>
    public void Begin(Node3D node)
    {
        _camera = node.GetViewport().GetCamera3D().GlobalBasis;
        Mesh.ClearSurfaces();
        Mesh.SurfaceBegin(Godot.Mesh.PrimitiveType.Triangles, Material);
    }

    public void End() => Mesh.SurfaceEnd();

    /// <summary>Hot in the middle and gone at the sides.</summary>
    public void Flame(Vector3 start, Vector3 end, float size, Color core, Color edge)
    {
        var width = (end - start).Cross(_camera.Z).Normalized() * size;
        var center = start.Lerp(end, 0.34f);
        var gone = new Color(edge, 0);
        for (var side = -1; side <= 1; side += 2)
        {
            Add(core, center);
            Add(gone, center + width * side);
            Add(edge, start);
            Add(core, center);
            Add(gone, center + width * side);
            Add(gone, end);
        }
    }

    /// <summary>Pointed at both ends.</summary>
    public void Streak(Vector3 start, Vector3 end, float size, Color color)
    {
        var width = (end - start).Cross(_camera.Z).Normalized() * size;
        var middle = start.Lerp(end, 0.43f);
        Mesh.SurfaceSetColor(color);
        Mesh.SurfaceAddVertex(start);
        Mesh.SurfaceAddVertex(middle + width);
        Mesh.SurfaceAddVertex(end);
        Mesh.SurfaceAddVertex(start);
        Mesh.SurfaceAddVertex(end);
        Mesh.SurfaceAddVertex(middle - width);
    }

    /// <summary>A soft line that can change on its way.</summary>
    public void Trail(Vector3 start, Vector3 end, float startSize, float endSize, Color startColor, Color endColor)
    {
        var side = (end - start).Cross(_camera.Z).Normalized();
        for (var sign = -1; sign <= 1; sign += 2)
        {
            var from = start + side * (startSize * sign);
            var to = end + side * (endSize * sign);
            Add(startColor, start);
            Add(endColor, end);
            Add(new Color(startColor, 0), from);
            Add(new Color(startColor, 0), from);
            Add(endColor, end);
            Add(new Color(endColor, 0), to);
        }
    }

    public void Flare(Vector3 center, float radius, Color color) => Fan(center, _camera.X * radius, _camera.Y * radius, color);

    /// <summary>Light on the ground.</summary>
    public void Pool(Vector3 center, float radius, Color color) => Fan(center, Vector3.Right * radius, Vector3.Back * radius, color);

    private void Fan(Vector3 center, Vector3 across, Vector3 up, Color color)
    {
        var previous = across;
        for (var i = 1; i <= 8; i++)
        {
            var angle = i * Mathf.Tau / 8;
            var next = across * Mathf.Cos(angle) + up * Mathf.Sin(angle);
            Add(color, center);
            Add(new Color(color, 0), center + previous);
            Add(new Color(color, 0), center + next);
            previous = next;
        }
    }

    private void Add(Color color, Vector3 at)
    {
        Mesh.SurfaceSetColor(color);
        Mesh.SurfaceAddVertex(at);
    }
}
