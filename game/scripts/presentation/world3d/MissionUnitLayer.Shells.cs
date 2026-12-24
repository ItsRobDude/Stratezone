using Godot;
using Stratezone.Presentation.Sound;
using Stratezone.Simulation;

namespace Stratezone.Presentation.World3D;

/// <summary>
/// Tank shots from the barrel to the blast. The simulation hurts everyone at once. On screen the turret gets a moment
/// to point there and the shell flies for about a tenth of a second.
/// </summary>
public partial class MissionUnitLayer
{
    private const float MostWait = 0.16f;
    private readonly List<(int Tank, Action End)> _dying = [];

    private sealed class Shell
    {
        public required UnitState Unit { get; init; }
        /// <summary>Where the simulation centred the damage.</summary>
        public required Vector3 Center { get; init; }
        public required int? TargetId { get; init; }
        public float Waited { get; set; }
    }

    /// <summary>Notices every shot, even when the gun itself is off camera.</summary>
    private void WatchShells(UnitState unit)
    {
        if (unit.Definition.AreaRadius <= 0) return;
        var fired = unit.AttackFlashSeconds > _shellFlashes.GetValueOrDefault(unit.EntityId);
        _shellFlashes[unit.EntityId] = unit.AttackFlashSeconds;
        if (!fired || unit.LastAttackTargetPosition is not { } hit) return;
        _shells.Add(new Shell { Unit = unit, Center = Ground(new Vector2(hit.X, hit.Y)), TargetId = unit.LastAttackTargetId });
    }

    // Waits until this frame's buildings stand, or a shell would miss the walls of one that just came into view.
    private void FireShells(float delta)
    {
        for (var i = 0; i < _shells.Count; i++)
        {
            var shell = _shells[i];
            var tank = VisibleTank(shell.Unit.EntityId);
            if (tank?.Swing(shell.Center, delta) == false && (shell.Waited += delta) < MostWait) continue;
            _shells.RemoveAt(i--);
            FireShell(shell, tank);
        }
        _rounds.Advance(delta, Explode);
        for (var i = 0; i < _dying.Count; i++)
        {
            var (tank, end) = _dying[i];
            if (_shells.Exists(shell => shell.Unit.EntityId == tank) || _rounds.IsFlying(tank)) continue;
            _dying.RemoveAt(i--);
            end();
        }
    }

    /// <summary>
    /// Whatever a tank destroys stands until its shell is there. The shot may only be noticed later in this frame, so
    /// everybody else waits for the end of it as well.
    /// </summary>
    private void AfterTheShell(int? attackerId, Action end) => _dying.Add((attackerId ?? 0, end));

    private void FireShell(Shell shell, MissionUnitModel? tank)
    {
        var (unit, center) = (shell.Unit, shell.Center);
        var from = Ground(new Vector2(unit.Position.X, unit.Position.Y)) + Vector3.Up * 1.6f;
        var (muzzle, forward) = tank?.Fire(center, shell.TargetId) ?? (from, (center - from) with { Y = 0 });
        // A building's damage is centred inside it and stays there, so show the hit on the near wall. At arm's length
        // the barrel may already be inside.
        var chest = center + Vector3.Up;
        var wall = shell.TargetId is { } id ? BuildingImpact(id, from, chest) : chest;
        var radius = unit.Definition.AreaRadius;
        // A gun in the black fog stays hidden. Its shell comes out of the dark.
        if (tank == null) muzzle = EdgeOfTheFog(muzzle, wall);
        _rounds.Fire(muzzle, forward.Normalized(), new TankRounds.Strike(unit.EntityId, wall, center, radius, wall != chest), radius > 1.5f ? 1.3f : 1, tank != null, Puffs);
        Fired?.Invoke(unit);
    }

    /// <returns>Where the player begins to see something that flies from the gun to the hit.</returns>
    private Vector3 EdgeOfTheFog(Vector3 gun, Vector3 hit)
    {
        var steps = Mathf.CeilToInt(gun.DistanceTo(hit) / 0.25f);
        for (var i = 1; i <= steps; i++)
        {
            var at = hit.Lerp(gun, (float)i / steps);
            if (!IsKnown(new Vector2(at.X, at.Z) * PixelsPerMeter)) return hit.Lerp(gun, (i - 1f) / steps);
        }
        return gun;
    }

    private void Explode(TankRounds.Strike strike)
    {
        if (strike.Wall) _bursts.Burst(strike.At, strike.Radius * 0.6f, ground: false, fire: 1.8f);
        else _bursts.Burst(strike.Center, strike.Radius, ground: !OverGap(strike.Center), fire: 1.35f);
        // Dark smoke stands over the place for a while, so a glance is enough to see where the tanks shoot.
        var size = Mathf.Lerp(0.8f, 1.15f, strike.Radius - 1);
        for (var i = 0; i < 9; i++)
        {
            var turn = (i + GD.Randf()) * Mathf.Tau / 9;
            var outward = new Vector3(Mathf.Cos(turn), 0, Mathf.Sin(turn));
            Puffs.Add(i % 3 == 0 ? PuffKind.Smoke : PuffKind.Cloud, strike.At with { Y = strike.At.Y - (strike.Wall ? 0 : 0.6f) } + outward * 0.4f * size,
                outward * Mathf.Lerp(0.8f, 2.4f, GD.Randf()) * size + Vector3.Up * Mathf.Lerp(1.2f, 3.2f, GD.Randf()),
                Mathf.Lerp(0.6f, 1.05f, GD.Randf()) * size, Mathf.Lerp(1.2f, 2.4f, GD.Randf()), 0.85f);
        }
        // The heavy tank's shell does more, and sounds like it.
        Hear(Sfx.ShellExplosion, strike.Center, strike.Radius > 1.5f ? 0.88f : 1.05f, strike.Radius > 1.5f ? 1 : 0.8f);
    }
}
