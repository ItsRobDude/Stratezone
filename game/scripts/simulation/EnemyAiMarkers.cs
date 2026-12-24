using Stratezone.Simulation.Content;

namespace Stratezone.Simulation;

// A building the enemy keeps standing. Sites are listed in the order they are paid for.
public sealed record EnemyBuildSite(string BuildingId, SimVector2 Position, bool OnlyForWell = false);

public sealed record EnemyAiMarkers(
    SimVector2 HubPosition,
    SimVector2 ExtractorPosition,
    SimVector2 RallyPosition,
    IReadOnlyList<EnemyBuildSite> RebuildSites,
    IReadOnlyList<SimVector2> PatrolPositions,
    IReadOnlyList<SimVector2> WallGuardPositions,
    IReadOnlyDictionary<string, SimVector2> FocusPositions
)
{
    public IReadOnlyList<SimVector2> HomeWells { get; init; } = [];
    public bool CanBuildPylons { get; init; } = true;

    // For tests that build a bare simulation. Mission data never falls back to these sites.
    public static EnemyAiMarkers FirstLanding { get; } = new(
        new SimVector2(700, 140),
        new SimVector2(390, 30),
        new SimVector2(300, 80),
        [
            new(ContentIds.Buildings.PowerPlant, new SimVector2(500, -220)),
            new(ContentIds.Buildings.Barracks, new SimVector2(650, -90)),
            new(ContentIds.Buildings.Pylon, new SimVector2(300, -190)),
            new(ContentIds.Buildings.Pylon, new SimVector2(220, 30), OnlyForWell: true),
            new(ContentIds.Buildings.ExtractorRefinery, new SimVector2(390, 30)),
            new(ContentIds.Buildings.DefenseTower, new SimVector2(110, -45))
        ],
        [],
        [],
        new Dictionary<string, SimVector2>());

    public SimVector2 SiteOf(string buildingId, int index = 0) =>
        RebuildSites.Where(site => site.BuildingId == buildingId).ElementAt(index).Position;

    public static EnemyAiMarkers FromMission(MissionDefinition mission, ContentCatalog catalog)
    {
        var markers = mission.Markers.ToDictionary(marker => marker.Id, marker => marker.Position, StringComparer.Ordinal);
        var profile = mission.EnemyAiProfile;
        if (ReferenceEquals(profile, EnemyAiProfileDefinition.Default))
        {
            if (mission.StartingEntities.Any(entity => entity.FactionId == ContentIds.Factions.PrivateMilitary))
                throw new InvalidDataException($"{mission.Id}: there are enemies on the map, so it needs an enemy_ai_profile.");
            return FirstLanding; // Nobody uses these.
        }

        SimVector2 At(string id) => markers.TryGetValue(id, out var position)
            ? position
            : throw new InvalidDataException($"{mission.Id}: the enemy uses marker '{id}', which the mission does not have.");
        SimVector2[] Positions(IEnumerable<string> ids) => ids.Select(At).ToArray();
        var rally = At(profile.RallyMarkerId);
        var hub = At(profile.HubMarkerId);
        var extractor = At(profile.ExtractorMarkerId);
        var focus = (profile.Doctrine?.AttackFocus ?? []).Distinct(StringComparer.Ordinal).ToArray();
        foreach (var entry in focus)
        {
            if (!markers.ContainsKey(entry) && !catalog.Buildings.ContainsKey(entry) && !catalog.Units.ContainsKey(entry) &&
                entry is not (EnemyDoctrineDefinition.AnyKnownBuilding or EnemyDoctrineDefinition.AnyKnownUnit))
            {
                throw new InvalidDataException($"{mission.Id}: the enemy is sent after '{entry}', which is no building, unit or marker of this mission.");
            }
        }

        return new EnemyAiMarkers(
            hub,
            extractor,
            rally,
            RebuildSitesFor(mission, markers, At, hub, extractor),
            Positions(profile.PatrolMarkerIds),
            Positions(profile.WallGuardMarkerIds),
            focus.Where(markers.ContainsKey).ToDictionary(id => id, id => markers[id], StringComparer.Ordinal))
        {
            CanBuildPylons = mission.AvailableBuildingIds.Contains(ContentIds.Buildings.Pylon),
            HomeWells = mission.StartingEntities
                .Where(entity => entity.FactionId == ContentIds.Factions.PrivateMilitary &&
                    entity.ContentId == ContentIds.Buildings.ExtractorRefinery)
                .Select(entity => At(entity.MarkerId) + entity.Offset)
                .Where(position => position != extractor)
                .ToArray()
        };
    }

    private static IReadOnlyList<EnemyBuildSite> RebuildSitesFor(
        MissionDefinition mission, IReadOnlyDictionary<string, SimVector2> markers, Func<string, SimVector2> at, SimVector2 hub, SimVector2 extractor)
    {
        var profile = mission.EnemyAiProfile;
        if (profile.RebuildSites.Count > 0)
        {
            return profile.RebuildSites
                .Select(site => new EnemyBuildSite(site.BuildingId, at(site.MarkerId), site.OnlyForWell))
                .ToArray();
        }

        // Nearest the Hub first, because each Pylon needs the one before it.
        var order = profile.Doctrine?.RebuildOrder ?? [];
        return mission.StartingEntities
            .Where(entity => entity.FactionId == ContentIds.Factions.PrivateMilitary &&
                entity.ContentId.StartsWith("building_", StringComparison.Ordinal) &&
                entity.ContentId != ContentIds.Buildings.ColonyHub &&
                markers.ContainsKey(entity.MarkerId))
            .Select(entity => new EnemyBuildSite(entity.ContentId, markers[entity.MarkerId] + entity.Offset))
            .Append(new EnemyBuildSite(ContentIds.Buildings.ExtractorRefinery, extractor))
            .Distinct()
            .OrderBy(site => EnemyDoctrineDefinition.RankOf(order, site.BuildingId))
            .ThenBy(site => site.Position.DistanceTo(hub))
            .ToArray();
    }

}
