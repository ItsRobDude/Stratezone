using Godot;
using Stratezone.Simulation;

namespace Stratezone.Presentation.World3D;

/// <summary>Grunt poses follow visible travel, confirmed placement and actual repair progress.</summary>
internal sealed class GruntMotion
{
    private const float StrideMeters = 2.4024f;
    private static readonly StringName Ready = "Ready_grunt";
    private static readonly StringName Run = "Run_grunt";
    private static readonly StringName Work = "Work_grunt";
    private static readonly Vector3 Nozzle = new(0.100549f, 0.149543f, -0.449471f);
    private readonly Node3D _root;
    private readonly AnimationPlayer _player;
    private readonly Skeleton3D _rig;
    private readonly int _tool;
    private readonly float _idleOffset;
    private readonly float _strideTime;
    private readonly float _workTime;
    private GruntWelder? _welder;
    private StringName _clip = Ready;
    private float _stride;
    private float _working;
    private float _placementRemaining;
    private int? _lastPlacement;
    private bool _firstFrame;

    public GruntMotion(Node3D root, int id)
    {
        _root = root;
        _player = root.FindChildren("*", "AnimationPlayer", true, false).OfType<AnimationPlayer>().Single();
        _rig = root.FindChildren("*", "Skeleton3D", true, false).OfType<Skeleton3D>().Single();
        _tool = _rig.FindBone("weapon");
        _player.CallbackModeProcess = AnimationMixer.AnimationCallbackModeProcess.Manual;
        _idleOffset = id * .413f % (float)_player.GetAnimation(Ready).Length;
        _strideTime = (float)_player.GetAnimation(Run).Length;
        _workTime = (float)_player.GetAnimation(Work).Length;
        Reset();
    }

    /// <summary>The weld arc follows the tool.</summary>
    public bool NeedsEveryFrame => _clip == Work;

    public void StopWork() => _welder?.Hide();

    public void Reset()
    {
        _firstFrame = true;
        _placementRemaining = _working = _stride = 0;
        StopWork();
        _clip = Ready;
        _player.Stop();
        _player.Play(Ready);
        _player.Seek(_idleOffset, true);
    }

    public float Apply(UnitState unit, float yaw, float facing, float distance, float delta, MissionUnitLayer layer)
    {
        var moving = distance > .0001f;
        var placement = unit.LastPlacement;
        // Placement is instant. A stationary builder acknowledges it once, never on reveal.
        if (!_firstFrame && placement is { } placed && placed.BuildingId != _lastPlacement)
            _placementRemaining = _workTime;
        _firstFrame = false;
        _lastPlacement = placement?.BuildingId;
        if (moving || unit.ActiveRepair != null) _placementRemaining = 0;
        var target = unit.ActiveRepair?.Point ?? (_placementRemaining > 0 ? placement?.Point : null);
        var next = moving ? Run : target != null ? Work : Ready;
        if (next != _clip)
        {
            _working = 0;
            _clip = next;
            _player.Play(next, next == Work ? .16 : .12, next == Run ? 0 : 1);
        }

        if (moving)
        {
            var before = _stride;
            _stride = (_stride + distance / StrideMeters) % 1;
            if (_stride < before || before < 0.5f && _stride >= 0.5f) layer.Step(unit, _root.Position);
            _player.Seek(_stride * _strideTime);
        }

        var surface = _root.Position;
        if (_clip == Work && target is { } point)
        {
            surface = MissionUnitLayer.Ground(new Vector2(point.X, point.Y));
            var direction = surface - _root.Position;
            if (direction.LengthSquared() > .0001f)
                facing = Mathf.Atan2(direction.X, direction.Z);
            _working += delta;
            _placementRemaining = Mathf.Max(0, _placementRemaining - delta);
        }
        yaw = Mathf.RotateToward(yaw, facing, 14f * delta);
        _root.Rotation = Vector3.Up * yaw;
        _player.Advance(delta);

        if (_clip == Work && _working >= .16f && Mathf.Abs(Mathf.AngleDifference(yaw, facing)) < .14f)
        {
            var tip = _rig.GlobalTransform * (_rig.GetBoneGlobalPose(_tool) * Nozzle);
            _welder ??= new GruntWelder(_root);
            _welder.Draw(tip, surface, unit.ActiveRepair?.IsBridge == true, _working);
        }
        else _welder?.Hide();
        return yaw;
    }
}
