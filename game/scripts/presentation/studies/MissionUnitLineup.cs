using Godot;
using Stratezone.Localization;
using Stratezone.Presentation.World3D;
using Stratezone.Simulation;
using Stratezone.Simulation.Content;
using Units = Stratezone.Simulation.ContentIds.Units;

namespace Stratezone.Presentation.Studies;

/// <summary>Inspect both teams using the mission renderer, without spawning or training units in a mission.</summary>
public partial class MissionUnitLineup : Node2D
{
    private readonly Camera2D _camera = new() { Name = "ReviewCamera" };
    private readonly MissionUnitLayer _layer = new() { Name = "MissionUnits" };
    private readonly List<GreyboxSimUnit> _units = [];

    public override void _Ready()
    {
        AddChild(_camera);
        AddChild(_layer);
        var reader = new GodotGameDataReader();
        var catalog = ContentCatalog.LoadFromGameData(reader);
        var localization = LocalizationCatalog.LoadFromGameData(reader).Catalog;
        foreach (var side in new[] { -1, 1 })
        {
            var faction = side < 0 ? ContentIds.Factions.PlayerExpedition : ContentIds.Factions.PrivateMilitary;
            void Place(string id, float x, float y, int angle)
            {
                var unit = new UnitState(_units.Count + 1, catalog.GetUnit(id), faction, new SimVector2(side * x, y / MissionUnitLayer.MapScale.Y));
                var view = new GreyboxSimUnit { Name = $"SimUnit_{unit.EntityId}_{id}", ZIndex = 2 };
                AddChild(view);
                view.Initialize(unit, localization, _layer.Supports(id), 180 + side * angle);
                view.RenderInterpolated(1);
                _units.Add(view);
            }

            Place(Units.Rover, 407, -42, 45);
            Place(Units.MediumTank, 258, -68, 45);
            Place(Units.Tank, 97, -38, 45);
            Place(Units.Grunt, 402, 106, 0);
            Place(Units.Cadet, 328, 117, 0);
            Place(Units.Commander, 254, 128, 0);
            Place(Units.Rifleman, 180, 117, 0);
            Place(Units.Guardian, 106, 106, 0);
        }
        Frame(0);
    }

    public override void _Process(double delta)
    {
        _layer.Align(_camera);
        var pointer = GetGlobalMousePosition();
        foreach (var unit in _units)
        {
            unit.UpdateHover(pointer);
            unit.SetCameraZoom(_camera.Zoom.X);
            _layer.Present(unit, (float)delta);
        }
    }

    private void Frame(int side)
    {
        foreach (var unit in _units)
            unit.Visible = side == 0 || Mathf.Sign(unit.Position.X) == side;
        _camera.Position = new Vector2(side * 254, 0);
        var size = GetViewportRect().Size;
        _camera.Zoom = MissionUnitLayer.MapScale * Mathf.Min(size.X / (side == 0 ? 1030 : 510), size.Y / 342);
    }

    public override void _UnhandledInput(InputEvent input)
    {
        if (input is InputEventKey { Pressed: true, Echo: false } key)
        {
            switch (key.Keycode)
            {
                case Key.Home: Frame(0); break;
                case Key.Key1: Frame(-1); break;
                case Key.Key2: Frame(1); break;
            }
        }
        if (input is InputEventMouseMotion motion && motion.ButtonMask.HasFlag(MouseButtonMask.Middle))
            _camera.Position -= motion.Relative / _camera.Zoom;
        if (input is InputEventMouseButton { Pressed: true } wheel &&
            wheel.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown)
        {
            var cursor = wheel.Position - GetViewportRect().Size / 2;
            var before = cursor / _camera.Zoom;
            var factor = wheel.ButtonIndex == MouseButton.WheelUp ? 1.2f : 1 / 1.2f;
            _camera.Zoom = MissionUnitLayer.MapScale * Mathf.Clamp(_camera.Zoom.X * factor, 0.55f, 6);
            _camera.Position += before - cursor / _camera.Zoom;
        }
    }
}
