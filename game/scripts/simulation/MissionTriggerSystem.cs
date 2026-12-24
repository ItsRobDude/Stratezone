using Stratezone.Simulation.Content;

namespace Stratezone.Simulation;

internal sealed class MissionTriggerSystem
{
    private readonly MissionTriggerState[] _states;

    public MissionTriggerSystem(IEnumerable<MissionTriggerDefinition>? definitions)
    {
        _states = definitions?
            .Select(definition => new MissionTriggerState(definition))
            .ToArray() ?? [];
    }

    public void RecordPlayerBuildingPlaced(BuildingState building)
    {
        foreach (var state in _states)
        {
            state.Watch(building);
        }
    }

    public void Tick(RtsSimulation simulation, float elapsedSeconds)
    {
        foreach (var state in _states)
        {
            if (!state.ShouldFire(simulation, elapsedSeconds))
            {
                continue;
            }

            var committed = simulation.CommitMissionTriggerEnemyPressure(state.Definition.EnemyAttackGroupSize);
            if (committed > 0)
            {
                state.MarkFired(elapsedSeconds);
            }
        }
    }
}

internal sealed class MissionTriggerState
{
    private readonly List<BuildingState> _undiscovered = [];
    private float? _pendingFireSeconds;
    private float _lastFireSeconds = float.NegativeInfinity;
    private int _fireCount;

    public MissionTriggerState(MissionTriggerDefinition definition)
    {
        Definition = definition;
    }

    public MissionTriggerDefinition Definition { get; }

    public void Watch(BuildingState building)
    {
        if (_fireCount < Definition.MaxFireCount &&
            Definition.WatchedPlayerBuildingIds.Contains(building.Definition.Id, StringComparer.Ordinal))
        {
            _undiscovered.Add(building);
        }
    }

    public bool ShouldFire(RtsSimulation simulation, float elapsedSeconds)
    {
        // Start the clock on discovery. The enemy cannot infer how long a hidden building stood.
        for (var i = _undiscovered.Count - 1; i >= 0; i--)
        {
            var building = _undiscovered[i];
            if (!building.IsDestroyed && !simulation.IsVisibleToFaction(ContentIds.Factions.PrivateMilitary, building.Position)) continue;
            _undiscovered.RemoveAt(i);
            if (!building.IsDestroyed && elapsedSeconds >= _lastFireSeconds + Definition.CooldownSeconds)
                _pendingFireSeconds ??= MathF.Max(Definition.MinElapsedSeconds, elapsedSeconds + Definition.CoalesceWindowSeconds);
        }
        return _pendingFireSeconds is not null &&
            elapsedSeconds >= _pendingFireSeconds.Value &&
            _fireCount < Definition.MaxFireCount &&
            elapsedSeconds >= _lastFireSeconds + Definition.CooldownSeconds;
    }

    public void MarkFired(float elapsedSeconds)
    {
        _pendingFireSeconds = null;
        _lastFireSeconds = elapsedSeconds;
        _fireCount++;
        if (_fireCount >= Definition.MaxFireCount) _undiscovered.Clear();
    }
}
