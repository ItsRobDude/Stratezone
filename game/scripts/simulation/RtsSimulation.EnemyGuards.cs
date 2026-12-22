namespace Stratezone.Simulation;

// Riflemen standing behind the enemy wall, so that the wall is defended and not only built.
public sealed partial class RtsSimulation
{
    private bool _enemyWallGuardsPosted;

    // The first ones go once the enemy can pay to replace them. After that an empty post only needs a man to spare.
    private void PostWallGuards()
    {
        var posts = _enemyAi.WallGuardPositions;
        if (posts.Count == 0 ||
            (!_enemyWallGuardsPosted && EnemyMaterials < _enemyAi.Profile.WallGuardMinMaterials) ||
            !EnemyProductionOnline ||
            !_energyWalls.Any(wall => FindLiveBuilding(wall.StartAnchorEntityId)?.FactionId == ContentIds.Factions.PrivateMilitary) ||
            IsEnemyBaseUnderThreat())
        {
            return;
        }

        foreach (var post in posts)
        {
            if (_units.Any(unit => !unit.IsDestroyed && unit.GuardPost == post)) continue;
            if (IsPostOverrun(post)) continue; // One man alone would only die there.

            var spare = _units.Where(IsIdleEnemyTroop).ToArray();
            var atHome = spare.Count(unit => !unit.IsEnemyRoaming);
            // The scout waits near the wall already, so he is usually the first pick.
            var guard = spare
                .Where(unit =>
                    EnemyDoctrine.GuardUnitIds.Contains(unit.Definition.Id, StringComparer.Ordinal) &&
                    IsFitEnemyTroop(unit) &&
                    unit.Reaction == UnitReaction.None &&
                    (unit.IsEnemyRoaming || atHome > EnemyDoctrine.HomeDefenders))
                .OrderBy(unit => unit.Position.DistanceTo(post))
                .FirstOrDefault();
            if (guard is null) return;

            guard.IsEnemyRoaming = false;
            guard.GuardPost = post;
            guard.TargetUnitEntityId = null;
            SetUnitPathTo(guard, post);
            _enemyWallGuardsPosted = true;
        }
    }

    private bool IsPostOverrun(SimVector2 post)
    {
        var radius = ToWorldRadius(EnemyDoctrine.HeldGroundRadius);
        return SeenThreatNear(post).Count > 0 ||
            _enemyHeldSites.Keys.Any(site => site.DistanceTo(post) <= radius) ||
            _enemyAlarms.Any(alarm => alarm.Position.DistanceTo(post) <= radius);
    }
}
