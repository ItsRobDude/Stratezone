using Stratezone.Simulation.Content;

namespace Stratezone.Simulation;

// What the enemy spends its materials on: rebuilding, the contested well, then troops.
// RtsSimulation.EnemyCommand.cs decides what the troops do.
internal sealed partial class EnemyAiSystem
{
    private static readonly SimVector2[] PlacementFallbackOffsets =
    [
        new(0, 0),
        new(64, 0),
        new(-64, 0),
        new(0, 64),
        new(0, -64),
        new(64, 64),
        new(64, -64),
        new(-64, 64),
        new(-64, -64),
        new(112, 0),
        new(-112, 0),
        new(0, 112),
        new(0, -112)
    ];

    private readonly EnemyAiMarkers _markers;
    private readonly EnemyBuildSite[] _sites;
    private readonly EnemyAiProfileDefinition _profile;
    private float _elapsedSeconds;
    private float _nextCentralWellRebuildSeconds;
    private float _nextRebuildSeconds;
    private float _nextProductionSeconds;
    private float _nextEmergencySeconds;
    private int _centralWellRebuilds;

    public EnemyAiSystem(EnemyAiMarkers markers, EnemyAiProfileDefinition profile, EnemyDoctrineDefinition doctrine)
    {
        _markers = markers;
        _sites = markers.RebuildSites.ToArray();
        _profile = profile;
        Doctrine = doctrine;
        _nextCentralWellRebuildSeconds = _profile.FirstCentralWellRebuildDelaySeconds > 0.0f
            ? _profile.FirstCentralWellRebuildDelaySeconds
            : _profile.FirstRebuildDelaySeconds;
        _nextRebuildSeconds = _profile.FirstRebuildDelaySeconds;
        _nextProductionSeconds = _profile.FirstAttackDelaySeconds;
    }

    public EnemyAiProfileDefinition Profile => _profile;
    public EnemyDoctrineDefinition Doctrine { get; }
    public SimVector2 HubPosition => _markers.HubPosition;
    public SimVector2 ExtractorPosition => _markers.ExtractorPosition;
    public SimVector2 RallyPosition => _markers.RallyPosition;
    public IReadOnlyList<EnemyBuildSite> RebuildSites => _sites;
    public IReadOnlyList<SimVector2> PatrolPositions => _markers.PatrolPositions;
    public IReadOnlyList<SimVector2> WallGuardPositions => _markers.WallGuardPositions;
    public IReadOnlyDictionary<string, SimVector2> FocusPositions => _markers.FocusPositions;

    public void Tick(RtsSimulation simulation)
    {
        _elapsedSeconds = simulation.ElapsedSeconds;
        if (!simulation.HasLiveBuilding(ContentIds.Factions.PrivateMilitary, ContentIds.Buildings.ColonyHub))
        {
            simulation.CancelEnemyBridgeWork();
            return;
        }

        var baseUnderThreat = simulation.IsEnemyBaseUnderThreat();
        var needsTroopsNow = baseUnderThreat || simulation.EnemyCallsForTroops || simulation.EnemyIsLosingRaid;
        if (needsTroopsNow)
        {
            _nextProductionSeconds = MathF.Min(_nextProductionSeconds, MathF.Max(_elapsedSeconds, _nextEmergencySeconds));
        }

        var rebuildRound = _elapsedSeconds >= _nextRebuildSeconds;
        if (rebuildRound)
        {
            RebuildMissingSites(simulation, baseUnderThreat);
            // In a raid there is no time to wait for the next round, so try again wherever power just came back.
            if (baseUnderThreat) RebuildMissingSites(simulation, baseUnderThreat);
            PlanConstruction(simulation, baseUnderThreat);
            _nextRebuildSeconds = _elapsedSeconds + _profile.RebuildCooldownSeconds;
        }
        else
        {
            TryEnsureCentralWellExtractor(simulation, baseUnderThreat);
        }

        simulation.UpdateEnemyBridgeWork(rebuildRound, baseUnderThreat || simulation.EnemyIsRaided);
        simulation.TryStartEnemyGuardianRetrofitIfReady();
        TryStartProduction(simulation, baseUnderThreat, needsTroopsNow);
    }

    private void RebuildMissingSites(RtsSimulation simulation, bool baseUnderThreat)
    {
        var isRaided = IsRaided(simulation, baseUnderThreat);
        for (var index = 0; index < _sites.Length; index++)
        {
            var site = _sites[index];
            if (isRaided && !HelpsInRaid(site)) continue;
            if (IsContestedWell(site))
            {
                TryEnsureCentralWellExtractor(simulation, baseUnderThreat);
                continue;
            }

            if (!IsMissing(simulation, site) || !IsWorthRebuilding(simulation, site, baseUnderThreat)) continue;
            if (CanPayFor(simulation, site))
            {
                RebuildSite(simulation, index);
                continue;
            }

            // Pay for the important building first. A cheaper one further down must not eat the savings.
            // With no income there is nothing to wait for, so build whatever it can.
            if (Doctrine.SaveForRebuilds && simulation.EnemyEarns && simulation.CouldEnemyBuildAt(site.BuildingId, site.Position)) return;
        }
    }

    // Only what brings back power or income may use the money kept for a Pylon.
    internal bool CanPayFor(RtsSimulation simulation, EnemyBuildSite site)
    {
        var kept = site.BuildingId is ContentIds.Buildings.PowerPlant or ContentIds.Buildings.Pylon or ContentIds.Buildings.ExtractorRefinery
            ? 0.0f
            : PylonReserve(simulation);
        return simulation.EnemyMaterials - kept >= simulation.BuildingCost(site.BuildingId);
    }

    internal static bool IsMissing(RtsSimulation simulation, EnemyBuildSite site) =>
        !simulation.Buildings.Any(building =>
            building.FactionId == ContentIds.Factions.PrivateMilitary && !building.IsDestroyed && StandsFor(building, site));

    // On the site, or moved a little to one side of it.
    internal static bool StandsFor(BuildingState building, EnemyBuildSite site) =>
        building.Definition.Id == site.BuildingId && building.Position.DistanceTo(site.Position) <= RtsSimulation.ToWorldRadius(6.0f);

    private bool IsRaided(RtsSimulation simulation, bool baseUnderThreat) =>
        simulation.EnemyIsRaided || (baseUnderThreat && Doctrine.RaidMemorySeconds > 0.0f);

    // The Barracks and what powers it. The front has to wait until the shooting stops.
    private bool HelpsInRaid(EnemyBuildSite site) =>
        site.BuildingId is ContentIds.Buildings.Barracks or ContentIds.Buildings.PowerPlant ||
        (site.BuildingId == ContentIds.Buildings.Pylon &&
            site.Position.DistanceTo(_markers.HubPosition) <= RtsSimulation.ToWorldRadius(Doctrine.RaidRebuildRadius));

    private bool IsContestedWell(EnemyBuildSite site) =>
        site.BuildingId == ContentIds.Buildings.ExtractorRefinery && site.Position == _markers.ExtractorPosition;

    private bool IsWorthRebuilding(RtsSimulation simulation, EnemyBuildSite site, bool baseUnderThreat) =>
        !simulation.IsGroundHeldByPlayer(site.Position) &&
        !simulation.IsCoveredByPlayerGun(site.Position) &&
        (site.BuildingId != ContentIds.Buildings.Pylon || NeedsPower(simulation)) &&
        (site.BuildingId != ContentIds.Buildings.ExtractorRefinery || simulation.EnemyCanUseWell(site.Position)) &&
        (!site.OnlyForWell || (!baseUnderThreat && ShouldMaintainCentralWellRoute(simulation)));

    private void TryEnsureCentralWellExtractor(RtsSimulation simulation, bool baseUnderThreat)
    {
        if (baseUnderThreat || IsRaided(simulation, baseUnderThreat) || !ShouldMaintainCentralWellRoute(simulation))
        {
            return;
        }

        var cooldown = _profile.CentralWellRebuildCooldownSeconds > 0.0f
            ? _profile.CentralWellRebuildCooldownSeconds
            : _profile.RebuildCooldownSeconds;
        if (HasOwnCentralExtractor(simulation))
        {
            _nextCentralWellRebuildSeconds = _elapsedSeconds + cooldown;
            return;
        }

        if (_elapsedSeconds < _nextCentralWellRebuildSeconds ||
            simulation.IsGroundHeldByPlayer(_markers.ExtractorPosition) ||
            simulation.IsCoveredByPlayerGun(_markers.ExtractorPosition))
        {
            return;
        }

        if (simulation.TryPlaceEnemyBuilding(ContentIds.Buildings.ExtractorRefinery, _markers.ExtractorPosition))
        {
            _centralWellRebuilds++;
        }

        _nextCentralWellRebuildSeconds = _elapsedSeconds + cooldown;
    }

    private bool ShouldMaintainCentralWellRoute(RtsSimulation simulation) =>
        simulation.IsBridgeIntact(_profile.CentralIslandAttackViaBridgeId) && WantsCentralWell(simulation);

    internal bool WantsCentralWell(RtsSimulation simulation)
    {
        if (_profile.CentralWellInterest <= 0.0f ||
            !simulation.EnemyCanUseWell(_markers.ExtractorPosition))
        {
            return false;
        }

        return _centralWellRebuilds < _profile.MaxCentralWellRebuilds || HasOwnCentralExtractor(simulation);
    }

    private bool HasOwnCentralExtractor(RtsSimulation simulation) =>
        HasLiveBuildingNear(simulation, ContentIds.Buildings.ExtractorRefinery, _markers.ExtractorPosition, 1.0f);

    private static bool HasLiveBuildingNear(RtsSimulation simulation, string buildingId, SimVector2 position, float contentRadius)
    {
        var radius = RtsSimulation.ToWorldRadius(contentRadius);
        return simulation.Buildings.Any(building =>
            building.FactionId == ContentIds.Factions.PrivateMilitary &&
            building.Definition.Id == buildingId &&
            !building.IsDestroyed &&
            building.Position.DistanceTo(position) <= radius);
    }

    private void RebuildSite(RtsSimulation simulation, int index)
    {
        var site = _sites[index];
        foreach (var offset in PlacementFallbackOffsets)
        {
            var spot = site.Position + offset;
            if (spot != site.Position && !simulation.CanShiftEnemySite(site, spot)) continue;
            if (simulation.DoesSameJobAt(site, spot, _sites) && simulation.TryPlaceEnemyBuilding(site.BuildingId, spot)) return;
        }

        if (site.BuildingId is not (ContentIds.Buildings.PowerPlant or ContentIds.Buildings.Barracks)) return;
        if (simulation.RelocateEnemyBuilding(site) is not { } newPosition) return;
        _sites[index] = site with { Position = newPosition };
    }

    private void TryStartProduction(RtsSimulation simulation, bool baseUnderThreat, bool needsTroopsNow)
    {
        var recruitWorker = !needsTroopsNow && simulation.NeedsEnemyBridgeGrunt;
        if (_elapsedSeconds < _nextProductionSeconds ||
            simulation.ProductionOrders.Any(order => order.FactionId == ContentIds.Factions.PrivateMilitary) ||
            !simulation.EnemyProductionOnline ||
            (!baseUnderThreat && simulation.IsEnemyArmyFull && !recruitWorker))
        {
            return;
        }

        var selectedUnitId = needsTroopsNow
            ? simulation.SelectEnemyProductionUnit(isEmergency: true)?.Id
            : recruitWorker || simulation.ShouldEnemyTrainGuardianRetrofitGrunt()
                ? ContentIds.Units.Grunt
                : simulation.ShouldEnemyHoldProductionForGuardianRetrofit()
                    ? null
                    : simulation.SelectEnemyProductionUnit(isEmergency: false)?.Id;
        if (selectedUnitId is null ||
            (!needsTroopsNow && !simulation.CanEnemyAffordUnit(selectedUnitId, SavingsForBuildings(simulation))))
        {
            return;
        }

        var result = simulation.TryQueueUnitForFaction(
            ContentIds.Factions.PrivateMilitary,
            selectedUnitId,
            null,
            _profile.TrainTimeMultiplier);

        if (result.Success)
        {
            var cooldown = needsTroopsNow
                ? MathF.Min(_profile.ProductionCooldownSeconds, Doctrine.EmergencyProductionCooldownSeconds)
                : _profile.ProductionCooldownSeconds;
            _nextProductionSeconds = _elapsedSeconds + cooldown;
            if (needsTroopsNow) _nextEmergencySeconds = _nextProductionSeconds;
        }
    }

    // Buildings it is missing and could put up now, if only it had the materials.
    internal float SavingsForBuildings(RtsSimulation simulation) =>
        BuildingReserve(simulation) + simulation.EnemyBridgeSavings;

    internal float BuildingReserve(RtsSimulation simulation)
    {
        if (!Doctrine.SaveForRebuilds) return PylonReserve(simulation);
        var missing = _sites
            .Where(site => IsContestedWell(site)
                ? !HasOwnCentralExtractor(simulation) && ShouldMaintainCentralWellRoute(simulation) &&
                    !simulation.IsGroundHeldByPlayer(site.Position) &&
                    !simulation.IsCoveredByPlayerGun(site.Position)
                : IsMissing(simulation, site) && IsWorthRebuilding(simulation, site, baseUnderThreat: false))
            .Where(site => simulation.CouldEnemyBuildAt(site.BuildingId, site.Position))
            .ToArray();
        return MathF.Max(_projectSavings, missing.Sum(site => simulation.BuildingCost(site.BuildingId))) +
            PylonReserve(simulation, missing.Count(site => site.BuildingId == ContentIds.Buildings.Pylon));
    }

    // Kept back at all times, emergencies included. The power line carries the income, so an enemy that cannot
    // pay for a lost Pylon would be broke for the rest of the mission.
    internal float PylonReserve(RtsSimulation simulation, int alreadySaved = 0) =>
        _sites.Any(site => site.BuildingId == ContentIds.Buildings.Pylon)
            ? Math.Max(0, Doctrine.PylonReserve - alreadySaved) * simulation.BuildingCost(ContentIds.Buildings.Pylon)
            : 0.0f;
}
