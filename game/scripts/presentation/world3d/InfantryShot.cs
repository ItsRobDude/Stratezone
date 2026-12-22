using Godot;

namespace Stratezone.Presentation.World3D;

/// <summary>One reusable, depth-tested effect per firing soldier. Positions stay in world space.</summary>
internal sealed class InfantryShot
{
    private static readonly StandardMaterial3D Material = new()
    {
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        VertexColorUseAsAlbedo = true,
        CullMode = BaseMaterial3D.CullModeEnum.Disabled
    };
    private readonly Color _core;
    private readonly Color _edge;
    private readonly bool _energy;
    private readonly float _size;
    private readonly MeshInstance3D _node;
    private readonly ImmediateMesh _mesh = new();
    private Basis _camera;
    private Vector3 _origin;
    private Vector3 _target;
    private Vector3 _forward;
    private float _age;
    private int _sequence;
    private bool _lands;
    public bool Active { get; private set; }
    public bool ImpactVisible => Active && _lands && _age >= 0.06f;

    public InfantryShot(Node3D parent, string role)
    {
        _energy = role == "guardian";
        _size = role switch { "commander" => 0.62f, "cadet" => 0.72f, "guardian" => 1.38f, _ => 1f };
        _core = _energy ? new Color(1.55f, 2.85f, 3.0f) : new Color(2.8f, 2.5f, 1.2f);
        _edge = _energy ? new Color(0.13f, 0.66f, 2.25f) : new Color(1.9f, 0.54f, 0.075f);
        _node = new MeshInstance3D
        {
            Name = role == "rifleman" ? "RifleShot" : "InfantryShot", Mesh = _mesh, TopLevel = true,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        parent.AddChild(_node);
    }

    /// <param name="lands">False for a miss that flies on, so there are no sparks where it ends.</param>
    public void Start(Vector3 muzzle, Vector3 target, Vector3 forward, bool lands)
    {
        _lands = lands;
        _origin = muzzle;
        _target = target;
        _forward = forward;
        _age = 0;
        _sequence++;
        _node.Show();
        Active = true;
        Advance(0, muzzle);
    }

    public void Hide()
    {
        Active = false;
        _node.Hide();
    }

    public void Advance(float delta, Vector3 muzzle)
    {
        _age += delta;
        // An energy bolt leaves no smoke, so one that flies on is gone with its streak.
        if (_age >= 0.23f || (_energy && !_lands && _age >= 0.09f))
        {
            Hide();
            return;
        }

        _camera = _node.GetViewport().GetCamera3D().GlobalBasis;
        _mesh.ClearSurfaces();
        _mesh.SurfaceBegin(Mesh.PrimitiveType.Triangles, Material);
        if (_age < 0.074f)
        {
            var intensity = 1 - _age / 0.074f;
            // The burning gases follow the recoiling barrel. The tracer keeps its launch position.
            var center = muzzle + _forward * (0.13f * _size);
            var side = _forward.Cross(Vector3.Up);
            var length = (0.50f + (_sequence % 3) * 0.07f) * intensity * _size;
            Flare(center, 0.44f * intensity, new Color(_edge, 0.64f));
            Flare(center + _forward * length * 0.28f, 0.28f * intensity, new Color(_edge, 0.80f));
            Flame(muzzle, center + _forward * length, 0.20f * intensity);
            Flame(center, center + (_forward + side) * length * 0.44f, 0.09f * intensity);
            Flame(center, center + (_forward - side) * length * 0.38f, 0.07f * intensity);
            Flare(center, 0.14f * intensity, _core);
        }

        // The round is a short streak. Never draw a full-width line through the soldier at point blank.
        if (_age < 0.09f && (_target - _origin).Dot(_forward) > 0)
        {
            var head = 0.21f + _age * 11;
            var a = _origin.Lerp(_target, Mathf.Max(0, head - 0.37f));
            var b = _origin.Lerp(_target, Mathf.Min(1, head));
            if (_energy)
            {
                Streak(a, b, 0.105f, new Color(_edge, 0.40f));
                Flare(b, 0.115f, _core);
            }
            Streak(a, b, 0.038f, new Color(_edge, 0.85f));
            Streak(a, b, 0.015f, _core);
        }
        if (!_energy && _age > 0.04f)
        {
            var drift = (_age - 0.04f) / 0.19f;
            var wisp = _origin + _forward * (0.19f + 0.4f * drift) + Vector3.Up * (0.24f * drift);
            Flare(wisp, 0.16f + 0.23f * drift, new Color(0.91f, 0.87f, 0.78f, 0.4f * (1 - drift)));
        }
        if (ImpactVisible)
        {
            var t = (_age - 0.06f) / 0.17f;
            var point = _target - _forward * 0.04f;
            Flare(point, 0.36f * (1 - t), new Color(_edge, 1 - t));
            Flare(point, 0.13f * (1 - t), new Color(_core, 1 - t));
            for (var i = 0; i < 6; i++)
            {
                var angle = _sequence * 1.7f + i * 2.4f;
                var velocity = new Vector3(Mathf.Sin(angle), 0.55f + 0.14f * i, Mathf.Cos(angle)) - _forward;
                var end = point + velocity * (0.04f + 0.38f * t) - Vector3.Up * (0.37f * t * t);
                Streak(end - velocity * 0.105f, end, 0.018f * (1 - t), new Color(_core, 1 - t));
            }
        }
        _mesh.SurfaceEnd();
    }

    private void Flame(Vector3 start, Vector3 end, float size)
    {
        var width = (end - start).Cross(_camera.Z).Normalized() * (size * _size);
        var center = start.Lerp(end, 0.34f);
        var edge = new Color(_edge, 0);
        for (var side = -1; side <= 1; side += 2)
        {
            _mesh.SurfaceSetColor(_core);
            _mesh.SurfaceAddVertex(center);
            _mesh.SurfaceSetColor(edge);
            _mesh.SurfaceAddVertex(center + width * side);
            _mesh.SurfaceSetColor(_edge);
            _mesh.SurfaceAddVertex(start);
            _mesh.SurfaceSetColor(_core);
            _mesh.SurfaceAddVertex(center);
            _mesh.SurfaceSetColor(edge);
            _mesh.SurfaceAddVertex(center + width * side);
            _mesh.SurfaceAddVertex(end);
        }
    }

    private void Streak(Vector3 start, Vector3 end, float size, Color color)
    {
        var width = (end - start).Cross(_camera.Z).Normalized() * (size * _size);
        var middle = start.Lerp(end, 0.43f);
        _mesh.SurfaceSetColor(color);
        _mesh.SurfaceAddVertex(start);
        _mesh.SurfaceAddVertex(middle + width);
        _mesh.SurfaceAddVertex(end);
        _mesh.SurfaceAddVertex(start);
        _mesh.SurfaceAddVertex(end);
        _mesh.SurfaceAddVertex(middle - width);
    }

    private void Flare(Vector3 center, float radius, Color color)
    {
        radius *= _size;
        var previous = _camera.X * radius;
        for (var i = 1; i <= 8; i++)
        {
            var angle = i * Mathf.Tau / 8;
            var next = (_camera.X * Mathf.Cos(angle) + _camera.Y * Mathf.Sin(angle)) * radius;
            _mesh.SurfaceSetColor(color);
            _mesh.SurfaceAddVertex(center);
            _mesh.SurfaceSetColor(new Color(color, 0));
            _mesh.SurfaceAddVertex(center + previous);
            _mesh.SurfaceAddVertex(center + next);
            previous = next;
        }
    }
}
