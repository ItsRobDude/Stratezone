using Stratezone.Simulation.Content;

namespace Stratezone.Simulation;

public sealed partial class RtsSimulation
{
    private const float BridgeInteractionRange = 1.5f;
    // Bridges do not have build costs yet; full bridge repair is locked by smoke tests
    // at 60% of max health until map-object data grows a per-bridge repair override.
    private const float BridgeRepairMaterialCostPerHealth = FullRepairCostFraction;

    private void InitializeBridges(
        MapDefinition? map,
        IEnumerable<MissionMapObjectOverrideDefinition>? mapObjectOverrides)
    {
        if (map is null)
        {
            return;
        }

        var overrides = (mapObjectOverrides ?? [])
            .ToDictionary(item => item.ObjectId, item => item.StartingHealthPercent, StringComparer.Ordinal);
        foreach (var mapObject in map.MapObjects.Where(item => item.IsBridge))
        {
            var startingHealthPercent = overrides.TryGetValue(mapObject.Id, out var value)
                ? value
                : 1.0f;
            _bridges.Add(new BridgeState(mapObject, startingHealthPercent));
        }
    }

    public BridgeState? FindBridge(string bridgeId)
    {
        return _bridges.FirstOrDefault(bridge => string.Equals(bridge.Id, bridgeId, StringComparison.Ordinal));
    }

    public bool IsBridgeIntact(string bridgeId)
    {
        return string.IsNullOrWhiteSpace(bridgeId) || FindBridge(bridgeId)?.IsIntact == true;
    }

    /// <summary>True where a collapsed bridge leaves nothing to stand on. Its ends on the bank are still ground.</summary>
    public bool IsOverGap(SimVector2 position)
    {
        return _bridges.Any(bridge => !bridge.IsIntact && bridge.Contains(position)) && _map!.BlocksMovementAt(position, 0.0f);
    }

    public bool DebugDamageBridge(string bridgeId, float amount)
    {
        var bridge = FindBridge(bridgeId);
        if (bridge is null)
        {
            return false;
        }

        DamageBridge(bridge, amount);
        return true;
    }

    private void DamageBridge(BridgeState bridge, float amount, int? attackerId = null)
    {
        var wasIntact = bridge.IsIntact;
        var damaged = bridge.ApplyDamage(amount, attackerId);
        if (damaged <= 0.0f || wasIntact == bridge.IsIntact)
        {
            return;
        }

        // Whoever stands on the part over the water goes down with it, on both sides.
        foreach (var unit in _units.Where(unit => bridge.Contains(unit.Position) && IsOverGap(unit.Position))) unit.Destroy();
        _events.Add(new SimulationEvent(
            ContentIds.Factions.PlayerExpedition,
            "sim.event.bridge_collapsed",
            SimulationMessage.Args(("bridgeId", bridge.Id), ("bridge", BridgeDisplayName(bridge)))));
    }

    private static string BridgeDisplayName(BridgeState bridge)
    {
        return string.Join(
            " ",
            bridge.Id.Split('_', StringSplitOptions.RemoveEmptyEntries)
                .Where(part => part != "bridge")
                .Select(part => char.ToUpperInvariant(part[0]) + part[1..]));
    }

    private static ConvexShape BridgeWorkShape(BridgeState bridge)
    {
        var definition = bridge.Definition;
        return definition.Shape == "circle"
            ? ConvexShape.Circle(definition.Center, definition.Radius)
            : ConvexShape.Rect(definition.Center, definition.Size);
    }

    private bool TickUnitRepairBridge(UnitState unit, float deltaSeconds)
    {
        if (unit.RepairTargetBridgeId is null)
        {
            return false;
        }

        var bridge = FindBridge(unit.RepairTargetBridgeId);
        if (!unit.Definition.CanRepair || bridge is null)
        {
            unit.RepairTargetBridgeId = null;
            return false;
        }

        if (!bridge.IsDamaged)
        {
            unit.RepairTargetBridgeId = null;
            return true;
        }

        var repairRange = ToWorldRadius(BridgeInteractionRange);
        if (bridge.DistanceTo(unit.Position) > repairRange)
        {
            if (unit.MoveTarget is null || unit.IsPathBlocked)
            {
                // The nearest bank may be sealed by buildings. Choose a reachable
                // work point anywhere on this bridge before requesting one path.
                DebugPathRequestCount++;
                var grid = GetNavigationGrid();
                var path = PathfindingSystem.FindPathToRange(PlansWithWhatItHasSeen(unit) ? GetEnemyKnownGrid() : grid,
                    unit.Position, BridgeWorkShape(bridge), repairRange, UnitRadius(unit), unit.FactionId);
                if (PlansWithWhatItHasSeen(unit))
                    path = PathfindingSystem.FollowUntilBlocked(path, grid, unit.Position, path.Destination, UnitRadius(unit), unit.FactionId);
                if (!path.Success)
                {
                    unit.ClearPath();
                    unit.RepairTargetBridgeId = null;
                    return true;
                }

                unit.SetPath(path.Destination, path.Waypoints);
                unit.PathRevision = MapRevisionFor(unit);
            }

            if (unit.MoveTarget is { } workPoint) MoveUnitToward(unit, workPoint, deltaSeconds);
            if (unit.MoveTarget is null && bridge.DistanceTo(unit.Position) > repairRange)
                unit.RepairTargetBridgeId = null;
            return true;
        }

        unit.ClearPath();
        var materialsAvailable = GetMaterialsForFaction(unit.FactionId);
        if (materialsAvailable <= 0.0f)
        {
            return true;
        }

        var materialPerHealth = GetBridgeRepairMaterialCostPerHealth(bridge);
        var targetHealth = GruntRepairRatePerSecond * deltaSeconds;
        var affordableHealth = materialPerHealth <= 0.0f
            ? targetHealth
            : materialsAvailable / materialPerHealth;
        var repaired = bridge.Repair(MathF.Min(targetHealth, affordableHealth));
        if (repaired <= 0.0f)
        {
            return true;
        }

        unit.ActiveRepair = (bridge.Definition.ClosestPoint(unit.Position), true);
        SpendMaterialsForFaction(unit.FactionId, repaired * materialPerHealth);
        if (!bridge.IsDamaged)
        {
            unit.RepairTargetBridgeId = null;
            _events.Add(new SimulationEvent(
                unit.FactionId,
                "sim.event.bridge_repair_complete",
                SimulationMessage.Args(("bridgeId", bridge.Id), ("bridge", BridgeDisplayName(bridge)))));
        }

        return true;
    }

    private static float GetBridgeRepairMaterialCostPerHealth(BridgeState bridge)
    {
        return bridge.MaxHealth <= 0.0f
            ? 0.0f
            : BridgeRepairMaterialCostPerHealth;
    }
}
