using Godot;
using Stratezone.Presentation.World3D;
using Stratezone.Simulation;

public partial class Main
{
    private const int MaxSimulationStepsPerFrame = 4;
    private readonly FixedStepClock _frameClock = new();
    private readonly Dictionary<long, Action<CommandOutcome>> _commandCallbacks = [];
    private long? _pendingPlacementCommand;
    private int _printedEnemyDecisions;

    private void ProcessSimulation(double delta)
    {
        if (_simulation is null) return;
        FollowGround();
        if (_mapEditorEnabled || _simulation.MissionState.Status != MissionStatus.Active)
        {
            _frameClock.Reset();
            if (!_mapEditorEnabled && _simulation.FadeAfterMission((float)delta)) SyncWorldViews();
        }
        else
        {
            var discardedBefore = _frameClock.DiscardedSeconds;
            _frameClock.Advance(delta, () =>
            {
                var stepped = StepSimulation(_simulation);
                HandleCommandReceipts();
                HearStep();
                SyncWorldViews();
                PollPlayerKnowledgeAlerts();
                PrintEnemyDecisions();
                return stepped;
            }, MaxSimulationStepsPerFrame);
            if (_frameClock.DiscardedSeconds > discardedBefore)
                GD.Print($"Simulation catch-up capped: discarded {_frameClock.DiscardedSeconds - discardedBefore:0.000}s of wall time.");
        }
        HandleCommandReceipts();
        var alpha = _mapEditorEnabled || _simulation.MissionState.Status != MissionStatus.Active ? 1f : _frameClock.Alpha;
        foreach (var view in _simUnitViews.Values) view.RenderInterpolated(alpha);
        HearFrame((float)delta);
        RefreshWorldPresentation((float)delta);
    }

    protected virtual bool StepSimulation(RtsSimulation simulation) => simulation.Step();

    private void ResetSimulationLoop()
    {
        _frameClock.Reset();
        _commandCallbacks.Clear();
        _pendingPlacementCommand = null;
        _printedEnemyDecisions = 0;
    }

    // For tuning only, with STRATEZONE_DEBUG_LABELS on. The player never sees what the enemy is thinking.
    private void PrintEnemyDecisions()
    {
        if (!_debugLabelsEnabled || _simulation is null) return;
        var log = _simulation.EnemyDecisions;
        foreach (var decision in log.Entries.Skip(log.Entries.Count - (log.TotalCount - _printedEnemyDecisions)))
            GD.Print($"Enemy {decision.Seconds:0.0}s [{decision.Goal}] {decision.Reason}");
        _printedEnemyDecisions = log.TotalCount;
    }

    private long QueueGameplayCommand(SimulationCommand command, Action<CommandOutcome>? completed = null)
    {
        if (_simulation is null || _mapEditorEnabled) return 0;
        var id = _simulation.EnqueueCommand(command);
        _commandCallbacks[id] = completed ?? ShowCommandOutcome;
        return id;
    }

    private void HandleCommandReceipts()
    {
        if (_simulation is null) return;
        foreach (var receipt in _simulation.DrainCommandReceipts())
            if (_commandCallbacks.Remove(receipt.CommandId, out var completed)) completed(receipt.Outcome);
    }

    private void ShowCommandOutcome(CommandOutcome outcome)
    {
        if (outcome.MessageKey.Length > 0)
            _lastActionMessage = L(outcome.MessageKey, ResolveMessageArgs(outcome.MessageArgs));
        _hudRefreshElapsedSeconds = HudRefreshIntervalSeconds;
    }

    private void QueueUnitOrders(IReadOnlyList<SimulationCommand> commands, string successKey,
        IReadOnlyDictionary<string, string> args, string failureKey)
    {
        if (commands.Count == 0) { _lastActionMessage = L(failureKey); return; }
        var remaining = commands.Count;
        var successes = 0;
        CommandOutcome? failure = null;
        foreach (var command in commands)
            QueueGameplayCommand(command, outcome =>
            {
                if (outcome.Success) successes++;
                else if (outcome.MessageKey.Length > 0) failure = outcome;
                if (--remaining != 0) return;
                var resolved = new Dictionary<string, string>(args) { ["count"] = successes.ToString() };
                if (successes > 0) _lastActionMessage = L(successKey, resolved);
                else if (failure is not null) ShowCommandOutcome(failure);
                else _lastActionMessage = L(failureKey);
                _hudRefreshElapsedSeconds = HudRefreshIntervalSeconds;
            });
    }

    protected virtual bool UseBuildingModel(BuildingState building) => true;

    private void RefreshWorldPresentation(float delta)
    {
        if (_simulation is null) return;
        var zoom = CurrentCameraZoom();
        if (_camera != null && _camera.Zoom != MapZoom(zoom)) _camera.Zoom = MapZoom(zoom);
        var bounds = GetExpandedCameraWorldBounds(OffscreenCullPaddingWorld);
        if (_unitLayer != null && _camera != null)
        {
            _unitLayer.Visible = !_mapEditorEnabled;
            if (!_mapEditorEnabled) _unitLayer.Align(_camera);
            if (_terrain != null)
            {
                _terrain.Visible = !_mapEditorEnabled;
                if (!_mapEditorEnabled) _terrain.Align(_unitLayer);
            }
            _mapRegionView?.ShowTerrainModels(_terrain?.Visible == true);
        }
        foreach (var building in _simulation.Buildings)
            if (_buildingViews.TryGetValue(building.EntityId, out var view))
            {
                view.Visible = !building.IsDestroyed &&
                    (building.FactionId != ContentIds.Factions.PrivateMilitary || _simulation.IsVisibleToFaction(ContentIds.Factions.PlayerExpedition, building.Position)) &&
                    IsCircleInsideWorldBounds(building.Position, building.Footprint.BoundingRadius, bounds);
                view.SetCameraZoom(zoom);
                _unitLayer?.PlaceBuilding(view, building, _mapEditorEnabled, UseBuildingModel(building));
            }
        foreach (var view in _simUnitViews.Values)
        {
            var unit = view.State;
            view.Visible = !unit.IsDestroyed &&
                (unit.FactionId != ContentIds.Factions.PrivateMilitary || _simulation.IsVisibleToFaction(ContentIds.Factions.PlayerExpedition, unit.Position)) &&
                bounds.Grow(view.SelectionRadius).HasPoint(view.Position);
            view.SetCameraZoom(zoom);
            view.SetEditorMode(_mapEditorEnabled);
            _unitLayer?.Present(view, delta);
        }
        _unitLayer?.AdvanceEffects(delta);
        foreach (var building in _simulation.Buildings)
            if (_buildingViews.TryGetValue(building.EntityId, out var view)) _unitLayer?.FinishBuilding(view, building);
        if (!_mapEditorEnabled) _unitLayer?.PresentLinks(_simulation);
        if (UltraLighting && !_mapEditorEnabled) _terrain?.UpdateRayModels();
        for (var index = 0; index < _resourceWellViews.Count; index++)
        {
            var view = _resourceWellViews[index];
            var well = _simulation.ResourceWells[index];
            // Only hide the placeholder marker while the occupying building is actually presented.
            var covered = well.ExtractorEntityId is int id && _buildingViews.TryGetValue(id, out var extractor) && extractor.Visible;
            view.Visible = (_mapEditorEnabled || !covered) && IsCircleInsideWorldBounds(well.Position, 48f, bounds);
            view.SetEditorMode(_mapEditorEnabled, _terrain?.Visible == true);
            view.SetCameraZoom(zoom);
        }
        _fogOfWarView?.UpdateFromState(_simulation.PlayerFog, bounds);
        UpdateMissionCallouts(bounds, zoom);
    }
}
