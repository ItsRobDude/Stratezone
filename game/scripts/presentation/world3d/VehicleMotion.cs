using Godot;
using Stratezone.Presentation.Studies;
using Stratezone.Simulation;

namespace Stratezone.Presentation.World3D;

/// <summary>
/// How a vehicle drives, aims and kicks. The simulation only says where it is and what it shot, so everything that
/// takes a moment in a real vehicle happens here.
/// </summary>
internal sealed class VehicleMotion(Node3D root, VehicleRtsModel model, UnitState unit)
{
    // The hull follows the way of the last few steps, so a sidestep around a friend does not swing it about.
    private const float CourseMeters = 0.9f;
    // A trip this short it drives backwards instead of turning round.
    private const float ReverseMeters = 5;
    private const float AimSpeed = 4.5f;
    private const float SnapSpeed = 16;
    private readonly bool _isRover = unit.Definition.Id == ContentIds.Units.Rover;
    private readonly float _turnSpeed = unit.Definition.Id switch { ContentIds.Units.Rover => 4.6f, ContentIds.Units.Tank => 2.8f, _ => 3.4f };
    private Vector3 _course;
    private Vector3 _target;
    private Vector3 _kickAxis;
    private int? _targetId;
    private bool _reversing;
    private bool _driving;
    private SimVector2? _goal;
    private float _trip;
    private float _travel;
    private float _yaw;
    private float _turret;
    private float _radar = unit.EntityId;
    private float _keepAim;
    private float _sinceShot = 10;

    public void Appear(float facing)
    {
        _yaw = _turret = facing;
        _course = Toward(facing);
        _reversing = _driving = false;
        _goal = null;
        _keepAim = 0;
        _sinceShot = 10;
    }

    public void Advance(Vector3 movement, float delta, MissionUnitLayer layer)
    {
        var distance = movement.Length();
        var steer = 0f;
        if (distance > 0.0001f)
        {
            // From a standstill the first bit of the way already shows where it is going.
            _course = _driving ? _course.Lerp(movement / distance, 1 - Mathf.Exp(-distance / CourseMeters)) : movement / distance;
            _driving = true;
            var ahead = Bearing(_course);
            var away = Mathf.Abs(Mathf.AngleDifference(_yaw, ahead));
            // The whole trip counts, or the end of every long one would be short enough to reverse.
            if (unit.MoveTarget is { } goal && goal != _goal)
            {
                _goal = goal;
                _trip = goal.DistanceTo(unit.Position) / RtsSimulation.ContentUnitScale;
            }
            _reversing = _reversing ? away > 1.3f && _trip < ReverseMeters * 1.5f : away > 1.9f && _trip < ReverseMeters;
            steer = Mathf.AngleDifference(_yaw, _reversing ? ahead + Mathf.Pi : ahead);
            // It eases into the new direction and never jerks.
            _yaw = Mathf.RotateToward(_yaw, _yaw + steer, Mathf.Clamp(Mathf.Abs(steer) * 6, 0.3f, _turnSpeed) * delta);
            _travel += _reversing ? -distance : distance;
            if (_reversing) steer = -steer;
        }
        else if (unit.MoveTarget is null)
        {
            _reversing = _driving = false;
            _goal = null;
        }

        Aim(distance > 0.0001f, delta, layer);
        _radar = Mathf.PosMod(_radar + delta * 1.65f, Mathf.Tau);
        _sinceShot += delta;
        // The barrel jumps back at once and slides forward again.
        var recoil = _sinceShot < 0.04f ? _sinceShot / 0.04f : Mathf.Exp((0.04f - _sinceShot) * 7);
        model.SetPose(_travel, _isRover ? _radar : _turret - _yaw, steer, recoil);
        // The whole tank rocks back on its tracks.
        var rock = _sinceShot is < 0.05f ? _sinceShot / 0.05f : Mathf.Exp((0.05f - _sinceShot) * 5) * Mathf.Cos((_sinceShot - 0.05f) * 11);
        root.Basis = _sinceShot < 1.2f ? new Basis(_kickAxis, 0.05f * rock) * new Basis(Vector3.Up, _yaw) : new Basis(Vector3.Up, _yaw);
    }

    // The turret already looks at the target on the way there. Without one it looks where the tank drives.
    private void Aim(bool moving, float delta, MissionUnitLayer layer)
    {
        _keepAim -= delta;
        if (_isRover) return;
        if (unit.TargetUnitEntityId is { } victim && layer.ShotTarget(victim)?.VisiblePosition is { } there) Look(there);
        else if (unit.TargetBuildingEntityId is { } building && layer.MiddleOf(building) is { } middle) Look(middle);
        else if (unit.Reaction == UnitReaction.Fight) Look(MissionUnitLayer.Ground(new Vector2(unit.ReactionPoint.X, unit.ReactionPoint.Y)));
        else if (_keepAim > 0 && !moving) Look(_targetId is { } id && layer.ShotTarget(id)?.VisiblePosition is { } now ? now : _target);
        else if (moving) Turn(_yaw);

        void Look(Vector3 at)
        {
            if ((at - root.Position) with { Y = 0 } is { } way && way.LengthSquared() > 0.1f) Turn(Bearing(way));
        }

        void Turn(float bearing)
        {
            var off = Mathf.Abs(Mathf.AngleDifference(_turret, bearing));
            _turret = Mathf.RotateToward(_turret, bearing, Mathf.Clamp(off * 7, 0.4f, AimSpeed) * delta);
        }
    }

    /// <summary>Turns the gun to a shot that the simulation has already fired. True once it points there.</summary>
    public bool Swing(Vector3 target, float delta)
    {
        var bearing = Bearing(target - root.Position);
        _turret = Mathf.RotateToward(_turret, bearing, SnapSpeed * delta);
        return Mathf.Abs(Mathf.AngleDifference(_turret, bearing)) < 0.05f;
    }

    /// <returns>The end of the barrel and the direction it points.</returns>
    public (Vector3 Muzzle, Vector3 Forward) Fire(Vector3 target, int? targetId)
    {
        _target = target;
        _targetId = targetId;
        _keepAim = unit.Definition.AttackCooldown + 1.5f;
        _turret = Bearing(target - root.Position);
        var forward = Toward(_turret);
        _kickAxis = forward.Cross(Vector3.Up);
        _sinceShot = 0;
        model.SetPose(_travel, _turret - _yaw, 0, 0);
        return (model.Muzzle, forward);
    }

    private static float Bearing(Vector3 way) => Mathf.Atan2(way.X, way.Z);
    private static Vector3 Toward(float bearing) => new(Mathf.Sin(bearing), 0, Mathf.Cos(bearing));
}
