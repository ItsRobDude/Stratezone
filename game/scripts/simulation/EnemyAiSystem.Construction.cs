using Stratezone.Simulation.Content;

namespace Stratezone.Simulation;

internal sealed partial class EnemyAiSystem
{
    private float _projectSavings;

    // A Pylon is a means of supplying a building. Once another route does that job,
    // there is no reason to spend again just because the old marker is vacant.
    private bool NeedsPower(RtsSimulation simulation) => _sites.Any(site =>
        site.BuildingId is not (ContentIds.Buildings.Pylon or ContentIds.Buildings.PowerPlant) &&
        (!IsContestedWell(site) || ShouldMaintainCentralWellRoute(simulation)) &&
        (site.BuildingId != ContentIds.Buildings.ExtractorRefinery || simulation.EnemyCanUseWell(site.Position)) &&
        simulation.EnemyNeedsPowerAt(site));

    private void PlanConstruction(RtsSimulation simulation, bool baseUnderThreat)
    {
        _projectSavings = 0;
        if (!_markers.CanBuildPylons) return;
        var raided = IsRaided(simulation, baseUnderThreat);
        var readyToExpand = !raided && !baseUnderThreat && _profile.ExpandAfterHomeWellDepletion &&
            _elapsedSeconds >= _profile.FirstCentralWellRebuildDelaySeconds && _markers.HomeWells.Count > 0 &&
            _markers.HomeWells.All(home => simulation.ResourceWells.Any(well => well.Position == home && well.IsDepleted));

        // Respect the mission's order even when the missing link is nowhere near its old site.
        foreach (var site in _sites)
        {
            if (site.BuildingId == ContentIds.Buildings.Pylon) continue;
            if (IsContestedWell(site) && (baseUnderThreat || !ShouldMaintainCentralWellRoute(simulation))) continue;
            if (site.BuildingId == ContentIds.Buildings.ExtractorRefinery &&
                !simulation.EnemyCanUseWell(site.Position)) continue;
            var missing = IsMissing(simulation, site);
            var needsPower = simulation.EnemyNeedsPowerAt(site);
            if (!needsPower && !missing) continue;
            readyToExpand = false;
            if (!needsPower || (raided && !HelpsInRaid(site)) ||
                !IsWorthRebuilding(simulation, site, baseUnderThreat)) continue;

            var cost = missing ? simulation.BuildingCost(site.BuildingId) : 0;
            var reserve = missing && site.BuildingId != ContentIds.Buildings.ExtractorRefinery ? PylonReserve(simulation) : 0;
            if (simulation.PlanEnemyPower(site, missing, simulation.EnemyMaterials - cost - reserve) is { } line &&
                BuildNextLink(simulation, line, cost)) return;
        }

        if (readyToExpand) ExpandToWell(simulation);
    }

    private void ExpandToWell(RtsSimulation simulation)
    {
        const string extractor = ContentIds.Buildings.ExtractorRefinery;
        var available = simulation.EnemyMaterials - SavingsForBuildings(simulation);
        var bestReturn = 0.0f;
        EnemyPowerLine? bestLine = null;
        EnemyBuildSite? bestSite = null;
        float bestCost = 0;
        foreach (var well in simulation.ResourceWells)
        {
            if (!simulation.IsExploredByFaction(ContentIds.Factions.PrivateMilitary, well.Position) || well.IsDepleted ||
                well.Position == ExtractorPosition || _sites.Any(site => site.BuildingId == extractor && site.Position == well.Position) ||
                !simulation.EnemyCanUseWell(well.Position)) continue;

            var site = new EnemyBuildSite(extractor, well.Position);
            var missing = IsMissing(simulation, site);
            var cost = missing ? simulation.BuildingCost(extractor) : 0;
            var budget = MathF.Min(available, well.Remaining * Doctrine.IncomeMultiplier) - cost;
            if (budget < 0) continue;
            EnemyPowerLine? line = null;
            if (simulation.EnemyNeedsPowerAt(site))
            {
                line = simulation.PlanEnemyPower(site, missing, budget);
                if (line is null) continue;
            }
            else if (!missing || !simulation.CanPlanEnemyBuilding(site)) continue;

            var gain = well.Remaining * Doctrine.IncomeMultiplier - cost - (line?.Cost ?? 0);
            if (gain <= bestReturn) continue;
            bestReturn = gain;
            bestLine = line;
            bestSite = site;
            bestCost = cost;
        }

        if (bestLine is not null) BuildNextLink(simulation, bestLine, bestCost);
        else if (bestSite is not null) simulation.TryPlaceEnemyBuilding(extractor, bestSite.Position);
        else simulation.ScoutEnemyWellApproach();
    }

    private bool BuildNextLink(RtsSimulation simulation, EnemyPowerLine line, float destinationCost)
    {
        if (!simulation.TryPlaceEnemyBuilding(ContentIds.Buildings.Pylon, line.Next)) return false;
        _projectSavings = line.Cost - simulation.BuildingCost(ContentIds.Buildings.Pylon) + destinationCost;
        return true;
    }
}
