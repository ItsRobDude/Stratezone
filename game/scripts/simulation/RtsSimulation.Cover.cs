using Stratezone.Simulation.Content;

namespace Stratezone.Simulation;

// Kneeling and cover make aimed shots miss. Explosions and wheels don't care.
public sealed partial class RtsSimulation
{
    private readonly IReadOnlyList<(ConvexShape Shape, float MissChance)> _cover;
    private ulong _dice;

    internal CombatRulesDefinition CombatRules { get; set; }

    private static IReadOnlyList<(ConvexShape, float)> FindCover(MapDefinition? map) =>
        (map?.TerrainRegions ?? [])
            .Where(region => region.Cover > 0.0f && region.ToShape() is not null)
            .Select(region => (region.ToShape()!, region.Cover))
            .ToArray();

    // Runs after everybody has moved and fired, so who comes first in the list makes no difference.
    private void TickStances(float deltaSeconds)
    {
        foreach (var unit in _units)
        {
            if (unit.IsDestroyed) continue;
            // A blocked route keeps its goal, but he is not going anywhere.
            if ((unit.MoveTarget is not null && !unit.IsPathBlocked) || unit.Position != unit.StoodAt)
            {
                unit.StoodAt = unit.Position;
                unit.StoodSeconds = 0.0f;
                unit.IsKneeling = unit.IsInCover = false;
                continue;
            }

            if (unit.StoodSeconds == 0.0f) unit.IsInCover = HasCoverAt(unit, unit.Position);
            unit.StoodSeconds += deltaSeconds;
            unit.IsKneeling = unit.Definition.CanKneel && (unit.FactionId == ContentIds.Factions.PlayerExpedition
                ? unit.IsToldToKneel
                : unit.StoodSeconds >= EnemyDoctrine.KneelDelaySeconds);
        }
    }

    // The player's men kneel on his word, the enemy's by themselves. Someone on his way goes down where he arrives.
    // From then on he fights from there: he does not go after anybody, and nobody calls him away. His next order ends
    // it, but told to attack something in range he fires from his knee.
    public bool CommandUnitKneel(int unitEntityId, bool kneel)
    {
        if (FindLiveUnit(unitEntityId) is not { Definition.CanKneel: true } unit) return false;
        unit.IsToldToKneel = kneel;
        if (kneel && unit.Reaction != UnitReaction.None)
        {
            unit.ClearPath();
            unit.ClearReaction();
        }

        return true;
    }

    // Whoever he was told to attack has left his range, and he stays.
    private void StayOnKnee(UnitState unit)
    {
        if (!unit.IsToldToKneel || !unit.IsKneeling || !HasOrderedTarget(unit) || IsOrderedTargetInRange(unit)) return;
        unit.ClearPath();
        unit.ClearCommandTargets();
        unit.IsToldToKneel = true;
    }

    private static bool HasOrderedTarget(UnitState unit) =>
        unit.TargetUnitEntityId is not null || unit.TargetBuildingEntityId is not null || unit.TargetBridgeId is not null;

    private bool IsOrderedTargetInRange(UnitState unit)
    {
        var range = ToWorldRadius(unit.Definition.AttackRange);
        if (unit.TargetUnitEntityId is { } unitId) return FindLiveUnit(unitId) is { } target && target.Position.DistanceTo(unit.Position) <= range;
        if (unit.TargetBuildingEntityId is { } buildingId) return FindLiveBuilding(buildingId) is { } building && building.Footprint.DistanceTo(unit.Position) <= range;
        return unit.TargetBridgeId is { } bridgeId && FindBridge(bridgeId) is { IsIntact: true } bridge && bridge.DistanceTo(unit.Position) <= range;
    }

    private static bool CanUseCover(UnitState unit) => unit.Definition.Tags.Contains("infantry", StringComparer.Ordinal);

    private bool HasCoverAt(UnitState unit, SimVector2 position) => CanUseCover(unit) && _cover.Any(piece => IsBeside(piece.Shape, position));

    private bool IsBeside(ConvexShape piece, SimVector2 position) => piece.DistanceTo(position) <= ToWorldRadius(CombatRules.CoverReach);

    // Cover only helps against shots that have to cross it, so going around the side beats it. Somebody standing in
    // a piece he can walk into, such as a crater, is covered from everywhere.
    internal float MissChance(SimVector2 from, UnitState target, out ConvexShape? cover)
    {
        cover = null;
        var coverChance = 0.0f;
        if (CanUseCover(target))
        {
            foreach (var piece in _cover)
            {
                if (piece.MissChance <= coverChance || !IsBeside(piece.Shape, target.Position) ||
                    piece.Shape.DistanceToSegment(from, target.Position) > 0.0f) continue;
                coverChance = piece.MissChance;
                cover = piece.Shape;
            }
        }

        var kneelChance = target.IsKneeling ? CombatRules.KneelMissChance : 0.0f;
        return MathF.Min(CombatRules.MaxMissChance, 1.0f - ((1.0f - coverChance) * (1.0f - kneelChance)));
    }

    // Dice with a memory: every hit makes the next miss likelier and every miss the next hit, so luck evens out within
    // a few shots. Over time exactly the promised share misses. Null means it hits.
    private ShotMiss? RollMiss(SimVector2 from, string damageType, float areaRadius, IReadOnlyList<string> targetFilters, UnitState target)
    {
        if (areaRadius > 0.0f || !CombatRules.AimedDamageTypes.Contains(damageType, StringComparer.Ordinal) ||
            !CombatResolver.MatchesUnitFilters(target.Definition, targetFilters)) return null;
        var chance = MissChance(from, target, out var cover);
        if (chance <= 0.0f) return null;
        var missed = RollDice() < chance + (CombatRules.MissMemory * target.OwedMisses);
        target.OwedMisses += chance - (missed ? 1.0f : 0.0f);
        return missed ? new ShotMiss(cover is null ? null : FirstPointOn(cover, from, target.Position)) : null;
    }

    private static SimVector2 FirstPointOn(ConvexShape shape, SimVector2 from, SimVector2 to)
    {
        const int steps = 24;
        for (var step = 0; step < steps; step++)
        {
            var point = from + ((to - from) * (step / (float)steps));
            if (shape.DistanceTo(point) <= 1.0f) return point;
        }

        return shape.ClosestPoint(from);
    }

    // SplitMix64. The whole state is one number, so the same orders always give the same battle and a save can keep it.
    private float RollDice()
    {
        var mixed = _dice += 0x9E3779B97F4A7C15UL;
        mixed = (mixed ^ (mixed >> 30)) * 0xBF58476D1CE4E5B9UL;
        mixed = (mixed ^ (mixed >> 27)) * 0x94D049BB133111EBUL;
        return ((mixed ^ (mixed >> 31)) >> 40) / (float)(1UL << 24);
    }
}

/// <summary>A shot that did no harm. It struck the cover at this point, or went past the soldier.</summary>
public readonly record struct ShotMiss(SimVector2? CoverHit);
