using Godot;

namespace Stratezone.Presentation.Studies;

/// <summary>Isolated art review. Labels and controls are developer-only.</summary>
public partial class FieldBuildingsStudy : Node3D
{
    private static readonly string[] Ids = { "barracks", "power_plant", "defense_tower", "gun_tower", "rocket_tower", "pylon", "extractor_refinery" };
    private static readonly string[] Names = { "BARRACKS", "POWER PLANT", "DEFENSE TOWER", "GUN TOWER", "ROCKET TOWER", "PYLON", "EXTRACTOR" };
    private static readonly string[] ShortNames = { "BARR", "POWER", "WALL", "GUN", "RKT", "PYL", "EXTR" };
    private static readonly float[] X = { -11, -5, 9, 13, 17, -1, 4 };
    private static readonly int[] Views = { 2, 3, 4, 5, 6, 8, 9 };
    private readonly Node3D[] _models = new Node3D[Ids.Length];
    private readonly Label[] _labels = new Label[Ids.Length];
    private Camera3D _camera = null!;
    private Node3D _soldier = null!;
    private Label _soldierLabel = null!;
    private TextureRect _reference = null!;
    private Label _referenceLabel = null!;
    private int _view = 1;
    private float _yaw = 20;
    private float _size = 18;
    private bool _animateTurrets;
    private double _time;

    public override void _Ready()
    {
        GetWindow().Title = "Stratezone — Buildings and defenses scale study";
        _camera = GetNode<Camera3D>("Camera");
        var layer = new CanvasLayer(); AddChild(layer);
        var title = Label("BUILDINGS + DEFENSES  |  Meter-scale art study", 22);
        title.Position = new Vector2(20, 16); layer.AddChild(title);
        var help = Label("1 Lineup    2–6 Buildings    7 Defenses    8 Pylon    9 Extractor    Middle drag to orbit    Wheel to zoom    T Turrets", 15);
        help.Position = new Vector2(20, 48); layer.AddChild(help);
        for (var i = 0; i < Ids.Length; i++)
        {
            _models[i] = GD.Load<PackedScene>($"res://assets/models/studies/field_buildings/{Ids[i]}.glb").Instantiate<Node3D>();
            _models[i].Name = Ids[i]; AddChild(_models[i]);
            _labels[i] = Label(Names[i], 15); layer.AddChild(_labels[i]);
        }
        _soldier = GD.Load<PackedScene>("res://assets/models/studies/rifleman/rifleman_study.glb").Instantiate<Node3D>();
        _soldier.Name = "Rifleman"; AddChild(_soldier);
        var player = new AnimationPlayer { Name = "SharedAnimations" }; _soldier.AddChild(player);
        player.AddAnimationLibrary("", GD.Load<AnimationLibrary>("res://assets/models/studies/rifleman/infantry_anims.glb"));
        player.Play("rifle_ready_idle");
        _soldierLabel = Label("RIFLEMAN · 2.23 m", 14); layer.AddChild(_soldierLabel);
        _reference = new TextureRect { Position = new Vector2(948, 136), Size = new Vector2(300, 320),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            MouseFilter = Control.MouseFilterEnum.Ignore };
        layer.AddChild(_reference);
        _referenceLabel = Label("ORIGINAL SPRITE · design reference", 14);
        _referenceLabel.Position = new Vector2(945, 106); layer.AddChild(_referenceLabel);
        SetView(1);
    }

    private static Label Label(string text, int size)
    {
        var label = new Label { Text = text, MouseFilter = Control.MouseFilterEnum.Ignore };
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_outline_color", new Color(.04f, .06f, .04f));
        label.AddThemeConstantOverride("outline_size", 4);
        return label;
    }

    public void SetView(int view)
    {
        _view = Mathf.Clamp(view, 1, 9);
        _size = _view == 1 ? 23 : _view == 7 ? 11 : _view is 2 or 9 ? 10 : 8.5f;
        for (var i = 0; i < Ids.Length; i++)
        {
            _models[i].Visible = _view == 1 || _view == Views[i] || _view == 7 && i is >= 2 and <= 4;
            _models[i].Position = new Vector3(_view == 1 ? X[i] : _view == 7 ? (i - 3) * 4 : -1.5f, 0, 0);
            _labels[i].Visible = _models[i].Visible;
        }
        _soldier.Position = _view == 1 ? new Vector3(0, 0, 4) : _view == 7 ? new Vector3(-6.4f, 0, 2) : new Vector3(-4, 0, 2.7f);
        _reference.Visible = _referenceLabel.Visible = _view is not (1 or 7);
        if (_reference.Visible)
        {
            var id = Ids[Array.IndexOf(Views, _view)];
            _reference.Texture = GD.Load<Texture2D>($"res://assets/buildings/{id}/directional/{id}_135.png");
        }
        UpdateCamera();
    }

    public void SetYaw(float yaw) { _yaw = yaw; UpdateCamera(); }
    public void SetSize(float size) { _size = size; UpdateCamera(); }
    public void SetTurretAngle(float degrees)
    {
        for (var i = 3; i < 5; i++)
            _models[i].GetNode<Node3D>("Turret").RotationDegrees = new Vector3(0, degrees, 0);
    }

    private void UpdateCamera()
    {
        var yaw = Mathf.DegToRad(_yaw);
        var right = new Vector3(Mathf.Cos(yaw), 0, -Mathf.Sin(yaw));
        var towardCamera = new Vector3(Mathf.Sin(yaw), 0, Mathf.Cos(yaw));
        var individual = _view is not (1 or 7);
        var target = individual ? new Vector3(-1.5f, _view == 9 ? 1.55f : 2.2f, 0) + right * 1.8f
            : new Vector3(_view == 1 ? 3 : 0, 2.2f, 0);
        if (individual) _soldier.Position = new Vector3(-1.5f, 0, 0) - right * 3.3f + towardCamera * 1.8f;
        _camera.Position = target + new Vector3(22 * Mathf.Sin(yaw), 22, 22 * Mathf.Cos(yaw));
        _camera.LookAt(target); _camera.Size = _size;
    }

    public override void _Process(double delta)
    {
        _time += delta;
        if (_animateTurrets) SetTurretAngle((float)System.Math.Sin(_time * .7) * 70);
        for (var i = 0; i < Ids.Length; i++)
        {
            var compact = _size > 28;
            _labels[i].Text = compact ? ShortNames[i] : Names[i];
            _labels[i].AddThemeFontSizeOverride("font_size", compact ? 11 : 15);
            _labels[i].Position = _camera.UnprojectPosition(_models[i].Position) + new Vector2(compact ? -18 : -55, compact ? 22 : _view == 9 || _view == 2 ? 155 : _view == 1 ? 83 : 92);
        }
        _soldierLabel.Position = _camera.UnprojectPosition(_soldier.Position) + new Vector2(-60, 14);
    }

    public override void _UnhandledInput(InputEvent input)
    {
        if (input is InputEventMouseMotion move && Input.IsMouseButtonPressed(MouseButton.Middle)) SetYaw(_yaw - move.Relative.X * .3f);
        if (input is InputEventMouseButton mouse && mouse.Pressed)
        {
            if (mouse.ButtonIndex == MouseButton.WheelUp) SetSize(Mathf.Max(6, _size * .9f));
            if (mouse.ButtonIndex == MouseButton.WheelDown) SetSize(Mathf.Min(60, _size / .9f));
        }
        if (input is not InputEventKey key || !key.Pressed || key.Echo) return;
        if (key.PhysicalKeycode >= Key.Key1 && key.PhysicalKeycode <= Key.Key9) SetView((int)key.PhysicalKeycode - (int)Key.Key1 + 1);
        if (key.PhysicalKeycode == Key.Home) SetYaw(0);
        if (key.PhysicalKeycode == Key.T) { _animateTurrets = !_animateTurrets; if (!_animateTurrets) SetTurretAngle(0); }
    }
}
