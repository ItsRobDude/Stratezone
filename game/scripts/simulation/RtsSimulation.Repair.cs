using Stratezone.Simulation.Content;

namespace Stratezone.Simulation;

public sealed partial class RtsSimulation
{
    private const float GruntRepairRatePerSecond = 24.0f;
    private const float FullRepairCostFraction = 0.6f;
    private const float RepairInteractionRange = 1.5f;
    private const float RepairApproachMargin = 4.0f;

    public RepairResult CommandUnitRepairBuilding(int unitEntityId, int targetBuildingEntityId)
    {
        var validation = ValidateUnitRepairBuilding(unitEntityId, targetBuildingEntityId);
        if (!validation.Success || validation.Grunt is null || validation.Building is null)
        {
            return validation;
        }

        validation.Grunt.TargetUnitEntityId = null;
        validation.Grunt.TargetBuildingEntityId = null;
        validation.Grunt.TargetBridgeId = null;
        validation.Grunt.RepairTargetBuildingEntityId = validation.Building.EntityId;
        validation.Grunt.RepairTargetBridgeId = null;
        validation.Grunt.TargetFormationOffset = default;
        validation.Grunt.ClearPath();
        PutOrderFirst(validation.Grunt);
        return validation;
    }

    public RepairResult CommandUnitRepairBridge(int unitEntityId, string targetBridgeId)
    {
        var validation = ValidateUnitRepairBridge(unitEntityId, targetBridgeId);
        if (!validation.Success || validation.Grunt is null || validation.Bridge is null)
        {
            return validation;
        }

        validation.Grunt.TargetUnitEntityId = null;
        validation.Grunt.TargetBuildingEntityId = null;
        validation.Grunt.TargetBridgeId = null;
        validation.Grunt.RepairTargetBuildingEntityId = null;
        validation.Grunt.RepairTargetBridgeId = validation.Bridge.Id;
        validation.Grunt.TargetFormationOffset = default;
        validation.Grunt.ClearPath();
        PutOrderFirst(validation.Grunt);
        return validation;
    }

    public RepairResult ValidateUnitRepairBuilding(int unitEntityId, int targetBuildingEntityId)
    {
        var unit = FindLiveUnit(unitEntityId);
        var building = FindLiveBuilding(targetBuildingEntityId);
        if (unit is null || !unit.Definition.CanRepair)
        {
            return new RepairResult(false, "Select a Grunt.", null, building, "sim.repair.requires_grunt");
        }

        if (building is null || building.FactionId != unit.FactionId)
        {
            return new RepairResult(false, "Select a damaged friendly structure.", unit, null, "sim.repair.requires_friendly_building");
        }

        if (!building.IsDamaged)
        {
            return new RepairResult(
                false,
                $"{building.Definition.DisplayName} does not need repair.",
                unit,
                building,
                "sim.repair.not_damaged",
                SimulationMessage.Args(("buildingId", building.Definition.Id), ("building", building.Definition.DisplayName)));
        }

        if (GetMaterialsForFaction(unit.FactionId) <= 0.0f)
        {
            return new RepairResult(false, "Need materials for repair.", unit, building, "sim.repair.need_materials");
        }

        return new RepairResult(
            true,
            $"Repairing {building.Definition.DisplayName}.",
            unit,
            building,
            "sim.repair.started",
            SimulationMessage.Args(("buildingId", building.Definition.Id), ("building", building.Definition.DisplayName)));
    }

    public RepairResult ValidateUnitRepairBridge(int unitEntityId, string targetBridgeId)
    {
        var unit = FindLiveUnit(unitEntityId);
        var bridge = FindBridge(targetBridgeId);
        if (unit is null || !unit.Definition.CanRepair)
        {
            return new RepairResult(false, "Select a Grunt.", unit, null, "sim.repair.requires_grunt", Bridge: bridge);
        }

        if (bridge is null)
        {
            return new RepairResult(false, "Select a damaged bridge.", unit, null, "sim.repair.requires_bridge", Bridge: null);
        }

        if (!bridge.IsDamaged)
        {
            return new RepairResult(
                false,
                $"{BridgeDisplayName(bridge)} does not need repair.",
                unit,
                null,
                "sim.repair.bridge_not_damaged",
                SimulationMessage.Args(("bridgeId", bridge.Id), ("bridge", BridgeDisplayName(bridge))),
                bridge);
        }

        if (GetMaterialsForFaction(unit.FactionId) <= 0.0f)
        {
            return new RepairResult(false, "Need materials for repair.", unit, null, "sim.repair.need_materials", Bridge: bridge);
        }

        return new RepairResult(
            true,
            $"Repairing {BridgeDisplayName(bridge)}.",
            unit,
            null,
            "sim.repair.bridge_started",
            SimulationMessage.Args(("bridgeId", bridge.Id), ("bridge", BridgeDisplayName(bridge))),
            bridge);
    }

    private bool TickUnitRepair(UnitState unit, float deltaSeconds)
    {
        if (TickUnitRepairBridge(unit, deltaSeconds))
        {
            return true;
        }

        if (unit.RepairTargetBuildingEntityId is null)
        {
            return false;
        }

        var target = FindLiveBuilding(unit.RepairTargetBuildingEntityId.Value);
        if (!unit.Definition.CanRepair ||
            target is null ||
            target.FactionId != unit.FactionId)
        {
            unit.RepairTargetBuildingEntityId = null;
            return false;
        }

        if (!target.IsDamaged)
        {
            unit.RepairTargetBuildingEntityId = null;
            return true;
        }

        // Pathing can stop a Grunt up to MaxApproachGap from a wall, so repair reaches at least that far.
        var repairReach = MathF.Max(ToWorldRadius(RepairInteractionRange), PathfindingSystem.MaxApproachGap(UnitRadius(unit)));
        if (!target.Footprint.IsWithin(unit.Position, repairReach))
        {
            MoveUnitToward(unit, GetBuildingApproachPoint(unit.Position, target, repairReach - RepairApproachMargin), deltaSeconds);
            if (unit.MoveTarget is null && !target.Footprint.IsWithin(unit.Position, repairReach))
            {
                // The Grunt is as close as pathing can bring it and still cannot reach.
                unit.RepairTargetBuildingEntityId = null;
            }

            return true;
        }

        unit.ClearPath();
        var materialsAvailable = GetMaterialsForFaction(unit.FactionId);
        if (materialsAvailable <= 0.0f)
        {
            return true;
        }

        var materialPerHealth = GetRepairMaterialCostPerHealth(target.Definition);
        var targetHealth = GruntRepairRatePerSecond * deltaSeconds;
        var affordableHealth = materialPerHealth <= 0.0f
            ? targetHealth
            : materialsAvailable / materialPerHealth;
        var repaired = target.Repair(MathF.Min(targetHealth, affordableHealth));
        if (repaired <= 0.0f)
        {
            return true;
        }

        unit.ActiveRepair = (target.Footprint.ClosestPoint(unit.Position), false);
        SpendMaterialsForFaction(unit.FactionId, repaired * materialPerHealth);
        if (!target.IsDamaged)
        {
            unit.RepairTargetBuildingEntityId = null;
            _events.Add(new SimulationEvent(
                unit.FactionId,
                "sim.event.repair_complete",
                SimulationMessage.Args(("buildingId", target.Definition.Id), ("building", target.Definition.DisplayName))));
        }

        return true;
    }

    private static float GetRepairMaterialCostPerHealth(BuildingDefinition definition)
    {
        return definition.Health <= 0
            ? 0.0f
            : definition.Cost * FullRepairCostFraction / definition.Health;
    }
}
