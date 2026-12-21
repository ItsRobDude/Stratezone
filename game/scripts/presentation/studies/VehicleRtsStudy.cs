using Godot;

namespace Stratezone.Presentation.Studies;

/// <summary>Opt-in viewer. Articulation in place only, with no mission state or combat.</summary>
public partial class VehicleRtsStudy : Node3D
{
    private Camera3D _camera = null!;
    private VehicleRtsModel[] _vehicles = [];
    private float _time;
    private float _azimuth = 0.53f;
    private float _pitch = Mathf.Pi / 4;
    private bool _enemy;
    private bool _motion = true;
    private int _view;

    public override void _Ready()
    {
        _camera = GetNode<Camera3D>("Camera");
        _vehicles = [GetNode<VehicleRtsModel>("Rover"), GetNode<VehicleRtsModel>("MediumTank"),
            GetNode<VehicleRtsModel>("HeavyTank")];
        SetView(0);
    }

    private void SetView(int view)
    {
        _view = view;
        _camera.Size = view switch { 0 => 13.2f, 1 => 6.6f, _ => 8.5f };
        for (int i = 0; i < _vehicles.Length; i++)
            _vehicles[i].Visible = view == 0 || view == i + 1;
        FrameCamera();
    }

    private void FrameCamera()
    {
        var target = _view == 0 ? new Vector3(0, 1, 0.4f) :
            _vehicles[_view - 1].Position + new Vector3(0, 1.25f, _view == 1 ? 0 : 0.72f);
        _camera.Position = target + Vector3.Back.Rotated(Vector3.Left, _pitch).Rotated(Vector3.Up, _azimuth) * 34;
        _camera.LookAt(target);
    }

    public override void _Process(double delta)
    {
        if (!_motion)
            return;
        _time += (float)delta;
        float offset = Mathf.Sin(_time * 0.8f);
        _vehicles[0].SetPose(_time * 1.9f, _time * 0.6f, offset * 0.23f, 0);
        for (int i = 1; i <= 2; i++)
        {
            float phase = (_time + i * 1.3f) % 3.8f;
            float kick = Mathf.Clamp(Mathf.Min(phase / 0.085f, (0.48f - phase) / 0.395f), 0, 1);
            _vehicles[i].SetPose(_time * 1.4f, 0.53f * offset, 0, kick);
        }
    }

    public override void _UnhandledInput(InputEvent input)
    {
        if (input is InputEventKey { Pressed: true, Echo: false } key)
        {
            switch (key.Keycode)
            {
                case Key.Key0: SetView(0); break;
                case Key.Key1: SetView(1); break;
                case Key.Key2: SetView(2); break;
                case Key.Key3: SetView(3); break;
                case Key.Space: _motion = !_motion; break;
                case Key.T:
                    _enemy = !_enemy;
                    foreach (var vehicle in _vehicles)
                        vehicle.SetEnemy(_enemy);
                    break;
                case Key.Home:
                    _azimuth = 0.53f;
                    _pitch = Mathf.Pi / 4;
                    SetView(_view);
                    break;
            }
        }
        if (input is InputEventMouseMotion drag && (drag.ButtonMask & MouseButtonMask.Middle) != 0)
        {
            _azimuth -= drag.Relative.X * 0.008f;
            _pitch = Mathf.Clamp(_pitch + drag.Relative.Y * 0.007f, 0.09f, 1.52f);
            FrameCamera();
        }
        if (input is InputEventMouseButton { Pressed: true } wheel)
        {
            float zoom = wheel.ButtonIndex switch
            {
                MouseButton.WheelUp => 0.9f,
                MouseButton.WheelDown => 1.1f,
                _ => 1f
            };
            _camera.Size = Mathf.Clamp(_camera.Size * zoom, 3.5f, 35f);
        }
    }
}
