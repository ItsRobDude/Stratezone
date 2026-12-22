using Godot;
using Stratezone.Simulation;

namespace Stratezone.Presentation.World3D;

/// <summary>In-place actions sampled from interpolated travel and confirmed sim shots.</summary>
internal sealed class InfantryCombatMotion
{
    // Distance per run cycle and bore cap in weapon bone space from the bake helpers.
    private sealed record Kit(string Role, float StrideMeters, Vector3 BarrelTip)
    {
        public readonly StringName Ready = $"Ready_{Role}";
        public readonly StringName Run = $"Run_{Role}";
        public readonly StringName Raise = $"Raise_{Role}";
        public readonly StringName Aim = $"Aim_{Role}";
        public readonly StringName Fire = $"Fire_{Role}";
    }

    private static readonly Kit Rifle = new("rifleman", 2.64f, new(-0.172314f, -0.086071f, -0.678726f));
    private static readonly Kit Compact = new("cadet", 2.508f, new(0.047732f, 0.067909f, -0.387998f));
    private static readonly Kit Pistol = new("commander", 2.4816f, new(0.150345f, 0.158318f, -0.252189f));
    private static readonly Kit Cannon = new("guardian", 2.3232f, new(-0.461944f, 0.440768f, -0.668589f));

    private readonly Kit _kit;
    private readonly Node3D _root;
    private readonly AnimationPlayer _player;
    private readonly Skeleton3D _skeleton;
    private readonly int _weapon;
    private readonly float _readyOffset;
    private readonly float _cycle;
    private readonly float _raiseTime;
    private readonly float _recovery;
    private readonly float _breathCycle;
    private InfantryShot? _shot;
    private StringName _clip;
    private Vector3 _target;
    private int? _targetId;
    private float? _lastFlash;
    private float _hold;
    private float _time;
    private float _breath;
    private float _stride;

    private bool Aiming => _clip == _kit.Fire || _clip == _kit.Aim;

    public bool ImpactVisible => _shot is { ImpactVisible: true };

    /// <summary>Raising the gun, firing, and the flash and tracer that follow the barrel.</summary>
    public bool NeedsEveryFrame(UnitState unit) =>
        !(unit.AttackFlashSeconds <= _lastFlash) || _clip == _kit.Raise || _shot is { Active: true };

    public static InfantryCombatMotion? Create(Node3D root, UnitState unit)
    {
        var kit = unit.Definition.Id switch
        {
            ContentIds.Units.Commander => Pistol,
            ContentIds.Units.Cadet => Compact,
            ContentIds.Units.Guardian => Cannon,
            ContentIds.Units.Rifleman => Rifle,
            _ => null
        };
        return kit == null ? null : new InfantryCombatMotion(root, unit.EntityId, kit);
    }

    private InfantryCombatMotion(Node3D root, int id, Kit kit)
    {
        _kit = kit;
        _clip = kit.Ready;
        _root = root;
        _player = root.FindChildren("*", "AnimationPlayer", true, false).OfType<AnimationPlayer>().Single();
        _skeleton = root.FindChildren("*", "Skeleton3D", true, false).OfType<Skeleton3D>().Single();
        _weapon = _skeleton.FindBone("weapon");
        _player.CallbackModeProcess = AnimationMixer.AnimationCallbackModeProcess.Manual;
        _readyOffset = id * 0.413f % (float)_player.GetAnimation(_kit.Ready).Length;
        _cycle = (float)_player.GetAnimation(_kit.Run).Length;
        _raiseTime = (float)_player.GetAnimation(_kit.Raise).Length;
        _breathCycle = (float)_player.GetAnimation(_kit.Aim).Length;
        _recovery = (float)_player.GetAnimation(_kit.Fire).Length;
        Reset();
    }

    public void CeaseFire() => _shot?.Hide();

    public void Reset()
    {
        CeaseFire();
        _time = _hold = _stride = 0;
        _breath = _readyOffset % _breathCycle;
        _lastFlash = null;
        _clip = _kit.Ready;
        _player.Stop();
        _player.Play(_kit.Ready);
        _player.Seek(_readyOffset, true);
    }

    public float Apply(UnitState unit, float yaw, float facing, float distance, float delta, MissionUnitLayer layer)
    {
        _hold = Mathf.Max(0, _hold - delta);
        _breath = (_breath + delta) % _breathCycle;
        // On return from fog or camera culling, show a fresh shot but not the tail of an older one.
        var fired = _lastFlash is { } last ? unit.AttackFlashSeconds > last : unit.JustAttacked;
        _lastFlash = unit.AttackFlashSeconds;
        if (fired && unit.LastAttackTargetPosition is { } hit)
        {
            _target = MissionUnitLayer.Ground(new Vector2(hit.X, hit.Y));
            _targetId = unit.LastAttackTargetId;
            _hold = unit.Definition.AttackCooldown + 0.18f;
            if (!Aiming) Play(_kit.Raise, 0.085);
        }

        // The first shot lifts the gun. Later shots start directly in the settled sight picture.
        var release = Aiming && fired;
        if (_clip == _kit.Raise)
        {
            _time += delta;
            release = _time >= _raiseTime;
        }
        else if (!release && (_clip != _kit.Fire || _time >= 0.13f))
        {
            if (distance > 0.0001f)
            {
                if (_clip != _kit.Run) Play(_kit.Run, 0.115);
                _stride = (_stride + distance / _kit.StrideMeters) % 1;
            }
            else if (_clip != _kit.Ready && (!Aiming || _hold <= 0))
            {
                Play(_kit.Ready, 0.16);
            }
            else if (_clip == _kit.Fire && _time >= _recovery - 0.12f)
            {
                // Recover into the current breath, so repeated shots don't reset the idle loop.
                Play(_kit.Aim, 0.12);
                _player.Seek(_breath);
            }
        }

        var victim = release ? layer.ShotTarget(_targetId) : null;
        if (victim?.VisiblePosition is { } position) _target = position;
        if (_clip == _kit.Raise || Aiming)
        {
            var aim = _target - _root.Position;
            facing = Mathf.Atan2(aim.X, aim.Z);
        }
        yaw = release ? facing : Mathf.RotateToward(yaw, facing, (_clip == _kit.Raise ? 26f : 14f) * delta);
        _root.Rotation = Vector3.Up * yaw;
        if (release)
        {
            // Begin at the current sight position and keep the flash anchored during recoil.
            Play(_kit.Fire, _clip == _kit.Aim ? 0.055 : 0);
            _player.Seek(0, true);
            var muzzle = Muzzle();
            var end = _target + Vector3.Up * 1.38f;
            if (victim != null) end = victim.Impact(muzzle, end);
            else if (_targetId is { } id) end = layer.BuildingImpact(id, muzzle, end);
            _shot ??= new InfantryShot(_root, _kit.Role);
            _shot.Start(muzzle, end, _root.Basis.Z);
        }
        else
        {
            // Keep time-based blends even when the run itself is distance driven.
            if (_clip == _kit.Run) _player.Seek(_stride * _cycle);
            if (_clip == _kit.Fire) _time += delta;
            _player.Advance(delta);
            if (_shot is { Active: true }) _shot.Advance(delta, Muzzle());
        }
        return yaw;
    }

    private Vector3 Muzzle() => _skeleton.GlobalTransform * (_skeleton.GetBoneGlobalPose(_weapon) * _kit.BarrelTip);

    private void Play(StringName clip, double blend)
    {
        _clip = clip;
        _time = 0;
        _player.Play(clip, blend, clip == _kit.Run ? 0 : 1);
    }
}
