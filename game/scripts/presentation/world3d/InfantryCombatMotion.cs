using Godot;
using Stratezone.Simulation;

namespace Stratezone.Presentation.World3D;

/// <summary>In-place actions sampled from interpolated travel and confirmed sim shots.</summary>
internal sealed class InfantryCombatMotion
{
    // Distance per run cycle and bore cap in weapon bone space from the bake helpers.
    private sealed record Kit(string Role, float StrideMeters, Vector3 BarrelTip)
    {
        private readonly Dictionary<Act, StringName> _standing = Enum.GetValues<Act>().ToDictionary(act => act, act => new StringName($"{act}_{Role}"));
        private readonly Dictionary<Act, StringName> _kneeling = new()
        {
            // On his knee the blend into the aim raises the gun.
            [Act.Ready] = $"KneelReady_{Role}", [Act.Raise] = $"KneelAim_{Role}",
            [Act.Aim] = $"KneelAim_{Role}", [Act.Fire] = $"KneelFire_{Role}"
        };

        public StringName Clip(Act act, bool kneeling) => kneeling && _kneeling.TryGetValue(act, out var clip) ? clip : _standing[act];
    }

    // The names of the clips. The last two take him down on his knee.
    private enum Act { Ready, Run, Raise, Aim, Fire, KneelDown, KneelDownAim }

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
    private readonly float _downTime;
    private InfantryShot? _shot;
    private Act _act;
    private bool _shown;
    private Vector3 _target;
    private int? _targetId;
    private float? _lastFlash;
    private float _hold;
    private float _time;
    private float _breath;
    private float _stride;
    private int _missSide = 1;
    private const float CrowdInterval = 1f / 60;
    private float _untilPose;
    private float _pendingPose;
    private float _blendRemaining;

    private bool Aiming => _act is Act.Fire or Act.Aim or Act.KneelDownAim;

    /// <summary>On his knee, or on the way down.</summary>
    public bool Kneeling { get; private set; }

    public bool ImpactVisible => _shot is { ImpactVisible: true };

    /// <summary>Raising the gun, firing, and the flash and tracer that follow the barrel.</summary>
    public bool NeedsEveryFrame(UnitState unit) =>
        !(unit.AttackFlashSeconds <= _lastFlash) || _act == Act.Raise || _shot is { Active: true };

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
        _root = root;
        _player = root.FindChildren("*", "AnimationPlayer", true, false).OfType<AnimationPlayer>().Single();
        _skeleton = root.FindChildren("*", "Skeleton3D", true, false).OfType<Skeleton3D>().Single();
        _weapon = _skeleton.FindBone("weapon");
        _player.CallbackModeProcess = AnimationMixer.AnimationCallbackModeProcess.Manual;
        _readyOffset = id * 0.413f % Length(Act.Ready);
        _untilPose = id * 0.618f % 1 * CrowdInterval;
        _cycle = Length(Act.Run);
        _raiseTime = Length(Act.Raise);
        _breathCycle = Length(Act.Aim);
        _recovery = Length(Act.Fire);
        // Zero for a role that never kneels.
        _downTime = _player.HasAnimation(_kit.Clip(Act.KneelDown, false)) ? Length(Act.KneelDown) : 0;
        Reset();
    }

    private float Length(Act act) => (float)_player.GetAnimation(_kit.Clip(act, false)).Length;

    public void CeaseFire() => _shot?.Hide();

    public void Reset()
    {
        CeaseFire();
        _time = _hold = _stride = 0;
        _breath = _readyOffset % _breathCycle;
        _lastFlash = null;
        _shown = Kneeling = false;
        _player.Stop();
        Play(Act.Ready, 0);
        _player.Seek(_readyOffset, true);
    }

    // On return from fog or camera culling, show a fresh shot but not the tail of an older one.
    private bool HasFired(UnitState unit) => _lastFlash is { } last ? unit.AttackFlashSeconds > last : unit.JustAttacked;

    /// <summary>He has fired in the simulation, but nobody has seen or heard it yet.</summary>
    public bool OwesShot(UnitState unit) => _act == Act.Raise || HasFired(unit);

    public float Apply(UnitState unit, float yaw, float facing, float distance, float delta, MissionUnitLayer layer)
    {
        _hold = Mathf.Max(0, _hold - delta);
        _breath = (_breath + delta) % _breathCycle;
        var kneel = unit.IsKneeling && _downTime > 0;
        var firstPose = !_shown;
        if (!_shown)
        {
            // Nobody saw him go down, so he is down already.
            _shown = true;
            if (kneel)
            {
                Kneeling = true;
                Play(Act.Ready, 0);
                _player.Seek(_readyOffset, true);
            }
        }
        var fired = HasFired(unit);
        _lastFlash = unit.AttackFlashSeconds;
        if (fired && unit.LastAttackTargetPosition is { } hit)
        {
            _target = MissionUnitLayer.Ground(new Vector2(hit.X, hit.Y));
            _targetId = unit.LastAttackTargetId;
            _hold = unit.Definition.AttackCooldown + 0.18f;
            if (!Aiming) Play(Act.Raise, Kneeling ? _raiseTime : 0.085);
        }

        // The first shot lifts the gun. Later shots start directly in the settled sight picture.
        var release = Aiming && fired;
        if (_act == Act.Raise)
        {
            _time += delta;
            release = _time >= _raiseTime;
        }
        else if (!release && (_act != Act.Fire || _time >= 0.13f))
        {
            if (distance > 0.0001f)
            {
                if (_act != Act.Run) Play(Act.Run, Kneeling ? 0.18 : 0.115);
                Kneeling = false;
                var before = _stride;
                _stride = (_stride + distance / _kit.StrideMeters) % 1;
                // One foot comes down at the start of the clip and the other in the middle.
                if (_stride < before || before < 0.5f && _stride >= 0.5f) layer.Step(unit, _root.Position);
            }
            else if (_act is Act.KneelDown or Act.KneelDownAim)
            {
                if (_time >= _downTime) Settle(0.1);
            }
            else if (_act != Act.Ready && (!Aiming || _hold <= 0))
            {
                Play(Act.Ready, 0.16);
            }
            else if (kneel != Kneeling && _act != Act.Fire)
            {
                Kneeling = kneel;
                if (kneel) Play(Aiming ? Act.KneelDownAim : Act.KneelDown, 0.08);
                else Settle(0.25);
            }
            else if (_act == Act.Fire && _time >= _recovery - 0.12f)
            {
                Settle(0.12);
            }
        }

        var victim = release ? layer.ShotTarget(_targetId) : null;
        if (victim?.VisiblePosition is { } position) _target = position;
        if (_act == Act.Raise || Aiming)
        {
            var aim = _target - _root.Position;
            facing = Mathf.Atan2(aim.X, aim.Z);
        }
        var previousYaw = yaw;
        yaw = release ? facing : Mathf.RotateToward(yaw, facing, (_act == Act.Raise ? 26f : 14f) * delta);
        if (firstPose || yaw != previousYaw) _root.Rotation = Vector3.Up * yaw;
        if (release)
        {
            // Begin at the current sight position and keep the flash anchored during recoil.
            Play(Act.Fire, _act switch { Act.Aim => 0.055, Act.KneelDownAim => 0.12, _ => 0 });
            _player.Seek(0, true);
            var muzzle = Muzzle();
            var end = _target + Vector3.Up * (victim?.ChestHeight ?? MissionUnitModel.StandingChest);
            var lands = true;
            if (unit.LastShotMiss is { } miss) end = MissedAt(miss, muzzle, end, out lands);
            else if (victim != null) end = victim.Impact(muzzle, end);
            else if (_targetId is { } id) end = layer.BuildingImpact(id, muzzle, end);
            _shot ??= new InfantryShot(_root, _kit.Role);
            _shot.Start(muzzle, end, _root.Basis.Z, lands);
            layer.Fired?.Invoke(unit);
        }
        else
        {
            if (_act is Act.Fire or Act.KneelDown or Act.KneelDownAim) _time += delta;
            AdvancePose(delta, layer.StaggerCrowdPoses);
            if (_shot is { Active: true }) _shot.Advance(delta, _shot.NeedsMuzzle ? Muzzle() : default);
        }
        return yaw;
    }

    // Only defer skeleton sampling. Feet, facing, target selection and shot timing advance above.
    private void AdvancePose(float delta, bool stagger)
    {
        _untilPose -= delta;
        if (stagger && _untilPose > 0 && _blendRemaining <= 0 && _shot is not { Active: true } &&
            _act is Act.Run or Act.Ready or Act.Aim)
        {
            _pendingPose += delta;
            return;
        }
        if (_untilPose <= 0) _untilPose = Mathf.PosMod(_untilPose, CrowdInterval);
        _blendRemaining -= delta;
        // The run follows accumulated distance. Breathing and blends follow elapsed time.
        if (_act == Act.Run) _player.Seek(_stride * _cycle);
        _player.Advance(delta + _pendingPose);
        _pendingPose = 0;
    }

    private Vector3 Muzzle() => _skeleton.GlobalTransform * (_skeleton.GetBoneGlobalPose(_weapon) * _kit.BarrelTip);

    /// <summary>A miss strikes the cover, or flies past his shoulder and on.</summary>
    private Vector3 MissedAt(ShotMiss miss, Vector3 muzzle, Vector3 chest, out bool lands)
    {
        lands = miss.CoverHit is not null;
        if (miss.CoverHit is { } cover) return MissionUnitLayer.Ground(new Vector2(cover.X, cover.Y)) + Vector3.Up * 0.5f;
        var along = (chest - muzzle) with { Y = 0 };
        along = along.Normalized();
        _missSide = -_missSide;
        return chest + along * 3.5f + along.Cross(Vector3.Up) * (0.75f * _missSide) + Vector3.Up * 0.25f;
    }

    private void Settle(double blend)
    {
        var aiming = Aiming;
        Play(aiming ? Act.Aim : Act.Ready, blend);
        // Join the current breath, so repeated shots don't reset the idle loop.
        if (aiming) _player.Seek(_breath);
    }

    private void Play(Act act, double blend)
    {
        _blendRemaining = (float)blend;
        _pendingPose = 0;
        _act = act;
        _time = 0;
        _player.Play(_kit.Clip(act, Kneeling), blend, act == Act.Run ? 0 : 1);
    }
}
