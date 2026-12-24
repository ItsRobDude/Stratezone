using Stratezone.Simulation.Content;

namespace Stratezone.Simulation;

public sealed partial class RtsSimulation
{
    public const int StepsPerSecond = 20;
    public const double TickSeconds = 1.0 / StepsPerSecond;
    private readonly FixedStepClock _advanceClock = new();
    public long StepIndex { get; private set; }
    public const float ContentUnitScale = 24.0f;
    private const float ResourceWellCoreRadius = 28.0f;
    private const float AddonAdjacencyGap = 1.5f;
    private const float CombatMovementScale = 95.0f;
    internal const float EnemyTrainTimeMultiplier = 1.25f;
    private const float FogCellSize = 64.0f;

    private readonly ContentCatalog _catalog;
    private readonly List<BuildingState> _buildings = [];
    private readonly List<UnitState> _units = [];
    private readonly Dictionary<int, UnitState> _unitsById = [];
    private readonly List<ProductionOrderState> _productionOrders = [];
    private readonly List<ResourceWellState> _resourceWells = [];
    private readonly List<EnergyWallSegment> _energyWalls = [];
    private readonly List<BridgeState> _bridges = [];
    private readonly List<SimulationEvent> _events = [];
    private readonly HashSet<string>? _trainableUnitIds;
    private readonly PlayableBounds _playableBounds;
    private readonly FogOfWarState _playerFog;
    private readonly FogOfWarState _enemyFog;
    private readonly Dictionary<int, int> _releasedUnitCounts = [];
    private readonly EnemyAiSystem _enemyAi;
    private readonly MissionObjectiveSystem _missionObjectives;
    private readonly MissionTriggerSystem _missionTriggers;
    private readonly MapDefinition? _map;
    private readonly EnemyOfficerState _enemyOfficer = new();
    private readonly EnemyAiTelemetry _enemyTelemetry = new();
    private readonly HashSet<int> _knownCommittedEnemyIds = [];
    private readonly HashSet<int> _knownDestroyedEnemyPowerIds = [];
    private readonly HashSet<int> _knownWallBlockedEnemyIds = [];
    private readonly HashSet<int> _enemyPatrolDestinationIndexes = [];
    private readonly HashSet<int> _knownDestroyedPowerBuildingIds = [];
    private readonly Random _enemyPatrolRandom;
    private float _elapsedSeconds;
    private float _nextEnemyPatrolDispatchSeconds;
    private int _enemyPatrolDispatches;
    private int _enemyPatrolDestinationOffset = -1;
    private int _nextEntityId = 1;
    private bool _powerDirty = true;

    public RtsSimulation(
        ContentCatalog catalog,
        int startingMaterials,
        IEnumerable<(string WellId, SimVector2 Position)> resourceWellPlacements,
        int enemyStartingMaterials = 0,
        EnemyAiMarkers? enemyAiMarkers = null,
        EnemyAiProfileDefinition? enemyAiProfile = null,
        IEnumerable<string>? trainableUnitIds = null,
        IEnumerable<string>? objectiveIds = null,
        MapDefinition? map = null,
        IEnumerable<MissionTriggerDefinition>? missionTriggers = null,
        IEnumerable<MissionMapObjectOverrideDefinition>? mapObjectOverrides = null)
    {
        _catalog = catalog;
        _map = map;
        _playableBounds = map?.PlayableBounds ?? PlayableBounds.Default;
        Ground = HeightField.Create(map, catalog.ElevationRules);
        _playerFog = new FogOfWarState(_playableBounds.MinX, _playableBounds.MaxX, _playableBounds.MinY, _playableBounds.MaxY, FogCellSize);
        _enemyFog = new FogOfWarState(_playableBounds.MinX, _playableBounds.MaxX, _playableBounds.MinY, _playableBounds.MaxY, FogCellSize);
        Materials = startingMaterials;
        EnemyMaterials = enemyStartingMaterials;
        var enemyProfile = enemyAiProfile ?? EnemyAiProfileDefinition.Default;
        _enemyAi = new EnemyAiSystem(
            enemyAiMarkers ?? EnemyAiMarkers.FirstLanding,
            enemyProfile,
            enemyProfile.Doctrine ?? catalog.GetEnemyDoctrine(EnemyDoctrineDefinition.BasicId));
        _enemyPatrolRandom = new Random(_enemyAi.Profile.RandomSeed);
        CombatRules = catalog.CombatRules;
        _cover = FindCover(map);
        _dice = (ulong)_enemyAi.Profile.RandomSeed;
        _nextEnemyPatrolDispatchSeconds = _enemyAi.Profile.FirstPatrolDelaySeconds;
        _missionObjectives = new MissionObjectiveSystem(objectiveIds);
        _missionTriggers = new MissionTriggerSystem(missionTriggers);
        _trainableUnitIds = trainableUnitIds is null
            ? null
            : new HashSet<string>(trainableUnitIds, StringComparer.Ordinal);
        InitializeBridges(map, mapObjectOverrides);

        foreach (var placement in resourceWellPlacements)
        {
            _resourceWells.Add(new ResourceWellState(_catalog.GetResourceWell(placement.WellId), placement.Position));
        }
    }

    public float Materials { get; private set; }
    public float EnemyMaterials { get; private set; }
    public IReadOnlyList<BuildingState> Buildings => _buildings;
    public IReadOnlyList<UnitState> Units => _units;
    public IReadOnlyList<ProductionOrderState> ProductionOrders => _productionOrders;
    public IReadOnlyList<ResourceWellState> ResourceWells => _resourceWells;
    public IReadOnlyList<EnergyWallSegment> EnergyWalls => _energyWalls;
    public IReadOnlyList<BridgeState> Bridges => _bridges;
    public IReadOnlyList<SimulationEvent> Events => _events;
    public FogOfWarState PlayerFog => _playerFog;
    public MapDefinition? Map => _map;

    // Null on a map that is flat everywhere.
    public HeightField? Ground { get; }
    public PlayableBounds PlayableBounds => _playableBounds;
    public MissionState MissionState { get; private set; } = new(MissionStatus.Active, "Objective: establish the outpost.");
    public float ElapsedSeconds => _elapsedSeconds;
    public EnemyAiProfileDefinition EnemyAiProfile => _enemyAi.Profile;
    public EnemyOfficerState EnemyOfficer => _enemyOfficer;
    public EnemyAiTelemetry EnemyAiTelemetry => _enemyTelemetry;
    public bool EnemyProductionOnline
    {
        get
        {
            EnsurePowerCurrent();
            return HasPoweredBuilding(ContentIds.Factions.PrivateMilitary, ContentIds.Buildings.Barracks) &&
                HasLiveBuilding(ContentIds.Factions.PrivateMilitary, ContentIds.Buildings.ColonyHub);
        }
    }

    internal int DebugPowerRecomputeCount { get; private set; }
    internal int DebugPathRequestCount { get; private set; }

    public static float ToWorldRadius(float contentRadius)
    {
        return contentRadius * ContentUnitScale;
    }

    public IReadOnlyList<SimulationEvent> DrainEvents()
    {
        var events = _events.ToArray();
        _events.Clear();
        return events;
    }

    public BuildingState AddStartingBuilding(string buildingId, SimVector2 position, string factionId = ContentIds.Factions.PlayerExpedition)
    {
        var definition = _catalog.GetBuilding(buildingId);
        var targetWell = FindWellUnder(definition, BuildingFootprint.Place(definition.Footprint, position), isFree: true);
        position = targetWell?.Position ?? position;
        var building = new BuildingState(_nextEntityId++, definition, factionId, position, targetWell?.Definition.Id)
        {
            IsPowered = !definition.RequiresPower
        };

        _buildings.Add(building);
        if (targetWell is not null)
        {
            targetWell.ExtractorEntityId = building.EntityId;
        }

        MarkPowerDirty();
        EnsurePowerCurrent();
        RecomputeFog();
        UpdateMissionState();
        return building;
    }

    public PlacementValidation ValidatePlacement(string buildingId, SimVector2 position)
    {
        return ValidatePlacement(buildingId, position, out _);
    }

    public PlacementValidation ValidatePlacement(string buildingId, SimVector2 requested, out SimVector2 position)
    {
        return ValidatePlacementForFaction(ContentIds.Factions.PlayerExpedition, buildingId, requested, Materials, out position);
    }

    // Only a future link may count on power that has yet to arrive. Actual construction always uses Live.
    private enum PlacementView { Live, Known, PlannedPower }

    private PlacementValidation ValidatePlacementForFaction(
        string factionId, string buildingId, SimVector2 requested, float availableMaterials, out SimVector2 position,
        PlacementView view = PlacementView.Live)
    {
        var enemyPlan = view != PlacementView.Live && factionId == ContentIds.Factions.PrivateMilitary;
        bool IsHidden(SimVector2 at) => view != PlacementView.Live && !IsVisibleToFaction(factionId, at);
        bool IsFree(ResourceWellState candidate) => IsHidden(candidate.Position) || (!candidate.IsDepleted && IsResourceWellOpen(candidate));
        var definition = _catalog.GetBuilding(buildingId);
        EnsurePowerCurrent();
        // Overlap picks a well, free or not: jumping only to a free one would tell him who owns a well he has not seen.
        // The preview and all legality checks use the machine's final foundation.
        var footprint = BuildingFootprint.Place(definition.Footprint, requested);
        var well = FindWellUnder(definition, footprint);
        var targetWell = well is not null && IsFree(well) ? well : null;
        position = well?.Position ?? requested;
        if (position != requested) footprint = BuildingFootprint.Place(definition.Footprint, position);

        if (definition.Id == ContentIds.Buildings.ColonyHub &&
            HasLiveBuilding(factionId, ContentIds.Buildings.ColonyHub))
        {
            return new PlacementValidation(
                false,
                "Colony Hub already deployed.",
                null,
                "sim.placement.colony_hub_exists");
        }

        if (definition.Id != ContentIds.Buildings.ColonyHub &&
            !HasLiveBuilding(factionId, ContentIds.Buildings.ColonyHub))
        {
            return new PlacementValidation(
                false,
                "Deploy a Colony Hub first.",
                null,
                "sim.placement.requires_colony_hub");
        }

        if (availableMaterials < definition.Cost)
        {
            return new PlacementValidation(
                false,
                $"Need {definition.Cost:0} materials.",
                null,
                "sim.need_materials",
                SimulationMessage.Args(("amount", definition.Cost)));
        }

        // First the land itself and his own base. Whatever stands on ground he has not seen cannot change these answers.
        if (_map?.BlocksBuildingAt(footprint) == true || footprint.Parts.Any(part => part.IsCircle
            ? !_playableBounds.Contains(part.Center, -part.Radius)
            : part.Points.Any(point => !_playableBounds.Contains(point))))
        {
            return new PlacementValidation(
                false,
                "Blocked by terrain.",
                null,
                "sim.placement.blocked_by_terrain");
        }

        if (Ground?.IsLevelUnder(footprint) == false)
        {
            return new PlacementValidation(
                false,
                "The ground is too steep.",
                null,
                "sim.placement.too_steep");
        }

        if (_map?.AllowsBuildingAt(footprint) == false)
        {
            return new PlacementValidation(
                false,
                "Must be placed in a buildable clearing.",
                null,
                "sim.placement.requires_buildable_clearing");
        }

        if (!IsAdjacentRequirementMet(factionId, definition, footprint))
        {
            var required = _catalog.GetBuilding(definition.RequiresAdjacentBuildingId!);
            return new PlacementValidation(
                false,
                $"{definition.DisplayName} must be built adjacent to {required.DisplayName}.",
                null,
                "sim.placement.requires_adjacent_building",
                SimulationMessage.Args(
                    ("buildingId", definition.Id),
                    ("building", definition.DisplayName),
                    ("requiredBuildingId", required.Id),
                    ("requiredBuilding", required.DisplayName)));
        }

        if (!IsNearEnoughToHub(factionId, definition, footprint))
        {
            return new PlacementValidation(
                false,
                $"{definition.DisplayName} must be built near the Colony Hub.",
                null,
                "sim.placement.too_far_from_hub",
                SimulationMessage.Args(("buildingId", definition.Id), ("building", definition.DisplayName)));
        }

        if (view != PlacementView.PlannedPower && definition.RequiresPower && !WouldBePowered(factionId, definition, footprint))
        {
            return new PlacementValidation(false, "Must be placed inside powered support.", null, "sim.placement.requires_powered_support");
        }

        foreach (var building in _buildings)
        {
            if (building.IsDestroyed || (building.FactionId != factionId && IsHidden(building.Position)))
            {
                continue;
            }

            // The buffer only keeps models from touching; it is not a walkway rule.
            var requiredGap = ToWorldRadius(MathF.Max(building.Definition.PlacementBuffer, definition.PlacementBuffer));
            if (building.Footprint.DistanceTo(footprint) < requiredGap)
            {
                return new PlacementValidation(
                    false,
                    $"Blocked by {building.Definition.DisplayName}.",
                    null,
                    "sim.placement.blocked_by_building",
                    SimulationMessage.Args(("buildingId", building.Definition.Id), ("building", building.Definition.DisplayName)));
            }
        }

        if (IsBuildingFootprintBlockedByEnergyWall(footprint, enemyPlan))
        {
            return new PlacementValidation(
                false,
                "Blocked by energy wall.",
                null,
                "sim.placement.blocked_by_energy_wall");
        }

        if (definition.ProvidesResourceExtraction && targetWell is null)
        {
            return new PlacementValidation(false, "Extractor must be placed on an open resource well.", null, "sim.placement.extractor_requires_well");
        }

        if (!definition.ProvidesResourceExtraction && _resourceWells.Any(other => IsFree(other) && footprint.IsWithin(other.Position, ResourceWellCoreRadius)))
        {
            return new PlacementValidation(false, "Resource wells are reserved for Extractors.", null, "sim.placement.resource_well_reserved");
        }

        if (!CanTroopsReachSite(factionId, footprint, enemyPlan ? GetEnemyKnownGrid() : GetNavigationGrid()))
        {
            return new PlacementValidation(false, "Your troops can't get there.", null, OutOfReachKey);
        }

        if (_units.Any(unit => !unit.IsDestroyed && !IsHidden(unit.Position) && footprint.IsWithin(unit.Position, ToWorldRadius(unit.Definition.SpawnRadius))))
        {
            return new PlacementValidation(false, "sim.placement.blocked_by_unit", null, "sim.placement.blocked_by_unit");
        }

        return new PlacementValidation(true, "Placement legal.", targetWell?.Definition.Id, "sim.placement.legal");
    }

    public PlacementResult TryPlaceBuilding(string buildingId, SimVector2 position)
    {
        return TryPlaceBuildingForFaction(ContentIds.Factions.PlayerExpedition, buildingId, position);
    }

    internal PlacementResult TryPlaceBuildingForFaction(string factionId, string buildingId, SimVector2 requested)
    {
        var availableMaterials = GetMaterialsForFaction(factionId);
        var validation = ValidatePlacementForFaction(factionId, buildingId, requested, availableMaterials, out var position);
        if (!validation.IsLegal)
        {
            return new PlacementResult(false, validation.Reason, null, validation.MessageKey, validation.MessageArgs);
        }

        var definition = _catalog.GetBuilding(buildingId);
        SpendMaterialsForFaction(factionId, definition.Cost);

        var building = new BuildingState(_nextEntityId++, definition, factionId, position, validation.ResourceWellId);
        _buildings.Add(building);

        if (validation.ResourceWellId is not null)
        {
            var well = _resourceWells.First(resourceWell => resourceWell.Definition.Id == validation.ResourceWellId);
            well.ExtractorEntityId = building.EntityId;
        }

        MarkPowerDirty();
        EnsurePowerCurrent();
        RecomputeFog();
        UpdateMissionState();
        _events.Add(new SimulationEvent(
            factionId,
            "sim.event.construction_complete",
            SimulationMessage.Args(("buildingId", definition.Id), ("building", definition.DisplayName))));
        if (factionId == ContentIds.Factions.PlayerExpedition)
        {
            _missionTriggers.RecordPlayerBuildingPlaced(building);
        }

        return new PlacementResult(
            true,
            $"Placed {definition.DisplayName}.",
            building,
            "sim.placement.placed",
            SimulationMessage.Args(("buildingId", definition.Id), ("building", definition.DisplayName)));
    }

    public void Advance(double seconds)
    {
        _advanceClock.Advance(seconds, Step);
    }

    public bool Step()
    {
        if (MissionState.Status != MissionStatus.Active)
        {
            CancelPendingCommands();
            return false;
        }

        _crushContactsThisStep.Clear();
        ApplyPendingCommands();
        if (MissionState.Status != MissionStatus.Active) return false;
        StepIndex++;
        _elapsedSeconds = (float)(StepIndex * TickSeconds);
        const float deltaSeconds = (float)TickSeconds;
        TickPresentationState(deltaSeconds);
        EnsurePowerCurrent();
        TickBarracksUpgrades(deltaSeconds);
        RememberLostGround(); // The enemy looks before it spends.
        _enemyAi.Tick(this);
        _missionTriggers.Tick(this, _elapsedSeconds);
        TickProduction(deltaSeconds);
        // Refresh active path revisions once before movement.
        if (_navigationGrid != null) GetNavigationGrid();
        if (_enemyKnownGrid != null) GetEnemyKnownGrid();
        TickEnemyPressure(deltaSeconds);
        TickBuildingAttacks(deltaSeconds);
        TickStances(deltaSeconds);

        foreach (var extractor in _buildings.Where(building => building.Definition.ProvidesResourceExtraction && building.IsPowered && !building.IsDestroyed))
        {
            if (extractor.ResourceWellId is null)
            {
                continue;
            }

            var well = _resourceWells.FirstOrDefault(resourceWell => resourceWell.Definition.Id == extractor.ResourceWellId);
            if (well is null || well.IsDepleted)
            {
                continue;
            }

            var extracted = well.Definition.ExtractionRate * deltaSeconds;
            if (well.Definition.Depletes)
            {
                extracted = MathF.Min(extracted, well.Remaining);
                well.Remaining -= extracted;
            }

            if (extractor.FactionId == ContentIds.Factions.PrivateMilitary)
            {
                EnemyMaterials += extracted * EnemyDoctrine.IncomeMultiplier;
            }
            else
            {
                Materials += extracted;
            }
        }

        // A casualty may be the last observer of the shooter. Record what was seen before removing that sight.
        if (_knownCommittedEnemyIds.Count > 0 && EnemyDoctrine.Adaptation.Enabled) ObserveAttackCasualty();
        RecomputeFog();
        RevealDestroyedBuildingUnits();
        UpdateEnemyOfficerState();
        UpdateMissionState();
        if (MissionState.Status != MissionStatus.Active) CancelPendingCommands();
        return true;
    }

    public UnitState AddUnit(string unitId, string factionId, SimVector2 position)
    {
        return AddUnit(unitId, factionId, position, false);
    }

    private UnitState AddUnit(string unitId, string factionId, SimVector2 position, bool isColonyHubOccupant)
    {
        var unit = new UnitState(_nextEntityId++, _catalog.GetUnit(unitId), factionId, position);
        unit.IsColonyHubOccupant = isColonyHubOccupant;
        _units.Add(unit);
        _unitsById.Add(unit.EntityId, unit);
        _trafficStep = -1; // The map of who stands where does not know him yet.
        RecomputeFog();
        UpdateMissionState();
        return unit;
    }

    /// <summary>
    /// Once the mission is over nothing steps any more: nobody goes on working, and the last shots and hits fade out.
    /// True as long as there was something to end.
    /// </summary>
    public bool FadeAfterMission(float seconds)
    {
        if (MissionState.Status == MissionStatus.Active) return false;
        if (!_units.Any(unit => unit.ActiveRepair != null || unit.AttackFlashSeconds > 0 || unit.HitFlashSeconds > 0) &&
            !_buildings.Any(building => building.HitFlashSeconds > 0)) return false;
        TickPresentationState(seconds);
        return true;
    }

    private void TickPresentationState(float deltaSeconds)
    {
        foreach (var unit in _units)
        {
            unit.TickPresentation(deltaSeconds);
        }

        foreach (var building in _buildings)
        {
            building.TickPresentation(deltaSeconds);
        }
    }

    public bool DebugDestroyBuilding(SimVector2 position)
    {
        var building = _buildings.FirstOrDefault(candidate => !candidate.IsDestroyed && candidate.Position.DistanceTo(position) < 1.0f);
        building?.ApplyDamage(building.Health + 999.0f, "debug");
        return building is not null;
    }

    public bool DebugKillPlayerCommander()
    {
        var commander = _units.FirstOrDefault(unit =>
            unit.FactionId == ContentIds.Factions.PlayerExpedition &&
            unit.Definition.Id == ContentIds.Units.Commander &&
            !unit.IsDestroyed);
        if (commander is null)
        {
            return false;
        }

        commander.ApplyDamage(commander.Health + 999.0f, "debug");
        UpdateMissionState();
        return MissionState.Status == MissionStatus.Lost;
    }

    public UpgradeResult TryUpgradeBuilding(int buildingEntityId, string upgradeBuildingId)
    {
        return TryUpgradeBuildingForFaction(ContentIds.Factions.PlayerExpedition, buildingEntityId, upgradeBuildingId);
    }

    public UpgradeResult ValidateBuildingUpgrade(int buildingEntityId, string upgradeBuildingId)
    {
        return ValidateBuildingUpgradeForFaction(ContentIds.Factions.PlayerExpedition, buildingEntityId, upgradeBuildingId);
    }

    internal UpgradeResult TryUpgradeBuildingForFaction(string factionId, int buildingEntityId, string upgradeBuildingId)
    {
        var validation = ValidateBuildingUpgradeForFaction(factionId, buildingEntityId, upgradeBuildingId);
        if (!validation.Success || validation.Building is null)
        {
            return validation;
        }

        var upgrade = _catalog.GetBuilding(upgradeBuildingId);
        SpendMaterialsForFaction(factionId, upgrade.Cost);
        validation.Building.UpgradeTo(upgrade);
        MarkPowerDirty();
        EnsurePowerCurrent();
        RecomputeFog();
        UpdateMissionState();
        return new UpgradeResult(
            true,
            $"Upgraded to {upgrade.DisplayName}.",
            validation.Building,
            "sim.upgrade.upgraded",
            SimulationMessage.Args(("buildingId", upgrade.Id), ("building", upgrade.DisplayName)));
    }

    private UpgradeResult ValidateBuildingUpgradeForFaction(string factionId, int buildingEntityId, string upgradeBuildingId)
    {
        EnsurePowerCurrent();
        var building = FindLiveBuilding(buildingEntityId);
        if (building is null || building.FactionId != factionId)
        {
            return new UpgradeResult(false, "Select a live friendly building.", null, "sim.upgrade.select_live_friendly");
        }

        var upgrade = _catalog.GetBuilding(upgradeBuildingId);
        if (upgrade.UpgradeFromBuildingId != building.Definition.Id)
        {
            return new UpgradeResult(
                false,
                $"{building.Definition.DisplayName} cannot upgrade into {upgrade.DisplayName}.",
                null,
                "sim.upgrade.invalid_target",
                SimulationMessage.Args(
                    ("buildingId", building.Definition.Id),
                    ("building", building.Definition.DisplayName),
                    ("upgradeBuildingId", upgrade.Id),
                    ("upgradeBuilding", upgrade.DisplayName)));
        }

        if (upgrade.RequiresPower && !building.IsPowered)
        {
            return new UpgradeResult(
                false,
                $"{building.Definition.DisplayName} is unpowered.",
                null,
                "sim.upgrade.unpowered",
                SimulationMessage.Args(("buildingId", building.Definition.Id), ("building", building.Definition.DisplayName)));
        }

        if (GetMaterialsForFaction(factionId) < upgrade.Cost)
        {
            return new UpgradeResult(false, $"Need {upgrade.Cost:0} materials.", null, "sim.need_materials", SimulationMessage.Args(("amount", upgrade.Cost)));
        }

        return new UpgradeResult(
            true,
            $"Can upgrade to {upgrade.DisplayName}.",
            building,
            "sim.upgrade.can_upgrade",
            SimulationMessage.Args(("buildingId", upgrade.Id), ("building", upgrade.DisplayName)));
    }

    private BuildingState? FindLiveBuilding(int entityId)
    {
        return _buildings.FirstOrDefault(building => building.EntityId == entityId && !building.IsDestroyed);
    }

    internal UnitState? FindLiveUnit(int entityId)
    {
        return _unitsById.TryGetValue(entityId, out var unit) && !unit.IsDestroyed ? unit : null;
    }

    private bool HasPoweredBuilding(string factionId, string buildingId)
    {
        EnsurePowerCurrent();
        return _buildings.Any(building =>
            building.FactionId == factionId &&
            building.Definition.Id == buildingId &&
            building.IsPowered &&
            !building.IsDestroyed);
    }

    internal bool HasLiveBuilding(string factionId, string buildingId)
    {
        return _buildings.Any(building =>
            building.FactionId == factionId &&
            building.Definition.Id == buildingId &&
            !building.IsDestroyed);
    }

    private ResourceWellState? ExploredWellAt(SimVector2 extractorPosition) =>
        _resourceWells
            .Where(well => _enemyFog.IsExplored(well.Position) && !well.IsDepleted)
            .Where(well => well.Position.DistanceTo(extractorPosition) <= ResourceWellCoreRadius + ToWorldRadius(2.0f))
            .MinBy(well => well.Position.DistanceTo(extractorPosition));

    internal bool EnemyCanUseWell(SimVector2 extractorPosition)
    {
        var targetWell = ExploredWellAt(extractorPosition);
        if (targetWell is null)
        {
            return false;
        }

        var liveExtractor = _buildings.FirstOrDefault(building =>
            building.ResourceWellId == targetWell.Definition.Id &&
            !building.IsDestroyed);
        return liveExtractor is null ||
            liveExtractor.FactionId == ContentIds.Factions.PrivateMilitary;
    }

    private ResourceWellState? FindWellUnder(BuildingDefinition definition, BuildingFootprint footprint, bool isFree = false)
    {
        if (!definition.ProvidesResourceExtraction || definition.ExtractorResourceId is null)
        {
            return null;
        }

        return _resourceWells
            .Where(well => well.Definition.ResourceId == definition.ExtractorResourceId)
            .Where(well => !isFree || (!well.IsDepleted && IsResourceWellOpen(well)))
            .Where(well => footprint.IsWithin(well.Position, ResourceWellCoreRadius))
            .OrderBy(well => well.Position.DistanceTo(footprint.Origin))
            .FirstOrDefault();
    }

    private bool IsResourceWellOpen(ResourceWellState well)
    {
        return well.ExtractorEntityId is null ||
            !_buildings.Any(building =>
                building.EntityId == well.ExtractorEntityId.Value &&
                building.ResourceWellId == well.Definition.Id &&
                !building.IsDestroyed);
    }

    private bool IsAdjacentRequirementMet(string factionId, BuildingDefinition definition, BuildingFootprint footprint)
    {
        if (definition.RequiresAdjacentBuildingId is null)
        {
            return true;
        }

        var maxGap = ToWorldRadius(AddonAdjacencyGap);
        return _buildings.Any(building =>
            building.FactionId == factionId &&
            building.Definition.Id == definition.RequiresAdjacentBuildingId &&
            !building.IsDestroyed &&
            building.Footprint.DistanceTo(footprint) <= maxGap);
    }

    // Measured like a power field: from the Hub's center to the nearest part of the new outline.
    private bool IsNearEnoughToHub(string factionId, BuildingDefinition definition, BuildingFootprint footprint)
    {
        return definition.MaxHubDistance <= 0 || _buildings.Any(building =>
            building.FactionId == factionId &&
            building.Definition.Id == ContentIds.Buildings.ColonyHub &&
            !building.IsDestroyed &&
            footprint.IsWithin(building.Position, ToWorldRadius(definition.MaxHubDistance)));
    }

    private float GetMaterialsForFaction(string factionId)
    {
        return factionId == ContentIds.Factions.PrivateMilitary ? EnemyMaterials : Materials;
    }

    private void SpendMaterialsForFaction(string factionId, float amount)
    {
        if (factionId == ContentIds.Factions.PrivateMilitary)
        {
            EnemyMaterials = MathF.Max(0.0f, EnemyMaterials - amount);
            return;
        }

        Materials = MathF.Max(0.0f, Materials - amount);
    }

    private bool WouldBePowered(string factionId, BuildingDefinition definition, BuildingFootprint footprint)
    {
        if (!definition.RequiresPower)
        {
            return true;
        }

        return definition.Id == ContentIds.Buildings.Pylon
            ? IsPylonSupported(factionId, footprint)
            : IsFootprintPowered(factionId, footprint);
    }

    // A building is powered when a power field reaches any part of its outline.
    private bool IsFootprintPowered(string factionId, BuildingFootprint footprint)
    {
        return _buildings.Any(building =>
            building.FactionId == factionId &&
            building.Definition.ProvidesPower &&
            building.IsPowered &&
            IsInsideLocalPowerField(building, footprint));
    }

    private bool IsPylonSupported(string factionId, BuildingFootprint footprint)
    {
        return _buildings.Any(building =>
            building.FactionId == factionId &&
            building.Definition.ProvidesPower &&
            building.IsPowered &&
            CanFeedPylon(building, footprint));
    }

    private static bool IsInsideLocalPowerField(BuildingState building, BuildingFootprint footprint)
    {
        return PowerFieldReaches(building.Definition, building.Position, footprint);
    }

    private void RecomputePower()
    {
        DebugPowerRecomputeCount++;
        foreach (var building in _buildings)
        {
            building.IsPowered = !building.IsDestroyed && !building.Definition.RequiresPower;
        }

        var changed = true;
        while (changed)
        {
            changed = false;

            foreach (var building in _buildings.Where(building => building.Definition.RequiresPower && !building.IsPowered && !building.IsDestroyed))
            {
                var powered = building.Definition.Id == ContentIds.Buildings.Pylon
                    ? IsPylonSupported(building.FactionId, building.Footprint)
                    : IsFootprintPowered(building.FactionId, building.Footprint);

                if (!powered)
                {
                    continue;
                }

                building.IsPowered = true;
                changed = true;
            }
        }

        RecomputePowerLinks();
        RecomputeEnergyWalls();
        _knownDestroyedPowerBuildingIds.Clear();
        foreach (var building in _buildings.Where(building => building.IsDestroyed))
        {
            _knownDestroyedPowerBuildingIds.Add(building.EntityId);
        }
    }

    private void MarkPowerDirty()
    {
        _powerDirty = true;
    }

    private void EnsurePowerCurrent()
    {
        RefreshPowerDirtyFromDestroyedBuildings();
        if (!_powerDirty)
        {
            return;
        }

        RecomputePower();
        _powerDirty = false;
    }

    private void RefreshPowerDirtyFromDestroyedBuildings()
    {
        foreach (var building in _buildings)
        {
            if (building.IsDestroyed && _knownDestroyedPowerBuildingIds.Add(building.EntityId))
            {
                MarkPowerDirty();
            }
        }
    }

    private void RecomputeEnergyWalls()
    {
        _energyWalls.Clear();

        var anchors = _buildings
            .Where(building => building.Definition.WallAnchor && building.IsPowered && !building.IsDestroyed && building.Definition.WallLinkRange > 0)
            .OrderBy(building => building.EntityId)
            .ToArray();

        for (var leftIndex = 0; leftIndex < anchors.Length; leftIndex++)
        {
            var left = anchors[leftIndex];
            for (var rightIndex = leftIndex + 1; rightIndex < anchors.Length; rightIndex++)
            {
                var right = anchors[rightIndex];
                if (left.FactionId != right.FactionId ||
                    !CanLinkWall(left.Definition, left.Position, right.Definition, right.Position))
                {
                    continue;
                }

                _energyWalls.Add(new EnergyWallSegment(left.EntityId, right.EntityId, left.Position, right.Position));
            }
        }
    }

}
