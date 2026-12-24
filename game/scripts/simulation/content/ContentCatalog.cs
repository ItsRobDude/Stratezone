using System.Text.Json;
using Stratezone.Simulation;

namespace Stratezone.Simulation.Content;

public sealed class ContentCatalog
{
    private readonly Dictionary<string, UnitDefinition> _units;
    private readonly Dictionary<string, BuildingDefinition> _buildings;
    private readonly Dictionary<string, BarracksUpgradeDefinition> _barracksUpgrades;
    private readonly Dictionary<string, ResourceWellDefinition> _resourceWells;
    private readonly Dictionary<string, MapDefinition> _maps;
    private readonly Dictionary<string, MissionDefinition> _missions;
    private readonly Dictionary<string, EnemyDoctrineDefinition> _enemyDoctrines;

    private ContentCatalog(
        Dictionary<string, UnitDefinition> units,
        Dictionary<string, BuildingDefinition> buildings,
        Dictionary<string, BarracksUpgradeDefinition> barracksUpgrades,
        Dictionary<string, ResourceWellDefinition> resourceWells,
        Dictionary<string, MapDefinition> maps,
        Dictionary<string, MissionDefinition> missions,
        Dictionary<string, EnemyDoctrineDefinition> enemyDoctrines,
        CombatRulesDefinition combatRules,
        ElevationRulesDefinition elevationRules)
    {
        _units = units;
        _buildings = buildings;
        _barracksUpgrades = barracksUpgrades;
        _resourceWells = resourceWells;
        _maps = maps;
        _missions = missions;
        _enemyDoctrines = enemyDoctrines;
        CombatRules = combatRules;
        ElevationRules = elevationRules;
    }

    public IReadOnlyDictionary<string, UnitDefinition> Units => _units;
    public IReadOnlyDictionary<string, BuildingDefinition> Buildings => _buildings;
    public IReadOnlyDictionary<string, BarracksUpgradeDefinition> BarracksUpgrades => _barracksUpgrades;
    public IReadOnlyDictionary<string, ResourceWellDefinition> ResourceWells => _resourceWells;
    public IReadOnlyDictionary<string, MapDefinition> Maps => _maps;
    public IReadOnlyDictionary<string, MissionDefinition> Missions => _missions;
    public CombatRulesDefinition CombatRules { get; }
    public ElevationRulesDefinition ElevationRules { get; }

    public UnitDefinition GetUnit(string id)
    {
        return _units.TryGetValue(id, out var unit)
            ? unit
            : throw new KeyNotFoundException($"Unknown unit id '{id}'.");
    }

    public BuildingDefinition GetBuilding(string id)
    {
        return _buildings.TryGetValue(id, out var building)
            ? building
            : throw new KeyNotFoundException($"Unknown building id '{id}'.");
    }

    public BarracksUpgradeDefinition GetBarracksUpgrade(string id)
    {
        return _barracksUpgrades.TryGetValue(id, out var upgrade)
            ? upgrade
            : throw new KeyNotFoundException($"Unknown Barracks upgrade id '{id}'.");
    }

    public ResourceWellDefinition GetResourceWell(string id)
    {
        return _resourceWells.TryGetValue(id, out var well)
            ? well
            : throw new KeyNotFoundException($"Unknown resource well id '{id}'.");
    }

    public MapDefinition GetMap(string id)
    {
        return _maps.TryGetValue(id, out var map)
            ? map
            : throw new KeyNotFoundException($"Unknown map id '{id}'.");
    }

    public MissionDefinition GetMission(string id)
    {
        return _missions.TryGetValue(id, out var mission)
            ? mission
            : throw new KeyNotFoundException($"Unknown mission id '{id}'.");
    }

    public EnemyDoctrineDefinition GetEnemyDoctrine(string id)
    {
        return _enemyDoctrines.TryGetValue(id, out var doctrine)
            ? doctrine
            : throw new KeyNotFoundException($"Unknown enemy doctrine id '{id}'.");
    }

    public static ContentCatalog LoadFromGameData(string gameRoot)
    {
        return LoadFromGameData(new FileSystemGameDataReader(gameRoot));
    }

    public static ContentCatalog LoadFromGameData(IGameDataReader reader)
    {
        var units = LoadUnits(reader, "data/units/units.json");
        var buildings = LoadBuildings(reader, "data/buildings/buildings.json");
        var barracksUpgrades = LoadBarracksUpgrades(reader, "data/upgrades/barracks_upgrades.json");
        var resourceWells = LoadResourceWells(reader, "data/resources/resource_wells.json");
        var maps = LoadMaps(reader, "data/maps/maps.json");
        var doctrineRecords = EnemyDoctrineDefinition.LoadRecords(reader, "data/ai/enemy_doctrines.json");
        var missions = LoadMissions(reader, "data/missions", doctrineRecords);
        var enemyDoctrines = doctrineRecords.ToDictionary(
            entry => entry.Key,
            entry => EnemyDoctrineDefinition.Read(entry.Value),
            StringComparer.Ordinal);
        var combatRules = CombatRulesDefinition.Load(reader, "data/combat/combat_rules.json");
        var elevationRules = ElevationRulesDefinition.Load(reader, "data/maps/elevation_rules.json");
        return new ContentCatalog(units, buildings, barracksUpgrades, resourceWells, maps, missions, enemyDoctrines, combatRules, elevationRules);
    }

    private static Dictionary<string, UnitDefinition> LoadUnits(IGameDataReader reader, string path)
    {
        using var document = JsonDocument.Parse(reader.ReadAllText(path));
        var records = document.RootElement.GetProperty("records");
        var units = new Dictionary<string, UnitDefinition>(StringComparer.Ordinal);

        foreach (var record in records.EnumerateArray())
        {
            var unit = new UnitDefinition(
                record.GetProperty("id").GetString() ?? string.Empty,
                record.GetProperty("display_name").GetString() ?? string.Empty,
                record.GetProperty("role").GetString() ?? string.Empty,
                record.GetProperty("cost").GetInt32(),
                record.GetProperty("train_time_seconds").GetSingle(),
                LoadResistances(record),
                record.GetProperty("movement_speed").GetSingle(),
                record.GetProperty("sight_range").GetSingle(),
                record.GetProperty("collision_radius").GetSingle(),
                GetOptionalTrainRequirement(record, "allowed_by_building_id"),
                GetOptionalTrainRequirement(record, "required_addon_building_id"),
                GetOptionalTrainRequirement(record, "required_barracks_upgrade_id"),
                GetOptionalTrainRequirement(record, "spawn_building_id"),
                record.GetProperty("health").GetInt32(),
                record.GetProperty("attack_damage").GetSingle(),
                record.GetProperty("attack_range").GetSingle(),
                record.GetProperty("attack_cooldown").GetSingle(),
                record.GetProperty("damage_type").GetString() ?? "none",
                record.GetProperty("area_radius").GetSingle(),
                record.GetProperty("friendly_fire").GetBoolean(),
                LoadStringArray(record, "target_filters"),
                record.GetProperty("can_attack").GetBoolean(),
                record.GetProperty("can_construct").GetBoolean(),
                record.GetProperty("can_repair").GetBoolean(),
                record.GetProperty("can_run_over_infantry").GetBoolean(),
                GetOptionalFloat(record, "run_over_damage"),
                GetOptionalString(record, "run_over_damage_type") ?? "crush",
                LoadStringArray(record, "tags"),
                record.TryGetProperty("spawn_radius", out var radius) ? radius.GetSingle() : record.GetProperty("collision_radius").GetSingle(),
                record.TryGetProperty("can_kneel", out var canKneel) && canKneel.GetBoolean()
            );

            units.Add(unit.Id, unit);
        }

        return units;
    }

    private static Dictionary<string, BuildingDefinition> LoadBuildings(IGameDataReader reader, string path)
    {
        using var document = JsonDocument.Parse(reader.ReadAllText(path));
        var records = document.RootElement.GetProperty("records");
        var buildings = new Dictionary<string, BuildingDefinition>(StringComparer.Ordinal);

        foreach (var record in records.EnumerateArray())
        {
            var building = new BuildingDefinition(
                record.GetProperty("id").GetString() ?? string.Empty,
                record.GetProperty("display_name").GetString() ?? string.Empty,
                record.GetProperty("role").GetString() ?? string.Empty,
                record.GetProperty("cost").GetInt32(),
                record.GetProperty("health").GetInt32(),
                LoadResistances(record),
                LoadFootprint(record),
                record.GetProperty("placement_buffer").GetSingle(),
                record.GetProperty("provides_spawn_location").GetBoolean() ? LoadVector(record.GetProperty("exit_point")) : null,
                record.GetProperty("requires_power").GetBoolean(),
                record.GetProperty("provides_power").GetBoolean(),
                record.GetProperty("power_radius").GetSingle(),
                GetOptionalFloat(record, "max_hub_distance"),
                record.GetProperty("pylon_link_range").GetSingle(),
                record.GetProperty("provides_resource_extraction").GetBoolean(),
                GetOptionalString(record, "extractor_resource_id"),
                GetOptionalString(record, "requires_adjacent_building_id"),
                LoadStringArray(record, "training_unlock_unit_ids"),
                record.GetProperty("wall_anchor").GetBoolean(),
                GetOptionalFloat(record, "wall_link_range"),
                record.GetProperty("attack_damage").GetSingle(),
                record.GetProperty("attack_range").GetSingle(),
                record.GetProperty("attack_cooldown").GetSingle(),
                record.GetProperty("damage_type").GetString() ?? "none",
                record.GetProperty("area_radius").GetSingle(),
                record.GetProperty("friendly_fire").GetBoolean(),
                LoadStringArray(record, "target_filters"),
                GetOptionalString(record, "upgrade_from_building_id"),
                GetOptionalBool(record, "upgrade_preserves_wall_anchor"),
                GetOptionalFloat(record, "sight_range"),
                LoadDestroyedReveal(record),
                LoadStringArray(record, "tags")
            );

            buildings.Add(building.Id, building);
        }

        return buildings;
    }

    private static Dictionary<string, BarracksUpgradeDefinition> LoadBarracksUpgrades(IGameDataReader reader, string path)
    {
        using var document = JsonDocument.Parse(reader.ReadAllText(path));
        var records = document.RootElement.GetProperty("records");
        var upgrades = new Dictionary<string, BarracksUpgradeDefinition>(StringComparer.Ordinal);

        foreach (var record in records.EnumerateArray())
        {
            var upgrade = new BarracksUpgradeDefinition(
                record.GetProperty("id").GetString() ?? string.Empty,
                record.GetProperty("display_name").GetString() ?? string.Empty,
                record.GetProperty("cost").GetInt32(),
                record.GetProperty("duration_seconds").GetSingle(),
                record.GetProperty("required_grunt_count").GetInt32(),
                record.GetProperty("required_grunt_range").GetSingle(),
                record.GetProperty("requires_powered_barracks").GetBoolean(),
                record.GetProperty("requires_colony_hub").GetBoolean(),
                LoadStringArray(record, "unlock_unit_ids"),
                LoadStringArray(record, "tags"));

            upgrades.Add(upgrade.Id, upgrade);
        }

        return upgrades;
    }

    private static Dictionary<string, ResourceWellDefinition> LoadResourceWells(IGameDataReader reader, string path)
    {
        using var document = JsonDocument.Parse(reader.ReadAllText(path));
        var records = document.RootElement.GetProperty("records");
        var wells = new Dictionary<string, ResourceWellDefinition>(StringComparer.Ordinal);

        foreach (var record in records.EnumerateArray())
        {
            var well = new ResourceWellDefinition(
                record.GetProperty("id").GetString() ?? string.Empty,
                record.GetProperty("resource_id").GetString() ?? string.Empty,
                record.GetProperty("capacity").GetSingle(),
                record.GetProperty("extraction_rate").GetSingle(),
                record.GetProperty("depletes").GetBoolean()
            );

            wells.Add(well.Id, well);
        }

        return wells;
    }

    private static Dictionary<string, MissionDefinition> LoadMissions(
        IGameDataReader reader, string missionsPath, IReadOnlyDictionary<string, JsonElement> doctrineRecords)
    {
        var missions = new Dictionary<string, MissionDefinition>(StringComparer.Ordinal);
        foreach (var path in reader.EnumerateFiles(missionsPath, "*.json"))
        {
            LoadMissionFile(reader, path, missions, doctrineRecords);
        }

        return missions;
    }

    private static Dictionary<string, MapDefinition> LoadMaps(IGameDataReader reader, string path)
    {
        using var document = JsonDocument.Parse(reader.ReadAllText(path));
        var records = document.RootElement.GetProperty("records");
        var maps = new Dictionary<string, MapDefinition>(StringComparer.Ordinal);

        foreach (var record in records.EnumerateArray())
        {
            var map = new MapDefinition(
                record.GetProperty("id").GetString() ?? string.Empty,
                record.GetProperty("display_name").GetString() ?? string.Empty,
                record.GetProperty("biome").GetString() ?? string.Empty,
                record.GetProperty("target_size").GetString() ?? string.Empty,
                record.TryGetProperty("requires_buildable_regions", out var requiresBuildableRegions) && requiresBuildableRegions.GetBoolean(),
                LoadStringArray(record, "required_features"),
                LoadMapRegions(record),
                LoadMapObjects(record),
                LoadStringArray(record, "tags"),
                LoadPlayableBounds(record))
            {
                HeightShapes = HeightShapeDefinition.LoadAll(record),
                Roads = MapRoadDefinition.LoadAll(record)
            };

            maps.Add(map.Id, map);
        }

        return maps;
    }

    private static PlayableBounds LoadPlayableBounds(JsonElement record)
    {
        if (!record.TryGetProperty("playable_bounds", out var bounds) || bounds.ValueKind != JsonValueKind.Object)
        {
            return PlayableBounds.Default;
        }

        return new PlayableBounds(
            bounds.GetProperty("min_x").GetSingle(),
            bounds.GetProperty("max_x").GetSingle(),
            bounds.GetProperty("min_y").GetSingle(),
            bounds.GetProperty("max_y").GetSingle());
    }

    private static IReadOnlyList<MapObjectDefinition> LoadMapObjects(JsonElement record)
    {
        if (!record.TryGetProperty("map_objects", out var objects) || objects.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        return objects.EnumerateArray()
            .Select(item => new MapObjectDefinition(
                item.GetProperty("id").GetString() ?? string.Empty,
                item.GetProperty("object_type").GetString() ?? string.Empty,
                item.GetProperty("shape").GetString() ?? string.Empty,
                LoadVector(item.GetProperty("center")),
                item.TryGetProperty("size", out var size) ? LoadVector(size) : new SimVector2(0, 0),
                GetOptionalFloat(item, "radius"),
                item.TryGetProperty("max_health", out var maxHealth) ? maxHealth.GetSingle() : 0.0f,
                !item.TryGetProperty("starts_intact", out var startsIntact) || startsIntact.GetBoolean(),
                !item.TryGetProperty("blocks_movement_when_broken", out var blocksWhenBroken) || blocksWhenBroken.GetBoolean(),
                LoadStringArray(item, "tags")))
            .Where(item => item.Id.Length > 0)
            .ToArray();
    }

    private static IReadOnlyList<MapRegionDefinition> LoadMapRegions(JsonElement record)
    {
        if (!record.TryGetProperty("terrain_regions", out var regions) || regions.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        return regions.EnumerateArray()
            .Select(region => new MapRegionDefinition(
                region.GetProperty("id").GetString() ?? string.Empty,
                region.GetProperty("region_type").GetString() ?? string.Empty,
                region.GetProperty("shape").GetString() ?? string.Empty,
                LoadVector(region.GetProperty("center")),
                region.TryGetProperty("size", out var size) ? LoadVector(size) : new SimVector2(0, 0),
                GetOptionalFloat(region, "radius"),
                region.TryGetProperty("blocks_movement", out var blocksMovement) && blocksMovement.GetBoolean(),
                region.TryGetProperty("blocks_building", out var blocksBuilding) && blocksBuilding.GetBoolean(),
                region.TryGetProperty("allows_building", out var allowsBuilding) && allowsBuilding.GetBoolean(),
                LoadStringArray(region, "tags"),
                GetOptionalFloat(region, "cover"))
            {
                Outline = LoadOutline(region)
            })
            .Where(region => region.Id.Length > 0)
            .ToArray();
    }

    // Points count from the region's center, so moving the center moves all of it.
    private static MapPolygon? LoadOutline(JsonElement region)
    {
        if (!region.TryGetProperty("points", out var points)) return null;
        var rings = new List<JsonElement> { points };
        if (region.TryGetProperty("holes", out var holes)) rings.AddRange(holes.EnumerateArray());
        return new MapPolygon(rings.Select(ring => ring.EnumerateArray().Select(LoadVector).ToArray()))
            .MovedBy(LoadVector(region.GetProperty("center")));
    }

    private static void LoadMissionFile(
        IGameDataReader reader,
        string path,
        Dictionary<string, MissionDefinition> missions,
        IReadOnlyDictionary<string, JsonElement> doctrineRecords)
    {
        using var document = JsonDocument.Parse(reader.ReadAllText(path));
        var records = document.RootElement.GetProperty("records");

        foreach (var record in records.EnumerateArray())
        {
            var id = record.GetProperty("id").GetString() ?? string.Empty;
            if (!IsPlayableMissionRecord(id, record))
            {
                continue;
            }

            var startingResources = new Dictionary<string, int>(StringComparer.Ordinal);
            var enemyStartingResources = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var resource in record.GetProperty("starting_resources").EnumerateArray())
            {
                var factionId = resource.GetProperty("faction_id").GetString() ?? string.Empty;
                var resourceId = resource.GetProperty("resource_id").GetString() ?? string.Empty;
                var amount = resource.GetProperty("amount").GetInt32();

                if (factionId == ContentIds.Factions.PlayerExpedition)
                {
                    startingResources[resourceId] = amount;
                }
                else if (factionId == ContentIds.Factions.PrivateMilitary)
                {
                    enemyStartingResources[resourceId] = amount;
                }
            }

            var wellIds = record.GetProperty("resource_wells")
                .EnumerateArray()
                .Select(well => well.GetString() ?? string.Empty)
                .Where(id => id.Length > 0)
                .ToArray();
            var markers = LoadMissionMarkers(record);
            var startingEntities = LoadMissionStartingEntities(record);
            var wellPlacements = LoadMissionResourceWellPlacements(record);
            var availableUnitIds = LoadStringArray(record, "available_unit_ids");
            var availableBuildingIds = LoadStringArray(record, "available_building_ids");
            var objectiveIds = LoadStringArray(record, "objectives");
            var failureConditionIds = LoadStringArray(record, "failure_conditions");
            var presentation = LoadMissionPresentation(record);
            var missionTriggers = LoadMissionTriggers(record);
            var mapObjectOverrides = LoadMissionMapObjectOverrides(record);
            var enemyAiProfile = LoadEnemyAiProfile(record, doctrineRecords);

            var mission = new MissionDefinition(
                id,
                record.GetProperty("display_name").GetString() ?? string.Empty,
                record.GetProperty("map_id").GetString() ?? string.Empty,
                GetOptionalString(record, "start_pattern") ?? "deployed_base",
                startingResources,
                enemyStartingResources,
                wellIds,
                markers,
                startingEntities,
                wellPlacements,
                availableUnitIds,
                availableBuildingIds,
                objectiveIds,
                failureConditionIds,
                presentation,
                missionTriggers,
                mapObjectOverrides,
                enemyAiProfile
            );

            missions.Add(mission.Id, mission);
        }
    }

    private static bool IsPlayableMissionRecord(string id, JsonElement record)
    {
        return id.StartsWith("mission_", StringComparison.Ordinal) &&
            record.TryGetProperty("starting_resources", out _) &&
            record.TryGetProperty("resource_wells", out _) &&
            record.TryGetProperty("available_unit_ids", out _) &&
            record.TryGetProperty("available_building_ids", out _);
    }

    private static IReadOnlyList<MissionMarkerDefinition> LoadMissionMarkers(JsonElement record)
    {
        if (!record.TryGetProperty("mission_markers", out var markers) || markers.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        return markers.EnumerateArray()
            .Select(marker => new MissionMarkerDefinition(
                marker.GetProperty("id").GetString() ?? string.Empty,
                LoadVector(marker.GetProperty("position")),
                LoadStringArray(marker, "tags")))
            .Where(marker => marker.Id.Length > 0)
            .ToArray();
    }

    private static IReadOnlyList<MissionStartingEntityDefinition> LoadMissionStartingEntities(JsonElement record)
    {
        if (!record.TryGetProperty("starting_entities", out var entities) || entities.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        return entities.EnumerateArray()
            .Select(entity => new MissionStartingEntityDefinition(
                entity.GetProperty("content_id").GetString() ?? string.Empty,
                entity.GetProperty("faction_id").GetString() ?? string.Empty,
                entity.GetProperty("marker").GetString() ?? string.Empty,
                entity.TryGetProperty("offset", out var offset) ? LoadVector(offset) : new SimVector2(0, 0)))
            .Where(entity => entity.ContentId.Length > 0 && entity.FactionId.Length > 0 && entity.MarkerId.Length > 0)
            .ToArray();
    }

    private static IReadOnlyList<MissionResourceWellPlacementDefinition> LoadMissionResourceWellPlacements(JsonElement record)
    {
        if (!record.TryGetProperty("resource_well_placements", out var placements) || placements.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        return placements.EnumerateArray()
            .Select(placement => new MissionResourceWellPlacementDefinition(
                placement.GetProperty("well_id").GetString() ?? string.Empty,
                placement.GetProperty("marker").GetString() ?? string.Empty,
                placement.TryGetProperty("offset", out var offset) ? LoadVector(offset) : new SimVector2(0, 0)))
            .Where(placement => placement.WellId.Length > 0 && placement.MarkerId.Length > 0)
            .ToArray();
    }

    private static MissionPresentationDefinition LoadMissionPresentation(JsonElement record)
    {
        if (!record.TryGetProperty("presentation", out var presentation) || presentation.ValueKind != JsonValueKind.Object)
        {
            return new MissionPresentationDefinition(
                string.Empty,
                string.Empty,
                string.Empty,
                string.Empty,
                string.Empty,
                string.Empty,
                string.Empty,
                []);
        }

        return new MissionPresentationDefinition(
            GetOptionalString(presentation, "briefing_title_key") ?? string.Empty,
            GetOptionalString(presentation, "briefing_body_key") ?? string.Empty,
            GetOptionalString(presentation, "start_objective_key") ?? string.Empty,
            GetOptionalString(presentation, "success_key") ?? string.Empty,
            GetOptionalString(presentation, "failure_key") ?? string.Empty,
            GetOptionalString(presentation, "retry_hint_key") ?? string.Empty,
            GetOptionalString(presentation, "tactical_note_key") ?? string.Empty,
            LoadMissionMapCallouts(presentation));
    }

    private static IReadOnlyList<MissionMapCalloutDefinition> LoadMissionMapCallouts(JsonElement presentation)
    {
        if (!presentation.TryGetProperty("map_callouts", out var callouts) || callouts.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        return callouts.EnumerateArray()
            .Select(callout => new MissionMapCalloutDefinition(
                callout.GetProperty("marker").GetString() ?? string.Empty,
                callout.GetProperty("text_key").GetString() ?? string.Empty))
            .Where(callout => callout.MarkerId.Length > 0 && callout.TextKey.Length > 0)
            .ToArray();
    }

    private static IReadOnlyList<MissionTriggerDefinition> LoadMissionTriggers(JsonElement record)
    {
        if (!record.TryGetProperty("mission_triggers", out var triggers) || triggers.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        return triggers.EnumerateArray()
            .Select(trigger => new MissionTriggerDefinition(
                trigger.GetProperty("id").GetString() ?? string.Empty,
                LoadStringArray(trigger, "watched_player_building_ids"),
                GetOptionalFloat(trigger, "min_elapsed_seconds"),
                GetOptionalFloat(trigger, "coalesce_window_seconds"),
                GetOptionalFloat(trigger, "cooldown_seconds"),
                trigger.TryGetProperty("max_fire_count", out var maxFireCount) ? maxFireCount.GetInt32() : 1,
                trigger.TryGetProperty("enemy_attack_group_size", out var enemyAttackGroupSize) ? enemyAttackGroupSize.GetInt32() : 1))
            .Where(trigger => trigger.Id.Length > 0 && trigger.WatchedPlayerBuildingIds.Count > 0)
            .ToArray();
    }

    private static IReadOnlyList<MissionMapObjectOverrideDefinition> LoadMissionMapObjectOverrides(JsonElement record)
    {
        if (!record.TryGetProperty("mission_object_overrides", out var overrides) || overrides.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        return overrides.EnumerateArray()
            .Select(item => new MissionMapObjectOverrideDefinition(
                item.GetProperty("object_id").GetString() ?? string.Empty,
                Math.Clamp(GetOptionalFloat(item, "starting_health_percent"), 0.0f, 1.0f)))
            .Where(item => item.ObjectId.Length > 0)
            .ToArray();
    }

    private static EnemyAiProfileDefinition LoadEnemyAiProfile(
        JsonElement record, IReadOnlyDictionary<string, JsonElement> doctrineRecords)
    {
        if (!record.TryGetProperty("enemy_ai_profile", out var profile) || profile.ValueKind != JsonValueKind.Object)
        {
            return EnemyAiProfileDefinition.Default;
        }

        return new EnemyAiProfileDefinition(
            profile.GetProperty("id").GetString() ?? EnemyAiProfileDefinition.Default.Id,
            GetOptionalFloat(profile, "first_rebuild_delay_seconds"),
            GetOptionalFloat(profile, "first_central_well_rebuild_delay_seconds"),
            GetOptionalFloat(profile, "first_attack_delay_seconds"),
            GetOptionalFloat(profile, "first_patrol_delay_seconds"),
            GetOptionalFloat(profile, "patrol_interval_seconds"),
            GetOptionalFloat(profile, "rebuild_cooldown_seconds"),
            GetOptionalFloat(profile, "production_cooldown_seconds"),
            profile.TryGetProperty("attack_group_sizes", out var attackGroupSizes)
                ? attackGroupSizes.EnumerateArray().Select(size => size.GetInt32()).ToArray()
                : EnemyAiProfileDefinition.Default.AttackGroupSizes,
            profile.TryGetProperty("patrol_group_size", out var patrolGroupSize) ? patrolGroupSize.GetInt32() : 1,
            profile.TryGetProperty("max_patrol_dispatches", out var maxPatrolDispatches) ? maxPatrolDispatches.GetInt32() : 0,
            GetOptionalFloat(profile, "central_well_interest"),
            GetOptionalFloat(profile, "central_well_rebuild_cooldown_seconds"),
            GetOptionalInt(profile, "max_central_well_rebuilds", int.MaxValue),
            profile.TryGetProperty("pressure_slowdown_multiplier", out var slowdown) ? slowdown.GetSingle() : 1.0f,
            profile.TryGetProperty("train_time_multiplier", out var trainTime) ? trainTime.GetSingle() : RtsSimulation.EnemyTrainTimeMultiplier,
            GetOptionalString(profile, "hub_marker") ?? EnemyAiProfileDefinition.Default.HubMarkerId,
            GetOptionalString(profile, "extractor_marker") ?? EnemyAiProfileDefinition.Default.ExtractorMarkerId,
            GetOptionalString(profile, "rally_marker") ?? EnemyAiProfileDefinition.Default.RallyMarkerId,
            LoadStringArray(profile, "patrol_markers"),
            GetOptionalString(profile, "central_island_attack_via_bridge_id") ?? string.Empty,
            GetOptionalInt(profile, "random_seed", EnemyAiProfileDefinition.Default.RandomSeed),
            LoadStringArray(profile, "wall_guard_markers"),
            GetOptionalFloat(profile, "wall_guard_min_materials"),
            LoadEnemyRebuildSites(profile),
            EnemyDoctrineDefinition.Read(
                doctrineRecords[GetOptionalString(profile, "doctrine_id") ?? EnemyDoctrineDefinition.BasicId],
                profile.TryGetProperty("doctrine_overrides", out var overrides) ? overrides : null),
            GetOptionalBool(profile, "expand_after_home_well_depletion"));
    }

    private static IReadOnlyList<EnemyRebuildSiteDefinition> LoadEnemyRebuildSites(JsonElement profile)
    {
        if (!profile.TryGetProperty("rebuild_sites", out var sites)) return [];
        return sites.EnumerateArray()
            .Select(site => new EnemyRebuildSiteDefinition(
                site.GetProperty("building_id").GetString()!,
                site.GetProperty("marker").GetString()!,
                GetOptionalBool(site, "only_for_well")))
            .ToArray();
    }

    private static DestroyedRevealDefinition? LoadDestroyedReveal(JsonElement record)
    {
        if (!record.TryGetProperty("destroyed_reveal", out var reveal) ||
            reveal.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        return new DestroyedRevealDefinition(
            reveal.GetProperty("unit_id").GetString() ?? string.Empty,
            reveal.TryGetProperty("count", out var count) ? count.GetInt32() : 0,
            reveal.TryGetProperty("occupant", out var occupant) && occupant.GetBoolean());
    }

    private static FootprintDefinition LoadFootprint(JsonElement record)
    {
        var id = record.GetProperty("id").GetString();
        var parts = new List<FootprintPartDefinition>();
        foreach (var part in record.GetProperty("footprint").EnumerateArray())
        {
            var shape = part.GetProperty("shape").GetString();
            parts.Add(shape switch
            {
                "rect" => FootprintPartDefinition.Rect(LoadVector(part.GetProperty("center")), LoadVector(part.GetProperty("size"))),
                "circle" => FootprintPartDefinition.Circle(LoadVector(part.GetProperty("center")), part.GetProperty("radius").GetSingle()),
                "polygon" => FootprintPartDefinition.Polygon(part.GetProperty("points").EnumerateArray().Select(LoadVector).ToArray()),
                _ => throw new InvalidDataException($"Building '{id}' has unknown footprint shape '{shape}'.")
            });
        }

        return new FootprintDefinition(parts);
    }

    internal static SimVector2 LoadVector(JsonElement record)
    {
        return new SimVector2(
            record.GetProperty("x").GetSingle(),
            record.GetProperty("y").GetSingle());
    }

    private static string? GetOptionalString(JsonElement record, string propertyName)
    {
        if (!record.TryGetProperty(propertyName, out var value) || value.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        return value.GetString();
    }

    private static string? GetOptionalTrainRequirement(JsonElement record, string propertyName)
    {
        if (!record.TryGetProperty("train_requirements", out var requirements) ||
            requirements.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        return GetOptionalString(requirements, propertyName);
    }

    private static float GetOptionalFloat(JsonElement record, string propertyName)
    {
        return record.TryGetProperty(propertyName, out var value) && value.ValueKind == JsonValueKind.Number
            ? value.GetSingle()
            : 0.0f;
    }

    private static int GetOptionalInt(JsonElement record, string propertyName, int fallback)
    {
        return record.TryGetProperty(propertyName, out var value) && value.ValueKind == JsonValueKind.Number
            ? value.GetInt32()
            : fallback;
    }

    private static bool GetOptionalBool(JsonElement record, string propertyName)
    {
        return record.TryGetProperty(propertyName, out var value) &&
            value.ValueKind == JsonValueKind.True;
    }

    private static IReadOnlyList<string> LoadStringArray(JsonElement record, string propertyName)
    {
        if (!record.TryGetProperty(propertyName, out var value) || value.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        return value.EnumerateArray()
            .Select(item => item.GetString() ?? string.Empty)
            .Where(item => item.Length > 0)
            .ToArray();
    }

    private static IReadOnlyDictionary<string, float> LoadResistances(JsonElement record)
    {
        var resistances = new Dictionary<string, float>(StringComparer.Ordinal);
        foreach (var resistance in record.GetProperty("damage_resistances").EnumerateObject())
        {
            resistances[resistance.Name] = resistance.Value.GetSingle();
        }

        return resistances;
    }
}
