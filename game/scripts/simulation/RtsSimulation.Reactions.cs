namespace Stratezone.Simulation;

internal enum UnitReaction
{
    None,
    Fight,
    Return,
    Flee
}

// What a unit does about being shot, or seeing a friend shot, when nobody has given it an order.
public sealed partial class RtsSimulation
{
    // How far a unit follows after the last hit. Every new hit starts the distance again.
    // Someone who came to help also gets the walk to whoever he is helping.
    private const float ReactionChaseRange = 9.0f;
    private const float FleeDistance = 9.0f;
    private const float FleeHealthRatio = 0.55f;
    private const float PostTolerance = 1.5f;

    // Armed units go for whoever shot them, then walk back to their post. True while that is in progress.
    private bool TickReaction(UnitState unit, float deltaSeconds)
    {
        if (unit.WasShot && IsIdle(unit)) StartFight(unit);

        switch (unit.Reaction)
        {
            case UnitReaction.Fight:
                TickFightBack(unit, deltaSeconds);
                return true;
            case UnitReaction.Return:
                if (TryShootInRange(unit)) return true;
                if (WalkTo(unit, unit.ReactionPost, deltaSeconds)) unit.ClearReaction();
                return true;
            default:
                return false;
        }
    }

    // Buildings cannot call for themselves, and neither can a soldier who fell to a single shot.
    private void AnswerCallsForHelp()
    {
        foreach (var building in _buildings)
        {
            if (building.WasShot) CallForHelp(building.FactionId, building.LastIncomingAttackerId, building.LastIncomingAttackOrigin, building.Footprint.DistanceTo);
        }

        foreach (var unit in _units)
        {
            if (!unit.IsDestroyed || !unit.WasShot) continue;
            CallForHelp(unit);
            unit.WasShot = false;
        }
    }

    private void CallForHelp(UnitState victim) =>
        CallForHelp(victim.FactionId, victim.LastIncomingAttackerId, victim.LastIncomingAttackOrigin, victim.Position.DistanceTo, victim);

    // Idle armed troops who see it happen go after the shooter. Player side only: the enemy decides
    // for itself who goes to help, in RtsSimulation.EnemyDefense.cs.
    private void CallForHelp(string factionId, int? attackerId, SimVector2? attackOrigin, Func<SimVector2, float> distanceToVictim, UnitState? victim = null)
    {
        if (factionId != ContentIds.Factions.PlayerExpedition || attackerId is not { } id || attackOrigin is not { } origin) return;
        var attackerFaction = FindLiveUnit(id)?.FactionId ?? FindLiveBuilding(id)?.FactionId;
        if (attackerFaction is null || attackerFaction == factionId) return;

        foreach (var helper in _units)
        {
            if (helper == victim || helper.IsDestroyed || helper.FactionId != factionId ||
                helper.Definition.Tags.Contains("mission_critical", StringComparer.Ordinal) || // Defends himself, but never runs into someone else's fight.
                !IsFreeToHelp(helper) || !CanHurt(helper, id) ||
                distanceToVictim(helper.Position) > ToWorldRadius(helper.Definition.SightRange))
            {
                continue;
            }

            var post = helper.Reaction == UnitReaction.Return ? helper.ReactionPost : helper.Position;
            var leash = ToWorldRadius(ReactionChaseRange) + distanceToVictim(post);
            // Already on his way back: only turn round for a shooter near enough to reach, or he would pace up and down.
            if (helper.Reaction == UnitReaction.Return && origin.DistanceTo(post) > leash) continue;
            if (!CanGetInRange(helper, id, origin)) continue;

            helper.ClearPath();
            helper.ReactionPost = post;
            helper.ReactionStart = post;
            helper.ReactionLeash = leash;
            helper.ReactionTargetId = id;
            helper.ReactionPoint = origin;
            helper.Reaction = UnitReaction.Fight;
        }
    }

    private bool IsFreeToHelp(UnitState unit) =>
        unit.Reaction == UnitReaction.Return ||
        (unit.Reaction == UnitReaction.None &&
            (unit.MoveTarget is null || unit.ReservingStop) &&
            (unit.TargetUnitEntityId is not { } unitId || FindLiveUnit(unitId) is null) &&
            (unit.TargetBuildingEntityId is not { } buildingId || FindLiveBuilding(buildingId) is null) &&
            (unit.TargetBridgeId is not { } bridgeId || FindBridge(bridgeId) is not { IsIntact: true }));

    // Hurt Grunts drop their work and run. A direct move order still wins.
    private bool TickFlee(UnitState unit, float deltaSeconds)
    {
        var isWorking = unit.RepairTargetBuildingEntityId is not null || unit.RepairTargetBridgeId is not null;
        if (unit.WasShot && unit.Reaction != UnitReaction.Flee &&
            unit.HealthRatio <= FleeHealthRatio &&
            unit.Definition.Tags.Contains("flees", StringComparer.Ordinal) &&
            (isWorking || IsIdle(unit)) &&
            IsHostileAttacker(unit) &&
            unit.LastIncomingAttackOrigin is { } origin)
        {
            StartFlee(unit, origin);
        }

        if (unit.Reaction != UnitReaction.Flee) return false;
        if (WalkTo(unit, unit.ReactionPoint, deltaSeconds)) unit.ClearReaction();
        return true;
    }

    // A new job wins over running away, also from a hit he took just before he was told. His friends still hear about that one.
    private void PutOrderFirst(UnitState unit)
    {
        unit.ClearReaction();
        if (!unit.WasShot) return;
        unit.LastShotAt = _elapsedSeconds;
        CallForHelp(unit);
        unit.WasShot = false;
    }

    private static bool IsIdle(UnitState unit) =>
        unit.Reaction != UnitReaction.None || unit.MoveTarget is null || unit.ReservingStop;

    private bool IsHostileAttacker(UnitState unit)
    {
        if (unit.LastIncomingAttackerId is not { } id) return false;
        var faction = FindLiveUnit(id)?.FactionId ?? FindLiveBuilding(id)?.FactionId;
        return faction is not null && faction != unit.FactionId;
    }

    private void StartFight(UnitState unit)
    {
        if (!IsHostileAttacker(unit) || unit.LastIncomingAttackerId is not { } id ||
            unit.LastIncomingAttackOrigin is not { } origin || !CanHurt(unit, id) || !CanGetInRange(unit, id, origin))
        {
            return;
        }

        if (unit.Reaction == UnitReaction.None) unit.ReactionPost = unit.Position;
        // Two shooters must not pull him back and forth. He finishes with the first.
        var busy = unit.Reaction == UnitReaction.Fight && unit.ReactionTargetId is { } current &&
            (FindLiveUnit(current) is not null || FindLiveBuilding(current) is not null);
        if (!busy) unit.ReactionTargetId = id;
        if (unit.ReactionTargetId == id) unit.ReactionPoint = origin;
        unit.ReactionStart = unit.Position;
        unit.ReactionLeash = ToWorldRadius(ReactionChaseRange);
        unit.Reaction = UnitReaction.Fight;
    }

    private bool CanHurt(UnitState unit, int attackerId)
    {
        if (!unit.Definition.CanAttack || unit.Definition.AttackDamage <= 0.0f) return false;
        return FindLiveUnit(attackerId) is { } target
            ? CombatResolver.MatchesUnitFilters(target.Definition, unit.Definition.TargetFilters)
            : unit.Definition.TargetFilters.Contains("building", StringComparer.Ordinal);
    }

    // Walls and buildings can keep a shooter out of reach for good. Walking up to them only gets the helper killed.
    private bool CanGetInRange(UnitState unit, int attackerId, SimVector2 origin)
    {
        var grid = GetNavigationGrid();
        var range = ToWorldRadius(unit.Definition.AttackRange);
        bool Reaches(ConvexShape target) =>
            PathfindingSystem.CanReachRange(grid, unit.Position, target, range, UnitRadius(unit), unit.FactionId);
        return FindLiveBuilding(attackerId) is { } building
            ? building.Footprint.Parts.Any(Reaches)
            : Reaches(ConvexShape.Circle(origin, 0.0f));
    }

    private void TickFightBack(UnitState unit, float deltaSeconds)
    {
        if (TryShootInRange(unit)) return;

        var target = unit.ReactionTargetId is { } id ? FindLiveUnit(id) : null;
        var building = unit.ReactionTargetId is { } buildingId ? FindLiveBuilding(buildingId) : null;
        if ((target is null && building is null) ||
            unit.Position.DistanceTo(unit.ReactionStart) > unit.ReactionLeash)
        {
            StartReturn(unit);
            return;
        }

        if (target is not null && CanSee(unit, target.Position))
        {
            unit.ReactionPoint = target.Position;
            // Stopped without a shot means this is as close as he gets.
            if (WalkTo(unit, target.Position, deltaSeconds)) StartReturn(unit);
        }
        else if (building is not null && CanSee(unit, building.Position))
        {
            TickUnitAttackTarget(unit, building, deltaSeconds);
            if ((unit.MoveTarget is null || unit.IsPathBlocked) &&
                building.Footprint.DistanceTo(unit.Position) > ToWorldRadius(unit.Definition.AttackRange))
            {
                StartReturn(unit);
            }
        }
        // Nobody in sight. Check where the shot came from.
        else if (WalkTo(unit, unit.ReactionPoint, deltaSeconds))
        {
            StartReturn(unit);
        }
    }

    private void StartReturn(UnitState unit)
    {
        unit.ClearPath();
        unit.ReactionTargetId = null;
        // Near enough is enough, unless he had cover there and has none here.
        if (unit.Position.DistanceTo(unit.ReactionPost) <= ToWorldRadius(PostTolerance) &&
            (HasCoverAt(unit, unit.Position) || !HasCoverAt(unit, unit.ReactionPost))) unit.ClearReaction();
        else unit.Reaction = UnitReaction.Return;
    }

    private bool TryShootInRange(UnitState unit)
    {
        if (FindNearestEnemyUnitInRange(unit) is not { } enemy) return false;
        unit.ClearPath();
        TryUnitAttackUnit(unit, enemy);
        return true;
    }

    // True once the unit has stopped, either there or as close as it can get.
    private bool WalkTo(UnitState unit, SimVector2 point, float deltaSeconds)
    {
        MoveUnitToward(unit, point, deltaSeconds);
        if (unit.IsPathBlocked) unit.ClearPath();
        return unit.MoveTarget is null || unit.ReservingStop;
    }

    // Matches what each side already targets: the player sees explored ground, the enemy only what it observes.
    private bool CanSee(UnitState unit, SimVector2 position) =>
        unit.FactionId == ContentIds.Factions.PlayerExpedition
            ? IsVisibleToFaction(unit.FactionId, position)
            : IsCurrentlyObservedByFaction(unit.FactionId, position);

    // Straight away from the shot, or the nearest open heading to it that needs no long detour.
    private void StartFlee(UnitState unit, SimVector2 origin)
    {
        var away = (unit.Position - origin).Normalized();
        if (away.Length() <= 0.0001f) away = new SimVector2(-1.0f, 0.0f);
        var distance = ToWorldRadius(FleeDistance);
        ReadOnlySpan<float> headings = [0, 35, -35, 70, -70, 100, -100];
        foreach (var degrees in headings)
        {
            var (sin, cos) = MathF.SinCos(degrees * MathF.PI / 180);
            var heading = new SimVector2((away.X * cos) - (away.Y * sin), (away.X * sin) + (away.Y * cos));
            var path = FindUnitPath(unit, unit.Position + (heading * distance));
            if (!path.Success || path.Destination.DistanceTo(unit.Position) < distance * 0.6f) continue;

            var length = 0.0f;
            var from = unit.Position;
            foreach (var waypoint in path.Waypoints)
            {
                length += waypoint.DistanceTo(from);
                from = waypoint;
            }

            if (length > distance * 1.4f) continue;
            unit.ClearPath();
            unit.ClearCommandTargets();
            unit.ReactionPoint = path.Destination;
            unit.Reaction = UnitReaction.Flee;
            return;
        }
    }
}
