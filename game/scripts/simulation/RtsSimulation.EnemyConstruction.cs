using Stratezone.Simulation.Content;

namespace Stratezone.Simulation;

// Only the first Pylon is committed. Next round the line may be cut, extended or no longer useful.
internal sealed record EnemyPowerLine(SimVector2 Next, float Cost);

public sealed partial class RtsSimulation
{
    private const string Builder = ContentIds.Factions.PrivateMilitary;

    private BuildingState? EnemyBuildingAt(EnemyBuildSite site) => _buildings.FirstOrDefault(building =>
        building.FactionId == Builder && !building.IsDestroyed && EnemyAiSystem.StandsFor(building, site));

    internal bool EnemyNeedsPowerAt(EnemyBuildSite site)
    {
        var definition = _catalog.GetBuilding(site.BuildingId);
        if (!definition.RequiresPower) return false;
        EnsurePowerCurrent();
        if (EnemyBuildingAt(site) is { } building) return !building.IsPowered;
        return !WouldBePowered(Builder, definition, BuildingFootprint.Place(definition.Footprint, site.Position));
    }

    internal bool CanPlanEnemyBuilding(EnemyBuildSite site) =>
        _enemyFog.IsExplored(site.Position) && SeenThreatNear(site.Position).Count == 0 &&
        ValidatePlacementForFaction(Builder, site.BuildingId, site.Position, float.MaxValue, out var center,
            PlacementView.PlannedPower).IsLegal && center == site.Position;

    // Claim the whole foundation, including its normal placement gap, before laying a line beside it.
    private (BuildingFootprint Footprint, float Buffer)[] ReservedFoundations(EnemyBuildSite? moving = null)
    {
        var wells = _resourceWells.Where(well => !_enemyFog.IsExplored(well.Position) || !well.IsDepleted)
            .Select(well => new EnemyBuildSite(ContentIds.Buildings.ExtractorRefinery, well.Position));
        return _enemyAi.RebuildSites
            .Where(site => site != moving && site.BuildingId != ContentIds.Buildings.Pylon && EnemyBuildingAt(site) is null)
            .Concat(wells).Distinct().Select(site =>
            {
                var definition = _catalog.GetBuilding(site.BuildingId);
                return (BuildingFootprint.Place(definition.Footprint, site.Position), definition.PlacementBuffer);
            }).ToArray();
    }

    private static bool LeavesRoom(BuildingDefinition definition, BuildingFootprint candidate,
        (BuildingFootprint Footprint, float Buffer)[] reserved) =>
        reserved.All(site => candidate.DistanceTo(site.Footprint) >= ToWorldRadius(MathF.Max(definition.PlacementBuffer, site.Buffer)));

    internal bool CanShiftEnemySite(EnemyBuildSite site, SimVector2 spot)
    {
        var definition = _catalog.GetBuilding(site.BuildingId);
        return !definition.ProvidesResourceExtraction && _enemyFog.IsExplored(spot) && SeenThreatNear(spot).Count == 0 &&
            LeavesRoom(definition, BuildingFootprint.Place(definition.Footprint, spot), ReservedFoundations(site));
    }

    internal SimVector2? RelocateEnemyBuilding(EnemyBuildSite site)
    {
        var definition = _catalog.GetBuilding(site.BuildingId);
        var radius = ToWorldRadius(EnemyDoctrine.HomeRadius);
        var reserved = ReservedFoundations(site);
        var consumers = _buildings.Where(building => building.FactionId == Builder &&
            !building.IsDestroyed && building.Definition.RequiresPower && !building.IsPowered).ToArray();
        int Restored(SimVector2 at) => !definition.ProvidesPower ? 0 :
            consumers.Count(building => PowerFieldReaches(definition, at, building.Footprint));

        foreach (var spot in ConstructionSpots(_enemyAi.HubPosition, radius)
            .Where(_enemyFog.IsExplored)
            .OrderByDescending(Restored)
            .ThenBy(at => at.DistanceTo(site.Position)))
        {
            var footprint = BuildingFootprint.Place(definition.Footprint, spot);
            if (!WouldBePowered(Builder, definition, footprint) || !LeavesRoom(definition, footprint, reserved) ||
                !CanPlanEnemyBuilding(site with { Position = spot })) continue;
            if (TryPlaceEnemyBuilding(site.BuildingId, spot)) return spot;
        }

        return null;
    }

    // Search backwards from the consumer and any dark Pylons already wired to it. The queue visits
    // the cheapest possible complete lines first. Break ties by how much comes back online, then distance.
    internal EnemyPowerLine? PlanEnemyPower(EnemyBuildSite site, bool missing, float budget)
    {
        var pylon = _catalog.GetBuilding(ContentIds.Buildings.Pylon);
        var reach = ToWorldRadius(pylon.PylonLinkRange);
        if (budget < pylon.Cost || reach <= 0 || (missing && !CanPlanEnemyBuilding(site))) return null;
        var sources = _buildings.Where(building => building.FactionId == Builder &&
            building.Definition.ProvidesPower && !building.IsDestroyed && building.IsPowered).ToArray();
        if (sources.Length == 0) return null;
        var destination = EnemyBuildingAt(site)?.Footprint ??
            BuildingFootprint.Place(_catalog.GetBuilding(site.BuildingId).Footprint, site.Position);
        var reserved = ReservedFoundations();
        var dark = _buildings.Where(building => building.FactionId == Builder && !building.IsDestroyed &&
            !building.IsPowered && building.Definition.RequiresPower).ToArray();
        var queue = new PriorityQueue<(SimVector2 Spot, int Count), (int Estimate, int Restored, float Gap, int Order)>();
        var cheapest = new Dictionary<SimVector2, int>();
        var order = 0;
        var pylonRadius = BuildingFootprint.Place(pylon.Footprint, default).BoundingRadius;

        void Offer(SimVector2 spot, int count)
        {
            if ((cheapest.TryGetValue(spot, out var previous) && previous <= count) ||
                !_playableBounds.Contains(spot) || !_enemyFog.IsExplored(spot)) return;
            var gap = float.MaxValue;
            foreach (var source in sources)
            {
                var range = IsPylon(source.Definition) ? reach : ToWorldRadius(source.Definition.PowerRadius) + pylonRadius;
                gap = MathF.Min(gap, source.Position.DistanceTo(spot) - range);
            }
            var estimate = count + (int)MathF.Ceiling(MathF.Max(0, gap) / reach);
            if (estimate * pylon.Cost > budget) return;
            cheapest[spot] = count;
            var restored = gap > 0 ? 0 : dark.Count(other => IsPylon(other.Definition)
                ? CanFeedPylon(pylon, spot, other.Footprint) : PowerFieldReaches(pylon, spot, other.Footprint));
            queue.Enqueue((spot, count), (estimate, -restored, gap, order++));
        }

        foreach (var spot in ConstructionSpots(destination.Origin, ToWorldRadius(pylon.PowerRadius) + destination.BoundingRadius))
        {
            if (PowerFieldReaches(pylon, spot, destination)) Offer(spot, 1);
        }

        var darkLinks = dark.Where(building => IsPylon(building.Definition)).ToArray();
        var connected = darkLinks.Where(link => PowerFieldReaches(link.Definition, link.Position, destination)).ToList();
        for (var index = 0; index < connected.Count; index++)
        {
            var link = connected[index];
            foreach (var other in darkLinks)
            {
                if (!connected.Contains(other) && CanFeedPylon(other, link.Footprint)) connected.Add(other);
            }
            foreach (var spot in ConstructionSpots(link.Position, reach)) Offer(spot, 1);
        }

        while (queue.TryDequeue(out var step, out _))
        {
            var (spot, count) = step;
            if (cheapest[spot] < count) continue;
            var footprint = BuildingFootprint.Place(pylon.Footprint, spot);
            if (!LeavesRoom(pylon, footprint, reserved) || !CanPlanEnemyBuilding(new EnemyBuildSite(pylon.Id, spot))) continue;
            if (sources.Any(source => CanFeedPylon(source, footprint)))
            {
                if (!WouldWallOffEnemyHub(pylon.Id, spot)) return new EnemyPowerLine(spot, count * pylon.Cost);
                continue;
            }

            if ((count + 1) * pylon.Cost > budget) continue;
            foreach (var next in ConstructionSpots(spot, reach)) Offer(next, count + 1);
        }
        return null;
    }

    private static IEnumerable<SimVector2> ConstructionSpots(SimVector2 center, float radius)
    {
        var steps = (int)(radius / FogCellSize);
        for (var x = -steps; x <= steps; x++)
        for (var y = -steps; y <= steps; y++)
        {
            var spot = center + new SimVector2(x * FogCellSize, y * FogCellSize);
            if (center.DistanceTo(spot) <= radius) yield return spot;
        }
    }
}
