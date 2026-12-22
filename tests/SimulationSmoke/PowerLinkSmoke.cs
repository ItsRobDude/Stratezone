using Stratezone.Simulation;
using static SmokeTestSupport;

/// <summary>What the placement preview promises has to match what the finished building does.</summary>
internal static class PowerLinkSmoke
{
    private static readonly SimVector2 First = new(48, -10);

    public static void Run(SmokeTestContext context)
    {
        var (fed, spare, walled, open) = (0, 0, 0, 0);
        for (var x = -240; x <= 560; x += 80)
        for (var y = -240; y <= 240; y += 80)
        {
            var at = new SimVector2(x, y);
            if (Place(context, ContentIds.Buildings.Pylon, at) is var (simulation, promised, pylon))
            {
                var links = simulation.PowerLinks
                    .Where(link => link.StartEntityId == pylon.EntityId || link.EndEntityId == pylon.EntityId)
                    .Select(link => link.StartEntityId == pylon.EntityId ? link.End : link.Start);
                Assert(pylon.IsPowered && promised.Power.Count > 0, $"a Pylon placed at {at} joins the network it previewed");
                Assert(promised.Power.ToHashSet().SetEquals(links), $"a Pylon at {at} makes exactly the links it previewed");
                fed++;
                if (promised.Power.Count > 1) spare++;
            }

            if (Place(context, ContentIds.Buildings.DefenseTower, at) is var (defended, wall, tower))
            {
                var anchors = defended.EnergyWalls
                    .Where(segment => segment.StartAnchorEntityId == tower.EntityId || segment.EndAnchorEntityId == tower.EntityId)
                    .Select(segment => segment.StartAnchorEntityId == tower.EntityId ? segment.End : segment.Start);
                Assert(tower.IsPowered == wall.Power.Count > 0, $"a tower at {at} is powered exactly when the preview says so");
                Assert(wall.Walls.ToHashSet().SetEquals(anchors), $"a tower at {at} raises exactly the walls it previewed");
                if (wall.Walls.Count > 0) walled++; else open++;
            }
        }

        Assert(fed > 20 && spare > 0 && walled > 0 && open > 0, $"the sweep covers every kind of link, got {(fed, spare, walled, open)}");
        ValidateLoop(context);
        ValidateRestoredLinks(context);
        ValidateHubDistance(context);
    }

    private static (RtsSimulation, PlacementLinks, BuildingState)? Place(SmokeTestContext context, string buildingId, SimVector2 at)
    {
        var simulation = Base(context);
        var promised = simulation.PreviewLinks(buildingId, at);
        var result = simulation.TryPlaceBuilding(buildingId, at);
        if (!result.Success) return null;
        simulation.Step();
        return (simulation, promised, result.Building!);
    }

    private static RtsSimulation Base(SmokeTestContext context)
    {
        var simulation = MissionRuntimeFactory.Create(context.Catalog, ContentIds.Missions.FirstLanding).Simulation;
        Build(simulation, ContentIds.Buildings.PowerPlant, new SimVector2(-135, 25));
        Build(simulation, ContentIds.Buildings.Pylon, First);
        Build(simulation, ContentIds.Buildings.DefenseTower, new SimVector2(20, -110));
        return simulation;
    }

    private static BuildingState Build(RtsSimulation simulation, string id, SimVector2 at)
    {
        var result = simulation.TryPlaceBuilding(id, at);
        Assert(result.Success, $"{id} can be built at {at} ({result.MessageKey})");
        return result.Building!;
    }

    // Two routes to the same Pylon keep it running until both are cut.
    private static void ValidateLoop(SmokeTestContext context)
    {
        var simulation = Base(context);
        var first = simulation.Buildings.Single(building => building.Position == First);
        var second = Build(simulation, ContentIds.Buildings.Pylon, new SimVector2(-80, 170));
        var end = Build(simulation, ContentIds.Buildings.Pylon, new SimVector2(370, 30));
        simulation.Step();
        Assert(end.IsPowered, "the looped Pylon starts powered");
        first.ApplyDamage(9999, "explosive");
        simulation.Step();
        Assert(end.IsPowered, "a loop keeps the chain running when one Pylon dies");
        Assert(simulation.PowerLinks.All(link => link.StartEntityId != first.EntityId && link.EndEntityId != first.EntityId), "a dead Pylon keeps no links");
        second.ApplyDamage(9999, "explosive");
        simulation.Step();
        Assert(!end.IsPowered, "cutting both routes shuts the end of the chain down");
    }

    // Putting back a lost link in the chain brings everything behind it to life. The preview shows that.
    private static void ValidateRestoredLinks(SmokeTestContext context)
    {
        foreach (var lost in new[] { ContentIds.Buildings.Pylon, ContentIds.Buildings.PowerPlant })
        {
            var simulation = new RtsSimulation(context.Catalog, 4000, [], 0);
            simulation.AddStartingBuilding(ContentIds.Buildings.ColonyHub, new SimVector2(-300, 0));
            simulation.AddStartingBuilding(ContentIds.Buildings.PowerPlant, new SimVector2(-100, 0));
            simulation.AddStartingBuilding(ContentIds.Buildings.Pylon, new SimVector2(20, 0));
            var far = simulation.AddStartingBuilding(ContentIds.Buildings.Pylon, new SimVector2(420, 0));
            simulation.Step();
            var gone = simulation.Buildings.Single(building => building.Definition.Id == lost && building != far);
            var at = gone.Position;
            gone.ApplyDamage(9999, "debug");
            simulation.Step();
            foreach (var survivor in simulation.Units) survivor.ApplyDamage(9999, "debug"); // A Power Plant leaves a Cadet standing on the spot.
            simulation.Step();
            Assert(!far.IsPowered, $"setup: the chain is dark without its {lost}");
            var promised = simulation.PreviewLinks(lost, at).Power.ToHashSet();
            var placed = Build(simulation, lost, at);
            simulation.Step();
            var links = simulation.PowerLinks
                .Where(link => link.StartEntityId == placed.EntityId || link.EndEntityId == placed.EntityId)
                .Select(link => link.StartEntityId == placed.EntityId ? link.End : link.Start);
            Assert(far.IsPowered && promised.Count > 0 && promised.SetEquals(links), $"the preview of a new {lost} shows the links it brings back");
        }

        // With no power itself, it brings nothing back.
        var dark = new RtsSimulation(context.Catalog, 4000, [], 0);
        dark.AddStartingBuilding(ContentIds.Buildings.ColonyHub, new SimVector2(-300, 0));
        dark.AddStartingBuilding(ContentIds.Buildings.Pylon, new SimVector2(420, 0));
        dark.Step();
        Assert(dark.PreviewLinks(ContentIds.Buildings.Pylon, new SimVector2(20, 0)).Power.Count == 0, "a Pylon without power promises nothing");
    }

    // Remote sites need a chain, so a Power Plant stays near its Hub. Both sides follow the rule.
    private static void ValidateHubDistance(SmokeTestContext context)
    {
        const string tooFar = "sim.placement.too_far_from_hub";
        var plant = context.Catalog.GetBuilding(ContentIds.Buildings.PowerPlant);
        var reach = RtsSimulation.ToWorldRadius(plant.MaxHubDistance + plant.Footprint.Parts[0].Points.Max(point => point.X));
        foreach (var faction in new[] { ContentIds.Factions.PlayerExpedition, ContentIds.Factions.PrivateMilitary })
        {
            var simulation = new RtsSimulation(context.Catalog, 4000, [], enemyStartingMaterials: 4000);
            simulation.AddStartingBuilding(ContentIds.Buildings.ColonyHub, new SimVector2(0, 0), faction);
            var other = faction == ContentIds.Factions.PlayerExpedition ? ContentIds.Factions.PrivateMilitary : ContentIds.Factions.PlayerExpedition;
            simulation.AddStartingBuilding(ContentIds.Buildings.ColonyHub, new SimVector2(reach + 200, 0), other);
            Assert(simulation.TryPlaceBuildingForFaction(faction, plant.Id, new SimVector2(0, reach + 4)).MessageKey == tooFar, "a Power Plant past the limit is refused, and the other side's Hub does not help");
            Assert(simulation.TryPlaceBuildingForFaction(faction, plant.Id, new SimVector2(0, -reach + 12)).Success, "a Power Plant whose wall is inside the limit is allowed");
            // A plant does not extend the limit for the next one.
            Assert(simulation.TryPlaceBuildingForFaction(faction, plant.Id, new SimVector2(0, -reach - 90)).MessageKey == tooFar, "Power Plants cannot leapfrog away from the Hub");
        }

        var checkedMissions = 0;
        foreach (var mission in context.Catalog.Missions.Values)
        {
            var runtime = MissionRuntimeFactory.Create(context.Catalog, mission.Id);
            var hub = runtime.Simulation.Buildings.SingleOrDefault(building =>
                building.FactionId == ContentIds.Factions.PrivateMilitary && building.Definition.Id == ContentIds.Buildings.ColonyHub);
            var well = mission.Markers.SingleOrDefault(marker => marker.Tags.Contains("contested_well"));
            // Not every mission has an enemy base, or a well to fight over.
            if (hub is null || well is null || EnemyAiMarkers.FromMission(mission, context.Catalog).RebuildSites.All(rebuilt => rebuilt.BuildingId != plant.Id)) continue;
            checkedMissions++;
            var site = BuildingFootprint.Place(plant.Footprint, EnemyAiMarkers.FromMission(mission, context.Catalog).SiteOf(plant.Id));
            Assert(site.IsWithin(hub.Position, RtsSimulation.ToWorldRadius(plant.MaxHubDistance)), $"the enemy can rebuild its Power Plant in {mission.Id}");
            // The farthest plant's field still has to stop short of the contested well.
            var extractor = RtsSimulation.ToWorldRadius(context.Catalog.GetBuilding(ContentIds.Buildings.ExtractorRefinery).Footprint.BoundingRadius);
            Assert(well.Position.DistanceTo(hub.Position) > reach + RtsSimulation.ToWorldRadius(plant.PowerRadius) + extractor,
                $"a Power Plant alone cannot run the contested well in {mission.Id}");
        }

        Assert(checkedMissions >= 2, "both authored missions are checked");
    }
}