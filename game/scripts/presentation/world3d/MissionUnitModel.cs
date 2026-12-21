using Godot;
using Stratezone.Presentation.Studies;
using Stratezone.Simulation;

namespace Stratezone.Presentation.World3D;

internal sealed class MissionUnitModel
{
    private readonly Node3D _root;
    private readonly VehicleRtsModel? _vehicle;
    private readonly GruntMotion? _worker;
    private readonly InfantryCombatMotion? _shooter;
    private bool _placed;
    private float _travel;
    private float _yaw;
    private float _turret;
    private float _radar;

    public MissionUnitModel(Node3D root, UnitState unit)
    {
        _root = root;
        var enemy = unit.FactionId == ContentIds.Factions.PrivateMilitary;
        if (root is VehicleRtsModel vehicle)
        {
            _vehicle = vehicle;
            _vehicle.SetEnemy(enemy);
            _radar = unit.EntityId;
        }
        else
        {
            var mesh = root.FindChildren("*", "MeshInstance3D", true, false).OfType<MeshInstance3D>().Single();
            mesh.SetInstanceShaderParameter("team_color", new Color(enemy ? "e0473f" : "46c2cc"));
            if (unit.Definition.Id == ContentIds.Units.Grunt)
                _worker = new GruntMotion(root, unit.EntityId);
            else
                _shooter = InfantryCombatMotion.Create(root, unit);
        }
    }

    public bool HasWeaponClips => _shooter != null;
    public InfantryCombatMotion? VisibleShooter => _placed ? _shooter : null;
    public Vector3? VisiblePosition => _placed ? _root.Position : null;
    public Vector3 Impact(Vector3 muzzle, Vector3 target)
    {
        if (_vehicle != null) return MissionUnitLayer.SurfaceImpact(_vehicle.Surfaces, muzzle, target);
        // Skinned infantry move inside the bind mesh. Use the near side of the torso instead.
        return target.MoveToward(muzzle, 0.18f);
    }

    public void Hide()
    {
        if (!_placed) return;
        _shooter?.Reset();
        _worker?.Reset();
        _root.Hide();
        _placed = false;
    }

    public void Release()
    {
        _root.GetParent().RemoveChild(_root);
        _root.QueueFree();
    }

    public void Present(GreyboxSimUnit view, float delta, MissionUnitLayer layer)
    {
        var unit = view.State;
        var anchor = MissionUnitLayer.Ground(view.Position);
        var movement = _placed ? anchor - _root.Position : Vector3.Zero;
        movement.Y = 0;
        var distance = movement.Length();
        var heading = Mathf.DegToRad(view.HeadingDegrees);
        var forward = MissionUnitLayer.Ground(new Vector2(Mathf.Sin(heading), -Mathf.Cos(heading)));
        var facing = Mathf.Atan2(forward.X, forward.Z);
        if (!_placed)
        {
            _root.Show();
            _yaw = _turret = facing;
            _placed = true;
        }
        var kick = Mathf.Clamp(unit.AttackFlashSeconds / 0.22f, 0, 1);
        kick *= kick;
        if (_vehicle != null)
        {
            _travel += distance;
            var bearing = distance > 0.0001f ? Mathf.Atan2(movement.X, movement.Z) : _yaw;
            var steer = Mathf.AngleDifference(_yaw, bearing);
            _yaw = Mathf.RotateToward(_yaw, bearing, 5.2f * delta);
            _radar = Mathf.PosMod(_radar + delta * 1.65f, Mathf.Tau);
            _turret = Mathf.RotateToward(_turret, facing, 9f * delta);
            var pivot = unit.Definition.Id == ContentIds.Units.Rover ? _radar : _turret - _yaw;
            _vehicle.SetPose(_travel, pivot, steer, kick);
            _root.Position = anchor;
            _root.Rotation = Vector3.Up * _yaw;
        }
        else if (_shooter != null)
        {
            _root.Position = anchor;
            _yaw = _shooter.Apply(unit, _yaw, facing, distance, delta, layer);
        }
        else if (_worker != null)
        {
            _root.Position = anchor;
            _yaw = _worker.Apply(unit, _yaw, facing, distance, delta);
        }
    }
}
