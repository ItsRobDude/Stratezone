using Godot;
using Stratezone.Presentation.World3D;
using Stratezone.Simulation;

public partial class Main
{
    private MissionUnitLayer? _unitLayer;
    private MissionTerrain? _terrain;
    private readonly HashSet<int> _liveBuildingIds = [];
    private readonly HashSet<int> _liveUnitIds = [];
    internal bool HighLighting { get; private set; }
    internal bool UltraLighting { get; private set; }

    internal void SetHighLighting(bool high) => SetLighting(high, false);

    internal void SetUltraLighting(bool ultra) => SetLighting(true, ultra);

    private void SetLighting(bool high, bool ultra)
    {
        _rayTracingUnavailable = ultra && (_terrain == null || !TerrainRayEffect.Supported);
        ultra &= !_rayTracingUnavailable;
        if (HighLighting == high && UltraLighting == ultra) return;
        HighLighting = high;
        UltraLighting = ultra;
        var daylight = MissionDaylight.For(_activeMissionId);
        _unitLayer?.UseDaylight(daylight, high);
        _terrain?.UseDaylight(daylight, high);
        _terrain?.TraceDaylight(ultra ? daylight : null, _unitLayer);
    }

    private void SetupTerrain()
    {
        if (_terrain != null)
        {
            _terrain.GetParent().RemoveChild(_terrain);
            _terrain.QueueFree();
            _terrain = null;
        }
        if (_simulation?.Map is not { } map || _worldRoot == null) return;
        var daylight = MissionDaylight.For(_activeMissionId);
        _unitLayer?.UseDaylight(daylight, HighLighting);
        _terrain = _activeMissionId == ContentIds.Missions.FirstLanding ? new MissionMeadow() : MissionLand.Fits(map) ? new MissionLand() : null;
        if (_terrain == null) return;
        _terrain.Name = "MissionTerrain";
        _worldRoot.AddChild(_terrain);
        if (!_terrain.Build(_simulation, _markersById, daylight, HighLighting))
        {
            // Source-only checkouts can run the game with the map's 2D regions.
            _worldRoot.RemoveChild(_terrain);
            _terrain.QueueFree();
            _terrain = null;
        }
        else if (UltraLighting) _terrain.TraceDaylight(daylight, _unitLayer);
    }

    // Everything is drawn at the height of its ground. The editor and the plain 2D map show the map from straight above.
    private void FollowGround()
    {
        var ground = _terrain == null ? null : _simulation?.Ground;
        GroundLift.Use(_mapEditorEnabled ? null : ground);
        _unitLayer?.UseGround(ground);
    }

    private bool IsKnownToPlayer(Vector2 at) => _simulation?.IsVisibleToFaction(ContentIds.Factions.PlayerExpedition, ToSim(at)) == true;

    private void SetupUnitLayer()
    {
        _unitLayer = new MissionUnitLayer { Name = "MissionUnits", Sounds = _sounds, Fired = HearFlash, IsOverGap = at => _simulation?.IsOverGap(ToSim(at)) == true, IsKnown = IsKnownToPlayer };
        _worldRoot!.AddChild(_unitLayer);
        // Initial mission setup precedes this layer. Direct launches into the Ridge need its sun and slopes too.
        _unitLayer.UseDaylight(MissionDaylight.For(_activeMissionId), HighLighting);
        _unitLayer.UseGround(_terrain == null ? null : _simulation?.Ground);
    }

    private void SetupPlacementGhost()
    {
        if (_worldRoot is null)
        {
            return;
        }

        _placementGhost = new PlacementGhost
        {
            Name = "PlacementGhost",
            Visible = false,
            ZIndex = 3
        };
        _worldRoot.AddChild(_placementGhost);
    }

    private void SetupEnergyWallView()
    {
        if (_worldRoot is null)
        {
            return;
        }

        _energyWallView = new EnergyWallView
        {
            Name = "EnergyWallView",
            ZIndex = -1
        };
        _worldRoot.AddChild(_energyWallView);
    }

    private void SetupMapRegionView()
    {
        if (_worldRoot is null)
        {
            return;
        }

        _mapRegionView = new MapRegionView
        {
            Name = "MapRegionView",
            ZIndex = -10
        };
        _worldRoot.AddChild(_mapRegionView);
        _mapRegionView.UpdateFromMap(_simulation?.Map);
    }

    private void SetupMissionCalloutView()
    {
        if (_worldRoot is null)
        {
            return;
        }

        _missionCalloutView = new MissionCalloutView
        {
            Name = "MissionCalloutView",
            ZIndex = 22
        };
        _worldRoot.AddChild(_missionCalloutView);
    }

    private void SetupFogOfWarView()
    {
        if (_worldRoot is null)
        {
            return;
        }

        _fogOfWarView = new FogOfWarView
        {
            Name = "FogOfWarView",
            // Hide unexplored ground, wells and links. The depth pass above this
            // contains only known actors, whose roofs can project over a fog cell.
            ZIndex = 0
        };
        _worldRoot.AddChild(_fogOfWarView);
    }

    private void SetupSelectionBoxView()
    {
        if (_worldRoot is null)
        {
            return;
        }

        _selectionBoxView = new SelectionBoxView
        {
            Name = "SelectionBoxView",
            ZIndex = 30
        };
        _worldRoot.AddChild(_selectionBoxView);
    }

    private void ClearWorldViews()
    {
        _unitLayer?.Clear();
        foreach (var view in _buildingViews.Values)
        {
            view.GetParent()?.RemoveChild(view);
            view.QueueFree();
        }

        foreach (var view in _simUnitViews.Values)
        {
            view.GetParent()?.RemoveChild(view);
            view.QueueFree();
        }

        foreach (var view in _resourceWellViews)
        {
            view.GetParent()?.RemoveChild(view);
            view.QueueFree();
        }

        _buildingViews.Clear();
        _simUnitViews.Clear();
        _resourceWellViews.Clear();
    }

    // Reading the mouse means asking the operating system, so ask once for everybody.
    // When every unit asked for itself, that was half the frame in a big fight.
    private void UpdateHover()
    {
        var pointer = PointerPosition();
        foreach (var view in _simUnitViews.Values) view.UpdateHover(pointer);
        foreach (var view in _buildingViews.Values) view.UpdateHover(pointer);
    }

    protected virtual Vector2 PointerPosition() => GetGlobalMousePosition();

    private void SyncWorldViews()
    {
        if (_simulation is null || _worldRoot is null)
        {
            return;
        }

        _terrain?.UpdateGround(_simulation);
        if (_terrain is { } terrain)
            foreach (var bridge in terrain.FallenBridges)
                _unitLayer?.BridgeFell(bridge, _simulation.IsVisibleToFaction(ContentIds.Factions.PlayerExpedition, bridge.Center), () => terrain.Collapse(bridge));
        var visibleWorldBounds = GetExpandedCameraWorldBounds(OffscreenCullPaddingWorld);
        var cameraZoom = CurrentCameraZoom();
        _liveBuildingIds.Clear();
        foreach (var building in _simulation.Buildings)
        {
            if (!building.IsDestroyed)
            {
                _liveBuildingIds.Add(building.EntityId);
            }
        }

        _liveUnitIds.Clear();
        foreach (var unit in _simulation.Units)
        {
            if (!unit.IsDestroyed)
            {
                _liveUnitIds.Add(unit.EntityId);
            }
        }

        foreach (var building in _simulation.Buildings)
        {
            if (!_buildingViews.TryGetValue(building.EntityId, out var view))
            {
                if (building.IsDestroyed)
                {
                    continue;
                }

                view = new GreyboxBuilding
                {
                    Name = $"Building_{building.EntityId}_{building.Definition.Id}",
                    ZIndex = -1
                };
                _worldRoot.AddChild(view);
                var well = building.ResourceWellId == null ? null :
                    _simulation.ResourceWells.FirstOrDefault(item => item.Definition.Id == building.ResourceWellId);
                view.Initialize(building, _localization, well);
                _buildingViews.Add(building.EntityId, view);
            }
            else
            {
                view.UpdateFromState(building);
            }

            var knownToPlayer = building.FactionId != ContentIds.Factions.PrivateMilitary ||
                _simulation.IsVisibleToFaction(ContentIds.Factions.PlayerExpedition, building.Position);
            view.SetCameraZoom(cameraZoom);
            view.LabelsSuppressed = _mapEditorEnabled;
            view.ShowAlwaysOnLabel = !_mapEditorEnabled && _debugLabelsEnabled;
            view.Visible = !building.IsDestroyed &&
                knownToPlayer &&
                IsCircleInsideWorldBounds(building.Position, building.Footprint.BoundingRadius, visibleWorldBounds);
        }

        while (_resourceWellViews.Count < _simulation.ResourceWells.Count)
        {
            var well = _simulation.ResourceWells[_resourceWellViews.Count];
            var view = new ResourceWellView
            {
                Name = well.Definition.Id,
                ZIndex = -2
            };
            _worldRoot.AddChild(view);
            view.Initialize(well);
            _resourceWellViews.Add(view);
        }

        for (var index = 0; index < _resourceWellViews.Count; index++)
        {
            var well = _simulation.ResourceWells[index];
            var view = _resourceWellViews[index];
            view.UpdateFromState(well);
            view.SetCameraZoom(cameraZoom);
            view.Visible = IsCircleInsideWorldBounds(well.Position, 48.0f, visibleWorldBounds);
        }

        _selectedUnitEntityIds.RemoveWhere(unitId => !_liveUnitIds.Contains(unitId));
        foreach (var unit in _simulation.Units)
        {
            if (!_simUnitViews.TryGetValue(unit.EntityId, out var view))
            {
                if (unit.IsDestroyed)
                {
                    continue;
                }

                view = new GreyboxSimUnit
                {
                    Name = $"SimUnit_{unit.EntityId}_{unit.Definition.Id}",
                    ZIndex = 2
                };
                _worldRoot.AddChild(view);
                view.Initialize(unit, _localization, _unitLayer?.Supports(unit.Definition.Id) == true);
                _simUnitViews.Add(unit.EntityId, view);
            }
            else
            {
                view.UpdateFromState(unit);
            }

            var knownToPlayer = unit.FactionId != ContentIds.Factions.PrivateMilitary ||
                _simulation.IsVisibleToFaction(ContentIds.Factions.PlayerExpedition, unit.Position);
            view.Visible = !unit.IsDestroyed &&
                knownToPlayer &&
                IsCircleInsideWorldBounds(unit.Position, view.SelectionRadius, visibleWorldBounds);
            view.SetSelected(_selectedUnitEntityIds.Contains(unit.EntityId));
            view.SetCameraZoom(cameraZoom);
            view.LabelsSuppressed = _mapEditorEnabled;
            view.ShowAlwaysOnLabel = !_mapEditorEnabled && _debugLabelsEnabled;
        }

        PruneDeadWorldViews();
        _energyWallView?.UpdateSegments(_simulation.EnergyWalls);
        _mapRegionView?.UpdateBridgeStates(_simulation.Bridges);
        _fogOfWarView?.UpdateFromState(_simulation.PlayerFog, visibleWorldBounds);
        UpdateMissionCallouts(visibleWorldBounds, cameraZoom);
    }

    private void PruneDeadWorldViews()
    {
        // .NET 8 permits removing the current dictionary entry while enumerating its keys.
        foreach (var buildingId in _buildingViews.Keys)
        {
            if (_liveBuildingIds.Contains(buildingId)) continue;
            if (_buildingViews[buildingId].State is { } gone)
                _unitLayer?.CollapseBuilding(gone, gone.FactionId != ContentIds.Factions.PrivateMilitary ||
                    _simulation?.IsVisibleToFaction(ContentIds.Factions.PlayerExpedition, gone.Position) == true);
            _buildingViews[buildingId].QueueFree();
            _buildingViews.Remove(buildingId);
            if (_selectedBuildingEntityId == buildingId)
            {
                _selectedBuildingEntityId = null;
            }
        }

        foreach (var unitId in _simUnitViews.Keys)
        {
            if (_liveUnitIds.Contains(unitId)) continue;
            var dead = _simUnitViews[unitId].State;
            _unitLayer?.Forget(dead, dead.FactionId != ContentIds.Factions.PrivateMilitary ||
                _simulation?.IsVisibleToFaction(ContentIds.Factions.PlayerExpedition, dead.Position) == true);
            _simUnitViews[unitId].QueueFree();
            _simUnitViews.Remove(unitId);
            _selectedUnitEntityIds.Remove(unitId);
        }
    }

    private void UpdateMissionCallouts(Rect2 visibleWorldBounds, float cameraZoom)
    {
        if (_missionCalloutView is null || _simulation is null || _activeMission is null)
        {
            return;
        }

        _missionCalloutView.Visible = !_mapEditorEnabled;
        if (_mapEditorEnabled)
        {
            _missionCalloutView.UpdateCallouts([], visibleWorldBounds, cameraZoom);
            return;
        }

        _calloutBuffer.Clear();
        foreach (var callout in _activeMission.Presentation.MapCallouts)
        {
            if (!_markersById.TryGetValue(callout.MarkerId, out var marker) ||
                !_simulation.IsExploredByFaction(ContentIds.Factions.PlayerExpedition, marker.Position))
            {
                continue;
            }

            var text = L(callout.TextKey);
            if (!string.IsNullOrWhiteSpace(text))
            {
                // Keep well and power-line callouts clear of their hardware at every zoom.
                var position = GroundLift.ToCanvas(marker.Position);
                float? southEdge = null;
                foreach (var building in _simulation.Buildings)
                {
                    if (building.Position != marker.Position || building.IsDestroyed ||
                        !_buildingViews.TryGetValue(building.EntityId, out var view) || !view.Visible) continue;
                    southEdge = RtsSimulation.ToWorldRadius(building.Definition.Footprint.SouthExtent);
                    break;
                }
                _calloutBuffer.Add(new MissionCalloutSnapshot(position, text, southEdge));
            }
        }

        _missionCalloutView.UpdateCallouts(_calloutBuffer, visibleWorldBounds, cameraZoom);
    }
}
