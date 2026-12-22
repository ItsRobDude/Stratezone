using Godot;
using Stratezone.Simulation;

namespace Stratezone.Presentation.World3D;

/// <summary>
/// The body a soldier leaves when he dies in view. The simulation has already removed him, so it
/// never blocks movement, takes fire or answers clicks.
/// </summary>
internal sealed class FallenSoldier
{
    private const float BlendSeconds = 0.1f;
    private const float RestSeconds = 5f;
    private const float FadeSeconds = 0.8f;
    private const float LandedFraction = 0.72f;

    private readonly Node3D _root;
    private readonly AnimationPlayer _player;
    private readonly GeometryInstance3D _mesh;
    private readonly float _fallSeconds;
    private readonly BloodStains _blood;
    private readonly Vector3 _away;
    private bool _bled;
    private float _age;

    /// <summary>Returns null for a role without death clips.</summary>
    public static FallenSoldier? Create(Node3D root, UnitState unit, BloodStains blood)
    {
        var player = root.FindChildren("*", "AnimationPlayer", true, false).OfType<AnimationPlayer>().SingleOrDefault();
        if (player == null) return null;
        // Fall away from the shot or the vehicle. The clips are named for the side it came from.
        var away = ShotDirection(unit, root.Position);
        var behind = away.Dot(root.Basis.Z) > 0;
        var role = unit.Definition.Id.Substring("unit_".Length);
        StringName clip = $"Death_{role}_{(behind ? "back" : "front")}";
        // The Guardian slumps forward either way.
        if (!player.HasAnimation(clip)) clip = $"Death_{role}";
        return player.HasAnimation(clip) ? new FallenSoldier(root, player, clip, blood, away) : null;
    }

    /// <summary>Ground direction from the killer to the soldier, or zero when nothing hit him.</summary>
    internal static Vector3 ShotDirection(UnitState unit, Vector3 position) =>
        (unit.CrushedFrom ?? unit.LastIncomingAttackOrigin) is { } origin
            ? position - MissionUnitLayer.Ground(new Vector2(origin.X, origin.Y)) : Vector3.Zero;

    private FallenSoldier(Node3D root, AnimationPlayer player, StringName clip, BloodStains blood, Vector3 away)
    {
        _root = root;
        _blood = blood;
        _away = away;
        _root.Name = $"Fallen_{root.Name}";
        _player = player;
        _mesh = root.FindChildren("*", "MeshInstance3D", true, false).OfType<MeshInstance3D>().First(mesh => mesh.Skin != null);
        _fallSeconds = (float)player.GetAnimation(clip).Length;
        player.Play(clip, BlendSeconds);
    }

    /// <summary>Returns false once the body is gone.</summary>
    public bool Advance(float delta)
    {
        // The pose is final once he is down.
        if (_age < _fallSeconds) _player.Advance(delta);
        _age += delta;
        if (!_bled && _age >= _fallSeconds * LandedFraction)
        {
            // Under the chest, which can land over a metre from where he stood.
            _bled = true;
            var rig = _root.FindChildren("*", "Skeleton3D", true, false).OfType<Skeleton3D>().Single();
            var chest = rig.GlobalTransform * rig.GetBoneGlobalPose(rig.FindBone("mixamorig_Spine2")).Origin;
            _blood.Spill(chest, _away, fresh: true);
        }
        var fade = (_age - _fallSeconds - RestSeconds) / FadeSeconds;
        if (fade >= 1)
        {
            Release();
            return false;
        }
        if (fade > 0) _mesh.Transparency = fade;
        return true;
    }

    public void Release()
    {
        _root.GetParent().RemoveChild(_root);
        _root.QueueFree();
    }
}
