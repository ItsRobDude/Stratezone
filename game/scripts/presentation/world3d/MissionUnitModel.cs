using Godot;
using Stratezone.Presentation.Studies;
using Stratezone.Simulation;

namespace Stratezone.Presentation.World3D;

internal sealed class MissionUnitModel
{
    // From far away 20 poses a second look the same as 60. Posing is most of what a crowd costs.
    private const float FarPoseSeconds = 0.05f;
    public const float StandingChest = 1.38f;
    private const float KneelingChest = 0.95f;
    private readonly Node3D _root;
    private readonly bool _enemy;
    private readonly VehicleRtsModel? _vehicle;
    private readonly GruntMotion? _worker;
    private readonly InfantryCombatMotion? _shooter;
    private bool _placed;
    private bool _everPlaced;
    private readonly VehicleMotion? _motion;
    private float _yaw;
    private float _untilPose;
    private readonly Blaze? _blaze;
    private float _dustOwed;
    private float _owedTime;
    private float _owedDistance;

    public MissionUnitModel(Node3D root, UnitState unit)
    {
        _root = root;
        // Everybody keeps his own rhythm, so a crowd does not change pose all in one frame.
        _untilPose = unit.EntityId * 0.618f % 1 * FarPoseSeconds;
        var enemy = unit.FactionId == ContentIds.Factions.PrivateMilitary;
        _enemy = enemy;
        if (root is VehicleRtsModel vehicle)
        {
            _vehicle = vehicle;
            _vehicle.SetEnemy(enemy);
            _motion = new VehicleMotion(root, vehicle, unit);
            _blaze = MissionUnitLayer.VehicleFires(unit.Definition.Id);
            Girth = unit.Definition.CollisionRadius;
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

    /// <summary>Half as wide as this vehicle, in meters. Nothing for a soldier.</summary>
    public float Girth { get; }
    public bool HasWeaponClips => _shooter != null;
    public bool IsVehicle => _vehicle != null;
    public InfantryCombatMotion? VisibleShooter => _placed ? _shooter : null;
    public Vector3? VisiblePosition => _placed ? _root.Position : null;
    public float ChestHeight => _shooter is { Kneeling: true } ? KneelingChest : StandingChest;

    internal void CollectRayModel(ActorRayScene scene)
    {
        if (!_placed) return;
        if (_vehicle == null) scene.Soldier(_root.Transform, ChestHeight, _enemy);
        else foreach (var part in _vehicle.Surfaces) scene.Rigid(part, _enemy, vehicle: true);
    }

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
        _owedTime = _owedDistance = 0;
        _placed = false;
    }

    /// <summary>Turns the gun to a shot. True once it points there.</summary>
    public bool Swing(Vector3 target, float delta) => _motion!.Swing(target, delta);

    /// <returns>The end of the barrel and the direction it points.</returns>
    public (Vector3 Muzzle, Vector3 Forward) Fire(Vector3 target, int? targetId) => _motion!.Fire(target, targetId);

    /// <summary>Hands the model over to a body when the soldier died in view.</summary>
    public FallenSoldier? Fall(UnitState unit, BloodStains blood)
    {
        var body = _placed && _vehicle == null ? FallenSoldier.Create(_root, unit, blood) : null;
        if (body == null) return null;
        // Both draw in world space, so they would hang in the air above the body.
        _shooter?.CeaseFire();
        _worker?.StopWork();
        return body;
    }

    /// <summary>Hands the model of a vehicle over as a burnt wreck.</summary>
    public Node3D? Wreck(Vector3 at)
    {
        if (_vehicle == null) return null;
        if (!_placed) _root.Position = at;
        _root.Show();
        _vehicle.Wreck();
        return _root;
    }

    public void Release()
    {
        _root.GetParent().RemoveChild(_root);
        _root.QueueFree();
    }

    public void Present(GreyboxSimUnit view, float delta, MissionUnitLayer layer)
    {
        var unit = view.State;
        var anchor = MissionUnitLayer.Ground(view.MapPosition);
        var movement = _placed ? anchor - _root.Position : Vector3.Zero;
        bool moved = movement != Vector3.Zero;
        movement.Y = 0;
        var distance = movement.Length();
        var heading = Mathf.DegToRad(view.HeadingDegrees);
        var forward = MissionUnitLayer.Flat(new Vector2(Mathf.Sin(heading), -Mathf.Cos(heading)));
        var facing = Mathf.Atan2(forward.X, forward.Z);
        var appeared = !_placed;
        if (appeared)
        {
            _root.Show();
            _yaw = facing;
            // One that stood still meanwhile stands as it was left. It may have backed into its place.
            if (!_everPlaced || _root.Position.DistanceTo(anchor) > 0.1f) _motion?.Appear(facing);
            _everPlaced = true;
            _placed = true;
        }
        if (_vehicle != null)
        {
            _root.Position = anchor;
            _motion!.Advance(movement, delta, layer);
            if (_blaze!.Advance(layer.Puffs, _root.Transform, Blaze.Stage(unit.Health, unit.Definition.Health), delta, appeared))
                _vehicle.SetHurt(_blaze.Soot, unit.EntityId * 0.37f % 1);
            Dust(layer.Puffs, distance);
        }
        else
        {
            // He always moves smoothly. Only the pose waits, and then catches up on what it missed.
            if (appeared || moved) _root.Position = anchor;
            _owedTime += delta;
            // Once he stands still he owes no more steps, or he would seem to walk while he starts to work.
            _owedDistance = distance > 0.0001f ? _owedDistance + distance : 0;
            _untilPose -= delta;
            var busy = _shooter?.NeedsEveryFrame(unit) ?? _worker?.NeedsEveryFrame ?? true;
            if (layer.IsFarZoom && !busy && !appeared && _untilPose > 0) return;
            _untilPose = Mathf.PosMod(_untilPose, FarPoseSeconds);
            (delta, distance, _owedTime, _owedDistance) = (_owedTime, _owedDistance, 0, 0);
            if (_shooter != null) _yaw = _shooter.Apply(unit, _yaw, facing, distance, delta, layer);
            else if (_worker != null) _yaw = _worker.Apply(unit, _yaw, facing, distance, delta, layer);
        }
    }

    // From under both rear wheels or the back of the tracks.
    private void Dust(Puffs puffs, float distance)
    {
        const float EveryMeters = 0.28f;
        for (_dustOwed += distance; _dustOwed > EveryMeters; _dustOwed -= EveryMeters)
        {
            var side = _dustOwed + GD.Randf() > 0.7f ? 0.95f : -0.95f;
            puffs.Add(PuffKind.Dust, _root.Transform * new Vector3(side, 0.25f, -1.7f),
                new Vector3(GD.Randf() - 0.5f, 0.55f, GD.Randf() - 0.5f) - _root.Basis.Z * 0.6f,
                Mathf.Lerp(0.6f, 0.95f, GD.Randf()), Mathf.Lerp(1.3f, 2.2f, GD.Randf()));
        }
    }
}
