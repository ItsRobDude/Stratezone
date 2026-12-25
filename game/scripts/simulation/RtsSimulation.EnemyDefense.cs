using Stratezone.Simulation.Content;

namespace Stratezone.Simulation;

// How the enemy looks after its own: who notices an attack, who goes to help, and what troops at home do.
public sealed partial class RtsSimulation
{
    private readonly record struct SeenThreat(UnitState[] Troops, BuildingState[] Guns)
    {
        public int Count => Troops.Length + Guns.Length;
    }

    private readonly List<EnemyAlarm> _enemyAlarms = [];
    private float _enemyHomeAlarmUntil;

    // Armed player troops close enough to the Hub to call everybody home. Losing sight of them for a moment
    // does not end the alarm.
    internal bool IsEnemyBaseUnderThreat()
    {
        if (!_units.Any(unit => IsArmedPlayerTroop(unit) && IsInsideEnemyHome(unit))) return _elapsedSeconds < _enemyHomeAlarmUntil;
        _enemyHomeAlarmUntil = _elapsedSeconds + EnemyDoctrine.AlarmQuietSeconds;
        return true;
    }

    internal static bool IsArmedPlayerTroop(UnitState unit) =>
        unit.FactionId == ContentIds.Factions.PlayerExpedition && !unit.IsDestroyed && unit.Definition.CanAttack;

    internal bool IsInsideEnemyHome(UnitState unit) =>
        unit.Position.DistanceTo(_enemyAi.HubPosition) <= ToWorldRadius(EnemyDoctrine.HomeRadius) &&
        (!EnemyDoctrine.HomeAlarmNeedsSight || IsKnownToEnemy(unit));

    // Longer than any weapon's reload (4.2 s), so somebody who keeps shooting stays known.
    internal const float ShotGivesAwaySeconds = 4.5f;

    // Seen right now, or given away by its own shot.
    private bool IsKnownToEnemy(UnitState unit)
    {
        if (IsCurrentlyObservedByFaction(ContentIds.Factions.PrivateMilitary, unit.Position)) return true;
        foreach (var alarm in _enemyAlarms)
        {
            if (ShooterOf(alarm) == unit.EntityId) return true;
        }
        return false;
    }

    private int? ShooterOf(EnemyAlarm alarm) =>
        _elapsedSeconds <= alarm.LastHitAt + ShotGivesAwaySeconds ? alarm.AttackerId : null;

    private void NoteEnemyAlarms()
    {
        foreach (var building in _buildings)
        {
            if (!building.WasShot) continue;
            building.WasShot = false;
            if (building.FactionId == ContentIds.Factions.PrivateMilitary) NoteHitOnEnemy(building);
            var rank = EnemyDoctrineDefinition.RankOf(EnemyDoctrine.DefendBuildings, building.Definition.Id);
            if (building.FactionId == ContentIds.Factions.PrivateMilitary && rank < EnemyDoctrine.DefendBuildings.Count)
            {
                RaiseEnemyAlarm(building.EntityId, building.Definition.DisplayName, building.Position, rank, building.Health, building.LastIncomingAttackerId);
            }
        }

        _enemyAlarms.RemoveAll(alarm =>
            _elapsedSeconds > alarm.LastHitAt + EnemyDoctrine.AlarmQuietSeconds ||
            (FindLiveBuilding(alarm.SourceId) is null && FindLiveUnit(alarm.SourceId) is null));
    }

    private void RaiseEnemyAlarm(int sourceId, string name, SimVector2 position, int rank, float health, int? attackerId)
    {
        var attackerFaction = attackerId is { } id ? FindLiveUnit(id)?.FactionId ?? FindLiveBuilding(id)?.FactionId : null;
        if (attackerFaction == ContentIds.Factions.PrivateMilitary) return;
        var alarm = _enemyAlarms.FirstOrDefault(known => known.SourceId == sourceId);
        if (alarm is null)
        {
            alarm = new EnemyAlarm(sourceId, name, position, rank, _elapsedSeconds, health);
            _enemyAlarms.Add(alarm);
        }

        alarm.LastHitAt = _elapsedSeconds;
        alarm.AttackerId = attackerId;
    }

    // The most important thing under attack gets the help, and only if the help can win and get there in time.
    private EnemyPlan? AnswerEnemyAlarm()
    {
        if (_enemyAlarms.Count == 0) return null;
        var alarm = _enemyAlarms.OrderBy(known => known.Rank).ThenBy(known => known.RaisedAt).First();
        var radius = ToWorldRadius(EnemyDoctrine.HeldGroundRadius);
        if (_enemySquad is { } busy && busy.Site.DistanceTo(alarm.Position) > radius)
        {
            if (busy.SentIds.Count > 0) return null; // One fight at a time.
            foreach (var unit in _units) unit.SquadSite = null; // Only guards at their posts. They can manage.
            _enemySquad = null;
        }

        if (_enemySquad is { SentIds.Count: > 0 }) return null;
        if (_enemySquad is null)
        {
            // Guards and scouts who are already there join in without being told.
            var nearby = _units.Where(unit =>
                unit.FactionId == ContentIds.Factions.PrivateMilitary &&
                !unit.IsDestroyed &&
                unit.Definition.CanAttack &&
                (unit.GuardPost is not null || unit.IsEnemyRoaming) &&
                unit.Position.DistanceTo(alarm.Position) <= radius).ToArray();
            if (nearby.Length > 0) _enemySquad = new EnemySquad(alarm.Name, alarm.Position, isRetake: false, _elapsedSeconds + EnemyPatienceSeconds);
            foreach (var unit in nearby) unit.SquadSite = alarm.Position;
        }

        if (_elapsedSeconds < alarm.RaisedAt + EnemyDoctrine.ReactionSeconds)
        {
            return new EnemyPlan(EnemyGoal.Defend, $"{alarm.Name} hit, no orders yet");
        }

        var threat = SeenThreatNear(alarm.Position, ShooterOf(alarm));
        if (threat.Count == 0) return null;
        var there = _units.Where(unit => unit.SquadSite is not null && !unit.IsDestroyed).ToArray();
        var spare = SpareEnemyTroops(alarm.Position, forAttack: false);
        for (var size = 0; size <= Math.Min(EnemyDoctrine.HelpSize, spare.Length); size++)
        {
            var group = spare.Take(size).ToArray();
            if (EnemyOdds.Estimate(there.Concat(group), threat.Troops, threat.Guns) < EnemyDoctrine.Confidence) continue;
            if (size == 0) return new EnemyPlan(EnemyGoal.Defend, $"{alarm.Name} hit, the {there.Length} already there can handle {threat.Count}");
            if (!CanHelpArriveInTime(alarm, group))
            {
                return new EnemyPlan(EnemyGoal.Defend, $"{alarm.Name} hit, it will fall before help arrives, letting it go");
            }

            _enemySquad ??= new EnemySquad(alarm.Name, alarm.Position, isRetake: false, _elapsedSeconds + EnemyPatienceSeconds);
            SendToEnemySquad(group);
            return new EnemyPlan(EnemyGoal.Defend, $"{alarm.Name} hit, {there.Length + size} against {threat.Count}, sent {size}");
        }

        EnemyCallsForTroops = true;
        return new EnemyPlan(EnemyGoal.Defend, $"{alarm.Name} hit, {there.Length + spare.Length} against {threat.Count}, waiting");
    }

    private bool CanHelpArriveInTime(EnemyAlarm alarm, UnitState[] group)
    {
        if (FindLiveBuilding(alarm.SourceId) is not { } building) return true;
        var lost = alarm.HealthWhenRaised - building.Health;
        var elapsed = _elapsedSeconds - alarm.RaisedAt;
        if (lost <= 0.0f || elapsed <= 0.0f) return true;
        var walk = group.Max(unit => unit.Position.DistanceTo(alarm.Position)) / (group.Min(unit => unit.Definition.MovementSpeed) * CombatMovementScale);
        return walk < building.Health / (lost / elapsed);
    }

    private void SendToEnemySquad(UnitState[] group)
    {
        var squad = _enemySquad!;
        squad.MarchSpeed = group.Min(unit => unit.Definition.MovementSpeed);
        squad.GivesUpAt = EnemyGivesUpAt(group, squad.Site);
        foreach (var unit in group)
        {
            squad.SentIds.Add(unit.EntityId);
            unit.SquadSite = squad.Site;
            unit.IsEnemyRoaming = false;
            unit.ClearReaction();
            unit.ClearPath();
        }
    }

    // Keeps an eye on the squad: turn back from a hopeless fight, and go home once the place is safe.
    private EnemyPlan? TickEnemySquad()
    {
        if (_enemySquad is not { } squad) return null;
        var members = _units.Where(unit => unit.SquadSite is not null && !unit.IsDestroyed).ToArray();
        if (members.Length == 0)
        {
            ReleaseEnemySquad();
            return null;
        }

        var goal = squad.IsRetake ? EnemyGoal.Contest : EnemyGoal.Defend;
        if (squad.ClearSince is null && _elapsedSeconds > squad.GivesUpAt)
        {
            if (squad.IsRetake) _enemyGaveUpSites.Add(squad.Site);
            ReleaseEnemySquad();
            return new EnemyPlan(goal, $"getting nowhere at the {squad.Name}, giving up");
        }

        var threat = SeenThreatNear(squad.Site);
        if (threat.Count > 0 || FindPlayerBuildingAtSquadSite(squad, squad.Site) is not null)
        {
            squad.ClearSince = null;
            if (squad.SentIds.Count > 0 && !squad.HasFought &&
                EnemyOdds.Estimate(members, threat.Troops, threat.Guns) < EnemyDoctrine.Confidence)
            {
                ReleaseEnemySquad();
                return new EnemyPlan(goal, $"{members.Length} against {threat.Count} at the {squad.Name}, turning back");
            }

            return new EnemyPlan(goal, $"fighting for the {squad.Name}");
        }

        if (members.Any(unit => unit.Position.DistanceTo(squad.Site) <= ToWorldRadius(EnemyDoctrine.HeldGroundRadius)))
        {
            squad.ClearSince ??= _elapsedSeconds;
        }

        if (squad.ClearSince is { } since && _elapsedSeconds >= since + EnemyDoctrine.HoldSeconds)
        {
            ReleaseEnemySquad();
            return null;
        }

        return new EnemyPlan(goal, squad.ClearSince is null ? $"on the way to the {squad.Name}" : $"holding the {squad.Name}");
    }

    private void ReleaseEnemySquad()
    {
        if (_enemySquad is not { } squad) return;
        _enemySquad = null;
        foreach (var unit in _units.Where(unit => unit.SquadSite is not null && !unit.IsDestroyed)) StandDownEnemy(unit);
        if (squad.IsRetake || (squad.SentIds.Count > 0 && squad.HasFought)) StartEnemyRegroup();
    }

    private void StartEnemyRegroup()
    {
        _enemyOfficer.NextAttackAllowedSeconds = MathF.Max(
            _enemyOfficer.NextAttackAllowedSeconds,
            _elapsedSeconds + EnemyDoctrine.RegroupSeconds);
    }

    // Armed player troops the enemy can see around a place, and player towers it knows about that cover it.
    private SeenThreat SeenThreatNear(SimVector2 position, int? attackerId = null)
    {
        var radius = ToWorldRadius(EnemyDoctrine.HeldGroundRadius);
        return new SeenThreat(
            _units.Where(unit => IsArmedPlayerTroop(unit) &&
                (unit.EntityId == attackerId ||
                    (unit.Position.DistanceTo(position) <= radius &&
                        IsCurrentlyObservedByFaction(ContentIds.Factions.PrivateMilitary, unit.Position)))).ToArray(),
            _buildings.Where(building =>
                building.FactionId == ContentIds.Factions.PlayerExpedition &&
                !building.IsDestroyed &&
                building.IsPowered &&
                building.Definition.AttackDamage > 0.0f &&
                (building.EntityId == attackerId ||
                    (building.Footprint.DistanceTo(position) <= ToWorldRadius(building.Definition.AttackRange) &&
                        IsVisibleToFaction(ContentIds.Factions.PrivateMilitary, building.Position)))).ToArray());
    }

    private void TickEnemyDefenderUnit(UnitState unit, float deltaSeconds)
    {
        if (unit.RepairTargetBridgeId is not null && TickUnitRepairBridge(unit, deltaSeconds)) return;

        var baseIntruder = FindEnemyBaseIntruder(unit);
        if (baseIntruder is not null)
        {
            RememberPost(unit);
            unit.IsEnemyRoaming = false;
            unit.IsEnemyRetreating = false;
            unit.SquadSite = null;
            unit.GuardPost = null; // Called home. The post is filled again once the base is safe.
            unit.TargetUnitEntityId = baseIntruder.EntityId;
            unit.TargetBuildingEntityId = null;
            unit.TargetBridgeId = null;
            TickUnitAttackTarget(unit, baseIntruder, deltaSeconds);
            return;
        }

        // A tower over his post counts as well: one rocket kills a Rifleman, and a dead man raises no alarm.
        if (unit.GuardPost is { } guardPost && EnemyDoctrine.DefendBuildings.Count > 0 &&
            (unit.WasShot ? unit.LastIncomingAttackerId : unit.SquadSite is null ? FindTowerOver(unit, guardPost)?.EntityId : null) is { } threatId)
        {
            RaiseEnemyAlarm(unit.EntityId, "wall guard", unit.Position, EnemyDoctrine.DefendBuildings.Count, unit.Health, threatId);
        }

        // Badly hurt helpers and scouts go home. Guards hold their post.
        var isAway = unit.SquadSite is not null || (unit.IsEnemyRoaming && EnemyDoctrine.AttackInWaves);
        if (unit.IsEnemyRetreating || (isAway && unit.GuardPost is null && ShouldEnemyRetreat(unit)))
        {
            unit.SquadSite = null;
            unit.IsEnemyRoaming = false;
            TickEnemyRetreat(unit, deltaSeconds);
            return;
        }

        if (TickEnemySquadUnit(unit, deltaSeconds)) return;

        if (!unit.IsEnemyRoaming && TickReaction(unit, deltaSeconds))
        {
            return;
        }

        if (unit.IsEnemyRoaming)
        {
            TickEnemyScout(unit, deltaSeconds * _enemyAi.Profile.PressureSlowdownMultiplier);
        }
        // A guard on his way to the wall stops to shoot. Anyone else is only stepping out of the Hub.
        else if (unit.MoveTarget is { } stepOut &&
            (unit.GuardPost is null || FindNearestEnemyUnitInRange(unit) is null))
        {
            MoveUnitToward(unit, stepOut, deltaSeconds);
            return;
        }

        var targetUnit = FindNearestEnemyUnitInRange(unit);
        if (targetUnit is null)
        {
            return;
        }

        unit.TargetUnitEntityId = targetUnit.EntityId;
        unit.TargetBuildingEntityId = null;
        unit.TargetBridgeId = null;
        TryUnitAttackUnit(unit, targetUnit);
    }

    private bool TickEnemySquadUnit(UnitState unit, float deltaSeconds)
    {
        if (unit.SquadSite is not { } site || _enemySquad is not { } squad) return false;
        unit.ClearReaction();
        if (squad.SentIds.Contains(unit.EntityId))
        {
            // The group marches at its slowest man's pace, so nobody arrives alone.
            deltaSeconds *= squad.MarchSpeed / unit.Definition.MovementSpeed;
            if (squad.IsRetake) deltaSeconds *= _enemyAi.Profile.PressureSlowdownMultiplier;
            // They set off from different spots. Whoever is ahead walks at half pace until the rest catch up.
            if (!squad.HasFought && IsAheadOfEnemySquad(unit, squad)) deltaSeconds *= 0.5f;
        }

        var foe = FindEnemySquadTarget(unit, site);
        var isInRange = foe is not null && foe.Position.DistanceTo(unit.Position) <= ToWorldRadius(unit.Definition.AttackRange);
        var towerHere = FindTowerOver(unit, site);
        // Going after somebody can lead under a tower too.
        var tower = towerHere ?? (foe is not null && !isInRange ? FindTowerOver(unit, foe.Position) : null);
        if (tower is not null && !CanEnemySquadBeat(squad, tower, foe, hasStarted: squad.HasFought || unit.TargetBuildingEntityId == tower.EntityId))
        {
            // Together they take on a tower they can beat. Otherwise standing there only gets them killed, so they
            // leave, and a guard's post stays empty while the tower covers it.
            if (unit.GuardPost is { } post && FindTowerOver(unit, post) is null)
            {
                // He is safe here and still guards the gap. He shoots at what comes close, and follows nobody.
                if (!isInRange)
                {
                    unit.TargetUnitEntityId = null;
                    unit.TargetBuildingEntityId = null;
                    if (unit.Position.DistanceTo(post) > ToWorldRadius(1.0f)) MoveUnitToward(unit, post, deltaSeconds);
                    return true;
                }
            }
            else if (towerHere is not null)
            {
                unit.GuardPost = null;
                unit.IsEnemyRoaming = false;
                StandDownEnemy(unit);
                return true;
            }
            else
            {
                foe = null; // Let him go. The site itself is safe.
            }

            tower = null;
        }

        unit.TargetUnitEntityId = foe?.EntityId;
        unit.TargetBuildingEntityId = null;
        unit.TargetBridgeId = null;
        if (foe is not null)
        {
            if (unit.WasShot || isInRange)
            {
                squad.HasFought = true;
                KeepEnemySquadGoing(squad);
            }

            TickUnitAttackTarget(unit, foe, deltaSeconds);
            return true;
        }

        if (tower is not null)
        {
            unit.TargetBuildingEntityId = tower.EntityId;
            if (tower.Footprint.DistanceTo(unit.Position) <= ToWorldRadius(unit.Definition.AttackRange))
            {
                squad.HasFought = true;
                KeepEnemySquadGoing(squad);
            }

            TickUnitAttackTarget(unit, tower, deltaSeconds);
            return true;
        }

        if (FindPlayerBuildingAtSquadSite(squad, unit.Position) is { } building)
        {
            unit.TargetBuildingEntityId = building.EntityId;
            if (building.Footprint.DistanceTo(unit.Position) <= ToWorldRadius(unit.Definition.AttackRange)) KeepEnemySquadGoing(squad);
            TickUnitAttackTarget(unit, building, deltaSeconds);
            return true;
        }

        // The site itself may be under a building, so close and stopped counts as there.
        var distance = unit.Position.DistanceTo(site);
        if (distance > ToWorldRadius(6.0f) || (unit.MoveTarget is not null && distance > ToWorldRadius(2.0f)))
        {
            MoveUnitToward(unit, site, deltaSeconds);
        }

        return true;
    }

    // The tower, everyone it knows about around the site, and the man they are after.
    private bool CanEnemySquadBeat(EnemySquad squad, BuildingState tower, UnitState? foe, bool hasStarted)
    {
        var members = _units.Where(unit => unit.SquadSite is not null && !unit.IsDestroyed);
        var threat = SeenThreatNear(squad.Site, tower.EntityId);
        var troops = foe is null ? threat.Troops : threat.Troops.Append(foe).Distinct();
        return EnemyOdds.Estimate(members, troops, threat.Guns) >= (hasStarted ? 1.0f : EnemyDoctrine.Confidence); // Once started, only turn back when losing.
    }

    private bool IsAheadOfEnemySquad(UnitState unit, EnemySquad squad)
    {
        var last = _units
            .Where(other => other.SquadSite is not null && !other.IsDestroyed && squad.SentIds.Contains(other.EntityId))
            .Max(other => other.Position.DistanceTo(squad.Site));
        return last - unit.Position.DistanceTo(squad.Site) > ToWorldRadius(1.5f);
    }

    private void KeepEnemySquadGoing(EnemySquad squad) =>
        squad.GivesUpAt = MathF.Max(squad.GivesUpAt, _elapsedSeconds + EnemyPatienceSeconds);

    // Whoever threatens the site, nearest first. On the way there, anyone in range or anyone who shoots first.
    private UnitState? FindEnemySquadTarget(UnitState unit, SimVector2 site)
    {
        var atSite = SeenThreatNear(site).Troops
            .Where(foe => CombatResolver.MatchesUnitFilters(foe.Definition, unit.Definition.TargetFilters))
            .MinBy(foe => foe.Position.DistanceTo(unit.Position));
        if (atSite is not null) return atSite;
        if (FindNearestEnemyUnitInRange(unit) is { } inRange) return inRange;
        var shooterId = unit.WasShot ? unit.LastIncomingAttackerId : unit.TargetUnitEntityId;
        return shooterId is { } id && FindLiveUnit(id) is { } shooter &&
            shooter.FactionId == ContentIds.Factions.PlayerExpedition &&
            (IsKnownToEnemy(shooter) || HasJustBeenShotBy(unit, id)) && // Out of sight and quiet means he got away.
            shooter.Position.DistanceTo(unit.Position) <= ToWorldRadius(EnemyDoctrine.PursuitRange)
                ? shooter
                : null;
    }

    private bool HasJustBeenShotBy(UnitState unit, int attackerId) =>
        unit.LastIncomingAttackerId == attackerId && _elapsedSeconds <= unit.LastShotAt + ShotGivesAwaySeconds;

    // A working player tower that covers this man or this place.
    private BuildingState? FindTowerOver(UnitState unit, SimVector2 site)
    {
        return _buildings
            .Where(building =>
                building.FactionId == ContentIds.Factions.PlayerExpedition &&
                !building.IsDestroyed &&
                building.IsPowered &&
                building.Definition.AttackDamage > 0.0f &&
                (HasJustBeenShotBy(unit, building.EntityId) ||
                    (IsBuildingKnownToEnemy(building) &&
                        MathF.Min(building.Footprint.DistanceTo(unit.Position), building.Footprint.DistanceTo(site)) <= ToWorldRadius(building.Definition.AttackRange))))
            .MinBy(building => building.Footprint.DistanceTo(unit.Position));
    }

    // Taking ground back also means clearing what the player built on it.
    private BuildingState? FindPlayerBuildingAtSquadSite(EnemySquad squad, SimVector2 from)
    {
        if (!squad.IsRetake) return null;
        var radius = ToWorldRadius(EnemyDoctrine.HeldGroundRadius);
        return _buildings
            .Where(building =>
                building.FactionId == ContentIds.Factions.PlayerExpedition &&
                !building.IsDestroyed &&
                building.Footprint.IsWithin(squad.Site, radius) &&
                IsVisibleToFaction(ContentIds.Factions.PrivateMilitary, building.Position))
            .OrderBy(building => EnemyDoctrineDefinition.RankOf(EnemyDoctrine.AttackTargets, building.Definition.Id))
            .ThenBy(building => building.Footprint.DistanceTo(from))
            .FirstOrDefault();
    }

    internal UnitState? FindEnemyBaseIntruder(UnitState unit)
    {
        if (!unit.Definition.CanAttack || unit.Definition.AttackRange <= 0.0f)
        {
            return null;
        }

        EnsureTraffic();
        // Every defender checks this each tick. Keep the first in traffic order on an exact tie.
        UnitState? best = null;
        (int Priority, float Distance) bestRank = default;
        foreach (var candidate in _nearEnemyHome)
        {
            if (!IsArmedPlayerTroop(candidate) || !IsInsideEnemyHome(candidate)) continue;
            var rank = (IsEnemyPrey(candidate) ? 0 : 1, candidate.Position.DistanceTo(unit.Position));
            if (best is not null && rank.CompareTo(bestRank) >= 0) continue;
            best = candidate;
            bestRank = rank;
        }
        return best;
    }
}
