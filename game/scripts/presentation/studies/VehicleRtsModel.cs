using Godot;
using System.Linq;

namespace Stratezone.Presentation.Studies;

/// <summary>Rigid parts shared by the missions and vehicle studies. Local +Z is forward.</summary>
public partial class VehicleRtsModel : Node3D
{
    private static readonly StringName TeamColor = "team_color";
    private static readonly StringName Travel = "travel_m";
    private static readonly StringName Hurt = "hurt";
    private static readonly string[] WheelNames = { "Wheel_FL", "Wheel_FR", "Wheel_RL", "Wheel_RR" };
    private readonly Transform3D[] _wheelMounts = new Transform3D[4];
    private GeometryInstance3D[] _surfaces = [];
    private Node3D _pivot = null!;
    private MeshInstance3D? _tracks;
    private Node3D? _barrel;
    private Vector3 _batteryPosition;
    private Vector3 _barrelTip;
    private MultiMesh? _wheels;

    public override void _Ready()
    {
        var model = GetNode<Node3D>("Model");
        _tracks = model.GetNodeOrNull<MeshInstance3D>("Tracks");
        if (_tracks != null)
        {
            _pivot = model.GetNode<Node3D>("Turret");
            _barrel = _pivot.GetNode<Node3D>("Barrel");
            _batteryPosition = _barrel.Position;
            var barrel = ((MeshInstance3D)_barrel).GetAabb();
            _barrelTip = barrel.GetCenter() with { Z = barrel.End.Z };
        }
        else
        {
            _pivot = model.GetNode<Node3D>("Radar");
            var tire = model.GetNode<MeshInstance3D>(WheelNames[0]);
            _wheels = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                Mesh = tire.Mesh,
                InstanceCount = WheelNames.Length
            };
            for (int i = 0; i < WheelNames.Length; i++)
            {
                var source = model.GetNode<MeshInstance3D>(WheelNames[i]);
                _wheelMounts[i] = source.Transform;
                source.Hide();
            }
            model.AddChild(new MultiMeshInstance3D { Name = "Wheels", Multimesh = _wheels });
        }
        _surfaces = model.FindChildren("*", "GeometryInstance3D", true, false)
            .OfType<GeometryInstance3D>().Where(m => m.Visible).ToArray();
        SetPose(0, 0, 0, 0);
    }

    internal GeometryInstance3D[] Surfaces => _surfaces;

    /// <summary>The end of the gun in world space. Without a gun, the middle.</summary>
    internal Vector3 Muzzle => _barrel is { } barrel ? barrel.GlobalTransform * _barrelTip : GlobalPosition;

    public void SetEnemy(bool enemy)
    {
        Color color = new(enemy ? "e0473f" : "46c2cc");
        foreach (var surface in _surfaces)
            surface.SetInstanceShaderParameter(TeamColor, color);
    }

    /// <param name="amount">0 to 1. More is a wreck.</param>
    /// <param name="seed">Which scorch marks it gets.</param>
    public void SetHurt(float amount, float seed)
    {
        foreach (var surface in _surfaces)
            surface.SetInstanceShaderParameter(Hurt, new Vector2(amount, seed));
    }

    /// <summary>Burnt black, down on one side, with the turret or the radar out of its ring.</summary>
    public void Wreck()
    {
        SetHurt(1.5f, GD.Randf());
        var lean = GD.Randf() < 0.5f ? 1 : -1;
        Rotation = new Vector3(0.03f, Rotation.Y, lean * (_tracks == null ? 0.09f : 0.04f));
        _pivot.Rotation += new Vector3(0.09f, lean * 0.35f, lean * -0.11f);
        _pivot.Position += new Vector3(lean * 0.14f, -0.04f, -0.12f);
    }

    // Absolute distances and angles allow deterministic scrubbing in the viewer.
    public void SetPose(float meters, float yawRadians, float steerRadians, float recoil)
    {
        _pivot.Rotation = Vector3.Up * yawRadians;
        if (_tracks != null && _barrel != null)
        {
            _tracks.SetInstanceShaderParameter(Travel, meters);
            _barrel.Position = _batteryPosition + Vector3.Forward * (0.34f * Mathf.Clamp(recoil, 0, 1));
        }
        if (_wheels == null)
            return;

        var spin = new Basis(Vector3.Right, meters / 0.58f);
        var steer = new Basis(Vector3.Up, Mathf.Clamp(steerRadians, -0.245f, 0.245f));
        for (int i = 0; i < _wheelMounts.Length; i++)
        {
            var mount = _wheelMounts[i];
            mount.Basis = (i < 2 ? steer * spin : spin) * mount.Basis;
            _wheels.SetInstanceTransform(i, mount);
        }
    }
}
