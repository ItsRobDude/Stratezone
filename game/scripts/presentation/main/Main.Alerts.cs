using Stratezone.Simulation;

public partial class Main
{
    private const int MaxHudAlerts = 3;
    private const float HudAlertLifetimeSeconds = 4.0f;
    private const float UnderAttackAlertCooldownSeconds = 4.0f;
    private const float PowerAlertCooldownSeconds = 3.0f;

    private readonly List<HudAlertEntry> _hudAlerts = [];
    private readonly HashSet<int> _spottedEnemyUnitIds = [];
    private readonly HashSet<int> _spottedEnemyBuildingIds = [];
    private readonly Dictionary<int, float> _lastPlayerUnitHealth = [];
    private readonly Dictionary<int, float> _lastPlayerBuildingHealth = [];
    private readonly Dictionary<int, bool> _lastPlayerBuildingPower = [];
    private float _nextUnderAttackAlertSeconds;
    private float _nextCommanderAlertSeconds;
    private float _nextBaseAlertSeconds;
    private float _nextPowerAlertSeconds;

    // Times and unit numbers start over with every mission, so nothing remembered from the last one means anything.
    private void ResetAlerts()
    {
        _hudAlerts.Clear();
        _spottedEnemyUnitIds.Clear();
        _spottedEnemyBuildingIds.Clear();
        _lastPlayerUnitHealth.Clear();
        _lastPlayerBuildingHealth.Clear();
        _lastPlayerBuildingPower.Clear();
        _nextUnderAttackAlertSeconds = 0;
        _nextCommanderAlertSeconds = 0;
        _nextBaseAlertSeconds = 0;
        _dispatcher?.Silence();
        _nextPowerAlertSeconds = 0;
    }

    private void PollPlayerKnowledgeAlerts()
    {
        if (_simulation is null)
        {
            return;
        }

        foreach (var simEvent in _simulation.DrainEvents())
        {
            if (simEvent.FactionId == ContentIds.Factions.PlayerExpedition)
            {
                PushAlert(simEvent.MessageKey, simEvent.MessageArgs);
            }
        }

        PollEnemySpottedAlerts();
        PollOwnAssetDamageAlerts();
        PollOwnPowerAlerts();
    }

    private void PollEnemySpottedAlerts()
    {
        if (_simulation is null)
        {
            return;
        }

        var newUnits = 0;
        foreach (var unit in _simulation.Units.Where(unit =>
            unit.FactionId == ContentIds.Factions.PrivateMilitary &&
            !unit.IsDestroyed &&
            _simulation.IsVisibleToFaction(ContentIds.Factions.PlayerExpedition, unit.Position)))
        {
            if (_spottedEnemyUnitIds.Add(unit.EntityId))
            {
                newUnits++;
            }
        }

        if (newUnits > 0)
        {
            PushAlert("ui.alert.enemy_units_spotted", SimulationMessage.Args(("count", newUnits)));
        }

        var newBuildings = 0;
        foreach (var building in _simulation.Buildings.Where(building =>
            building.FactionId == ContentIds.Factions.PrivateMilitary &&
            !building.IsDestroyed &&
            _simulation.IsVisibleToFaction(ContentIds.Factions.PlayerExpedition, building.Position)))
        {
            if (_spottedEnemyBuildingIds.Add(building.EntityId))
            {
                newBuildings++;
            }
        }

        if (newBuildings > 0)
        {
            PushAlert("ui.alert.enemy_structures_spotted", SimulationMessage.Args(("count", newBuildings)));
        }
    }

    // Losing him can end the mission, so a fight somewhere else must not hide that he is being shot.
    private void PollCommanderDamageAlert()
    {
        if (_simulation is null || _simulation.ElapsedSeconds < _nextCommanderAlertSeconds) return;
        foreach (var unit in _simulation.Units)
            if (unit.FactionId == ContentIds.Factions.PlayerExpedition && unit.Definition.Id == ContentIds.Units.Commander &&
                _lastPlayerUnitHealth.TryGetValue(unit.EntityId, out var previousHealth) && unit.Health < previousHealth - 0.1f)
            {
                PushAlert("ui.alert.unit_under_attack", SimulationMessage.Args(("unitId", unit.Definition.Id), ("unit", unit.Definition.DisplayName)));
                _nextCommanderAlertSeconds = _simulation.ElapsedSeconds + UnderAttackAlertCooldownSeconds;
                return;
            }
    }

    // The same goes for the Hub.
    private void PollBaseDamageAlert()
    {
        if (_simulation is null || _simulation.ElapsedSeconds < _nextBaseAlertSeconds) return;
        foreach (var building in _simulation.Buildings)
            if (building.FactionId == ContentIds.Factions.PlayerExpedition && building.Definition.Id == ContentIds.Buildings.ColonyHub &&
                _lastPlayerBuildingHealth.TryGetValue(building.EntityId, out var previousHealth) && building.Health < previousHealth - 0.1f)
            {
                PushAlert("ui.alert.base_under_attack", SimulationMessage.Args(("buildingId", building.Definition.Id), ("building", building.Definition.DisplayName)));
                _nextBaseAlertSeconds = _simulation.ElapsedSeconds + UnderAttackAlertCooldownSeconds;
                return;
            }
    }

    private void PollOwnAssetDamageAlerts()
    {
        PollCommanderDamageAlert();
        PollBaseDamageAlert();
        if (_simulation is null || _simulation.ElapsedSeconds < _nextUnderAttackAlertSeconds)
        {
            SeedOwnHealthSnapshots();
            return;
        }

        foreach (var building in _simulation.Buildings.Where(building =>
            building.FactionId == ContentIds.Factions.PlayerExpedition && building.Definition.Id != ContentIds.Buildings.ColonyHub))
        {
            if (_lastPlayerBuildingHealth.TryGetValue(building.EntityId, out var previousHealth) &&
                building.Health < previousHealth - 0.1f)
            {
                var key = building.Definition.Id switch
                {
                    ContentIds.Buildings.ExtractorRefinery => "ui.alert.extractor_under_attack",
                    _ => "ui.alert.building_under_attack"
                };
                PushAlert(key, SimulationMessage.Args(("buildingId", building.Definition.Id), ("building", building.Definition.DisplayName)));
                _nextUnderAttackAlertSeconds = _simulation.ElapsedSeconds + UnderAttackAlertCooldownSeconds;
                break;
            }
        }

        if (_simulation.ElapsedSeconds >= _nextUnderAttackAlertSeconds)
        {
            foreach (var unit in _simulation.Units.Where(unit =>
                unit.FactionId == ContentIds.Factions.PlayerExpedition && unit.Definition.Id != ContentIds.Units.Commander))
            {
                if (_lastPlayerUnitHealth.TryGetValue(unit.EntityId, out var previousHealth) &&
                    unit.Health < previousHealth - 0.1f)
                {
                    PushAlert("ui.alert.unit_under_attack", SimulationMessage.Args(("unitId", unit.Definition.Id), ("unit", unit.Definition.DisplayName)));
                    _nextUnderAttackAlertSeconds = _simulation.ElapsedSeconds + UnderAttackAlertCooldownSeconds;
                    break;
                }
            }
        }

        SeedOwnHealthSnapshots();
    }

    private void PollOwnPowerAlerts()
    {
        if (_simulation is null)
        {
            return;
        }

        foreach (var building in _simulation.Buildings.Where(building =>
            building.FactionId == ContentIds.Factions.PlayerExpedition &&
            building.Definition.RequiresPower &&
            !building.IsDestroyed))
        {
            if (_lastPlayerBuildingPower.TryGetValue(building.EntityId, out var wasPowered) &&
                wasPowered &&
                !building.IsPowered &&
                _simulation.ElapsedSeconds >= _nextPowerAlertSeconds)
            {
                PushAlert("ui.alert.power_offline", SimulationMessage.Args(("buildingId", building.Definition.Id), ("building", building.Definition.DisplayName)));
                _nextPowerAlertSeconds = _simulation.ElapsedSeconds + PowerAlertCooldownSeconds;
            }

            _lastPlayerBuildingPower[building.EntityId] = building.IsPowered;
        }

        var liveIds = _simulation.Buildings
            .Where(building => building.FactionId == ContentIds.Factions.PlayerExpedition && !building.IsDestroyed)
            .Select(building => building.EntityId)
            .ToHashSet();
        foreach (var staleId in _lastPlayerBuildingPower.Keys.Where(id => !liveIds.Contains(id)).ToArray())
        {
            _lastPlayerBuildingPower.Remove(staleId);
        }
    }

    private void SeedOwnHealthSnapshots()
    {
        if (_simulation is null)
        {
            return;
        }

        foreach (var unit in _simulation.Units.Where(unit => unit.FactionId == ContentIds.Factions.PlayerExpedition && !unit.IsDestroyed))
        {
            _lastPlayerUnitHealth[unit.EntityId] = unit.Health;
        }

        foreach (var building in _simulation.Buildings.Where(building => building.FactionId == ContentIds.Factions.PlayerExpedition && !building.IsDestroyed))
        {
            _lastPlayerBuildingHealth[building.EntityId] = building.Health;
        }

        var liveUnitIds = _simulation.Units
            .Where(unit => unit.FactionId == ContentIds.Factions.PlayerExpedition && !unit.IsDestroyed)
            .Select(unit => unit.EntityId)
            .ToHashSet();
        foreach (var staleId in _lastPlayerUnitHealth.Keys.Where(id => !liveUnitIds.Contains(id)).ToArray())
        {
            _lastPlayerUnitHealth.Remove(staleId);
        }

        var liveBuildingIds = _simulation.Buildings
            .Where(building => building.FactionId == ContentIds.Factions.PlayerExpedition && !building.IsDestroyed)
            .Select(building => building.EntityId)
            .ToHashSet();
        foreach (var staleId in _lastPlayerBuildingHealth.Keys.Where(id => !liveBuildingIds.Contains(id)).ToArray())
        {
            _lastPlayerBuildingHealth.Remove(staleId);
        }
    }

    private void PushAlert(string key, IReadOnlyDictionary<string, string>? args = null)
    {
        if (_simulation?.MissionState.Status == MissionStatus.Active && SpokenAlert(key, args) is { } line) _dispatcher?.Report(line);
        var text = L(key, ResolveMessageArgs(args));
        if (_hudAlerts.Count > 0 && _hudAlerts[^1].Text == text)
        {
            return;
        }

        _hudAlerts.Add(new HudAlertEntry(text, _simulation?.ElapsedSeconds ?? 0.0f));
        while (_hudAlerts.Count > MaxHudAlerts)
        {
            _hudAlerts.RemoveAt(0);
        }
    }

    // She leaves out names and numbers. Those are on the screen.
    private static string? SpokenAlert(string key, IReadOnlyDictionary<string, string>? args) => key switch
    {
        "ui.alert.enemy_units_spotted" => "enemy_spotted",
        "ui.alert.enemy_structures_spotted" => "enemy_building_spotted",
        "ui.alert.base_under_attack" => "base_under_attack",
        "ui.alert.extractor_under_attack" => "extractor_under_attack",
        "ui.alert.building_under_attack" => "building_under_attack",
        "ui.alert.unit_under_attack" => args?.GetValueOrDefault("unitId") == ContentIds.Units.Commander ? "commander_under_attack" : "unit_under_attack",
        "ui.alert.power_offline" => "power_offline",
        "sim.event.construction_complete" => "construction_complete",
        "sim.event.training_complete" => "training_complete",
        "sim.event.barracks_upgrade_complete" => "upgrade_complete",
        "sim.event.repair_complete" => "repair_complete",
        "sim.event.bridge_collapsed" => "bridge_collapsed",
        "sim.event.bridge_repair_complete" => "bridge_repaired",
        _ => null
    };

    private IReadOnlyList<HudAlertSnapshot> GetVisibleAlertSnapshots()
    {
        var elapsed = _simulation?.ElapsedSeconds ?? 0.0f;
        _hudAlerts.RemoveAll(alert => elapsed - alert.CreatedSeconds >= HudAlertLifetimeSeconds);
        return _hudAlerts
            .OrderByDescending(alert => alert.CreatedSeconds)
            .Select(alert => new HudAlertSnapshot(alert.Text, elapsed - alert.CreatedSeconds))
            .ToArray();
    }

    private sealed record HudAlertEntry(string Text, float CreatedSeconds);
}
