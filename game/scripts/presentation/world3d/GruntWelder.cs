using Godot;

namespace Stratezone.Presentation.World3D;

/// <summary>Short work arc and cooling flecks in world space. No projectiles or damage.</summary>
internal sealed class GruntWelder
{
    private static readonly StandardMaterial3D Material = new()
    {
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        VertexColorUseAsAlbedo = true,
        CullMode = BaseMaterial3D.CullModeEnum.Disabled
    };
    private static readonly Color White = new(1.7f, 2.8f, 3f);
    private static readonly Color Cyan = new(.11f, 1.4f, 2.4f);
    private readonly ImmediateMesh _mesh = new();
    private readonly MeshInstance3D _node;
    private Basis _camera;

    public GruntWelder(Node3D parent)
    {
        _node = new MeshInstance3D
        {
            Name = "Welder", Mesh = _mesh, TopLevel = true,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        parent.AddChild(_node);
    }

    public void Hide() => _node.Hide();

    public void Draw(Vector3 tip, Vector3 surface, bool bridge, float time)
    {
        _node.Show();
        _camera = _node.GetViewport().GetCamera3D().GlobalBasis;
        _mesh.ClearSurfaces();
        _mesh.SurfaceBegin(Mesh.PrimitiveType.Triangles, Material);
        var pulse = .8f + .16f * Mathf.Sin(time * 61) + .12f * Mathf.Cos(time * 97);
        Glow(tip, .16f * pulse);
        // A remote placement gets a local tool pulse. Only bridge the gap at arm's reach.
        var end = new Vector3(surface.X, bridge ? .12f : tip.Y, surface.Z);
        if (tip.DistanceSquaredTo(end) < (bridge ? 3.5f : 1.15f))
        {
            var mid = tip.Lerp(end, .5f) + _camera.Y * (.04f * Mathf.Sin(83 * time));
            Ribbon(tip, mid, .011f * pulse, White);
            Ribbon(mid, end, .009f * pulse, Cyan);
            Glow(end, .19f * pulse);
            for (var i = 0; i < 8; i++)
            {
                var age = Mathf.PosMod(time * 3.6f + i * .38197f, 1);
                var angle = i * 2.4f + Mathf.Floor(time * 3.6f + i * .38197f);
                var scatter = new Vector3(Mathf.Cos(angle), .3f + .12f * (i % 4), Mathf.Sin(angle));
                var point = end + scatter * (.27f * age) - Vector3.Up * (.48f * age * age);
                var velocity = scatter * .27f - Vector3.Up * (.96f * age);
                Ribbon(point - velocity * .12f, point, .012f, new Color(2.5f, 1.25f, .28f, 1-age));
            }
        }
        _mesh.SurfaceEnd();
    }

    private void Glow(Vector3 center, float radius)
    {
        var prev = _camera.X;
        for (var i = 1; i <= 16; i++)
        {
            var angle = i * Mathf.Tau / 16;
            var next = _camera.X * Mathf.Cos(angle) + _camera.Y * Mathf.Sin(angle);
            _mesh.SurfaceSetColor(White);
            _mesh.SurfaceAddVertex(center);
            _mesh.SurfaceSetColor(new Color(Cyan, 0));
            _mesh.SurfaceAddVertex(center + prev * radius);
            _mesh.SurfaceAddVertex(center + next * radius);
            prev = next;
        }
    }

    private void Ribbon(Vector3 a, Vector3 b, float width, Color color)
    {
        var side = (b - a).Cross(_camera.Z).Normalized() * width;
        _mesh.SurfaceSetColor(color);
        _mesh.SurfaceAddVertex(a - side);
        _mesh.SurfaceAddVertex(a + side);
        _mesh.SurfaceAddVertex(b + side);
        _mesh.SurfaceAddVertex(a - side);
        _mesh.SurfaceAddVertex(b + side);
        _mesh.SurfaceAddVertex(b - side);
    }
}
