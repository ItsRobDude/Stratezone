using Stratezone.Simulation.Content;

namespace Stratezone.Simulation;

public sealed partial class RtsSimulation
{
    private sealed record AttackAdjustment(AttackLoss Evidence, BuildingFootprint? Avoid, BuildingState? Supply);
    private AttackAdjustment? _attackAdjustment;

    private void UpdateAttackMemory()
    {
        var memory = _enemyOfficer.Losses;
        memory.Expire(EnemyDoctrine.Adaptation, _elapsedSeconds, KnownActiveTower);
        if (_attackAdjustment is { } plan && plan.Evidence != memory.Response) _attackAdjustment = null;
    }

    // Read the casualty when it happens. A tower discovered later cannot explain an earlier death.
    private void ObserveAttackCasualty()
    {
        var memory = _enemyOfficer.Losses;
        if (memory.Pending is not null) return;
        foreach (var id in _knownCommittedEnemyIds)
        {
            if (!_unitsById.TryGetValue(id, out var victim) || !victim.IsDestroyed ||
                !victim.IsEnemyAttackCommitted || victim.KilledBy is not { } attackerId) continue;
            var armor = false;
            int? tower = null;
            if (_unitsById.TryGetValue(attackerId, out var attacker))
            {
                if (attacker.FactionId != ContentIds.Factions.PlayerExpedition) continue;
                armor = IsCurrentlyObservedByFaction(ContentIds.Factions.PrivateMilitary, attacker.Position) &&
                    IsVehicle(attacker) && attacker.Definition.CanAttack;
            }
            else
            {
                var building = _buildings.FirstOrDefault(item => item.EntityId == attackerId);
                if (building?.FactionId != ContentIds.Factions.PlayerExpedition) continue;
                if (KnownActiveTower(attackerId)) tower = attackerId;
            }

            memory.Pending = new AttackLoss(_elapsedSeconds, victim.Position, tower, armor);
            break;
        }
    }

    private bool KnownActiveTower(int id) => FindLiveBuilding(id) is { IsPowered: true } tower &&
        IsBuildingKnownToEnemy(tower) && tower.Definition.AttackDamage > 0;

    private int PreferredGuardians => _enemyOfficer.Losses.Response is { } loss &&
        (loss.Armor || loss.TowerId.HasValue) ? EnemyDoctrine.Adaptation.Guardians : 0;

    private static string DescribeAttackAdjustment(AttackAdjustment plan, UnitState[] group)
    {
        var danger = plan.Evidence.TowerId is { } id ? $"tower #{id}" :
            plan.Evidence.Armor ? "armor" : "the same approach";
        var order = plan.Supply is { } supply ? $"target {supply.Definition.Id} #{supply.EntityId}" :
            plan.Avoid is not null ? "try a detour" : "keep course";
        var guardians = group.Count(unit => unit.Definition.Id == ContentIds.Units.Guardian);
        return $"losses to {danger}, {order}, sending {group.Length} including {guardians} Guardians";
    }

    private AttackAdjustment? PlanAttackAdjustment()
    {
        if (_enemyOfficer.Losses.Response is not { } loss) return null;
        var settings = EnemyDoctrine.Adaptation;
        var tower = loss.TowerId is { } id ? FindLiveBuilding(id) : null;
        var supply = settings.CutPower && tower is not null ? ExposedSupplyOf(tower) : null;
        BuildingFootprint? avoid = null;
        if (settings.LossRadius > 0)
        {
            var radius = tower is null ? settings.LossRadius :
                MathF.Max(settings.LossRadius, tower.Definition.AttackRange + tower.Footprint.BoundingRadius / ContentUnitScale);
            avoid = BuildingFootprint.Place(new FootprintDefinition([FootprintPartDefinition.Circle(default, radius)]),
                tower?.Position ?? loss.Position);
        }
        return new AttackAdjustment(loss, avoid, supply);
    }

    // Remove one source at a time from the network the officer can see. An unrelated branch or
    // a link with a known backup is a poor target. Never consult connections in unexplored territory.
    private BuildingState? ExposedSupplyOf(BuildingState tower)
    {
        var known = _buildings.Where(building => !building.IsDestroyed && building.IsPowered &&
            building.FactionId == ContentIds.Factions.PlayerExpedition && IsBuildingKnownToEnemy(building)).ToArray();
        var sources = known.Where(building => building.Definition.ProvidesPower).ToArray();
        bool StillPoweredWithout(BuildingState? removed)
        {
            var powered = sources.Where(source => source != removed && !source.Definition.RequiresPower).ToList();
            for (var i = 0; i < powered.Count; i++)
            {
                var source = powered[i];
                if (IsInsideLocalPowerField(source, tower.Footprint)) return true;
                foreach (var link in sources)
                {
                    if (link != removed && IsPylon(link.Definition) && !powered.Contains(link) &&
                        CanFeedPylon(source, link.Footprint)) powered.Add(link);
                }
            }
            return false;
        }

        if (!StillPoweredWithout(null)) return null;
        return sources.Where(source => !known.Any(gun => gun.Definition.AttackDamage > 0 &&
                gun.Footprint.DistanceTo(source.Position) <= ToWorldRadius(gun.Definition.AttackRange)))
            .OrderBy(source => source.Position.DistanceTo(_enemyAi.HubPosition))
            .FirstOrDefault(source => !StillPoweredWithout(source) && EnemyKnowsRoadTo(source.Position));
    }
}
