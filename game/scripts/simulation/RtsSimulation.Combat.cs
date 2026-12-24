namespace Stratezone.Simulation;

public sealed partial class RtsSimulation
{
    private void TickEnemyPressure(float deltaSeconds)
    {
        AnswerCallsForHelp();
        DispatchEnemyPatrol();
        DispatchEnemyScout();
        PostWallGuards();
        TickEnemyCommand();
        var waveSpeed = EnemyWaveSpeed();

        foreach (var unit in _units.Where(unit => !unit.IsDestroyed))
        {
            unit.AttackCooldownRemaining = MathF.Max(0.0f, unit.AttackCooldownRemaining - deltaSeconds);

            if (unit.WasShot)
            {
                unit.LastShotAt = _elapsedSeconds;
                CallForHelp(unit);
            }

            if (unit.IsEnemyAttackCommitted || unit.IsEnemyRoaming) unit.ClearReaction();
            if (TickFlee(unit, deltaSeconds))
            {
                unit.WasShot = false;
                continue;
            }

            if (unit.FactionId == ContentIds.Factions.PrivateMilitary)
            {
                if (unit.IsEnemyAttackCommitted)
                {
                    var pace = waveSpeed > 0.0f ? MathF.Min(1.0f, waveSpeed / unit.Definition.MovementSpeed) : 1.0f;
                    TickEnemyUnit(unit, deltaSeconds * _enemyAi.Profile.PressureSlowdownMultiplier * pace);
                }
                else
                {
                    TickEnemyDefenderUnit(unit, deltaSeconds);
                }
            }
            else
            {
                TickPlayerUnit(unit, deltaSeconds);
            }

            unit.WasShot = false;
        }
    }

    private void TickBuildingAttacks(float deltaSeconds)
    {
        foreach (var building in _buildings.Where(building => !building.IsDestroyed))
        {
            building.AttackCooldownRemaining = MathF.Max(0.0f, building.AttackCooldownRemaining - deltaSeconds);
            if (!building.IsPowered ||
                building.Definition.AttackDamage <= 0.0f ||
                building.Definition.AttackRange <= 0.0f ||
                building.AttackCooldownRemaining > 0.0f)
            {
                continue;
            }

            var targetUnit = FindNearestHostileUnitForBuilding(building);
            if (targetUnit is not null)
            {
                var gun = building.Definition;
                var miss = RollMiss(building.Position, gun.DamageType, gun.AreaRadius, gun.TargetFilters, targetUnit);
                if (CombatResolver.ResolveBuildingAttack(building, targetUnit, _units, _buildings, miss))
                {
                    MarkPowerDirty();
                    EnsurePowerCurrent();
                }

                continue;
            }

            if (!building.Definition.TargetFilters.Contains("building", StringComparer.Ordinal))
            {
                continue;
            }

            var targetBuilding = FindNearestHostileBuildingForBuilding(building);
            if (targetBuilding is null)
            {
                continue;
            }

            if (CombatResolver.ResolveBuildingAttack(building, targetBuilding, _units, _buildings))
            {
                MarkPowerDirty();
                EnsurePowerCurrent();
            }
        }
    }

    private void TickPlayerUnit(UnitState unit, float deltaSeconds)
    {
        if (TickUnitRepair(unit, deltaSeconds))
        {
            return;
        }

        StayOnKnee(unit);
        var targetUnit = unit.TargetUnitEntityId is null ? null : FindLiveUnit(unit.TargetUnitEntityId.Value);
        if (targetUnit is not null && targetUnit.FactionId != unit.FactionId)
        {
            TickUnitAttackTarget(unit, targetUnit, deltaSeconds);
            return;
        }

        var targetBuilding = unit.TargetBuildingEntityId is null ? null : FindLiveBuilding(unit.TargetBuildingEntityId.Value);
        if (targetBuilding is not null && targetBuilding.FactionId != unit.FactionId)
        {
            TickUnitAttackTarget(unit, targetBuilding, deltaSeconds);
            return;
        }

        var targetBridge = unit.TargetBridgeId is null ? null : FindBridge(unit.TargetBridgeId);
        if (targetBridge is not null && targetBridge.IsIntact)
        {
            TickUnitAttackTarget(unit, targetBridge, deltaSeconds);
            return;
        }

        if (TickReaction(unit, deltaSeconds))
        {
            return;
        }

        if (unit.MoveTarget is not null)
        {
            MoveUnitToward(unit, unit.MoveTarget.Value, deltaSeconds);
            return;
        }

        var nearbyEnemy = FindNearestEnemyUnitInRange(unit);
        if (nearbyEnemy is not null)
        {
            TryUnitAttackUnit(unit, nearbyEnemy);
            return;
        }

        unit.ClearPath();
    }

    private void TickUnitAttackTarget(UnitState attacker, UnitState target, float deltaSeconds)
    {
        var distanceToTarget = attacker.Position.DistanceTo(target.Position);
        if (attacker.Definition.CanAttack && distanceToTarget <= ToWorldRadius(attacker.Definition.AttackRange))
        {
            attacker.ClearPath(); // He stands and shoots. With his old route he would look like he is still walking.
            TryUnitAttackUnit(attacker, target);
            return;
        }

        // The nearest free ground to a unit is in range whenever anything is, so nobody has to look further.
        MoveUnitToward(attacker, target.Position + attacker.TargetFormationOffset, deltaSeconds);
        if (attacker.MoveTarget is null && attacker.Position.DistanceTo(target.Position) > ToWorldRadius(attacker.Definition.AttackRange))
            attacker.TargetFormationOffset = default;
    }

    private void TickUnitAttackTarget(UnitState attacker, BuildingState target, float deltaSeconds)
    {
        var distanceToTarget = target.Footprint.DistanceTo(attacker.Position);
        var attackRange = ToWorldRadius(attacker.Definition.AttackRange);
        if (attacker.Definition.CanAttack && distanceToTarget <= attackRange)
        {
            attacker.ClearPath();
            TryUnitAttackBuilding(attacker, target);
            return;
        }

        var approachPoint = GetBuildingApproachPoint(attacker.Position, target, StandOff(attacker));
        // Without a place in a formation a helper looks for one himself, and so does a vehicle, which must not park inside another.
        if (attacker.TargetFormationOffset == default && (attacker.Reaction == UnitReaction.Fight || IsVehicle(attacker)))
            PickRoomInRange(attacker, target, approachPoint);
        WalkIntoRange(attacker, target, approachPoint, target.Footprint.DistanceTo, target.Footprint.BoundingRadius, deltaSeconds);
    }

    private void TickUnitAttackTarget(UnitState attacker, BridgeState target, float deltaSeconds)
    {
        if (!target.IsIntact)
        {
            attacker.TargetBridgeId = null;
            attacker.ClearPath();
            return;
        }

        var attackRange = ToWorldRadius(attacker.Definition.AttackRange);
        if (attacker.Definition.CanAttack && target.DistanceTo(attacker.Position) <= attackRange)
        {
            attacker.ClearPath();
            TryUnitAttackBridge(attacker, target);
            return;
        }

        // From the nearest part of it. Its middle can be on the far side of an enemy wall.
        var nearest = target.Definition.ClosestPoint(attacker.Position);
        var approachPoint = nearest + ((attacker.Position - nearest).Normalized() * StandOff(attacker));
        WalkIntoRange(attacker, target, approachPoint, target.DistanceTo, target.Definition.BoundingRadius, deltaSeconds);
    }

    // First to his own place in the formation. If he cannot shoot from there, straight at the target. If something stands
    // where that ends, to the nearest spot he can shoot from, and he sticks to it until the map changes.
    private void WalkIntoRange(
        UnitState attacker, object target, SimVector2 approachPoint, Func<SimVector2, float> distanceTo, float targetRadius, float deltaSeconds)
    {
        var plan = attacker.FiringSpot is { } known && known.Target == target && known.MapRevision == MapRevisionFor(attacker) ? attacker.FiringSpot : null;
        var grid = PlansWithWhatItHasSeen(attacker) ? GetEnemyKnownGrid() : GetNavigationGrid();
        // A place across the water or behind a wall is no use. The nearest free ground to it can be on the far shore.
        if (attacker.TargetFormationOffset != default &&
            !grid.HasLineOfSight(approachPoint, approachPoint + attacker.TargetFormationOffset, UnitRadius(attacker), attacker.FactionId))
        {
            attacker.TargetFormationOffset = default;
        }

        MoveUnitToward(attacker, plan?.Spot ?? approachPoint + attacker.TargetFormationOffset, deltaSeconds);
        var range = ToWorldRadius(attacker.Definition.AttackRange);
        if (attacker.MoveTarget is not null || distanceTo(attacker.Position) <= range) return;
        if (attacker.TargetFormationOffset != default)
        {
            attacker.TargetFormationOffset = default;
            return;
        }

        if (plan is not null) return; // He is there, or there is no such spot.
        DebugPathRequestCount++;
        var spot = PathfindingSystem.FindFiringSpot(grid, attacker.Position, distanceTo, targetRadius, range, UnitRadius(attacker), attacker.FactionId);
        attacker.FiringSpot = (target, MapRevisionFor(attacker), spot);
        if (spot is { } point) SetUnitPathTo(attacker, point);
    }

    // Just inside weapon range.
    private static float StandOff(UnitState attacker) => MathF.Max(4.0f, ToWorldRadius(attacker.Definition.AttackRange) - 0.5f);

    private void TryUnitAttackBuilding(UnitState unit, BuildingState target)
    {
        if (unit.AttackCooldownRemaining > 0.0f || target.IsDestroyed || unit.Definition.AttackDamage <= 0.0f)
        {
            return;
        }

        if (CombatResolver.ResolveUnitAttack(unit, target, _units, _buildings))
        {
            MarkPowerDirty();
            EnsurePowerCurrent();
        }
    }

    private void TryUnitAttackBridge(UnitState unit, BridgeState target)
    {
        if (unit.AttackCooldownRemaining > 0.0f ||
            !target.IsIntact ||
            unit.Definition.AttackDamage <= 0.0f)
        {
            return;
        }

        unit.AttackCooldownRemaining = unit.Definition.AttackCooldown;
        unit.RegisterOutgoingAttack(target.Center, null);
        DamageBridge(target, unit.Definition.AttackDamage, unit.EntityId);
        if (CombatResolver.ResolveBlast(unit, target.Center, _units, _buildings))
        {
            MarkPowerDirty();
            EnsurePowerCurrent();
        }

        if (!target.IsIntact)
        {
            unit.TargetBridgeId = null;
        }
    }

    internal void TryUnitAttackUnit(UnitState attacker, UnitState target)
    {
        if (attacker.AttackCooldownRemaining > 0.0f ||
            target.IsDestroyed ||
            attacker.Definition.AttackDamage <= 0.0f)
        {
            return;
        }

        var gun = attacker.Definition;
        var miss = RollMiss(attacker.Position, gun.DamageType, gun.AreaRadius, gun.TargetFilters, target);
        if (CombatResolver.ResolveUnitAttack(attacker, target, _units, _buildings, miss))
        {
            MarkPowerDirty();
            EnsurePowerCurrent();
        }
    }

    private UnitState? FindNearestEnemyUnitInRange(UnitState unit)
    {
        if (!unit.Definition.CanAttack || unit.Definition.AttackRange <= 0.0f)
        {
            return null;
        }

        return FindNearestFoe(unit.Position, ToWorldRadius(unit.Definition.AttackRange), unit.FactionId);
    }

    private UnitState? FindNearestHostileUnitForBuilding(BuildingState building)
    {
        var range = ToWorldRadius(building.Definition.AttackRange);
        return _units
            .Where(candidate => candidate.FactionId != building.FactionId && !candidate.IsDestroyed)
            .Where(candidate => building.FactionId != ContentIds.Factions.PlayerExpedition ||
                IsVisibleToFaction(ContentIds.Factions.PlayerExpedition, candidate.Position))
            .Where(candidate => building.Footprint.IsWithin(candidate.Position, range))
            .OrderBy(candidate => building.Footprint.DistanceTo(candidate.Position))
            .FirstOrDefault();
    }

    private BuildingState? FindNearestHostileBuildingForBuilding(BuildingState building)
    {
        var range = ToWorldRadius(building.Definition.AttackRange);
        return _buildings
            .Where(candidate => candidate.FactionId != building.FactionId && !candidate.IsDestroyed)
            .Where(candidate => building.FactionId != ContentIds.Factions.PlayerExpedition ||
                IsVisibleToFaction(ContentIds.Factions.PlayerExpedition, candidate.Position))
            .Where(candidate => candidate.Footprint.DistanceTo(building.Footprint) <= range)
            .OrderBy(candidate => candidate.Footprint.DistanceTo(building.Footprint))
            .FirstOrDefault();
    }
}
