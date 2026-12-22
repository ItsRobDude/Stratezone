using Stratezone.Simulation.Content;

namespace Stratezone.Simulation;

// Where the player may build, and what a refusal may tell him.
public sealed partial class RtsSimulation
{
    private const string OutOfReachKey = "sim.placement.out_of_reach";
    private const string ScoutFirstKey = "ui.placement.blocked_unexplored";

    // Power passes over a wall, builders do not. Ground counts once his Hub's exit or any of his units can walk to it.
    private bool CanPlayerTroopsReach(BuildingFootprint site)
    {
        const string player = ContentIds.Factions.PlayerExpedition;
        var starts = _units.Where(unit => unit.FactionId == player && !unit.IsDestroyed).Select(unit => unit.Position)
            .Concat(_buildings.Where(building => building.FactionId == player && !building.IsDestroyed)
                .Select(building => building.ExitPoint).OfType<SimVector2>())
            .ToArray();
        // A mission may start him with nothing on the map yet.
        return starts.Length == 0 || PathfindingSystem.CanWalkToSite(GetNavigationGrid(), starts, site, SmallestUnitRadius, player);
    }

    // What he may be told about a refusal: the reason he could work out from what he has seen. When that gives no reason,
    // something he has not scouted is in the way, and he only hears to scout first. What is really there never shows.
    public PlacementValidation ExplainPlacement(string buildingId, SimVector2 center, PlacementValidation validation)
    {
        const string player = ContentIds.Factions.PlayerExpedition;
        var isAboutTheGround = validation.MessageKey.StartsWith("sim.placement.blocked_by_", StringComparison.Ordinal) ||
            validation.MessageKey is OutOfReachKey or "sim.placement.resource_well_reserved" or
                "sim.placement.extractor_requires_well" or "sim.placement.requires_buildable_clearing";
        if (validation.IsLegal || !isAboutTheGround) return validation;
        var known = IsExploredByFaction(player, center)
            ? ValidatePlacementForFaction(player, buildingId, center, Materials, out _, asPlayerKnows: true)
            : null;
        return known is { IsLegal: false } ? known : new PlacementValidation(false, "Not scouted yet.", null, ScoutFirstKey);
    }
}
