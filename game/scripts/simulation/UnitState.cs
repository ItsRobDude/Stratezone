using Stratezone.Simulation.Content;

namespace Stratezone.Simulation;

public sealed class UnitState
{
    private const float AttackFlashLength = 0.22f;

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
    // Where an enemy Rifleman stands to guard the wall. RtsSimulation.EnemyGuards.cs owns this.
    public SimVector2? GuardPost { get; internal set; }
    // The place an enemy soldier is fighting for right now. RtsSimulation.EnemyDefense.cs owns this.
    public SimVector2? SquadSite { get; internal set; }
    public bool IsColonyHubOccupant { get; internal set; }
    public int? LastIncomingAttackerId { get; private set; }
    internal int? KilledBy { get; private set; }
    public SimVector2? LastIncomingAttackOrigin { get; private set; }
    public SimVector2? LastAttackTargetPosition { get; private set; }
    // The unit or building the last shot was meant for, whether by order or on his own account.
    public int? LastAttackTargetId { get; private set; }
    // Set only when a run-over was the killing blow. Shots use LastIncomingAttackOrigin.
    public SimVector2? CrushedFrom { get; internal set; }
    // Presentation observes accepted placements and paid repair ticks, never pending orders.
    public (int BuildingId, SimVector2 Point)? LastPlacement { get; internal set; }
    public (SimVector2 Point, bool IsBridge)? ActiveRepair { get; internal set; }
    public float HitFlashSeconds { get; private set; }
    public float AttackFlashSeconds { get; private set; }
    /// <summary>He attacked in the latest step, so this is no leftover of an older flash.</summary>
    public bool JustAttacked => AttackFlashSeconds > AttackFlashLength - (float)RtsSimulation.TickSeconds / 2;
    public bool IsDestroyed => Health <= 0.0f;

    // RtsSimulation.Cover.cs owns these.
    public bool IsKneeling { get; internal set; }
    /// <summary>The player ordered it. He may still be on his way to where he goes down.</summary>
    public bool IsToldToKneel { get; internal set; }
    /// <summary>He stands still beside something that stops shots, on one side or another.</summary>
    public bool IsInCover { get; internal set; }
    /// <summary>What became of his latest shot. Null means it hit.</summary>
    public ShotMiss? LastShotMiss { get; private set; }
    public bool LastIncomingMissed { get; private set; }
    internal SimVector2? StoodAt { get; set; }
    internal float StoodSeconds { get; set; }
    // How many shots at him should have missed by now but did not. Below zero, he had more luck than promised.
    internal float OwedMisses { get; set; }

    internal float HealthRatio => Definition.Health <= 0 ? 0.0f : Health / Definition.Health;

    // Being shot and what the unit is doing about it. RtsSimulation.Reactions.cs owns these.
    internal bool WasShot { get; set; }
    internal float LastShotAt { get; set; } = float.NegativeInfinity;
    internal UnitReaction Reaction { get; set; }
    internal int? ReactionTargetId { get; set; }
    internal SimVector2 ReactionPoint { get; set; }
    internal SimVector2 ReactionStart { get; set; }
    internal float ReactionLeash { get; set; }
    internal SimVector2 ReactionPost { get; set; }
    internal float ReactionWaitUntil { get; set; }

    internal void ClearReaction()
    {
        Reaction = UnitReaction.None;
        ReactionTargetId = null;
    }

    internal bool ReservingStop { get; set; }
    internal int PathRevision { get; set; }
    internal SimVector2? CurrentWaypoint => CurrentWaypointIndex < _pathWaypoints.Count
        ? _pathWaypoints[CurrentWaypointIndex]
        : null;

    // The point the current path was requested for. MoveTarget may differ when pathing
    // substituted a nearby reachable point for a blocked one.
    internal SimVector2? RequestedMoveTarget { get; private set; }

    // Where the last finished walk was meant to go, and where it ended. Asking again from the same spot on the same
    // map gives the same answer, so a unit that got as close as it can waits there.
    private (SimVector2 Goal, SimVector2 At)? _arrival;

    // The route ends in front of a wall, or something its planner did not know about.
    internal bool IsPathCutShort { get; set; }

    internal void NoteArrival(SimVector2? goal) => _arrival = goal is { } point ? (point, Position) : null;

    internal bool HasAlreadyArrivedFor(SimVector2 goal) => _arrival == (goal, Position) && MoveTarget is null;

    // Where he shoots from when the straight way did not get him in range. No spot means there is none on this map.
    internal (object Target, int MapRevision, SimVector2? Spot)? FiringSpot { get; set; }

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
        FiringSpot = null;
        IsToldToKneel = false;
        ClearReaction();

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

    public void ApplyDamage(float rawDamage, string damageType) => ApplyDamage(rawDamage, damageType, null);

    internal void ApplyDamage(float rawDamage, string damageType, int? attackerId)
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
        if (IsDestroyed) KilledBy = attackerId;
    }

    internal void Destroy() => Health = 0.0f;

    internal void RestoreHealth() => Health = Definition.Health;

    internal void RegisterIncomingAttack(int attackerId, SimVector2 origin, bool missed = false)
    {
        LastIncomingMissed = missed;
        LastIncomingAttackerId = attackerId;
        LastIncomingAttackOrigin = origin;
        WasShot = true;
        HitFlashSeconds = 0.28f;
    }

    internal void RegisterOutgoingAttack(SimVector2 targetPosition, int? targetId, ShotMiss? miss = null)
    {
        LastShotMiss = miss;
        LastAttackTargetPosition = targetPosition;
        LastAttackTargetId = targetId;
        AttackFlashSeconds = AttackFlashLength;
    }

    internal void TickPresentation(float deltaSeconds)
    {
        ActiveRepair = null;
        HitFlashSeconds = MathF.Max(0.0f, HitFlashSeconds - deltaSeconds);
        AttackFlashSeconds = MathF.Max(0.0f, AttackFlashSeconds - deltaSeconds);
    }
}
