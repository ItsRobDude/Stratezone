using Stratezone.Simulation.Content;

namespace Stratezone.Simulation;

// What the enemy makes of a raid: whether one is on, who is out there, and whether it can beat them.
// Being looked at costs it nothing. Only shots that land make it spend. A doctrine that remembers no raids skips all this.
public sealed partial class RtsSimulation
{
    private readonly record struct Sighting(EnemyOdds.Fighter Raider, float SeenAt);

    private readonly Dictionary<int, Sighting> _raiders = [];
    private readonly Dictionary<SimVector2, SimVector2> _gunsOnEnemySites = []; // Site to where the shots came from.
    private float _enemyRaidUntil;

    internal bool EnemyIsRaided => EnemyDoctrine.RaidMemorySeconds > 0.0f && _elapsedSeconds < _enemyRaidUntil;

    // Raided by more than its troops at home can beat, so it trains past its usual army and sends nobody away.
    internal bool EnemyIsLosingRaid { get; private set; }

    // A player tower shot this site empty. Whatever goes up there is shot down again.
    internal bool IsCoveredByPlayerGun(SimVector2 site) => _gunsOnEnemySites.ContainsKey(site);

    internal bool IsEnemyArmyFull =>
        EnemyDoctrine.ArmyLimit > 0 && !EnemyIsLosingRaid && CountFitEnemyTroops() >= EnemyDoctrine.ArmyLimit;

    private void NoteHitOnEnemy(BuildingState building)
    {
        if (EnemyDoctrine.RaidMemorySeconds <= 0.0f || building.LastIncomingAttackerId is not { } attackerId) return;
        var gun = _buildings.FirstOrDefault(candidate => candidate.EntityId == attackerId);
        if ((gun?.FactionId ?? _units.FirstOrDefault(unit => unit.EntityId == attackerId)?.FactionId) != ContentIds.Factions.PlayerExpedition) return;

        _enemyRaidUntil = _elapsedSeconds + EnemyDoctrine.AlarmQuietSeconds;
        if (gun is null) return;
        foreach (var site in _enemyAi.RebuildSites.Where(site => EnemyAiSystem.StandsFor(building, site)))
        {
            _gunsOnEnemySites[site.Position] = gun.Position;
        }
    }

    private void WatchRaiders()
    {
        if (EnemyDoctrine.RaidMemorySeconds <= 0.0f) return;
        foreach (var unit in _units)
        {
            // It learns nothing from a raider who comes, goes or dies where nobody sees him.
            if (unit.FactionId != ContentIds.Factions.PlayerExpedition || !unit.Definition.CanAttack) continue;
            if (unit.IsDestroyed ? !_raiders.ContainsKey(unit.EntityId) : !IsKnownToEnemy(unit)) continue;
            if (!unit.IsDestroyed && IsNearEnemyBuilding(unit.Position)) _raiders[unit.EntityId] = new Sighting(EnemyOdds.ToFighter(unit), _elapsedSeconds);
            else if (IsCurrentlyObservedByFaction(ContentIds.Factions.PrivateMilitary, unit.Position)) _raiders.Remove(unit.EntityId);
        }

        foreach (var (id, sighting) in _raiders)
        {
            if (_elapsedSeconds > sighting.SeenAt + EnemyDoctrine.RaidMemorySeconds) _raiders.Remove(id);
        }

        foreach (var (site, gun) in _gunsOnEnemySites)
        {
            if (IsCurrentlyObservedByFaction(ContentIds.Factions.PrivateMilitary, gun) &&
                !_buildings.Any(building => building.Position == gun && building.IsPowered && !building.IsDestroyed)) _gunsOnEnemySites.Remove(site);
        }

        // Guards, scouts, attackers and men limping home are not there to defend it.
        EnemyIsLosingRaid = EnemyIsRaided && _raiders.Count > 0 && EnemyOdds.Estimate(
            _units.Where(unit =>
                unit.FactionId == ContentIds.Factions.PrivateMilitary &&
                !unit.IsDestroyed &&
                unit.Definition.CanAttack &&
                unit.GuardPost is null &&
                !unit.IsEnemyRoaming &&
                !unit.IsEnemyRetreating &&
                !unit.IsEnemyAttackCommitted),
            _raiders.Values.Select(sighting => sighting.Raider)) < EnemyDoctrine.Confidence;
    }

    private bool IsNearEnemyBuilding(SimVector2 position)
    {
        var radius = ToWorldRadius(EnemyDoctrine.HeldGroundRadius);
        foreach (var building in _buildings)
        {
            if (building.FactionId == ContentIds.Factions.PrivateMilitary &&
                !building.IsDestroyed && building.Position.DistanceTo(position) <= radius) return true;
        }
        return false;
    }
}
