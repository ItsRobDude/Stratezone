using Godot;
using Stratezone.Localization;
using Stratezone.Presentation.World3D;
using Stratezone.Simulation;
using Stratezone.Simulation.Content;
using Stratezone.Simulation.Tools;

public partial class Main : Node2D
{
    private const float OffscreenCullPaddingWorld = 180.0f;
    private const float HudRefreshIntervalSeconds = 0.12f;
    private const string DefaultMissionId = ContentIds.Missions.FirstLanding;
    private const string InitialMissionEnvironmentVariable = "STRATEZONE_MISSION_ID";
    private const string DebugHotkeysEnvironmentVariable = "STRATEZONE_DEBUG_HOTKEYS";
    private const string DebugLabelsEnvironmentVariable = "STRATEZONE_DEBUG_LABELS";

    private static readonly string[] BuildHotkeyOrder =
    [
        ContentIds.Buildings.ColonyHub,
        ContentIds.Buildings.PowerPlant,
        ContentIds.Buildings.Pylon,
        ContentIds.Buildings.Barracks,
        ContentIds.Buildings.ExtractorRefinery,
        ContentIds.Buildings.DefenseTower
    ];

    private static readonly string[] TrainHotkeyOrder =
    [
        ContentIds.Units.Grunt,
        ContentIds.Units.Cadet,
        ContentIds.Units.Rifleman,
        ContentIds.Units.Guardian,
        ContentIds.Units.Rover
    ];

    private readonly Dictionary<int, GreyboxBuilding> _buildingViews = [];
    private readonly Dictionary<int, GreyboxSimUnit> _simUnitViews = [];
    private readonly Dictionary<string, MissionMarkerDefinition> _markersById = new(StringComparer.Ordinal);
    private readonly List<MissionCalloutSnapshot> _calloutBuffer = [];
    private readonly List<ResourceWellView> _resourceWellViews = [];
    private readonly HashSet<string> _availableUnitIds = new(StringComparer.Ordinal);
    private readonly HashSet<string> _availableBuildingIds = new(StringComparer.Ordinal);

    private ContentCatalog? _catalog;
    private LocalizationCatalog? _localization;
    private string _gameRoot = string.Empty;
    private RtsSimulation? _simulation;
    protected RtsSimulation? Simulation => _simulation;
    private Camera2D? _camera;
    private Control? _uiLayoutRoot;
    private Control? _gameHudRoot;
    private HudResourceBar? _hudResourceBar;
    private HudCommanderIndicator? _hudCommander;
    private Label? _hudObjective;
    private HudAlertsTicker? _hudAlertsTicker;
    private MissionBriefingOverlay? _briefingOverlay;
    private MissionRadio? _missionRadio;
    private Dispatcher? _dispatcher;
    private CommandPanelView? _commandPanel;
    private Panel? _missionResultPanel;
    private Label? _missionResultLabel;
    private PlacementGhost? _placementGhost;
    private EnergyWallView? _energyWallView;
    private FogOfWarView? _fogOfWarView;
    private MapRegionView? _mapRegionView;
    private MissionCalloutView? _missionCalloutView;
    private SelectionBoxView? _selectionBoxView;
    private Node2D? _worldRoot;
    private readonly HashSet<int> _selectedUnitEntityIds = [];
    private int? _selectedBuildingEntityId;
    private string? _placementBuildingId;
    private string _activeMissionId = DefaultMissionId;
    private MissionDefinition? _activeMission;
    private bool _leftMouseSelecting;
    private Vector2 _selectionStartWorld;
    private string _lastActionMessage = string.Empty;
    private float _hudRefreshElapsedSeconds = HudRefreshIntervalSeconds;
    private bool _briefingOverlayVisible;
    private bool _debugHotkeyHintsEnabled;
    private bool _debugLabelsEnabled;

    public override void _Ready()
    {
        var gameRoot = ProjectSettings.GlobalizePath("res://");
        _gameRoot = gameRoot;
        var gameDataReader = CreateGameDataReader();
        _catalog = ContentCatalog.LoadFromGameData(gameDataReader);
        var localizationResult = LocalizationCatalog.LoadFromGameData(gameDataReader);
        _localization = localizationResult.Catalog;
        foreach (var warning in localizationResult.Warnings)
        {
            GD.PushWarning(warning);
        }

        _debugHotkeyHintsEnabled = string.Equals(
            System.Environment.GetEnvironmentVariable(DebugHotkeysEnvironmentVariable),
            "1",
            StringComparison.Ordinal);
        _debugLabelsEnabled = string.Equals(
            System.Environment.GetEnvironmentVariable(DebugLabelsEnvironmentVariable),
            "1",
            StringComparison.Ordinal);
        _lastActionMessage = L("ui.action.initial_hint");
        _worldRoot = GetNode<Node2D>("WorldRoot");
        FillScreen();
        InitializeUiScaleDefault();

        SetupSimulation(ResolveInitialMissionId());
        SetupCamera();
        SetupSounds();
        SetupUnitLayer();
        LoadLightingPreference();
        SetupHud();
        BriefOverRadio();
        SetupMissionResultOverlay();
        SetupMapRegionView();
        SetupMissionCalloutView();
        SetupMapEditorOverlay();
        SyncWorldViews();
        SetupEnergyWallView();
        SetupFogOfWarView();
        SetupSelectionBoxView();
        SetupPlacementGhost();
        RefreshWorldPresentation(0);
        UpdateHud();

        GD.Print($"{GameInfo.Title} scaffold ready. Mission target: {_activeMissionId}");
    }

    protected virtual IGameDataReader CreateGameDataReader() => new GodotGameDataReader();

    public override void _Process(double delta)
    {
        var deltaSeconds = (float)delta;
        HandleCameraPan(delta);
        HandleMapEditorEdgePan(deltaSeconds);
        ApplyUiScaleIfViewportChanged();
        CheckLighting();
        UpdateUiScaleIndicator(deltaSeconds);

        ProcessSimulation(delta);
        UpdateHover();

        UpdatePlacementGhost();
        if (_mapEditorEnabled)
        {
            _mapEditorOverlay?.QueueRedraw();
        }

        _hudRefreshElapsedSeconds += deltaSeconds;
        if (_placementBuildingId is not null || _hudRefreshElapsedSeconds >= HudRefreshIntervalSeconds)
        {
            UpdateHud();
            _hudRefreshElapsedSeconds = 0.0f;
        }
    }

    public override void _UnhandledInput(InputEvent inputEvent)
    {
        if (inputEvent is InputEventKey keyEvent && keyEvent.Pressed && !keyEvent.Echo)
        {
            if (HandleMapEditorKey(keyEvent))
            {
                return;
            }

            if (_mapEditorEnabled)
            {
                return;
            }

            if (HandleBriefingHotkey(keyEvent.Keycode))
            {
                return;
            }

            if (keyEvent.Keycode == Key.F8 && keyEvent.CtrlPressed)
            {
                ToggleLighting(keyEvent.ShiftPressed);
                return;
            }

            var upgradeHotkeysFirst = IsSelectedBuilding(ContentIds.Buildings.DefenseTower);

            if (HandleUiScaleHotkey(keyEvent.Keycode))
            {
                return;
            }

            if (HandleDebugHotkey(keyEvent.Keycode))
            {
                return;
            }

            // A key sounds like the button it stands for.
            if (HandleStanceHotkey(keyEvent.Keycode) ||
                (upgradeHotkeysFirst && HandleUpgradeHotkey(keyEvent.Keycode)) ||
                HandleProductionHotkey(keyEvent.Keycode) ||
                (!upgradeHotkeysFirst && HandleUpgradeHotkey(keyEvent.Keycode)))
            {
                _sounds?.Click();
                return;
            }

            HandleBuildHotkey(keyEvent.Keycode);
            return;
        }

        if (HandleMapEditorMouse(inputEvent))
        {
            return;
        }

        if (inputEvent is InputEventMouseMotion)
        {
            if (_leftMouseSelecting)
            {
                _selectionBoxView?.UpdateEnd(GetGlobalMousePosition());
            }

            return;
        }

        if (inputEvent is not InputEventMouseButton mouseButton)
        {
            return;
        }

        if (mouseButton.ButtonIndex == MouseButton.Left)
        {
            if (mouseButton.Pressed)
            {
                if (_placementBuildingId is not null)
                {
                    TryPlaceSelectedBuilding(GroundLift.ToMap(GetGlobalMousePosition()));
                    return;
                }

                BeginSelection(GetGlobalMousePosition());
                return;
            }

            CompleteSelection(GetGlobalMousePosition());
        }
        else if (mouseButton.ButtonIndex == MouseButton.Right && mouseButton.Pressed)
        {
            if (_placementBuildingId is not null)
            {
                CancelPlacementMode();
                return;
            }

            var target = PointerPosition();
            if (!mouseButton.CtrlPressed || !ShootBridgeAt(target)) CommandSelectedUnits(target);
        }
        else if (mouseButton.ButtonIndex == MouseButton.WheelUp && mouseButton.Pressed)
        {
            AdjustZoom(-0.1f);
        }
        else if (mouseButton.ButtonIndex == MouseButton.WheelDown && mouseButton.Pressed)
        {
            AdjustZoom(0.1f);
        }
    }

    private void SetupSimulation(string missionId)
    {
        if (_catalog is null)
        {
            return;
        }

        var mission = _catalog.GetMission(missionId);
        var map = _catalog.GetMap(mission.MapId);
        SetupSimulation(mission, map);
    }

    private void SetupSimulation(MissionDefinition mission, MapDefinition map)
    {
        if (_catalog is null)
        {
            return;
        }

        _activeMissionId = mission.Id;
        var runtime = MissionRuntimeFactory.Create(_catalog, mission, map);
        _activeMission = mission;
        _markersById.Clear();
        foreach (var marker in mission.Markers)
        {
            _markersById[marker.Id] = marker;
        }

        _availableUnitIds.Clear();
        _availableBuildingIds.Clear();
        foreach (var unitId in mission.AvailableUnitIds)
        {
            _availableUnitIds.Add(unitId);
        }

        foreach (var buildingId in mission.AvailableBuildingIds)
        {
            _availableBuildingIds.Add(buildingId);
        }

        ResetSimulationLoop();
        ResetAlerts();
        _simulation = runtime.Simulation;
        ResetSounds();
        SetupTerrain();
        FollowGround();
        _mapRegionView?.UpdateFromMap(runtime.Map);
        UpdateMapEditorOverlayData();
    }

    private string ResolveInitialMissionId()
    {
        var missionId = System.Environment.GetEnvironmentVariable(InitialMissionEnvironmentVariable);
        if (string.IsNullOrWhiteSpace(missionId) ||
            _catalog?.Missions.ContainsKey(missionId) != true)
        {
            return DefaultMissionId;
        }

        return missionId!;
    }

    private void SetupHud()
    {
        _uiLayoutRoot = GetNode<Control>("UiRoot/HudRoot");
        _uiLayoutRoot.Name = "HudRoot";
        _uiLayoutRoot.MouseFilter = Control.MouseFilterEnum.Pass;
        _uiLayoutRoot.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);

        _gameHudRoot = new Control
        {
            Name = "GameHudRoot",
            MouseFilter = Control.MouseFilterEnum.Pass
        };
        _gameHudRoot.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _uiLayoutRoot.AddChild(_gameHudRoot);

        _hudResourceBar = new HudResourceBar
        {
            Name = "HudResourceBar"
        };
        _gameHudRoot.AddChild(_hudResourceBar);

        _hudCommander = new HudCommanderIndicator
        {
            Name = "HudCommander"
        };
        _gameHudRoot.AddChild(_hudCommander);

        _hudObjective = new Label
        {
            Name = "HudObjective",
            ThemeTypeVariation = "LabelTitle",
            HorizontalAlignment = HorizontalAlignment.Center,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _gameHudRoot.AddChild(_hudObjective);

        _hudAlertsTicker = new HudAlertsTicker
        {
            Name = "HudAlertsTicker",
            MouseFilter = Control.MouseFilterEnum.Pass
        };
        _gameHudRoot.AddChild(_hudAlertsTicker);

        _commandPanel = new CommandPanelView
        {
            Name = "CommandPanel",
            Pressed = () => _sounds?.Click()
        };
        _gameHudRoot.AddChild(_commandPanel);

        _briefingOverlay = new MissionBriefingOverlay
        {
            Name = "MissionBriefingOverlay"
        };
        _gameHudRoot.AddChild(_briefingOverlay);
        _missionRadio = new MissionRadio { Name = "MissionRadio" };
        _gameHudRoot.AddChild(_missionRadio);
        // The studies stage their own fights and need nobody calling them out.
        if (GetType() == typeof(Main))
            AddChild(_dispatcher = new Dispatcher { Name = "Dispatcher", LineIsTaken = () => _missionRadio.IsTalking });
        SetupUiScaleIndicator();
        ApplyUiScale();
    }

    private void HandleBuildHotkey(Key keycode)
    {
        var index = keycode switch
        {
            Key.Key1 => 0,
            Key.Key2 => 1,
            Key.Key3 => 2,
            Key.Key4 => 3,
            Key.Key5 => 4,
            Key.Key6 => 5,
            _ => -1
        };

        if (index < 0)
        {
            return;
        }

        var availableBuildingIds = BuildHotkeyOrder
            .Where(IsBuildingCommandAvailable)
            .ToArray();
        if (index >= availableBuildingIds.Length)
        {
            return;
        }

        _sounds?.Click();
        EnterPlacementMode(availableBuildingIds[index]);
    }

    private void LoadMission(string missionId)
    {
        if (_catalog is null)
        {
            return;
        }

        ClearWorldViews();
        _selectedUnitEntityIds.Clear();
        _selectedBuildingEntityId = null;
        _placementBuildingId = null;
        _placementGhost?.Clear();
        ClearPendingMapEditorSave();
        ClearMapEditorPendingDecisions();
        SetupSimulation(missionId);
        ResetCameraToMissionStart();
        _mapRegionView?.UpdateFromMap(_simulation?.Map);
        UpdateMapEditorOverlayData();
        SyncWorldViews();
        RefreshWorldPresentation(0);
        UpdateHud();
        BriefOverRadio();
    }

    private bool IsSelectedBuilding(string buildingId)
    {
        if (_simulation is null || _selectedBuildingEntityId is null)
        {
            return false;
        }

        return _simulation.Buildings.Any(building =>
            building.EntityId == _selectedBuildingEntityId.Value &&
            !building.IsDestroyed &&
            building.Definition.Id == buildingId);
    }

    private bool HandleProductionHotkey(Key keycode)
    {
        var index = keycode switch
        {
            Key.W => 0,
            Key.C => 1,
            Key.R => 2,
            Key.G => 3,
            Key.V => 4,
            _ => -1
        };

        if (index < 0)
        {
            return false;
        }

        if (_simulation is null || _selectedBuildingEntityId is null)
        {
            _lastActionMessage = L("ui.action.select_barracks_before_training");
            return true;
        }

        var unitId = TrainHotkeyOrder[index];
        if (!IsUnitCommandAvailable(unitId))
        {
            _lastActionMessage = L("ui.action.command_unavailable_mission");
            return true;
        }

        QueueGameplayCommand(new TrainUnitCommand(unitId, _selectedBuildingEntityId.Value));
        return true;
    }

    private bool HandleUpgradeHotkey(Key keycode)
    {
        if (keycode == Key.U)
        {
            if (!IsUnitCommandAvailable(ContentIds.Units.Guardian))
            {
                return false;
            }

            if (_simulation is null || _selectedBuildingEntityId is null)
            {
                _lastActionMessage = L("ui.action.select_barracks_before_retrofit");
                return true;
            }

            QueueGameplayCommand(new GuardianRetrofitCommand(_selectedBuildingEntityId.Value));
            return true;
        }

        var upgradeId = keycode switch
        {
            Key.G => ContentIds.Buildings.GunTower,
            Key.T => ContentIds.Buildings.RocketTower,
            _ => null
        };

        if (upgradeId is null)
        {
            return false;
        }

        if (!IsBuildingCommandAvailable(upgradeId))
        {
            _lastActionMessage = L("ui.action.command_unavailable_mission");
            return true;
        }

        if (_simulation is null || _selectedBuildingEntityId is null)
        {
            _lastActionMessage = L("ui.action.select_tower_before_upgrading");
            return true;
        }

        QueueGameplayCommand(new UpgradeBuildingCommand(_selectedBuildingEntityId.Value, upgradeId));
        return true;
    }

    private void EnterPlacementMode(string buildingId)
    {
        if (_catalog is null)
        {
            return;
        }

        if (!IsBuildingCommandAvailable(buildingId))
        {
            _lastActionMessage = L("ui.action.command_unavailable_mission");
            return;
        }

        if (!SelectedUnits().Any(unit => unit.Definition.CanConstruct))
        {
            _lastActionMessage = L("ui.action.select_grunt_before_building");
            return;
        }

        var blockedReason = GetBuildingCommandBlockedReason(buildingId);
        if (blockedReason is not null)
        {
            _lastActionMessage = blockedReason;
            return;
        }

        var definition = _catalog.GetBuilding(buildingId);
        _placementBuildingId = buildingId;
        _lastActionMessage = L(
            "ui.action.placing_building",
            SimulationMessage.Args(("building", BuildingName(definition))));
    }

    private void CancelPlacementMode()
    {
        if (_pendingPlacementCommand is { } commandId)
        {
            _simulation?.CancelPendingCommand(commandId);
            // A cancelled receipt must not clear a replacement placement's state.
            _commandCallbacks.Remove(commandId);
            _pendingPlacementCommand = null;
        }
        _placementBuildingId = null;
        _placementGhost?.Clear();
        _unitLayer?.PreviewBuilding(null, default, false);
        _lastActionMessage = L("ui.action.placement_cancelled");
    }

    private void TryPlaceSelectedBuilding(Vector2 worldPosition)
    {
        if (_simulation is null || _placementBuildingId is null)
        {
            return;
        }

        if (!SelectedUnits().Any(unit => unit.Definition.CanConstruct))
        {
            _lastActionMessage = L("ui.action.select_grunt_before_building");
            return;
        }

        if (_pendingPlacementCommand is not null) return;
        var buildingId = _placementBuildingId;
        var builderId = SelectedUnits().First(unit => unit.Definition.CanConstruct).EntityId;
        _pendingPlacementCommand = QueueGameplayCommand(new PlaceBuildingCommand(buildingId, ToSim(worldPosition), builderId), outcome =>
        {
            _pendingPlacementCommand = null;
            ShowCommandOutcome(outcome);
            if (outcome.Success && _placementBuildingId == buildingId)
            {
                _placementBuildingId = null;
                _placementGhost?.Clear();
                _unitLayer?.PreviewBuilding(null, default, false);
            }
        });
    }

    private void UpdatePlacementGhost()
    {
        if (_catalog is null || _simulation is null || _placementGhost is null)
        {
            return;
        }

        if (_placementBuildingId is null || _mapEditorEnabled)
        {
            _placementGhost.Clear();
            _unitLayer?.PreviewBuilding(null, default, false);
            return;
        }

        var definition = _catalog.GetBuilding(_placementBuildingId);
        var validation = _simulation.ValidatePlacement(_placementBuildingId, ToSim(GroundLift.ToMap(GetGlobalMousePosition())), out var center);
        var position = new Vector2(center.X, center.Y);
        // Show the ground this building may use: around the Hub for a Power Plant, inside live power for the rest.
        var fields = _simulation.Buildings
            .Where(source => source.FactionId == ContentIds.Factions.PlayerExpedition && source.IsPowered && !source.IsDestroyed)
            .Select(source => (Center: new Vector2(source.Position.X, source.Position.Y), Radius: RtsSimulation.ToWorldRadius(
                source.Definition.Id == ContentIds.Buildings.ColonyHub ? definition.MaxHubDistance :
                definition.RequiresPower && source.Definition.ProvidesPower ? source.Definition.PowerRadius : 0)))
            .Where(field => field.Radius > 0)
            .ToArray();
        var refusal = validation.IsLegal ? null : LocalizedPlacement(_simulation.ExplainPlacement(definition.Id, center, validation));
        _placementGhost.SetPreview(definition, position, refusal, _simulation.PreviewLinks(_placementBuildingId, center), fields);
        _unitLayer?.PreviewBuilding(_placementBuildingId, position, validation.IsLegal);
    }

    private void UpdateHud()    {
        if (_simulation is null)
        {
            return;
        }

        var livePlayerBuildings = _simulation.Buildings
            .Where(building => building.FactionId == ContentIds.Factions.PlayerExpedition && !building.IsDestroyed)
            .ToArray();
        var livePlayerUnits = _simulation.Units.Count(unit =>
            unit.FactionId == ContentIds.Factions.PlayerExpedition &&
            !unit.IsDestroyed);
        _hudResourceBar?.UpdateValues(
            Mathf.RoundToInt(_simulation.Materials),
            livePlayerBuildings.Count(building => building.IsPowered),
            livePlayerBuildings.Length,
            livePlayerUnits,
            L("ui.tooltip.resource.materials", SimulationMessage.Args(("materials", $"{Mathf.RoundToInt(_simulation.Materials):0}"))),
            L(
                "ui.tooltip.resource.power",
                SimulationMessage.Args(
                    ("powered", livePlayerBuildings.Count(building => building.IsPowered)),
                    ("total", livePlayerBuildings.Length))),
            L("ui.tooltip.resource.population", SimulationMessage.Args(("units", livePlayerUnits))));
        UpdateCommanderIndicator();
        if (_hudObjective is not null)
        {
            var objective = GetActiveObjectiveText();
            if (_hudObjective.Text != objective)
            {
                _hudObjective.Text = objective;
                PlaceObjective(GetSafeHudSize());
            }
        }

        _hudAlertsTicker?.UpdateAlerts(GetVisibleAlertSnapshots(), L("ui.tooltip.alerts"));
        UpdateBriefingOverlay();
        UpdateCommandPanel();
        UpdateMissionResultOverlay();
    }

    private static SimVector2 ToSim(Vector2 vector)
    {
        return new SimVector2(vector.X, vector.Y);
    }

}
