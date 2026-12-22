using Stratezone.Simulation.Content;

namespace Stratezone.Simulation;

/// <summary>A live connection between two power sources of one faction.</summary>
public sealed record PowerLinkSegment(int StartEntityId, int EndEntityId, SimVector2 Start, SimVector2 End);

/// <summary>What a building would connect to if it were placed here: power sources, and towers it would wall with.</summary>
public sealed record PlacementLinks(IReadOnlyList<SimVector2> Power, IReadOnlyList<SimVector2> Walls);

public sealed partial class RtsSimulation
{
    private readonly List<PowerLinkSegment> _powerLinks = [];

    /// <summary>Every live link, including the spare ones that keep a chain running when a Pylon dies.</summary>
    public IReadOnlyList<PowerLinkSegment> PowerLinks => _powerLinks;

    public PlacementLinks PreviewLinks(string buildingId, SimVector2 position)
    {
        EnsurePowerCurrent();
        var definition = _catalog.GetBuilding(buildingId);
        var footprint = BuildingFootprint.Place(definition.Footprint, position);
        var friendly = _buildings.Where(building =>
            building.FactionId == ContentIds.Factions.PlayerExpedition && !building.IsDestroyed).ToArray();
        var power = !definition.RequiresPower ? [] : friendly
            .Where(source => source.IsPowered && source.Definition.ProvidesPower && (IsPylon(definition)
                ? CanFeedPylon(source, footprint)
                : IsInsideLocalPowerField(source, footprint)))
            .Select(source => source.Position).ToArray();
        // An unpowered tower raises no wall, so don't promise one.
        var walls = definition.WallAnchor && power.Length > 0
            ? friendly.Where(tower => tower.IsPowered && CanLinkWall(tower.Definition, tower.Position, definition, position))
                .Select(tower => tower.Position).ToArray()
            : [];
        // A new power source also links to the Pylons it feeds. One that was dark comes back on.
        if (definition.ProvidesPower && (!definition.RequiresPower || power.Length > 0))
        {
            power = power.Union(friendly
                .Where(pylon => IsPylon(pylon.Definition) && CanFeedPylon(definition, position, pylon.Footprint))
                .Select(pylon => pylon.Position)).ToArray();
        }

        return new PlacementLinks(power, walls);
    }

    private static bool IsPylon(BuildingDefinition definition) => definition.Id == ContentIds.Buildings.Pylon;

    private static bool CanFeedPylon(BuildingState source, BuildingFootprint footprint) =>
        CanFeedPylon(source.Definition, source.Position, footprint);

    private static bool CanFeedPylon(BuildingDefinition source, SimVector2 at, BuildingFootprint footprint) =>
        PowerFieldReaches(source, at, footprint) ||
        (IsPylon(source) && source.PylonLinkRange > 0 &&
            at.DistanceTo(footprint.Origin) <= ToWorldRadius(source.PylonLinkRange));

    private static bool PowerFieldReaches(BuildingDefinition source, SimVector2 at, BuildingFootprint footprint) =>
        source.PowerRadius > 0 && footprint.IsWithin(at, ToWorldRadius(source.PowerRadius));

    private static bool CanLinkWall(BuildingDefinition left, SimVector2 leftPosition, BuildingDefinition right, SimVector2 rightPosition) =>
        left.WallAnchor && right.WallAnchor && left.WallLinkRange > 0 && right.WallLinkRange > 0 &&
        leftPosition.DistanceTo(rightPosition) <= ToWorldRadius(MathF.Min(left.WallLinkRange, right.WallLinkRange));

    private void RecomputePowerLinks()
    {
        _powerLinks.Clear();
        var sources = _buildings.Where(building => building.Definition.ProvidesPower && building.IsPowered && !building.IsDestroyed).ToArray();
        for (var i = 0; i < sources.Length; i++)
        for (var j = i + 1; j < sources.Length; j++)
        {
            var (a, b) = (sources[i], sources[j]);
            if (a.FactionId == b.FactionId &&
                ((IsPylon(b.Definition) && CanFeedPylon(a, b.Footprint)) || (IsPylon(a.Definition) && CanFeedPylon(b, a.Footprint))))
                _powerLinks.Add(new PowerLinkSegment(a.EntityId, b.EntityId, a.Position, b.Position));
        }
    }
}
