using Stratezone.Simulation.Content;

namespace Stratezone.Simulation;

public sealed partial class RtsSimulation
{
    // Buildings are walls, so the AI must not wall its own Hub off from its rally point by
    // accident. Players may trap themselves; this guard is AI-only.
    internal bool TryPlaceEnemyBuilding(string buildingId, SimVector2 position)
    {
        var factionId = ContentIds.Factions.PrivateMilitary;
        if (!ValidatePlacementForFaction(factionId, buildingId, position, EnemyMaterials, out var center).IsLegal ||
            WouldWallOffEnemyHub(buildingId, center))
        {
            return false;
        }

        if (!TryPlaceBuildingForFaction(factionId, buildingId, position).Success) return false;
        RememberLostGround(); // The new building sees further, and it may see somebody standing on the next site.
        return true;
    }

    internal float BuildingCost(string buildingId) => _catalog.GetBuilding(buildingId).Cost;

    // Everything except the price, and except troops on the spot, who will move. Used to decide what is worth saving for.
    internal bool CouldEnemyBuildAt(string buildingId, SimVector2 position)
    {
        var validation = ValidatePlacementForFaction(ContentIds.Factions.PrivateMilitary, buildingId, position,
            float.MaxValue, out _, PlacementView.Known);
        return validation.IsLegal || validation.MessageKey == "sim.placement.blocked_by_unit";
    }

    // Moved to one side, a Pylon or Power Plant still has to feed everything it fed before: whatever stands now, on the
    // rebuild list or not, and every site on the list, because that is where a lost building returns.
    // Its own power has to reach it from such a site too. A Pylon that is only lit through this building is no source.
    // A tower that holds up a wall cannot move at all, or the wall would miss its partner or leave a gap.
    internal bool DoesSameJobAt(EnemyBuildSite site, SimVector2 spot, IReadOnlyList<EnemyBuildSite> sites)
    {
        if (spot == site.Position) return true;
        var building = _catalog.GetBuilding(site.BuildingId);
        var standing = _buildings.Where(other => other.FactionId == ContentIds.Factions.PrivateMilitary && !other.IsDestroyed).ToArray();
        var homes = sites.Where(other => other != site).Select(other => (Definition: _catalog.GetBuilding(other.BuildingId), other.Position)).ToArray();
        var others = standing.Select(other => (other.Definition, other.Position)).Concat(homes).ToArray();
        if (building.WallAnchor) return !others.Any(other => CanLinkWall(building, site.Position, other.Definition, other.Position));

        static bool Feeds(BuildingDefinition source, SimVector2 from, BuildingDefinition other, SimVector2 at)
        {
            var footprint = BuildingFootprint.Place(other.Footprint, at);
            return IsPylon(other) ? CanFeedPylon(source, from, footprint) : other.RequiresPower && PowerFieldReaches(source, from, footprint);
        }

        var power = homes
            .Concat(standing.Where(other => !sites.Any(listed => EnemyAiSystem.StandsFor(other, listed))).Select(other => (other.Definition, other.Position)))
            .Where(other => other.Definition.ProvidesPower)
            .ToArray();
        var lit = power.Where(other => !other.Definition.RequiresPower).ToList();
        for (var index = 0; index < lit.Count; index++)
        {
            var (source, from) = lit[index];
            lit.AddRange(power.Where(other => !lit.Contains(other) && Feeds(source, from, other.Definition, other.Position)).ToArray());
        }

        lit.RemoveAll(source => !Feeds(source.Definition, source.Position, building, site.Position));
        if (building.RequiresPower && lit.Count > 0 && !lit.Any(source => Feeds(source.Definition, source.Position, building, spot))) return false;
        return !building.ProvidesPower || others.All(other =>
            !Feeds(building, site.Position, other.Definition, other.Position) || Feeds(building, spot, other.Definition, other.Position));
    }

    internal bool WouldWallOffEnemyHub(string buildingId, SimVector2 position)
    {
        var hub = _buildings.FirstOrDefault(building =>
            building.FactionId == ContentIds.Factions.PrivateMilitary &&
            building.Definition.Id == ContentIds.Buildings.ColonyHub &&
            !building.IsDestroyed);
        if (hub is null || buildingId == ContentIds.Buildings.ColonyHub)
        {
            return false;
        }

        var grid = GetNavigationGrid();
        if (!IsEnemyHubRouteOpen(grid, hub))
        {
            // Something else already cut the route (terrain, a broken bridge); do not freeze rebuilding.
            return false;
        }

        var candidate = BuildingFootprint.Place(_catalog.GetBuilding(buildingId).Footprint, position);
        return !IsEnemyHubRouteOpen(grid.WithExtraFootprint(candidate), hub);
    }

    private bool IsEnemyHubRouteOpen(NavigationGrid grid, BuildingState hub)
    {
        var exit = hub.ExitPoint!.Value;
        return grid.IsPassableAt(exit, SmallestUnitRadius, hub.FactionId) &&
            PathfindingSystem.CanReach(grid, exit, _enemyAi.RallyPosition, SmallestUnitRadius, hub.FactionId);
    }
}
