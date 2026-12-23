using Godot;
using Stratezone.Simulation;

public partial class Main
{
    private bool HandleDebugHotkey(Key keycode)
    {
        if (keycode == Key.F4)
        {
            LoadMission(_activeMissionId);
            var missionName = _localization?.ContentName(_activeMissionId, _activeMission?.DisplayName) ?? _activeMissionId;
            _lastActionMessage = L("ui.action.mission_restarted", SimulationMessage.Args(("mission", missionName)));
            return true;
        }

        if (keycode == Key.F6)
        {
            var nextMissionId = _activeMissionId == ContentIds.Missions.FirstLanding
                ? ContentIds.Missions.WellsAtTheRidge
                : ContentIds.Missions.FirstLanding;
            LoadMission(nextMissionId);
            var missionName = _localization?.ContentName(nextMissionId, _catalog?.GetMission(nextMissionId).DisplayName) ?? nextMissionId;
            _lastActionMessage = L("ui.action.debug_mission_loaded", SimulationMessage.Args(("mission", missionName)));
            return true;
        }

        if (keycode == Key.F12)
        {
            _lastActionMessage = L("ui.action.quit_requested");
            GetTree().Quit();
            return true;
        }

        if (keycode != Key.F7)
        {
            return false;
        }

        if (_simulation is null)
        {
            return true;
        }

        QueueGameplayCommand(new KillCommanderCommand());
        return true;
    }

    // For the check scripts under tools/, which look at models and must not depend on winning a fight first.
    private bool DebugDestroyBuildingAt(Vector2 position) =>
        _simulation?.DebugDestroyBuilding(new SimVector2(position.X, position.Y)) ?? false;

    private string GetCommanderHudLine()
    {
        if (_simulation is null)
        {
            return string.Empty;
        }

        var commander = _simulation.Units.FirstOrDefault(unit =>
            unit.FactionId == ContentIds.Factions.PlayerExpedition &&
            unit.Definition.Id == ContentIds.Units.Commander);
        if (commander is null)
        {
            return L("ui.hud.commander_missing_line");
        }

        var statusKey = commander.IsDestroyed
            ? "ui.hud.commander_destroyed_status"
            : "ui.hud.commander_alive_status";
        return L(
            "ui.hud.commander_line",
            SimulationMessage.Args(
                ("health", $"{commander.Health:0}"),
                ("maxHealth", $"{commander.Definition.Health:0}"),
                ("status", L(statusKey))));
    }

    private void UpdateCommanderIndicator()
    {
        if (_simulation is null || _hudCommander is null)
        {
            return;
        }

        var commander = _simulation.Units.FirstOrDefault(unit =>
            unit.FactionId == ContentIds.Factions.PlayerExpedition &&
            unit.Definition.Id == ContentIds.Units.Commander);
        if (commander is null)
        {
            _hudCommander.UpdateCommander(0, 1, missing: true, L("ui.tooltip.commander.missing"), string.Empty);
            return;
        }

        // The rule belongs to the mission. Where losing him is allowed, nothing may claim otherwise.
        var mustSurvive = _activeMission?.ObjectiveIds.Contains(ContentIds.Objectives.ProtectCommander) == true;
        _hudCommander.UpdateCommander(
            Mathf.RoundToInt(commander.Health),
            Mathf.RoundToInt(commander.Definition.Health),
            commander.IsDestroyed,
            L(
                "ui.tooltip.commander.health",
                SimulationMessage.Args(
                    ("health", $"{Mathf.RoundToInt(commander.Health):0}"),
                    ("maxHealth", $"{Mathf.RoundToInt(commander.Definition.Health):0}"))) +
                (mustSurvive ? "\n" + L("ui.tooltip.commander.must_survive") : string.Empty),
            mustSurvive ? L("ui.hud.commander_must_survive") : string.Empty);
    }
}
