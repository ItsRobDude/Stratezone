using Stratezone.Simulation.Content;

namespace Stratezone.Simulation;

public sealed class UnitState
{
    private readonly List<SimVector2> _pathWaypoints = [];

    public UnitState(int entityId, UnitDefinition definition, string factionId, SimVector2 position)
    {
        EntityId = entityId;
        Definition = definition;
        FactionId = factionId;
        Position = position;
        Health = definition.Health;
    }

    public int EntityId { get; }
    public UnitDefinition Definition { get; }
    public string FactionId { get; }
    public SimVector2 Position { get; internal set; }
    public float Health { get; private set; }
    public float AttackCooldownRemaining { get; internal set; }
    public SimVector2? MoveTarget { get; internal set; }
    public IReadOnlyList<SimVector2> PathWaypoints => _pathWaypoints;
    public int CurrentWaypointIndex { get; private set; }
    public bool IsPathBlocked { get; private set; }
    public string? PathBlockedReason { get; private set; }
    public int? TargetUnitEntityId { get; internal set; }
    public int? TargetBuildingEntityId { get; internal set; }
    public string? TargetBridgeId { get; internal set; }
    public int? RepairTargetBuildingEntityId { get; internal set; }
    public string? RepairTargetBridgeId { get; internal set; }
    public SimVector2 TargetFormationOffset { get; internal set; }
    public bool IsBlockedByEnergyWall { get; internal set; }
    public bool IsEnemyAttackCommitted { get; internal set; }
    public bool IsEnemyRoaming { get; internal set; }
    public bool IsEnemyRetreating { get; internal set; }
    public bool IsColonyHubOccupant { get; internal set; }
    public int? LastIncomingAttackerId { get; private set; }
    public SimVector2? LastIncomingAttackOrigin { get; private set; }
    public SimVector2? LastAttackTargetPosition { get; private set; }
    // Presentation observes accepted placements and paid repair ticks, never pending orders.
    public (int BuildingId, SimVector2 Point)? LastPlacement { get; internal set; }
    public (SimVector2 Point, bool IsBridge)? ActiveRepair { get; internal set; }
    public float HitFlashSeconds { get; private set; }
    public float AttackFlashSeconds { get; private set; }
    public bool IsDestroyed => Health <= 0.0f;
    internal float HealthRatio => Definition.Health <= 0 ? 0.0f : Health / Definition.Health;

    internal bool ReservingStop { get; set; }
    internal int PathRevision { get; set; }
    internal SimVector2? CurrentWaypoint => CurrentWaypointIndex < _pathWaypoints.Count
        ? _pathWaypoints[CurrentWaypointIndex]
        : null;

    // The point the current path was requested for. MoveTarget may differ when pathing
    // substituted a nearby reachable point for a blocked one.
    internal SimVector2? RequestedMoveTarget { get; private set; }

    internal void SetPath(SimVector2 destination, IReadOnlyList<SimVector2> waypoints)
    {
        SetPath(destination, destination, waypoints);
    }

    internal void SetPath(SimVector2 requested, SimVector2 destination, IReadOnlyList<SimVector2> waypoints)
    {
        ReservingStop = false;
        RequestedMoveTarget = requested;
        MoveTarget = destination;
        _pathWaypoints.Clear();
        _pathWaypoints.AddRange(waypoints);
        CurrentWaypointIndex = 0;
        IsPathBlocked = false;
        PathBlockedReason = null;
    }

    internal void SetPathBlocked(SimVector2 destination, string reason)
    {
        ReservingStop = false;
        RequestedMoveTarget = destination;
        MoveTarget = destination;
        _pathWaypoints.Clear();
        CurrentWaypointIndex = 0;
        IsPathBlocked = true;
        PathBlockedReason = reason;
    }

    internal void ClearPath()
    {
        ReservingStop = false;
        RequestedMoveTarget = null;
        MoveTarget = null;
        _pathWaypoints.Clear();
        CurrentWaypointIndex = 0;
        IsPathBlocked = false;
        PathBlockedReason = null;
    }

    internal void ClearCommandTargets(bool clearAttackPresentation = false)
    {
        TargetUnitEntityId = null;
        TargetBuildingEntityId = null;
        TargetBridgeId = null;
        RepairTargetBuildingEntityId = null;
        RepairTargetBridgeId = null;
        ActiveRepair = null;
        TargetFormationOffset = default;

        if (!clearAttackPresentation)
        {
            return;
        }

        LastAttackTargetPosition = null;
        AttackFlashSeconds = 0.0f;
    }

    internal void AdvanceWaypoint()
    {
        if (CurrentWaypointIndex < _pathWaypoints.Count)
        {
            CurrentWaypointIndex++;
        }
    }

    public void ApplyDamage(float rawDamage, string damageType)
    {
        if (IsDestroyed || rawDamage <= 0.0f)
        {
            return;
        }

        var resistance = Definition.DamageResistances.TryGetValue(damageType, out var value)
            ? value
            : 0.0f;
        var finalDamage = rawDamage * MathF.Max(0.0f, 1.0f - resistance);
        Health = MathF.Max(0.0f, Health - finalDamage);
    }

    internal void RegisterIncomingAttack(int attackerId, SimVector2 origin)
    {
        LastIncomingAttackerId = attackerId;
        LastIncomingAttackOrigin = origin;
        HitFlashSeconds = 0.28f;
    }

    internal void RegisterOutgoingAttack(SimVector2 targetPosition)
    {
        LastAttackTargetPosition = targetPosition;
        AttackFlashSeconds = 0.22f;
    }

    internal void TickPresentation(float deltaSeconds)
    {
        ActiveRepair = null;
        HitFlashSeconds = MathF.Max(0.0f, HitFlashSeconds - deltaSeconds);
        AttackFlashSeconds = MathF.Max(0.0f, AttackFlashSeconds - deltaSeconds);
    }
}
