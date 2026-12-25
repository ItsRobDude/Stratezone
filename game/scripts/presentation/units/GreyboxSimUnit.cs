using Godot;
using Stratezone.Localization;
using Stratezone.Presentation.World3D;
using Stratezone.Simulation;

public partial class GreyboxSimUnit : Node2D
{
    private const float DirectionalSpriteScale = 0.06f;
    private const int DirectionalAtlasColumns = 4;
    private const string UnitAnimationSettingsPath = "res://assets/units/unit_animation_settings.json";
    private const float UnitLabelZoomThreshold = 0.85f;
    private const float PathDebugZoomThreshold = 0.75f;
    private const float PlaceholderDetailZoomThreshold = 0.72f;
    private const float AttackFlashZoomThreshold = 0.68f;
    private static readonly int[] DirectionalAngles = [0, 45, 90, 135, 180, 225, 270, 315];
    private static readonly Dictionary<string, IReadOnlyDictionary<int, Texture2D>> DirectionalTextureCache = [];
    private static readonly Dictionary<string, IReadOnlyDictionary<int, IReadOnlyList<Texture2D>>> DirectionalAnimationTextureCache = [];
    private static readonly Dictionary<string, UnitRunAnimationConfig?> RunAnimationConfigCache = [];
    private static readonly Dictionary<string, UnitRunAnimationConfig?> AttackAnimationConfigCache = [];
    private static UnitAnimationSettingsFile? UnitAnimationSettings;

    private UnitState? _state;
    private readonly Stratezone.Presentation.UnitPoseInterpolation _pose = new();
    private Label? _label;
    private string _labelText = string.Empty;
    private (float Health, bool Blocked, bool Destroyed) _labelInputs;
    private LocalizationCatalog? _localization;
    private Sprite2D? _directionalSprite;
    private string? _directionalAssetSlug;
    private UnitRunAnimationConfig? _runAnimationConfig;
    private UnitRunAnimationConfig? _attackAnimationConfig;
    private bool _selected;
    private bool _useRiflemanPlaceholder;
    private bool _useCadetPlaceholder;
    private bool _useCommanderPlaceholder;
    private int _facingAngle = 180;
    private float _cameraZoom = 1.0f;
    private Vector2? _lastPosition;
    private bool _isMoving;
    private bool _isAttacking;
    private bool _hovered;
    private bool _showAlwaysOnLabel;
    private bool _labelsSuppressed;
    private UnitRenderSnapshot _lastRenderSnapshot;
    private bool _hasRenderSnapshot;
    private bool _wasHitFlashing;
    private bool _wasAttackFlashing;
    private string? _attackTargetKey;
    private float _runMovementGraceSeconds;
    private float _attackEngagementGraceSeconds;
    private float _runAnimationSeconds;
    private float _attackAnimationSeconds;
    private int _runAnimationFrameIndex;
    private int _attackAnimationFrameIndex;

    /// <summary>Where he is on the map. Position is where that is drawn, which is higher up on a hill.</summary>
    public Vector2 MapPosition { get; private set; }

    public UnitState State => _state ?? throw new InvalidOperationException("GreyboxSimUnit has not been initialized.");
    public float SelectionRadius { get; private set; } = 22.0f;
    public bool ShowAlwaysOnLabel
    {
        get => _showAlwaysOnLabel;
        set
        {
            if (_showAlwaysOnLabel == value)
            {
                return;
            }

            _showAlwaysOnLabel = value;
            ApplyZoomDetailVisibility();
        }
    }
    public bool LabelsSuppressed
    {
        get => _labelsSuppressed;
        set
        {
            if (_labelsSuppressed == value)
            {
                return;
            }

            _labelsSuppressed = value;
            ApplyZoomDetailVisibility();
        }
    }

    private bool _hasModel;
    private bool _vehicle;
    private Node2D? _groundOrders;
    public bool ModelActive { get; private set; }
    public float HeadingDegrees { get; private set; } = 180;
    private Vector2 _billboard = MissionUnitLayer.BillboardScale;
    public Vector2 PickCenter => GlobalPosition + Vector2.Up * (ModelActive ? 16 * _billboard.Y : 0);

    public float PickDistance(Vector2 point)
    {
        if (!ModelActive) return GlobalPosition.DistanceTo(point);
        if (_vehicle) return ((point - PickCenter) / _billboard).Length();
        // Cover the head and the original foot anchor without widening the click target.
        var offset = (point - GlobalPosition) / _billboard;
        offset.Y -= Mathf.Clamp(offset.Y, -23, 0);
        return offset.Length();
    }

    public void SetEditorMode(bool editing)
    {
        var scale = editing ? Vector2.One : MissionUnitLayer.BillboardScale;
        if (scale == _billboard) return;
        _billboard = scale;
        ModelActive = _hasModel && !editing;
        SetProcess(!ModelActive);
        if (_groundOrders != null) _groundOrders.Visible = _selected && ModelActive;
        if (editing && _directionalSprite == null) InitializeDirectionalSprite(State.Definition.Id);
        if (_directionalSprite != null)
        {
            _directionalSprite.Visible = !ModelActive;
            if (!ModelActive) UpdateDirectionalTexture();
        }
        UpdateOverlaySize();
        QueueRedraw();
    }

    private void UpdateOverlaySize()
    {
        SelectionRadius = ModelActive ? (_vehicle ? 52 : 17) : _useCommanderPlaceholder ? 28 : 22;
        if (_label == null) return;
        var scale = ModelActive ? 1 / Mathf.Max(0.85f, _cameraZoom) : 1;
        _label.Scale = _billboard * scale;
        _label.Position = new Vector2(-48 * scale, ModelActive ? (_vehicle ? -76 : -41) - 24 * scale : -38) * _billboard;
    }

    public void Initialize(UnitState state, LocalizationCatalog? localization = null, bool hasModel = false,
        int initialHeading = 180)
    {
        _facingAngle = initialHeading;
        _localization = localization;
        _useRiflemanPlaceholder = state.Definition.Id == ContentIds.Units.Rifleman;
        _useCadetPlaceholder = state.Definition.Id == ContentIds.Units.Cadet;
        _useCommanderPlaceholder = state.Definition.Id == ContentIds.Units.Commander;
        _vehicle = state.Definition.Id is ContentIds.Units.Rover or ContentIds.Units.MediumTank or ContentIds.Units.Tank;
        _hasModel = ModelActive = hasModel;
        SetProcess(!ModelActive);
        if (!hasModel) InitializeDirectionalSprite(state.Definition.Id);
        _label = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            Size = new Vector2(96, 24)
        };
        UpdateOverlaySize();
        _label.AddThemeConstantOverride("outline_size", 4);
        _label.AddThemeColorOverride("font_outline_color", new Color("101419"));
        AddChild(_label);
        ApplyZoomDetailVisibility();
        UpdateFromState(state);
    }

    public void SetSelected(bool selected)
    {
        if (_selected == selected) return;
        _selected = selected;
        if (selected && ModelActive && _groundOrders == null)
        {
            _groundOrders = new Node2D { Name = "GroundOrders", ZIndex = -2 };
            _groundOrders.Draw += () => DrawOrders(_groundOrders);
            AddChild(_groundOrders);
        }
        if (_groundOrders != null) _groundOrders.Visible = selected && ModelActive;
        ApplyZoomDetailVisibility();
        RequestRedrawIfChanged();
    }

    public void SetCameraZoom(float cameraZoom)
    {
        var nextZoom = Mathf.Max(0.01f, cameraZoom);
        if (Mathf.IsEqualApprox(_cameraZoom, nextZoom))
        {
            return;
        }

        _cameraZoom = nextZoom;
        UpdateOverlaySize();
        ApplyZoomDetailVisibility();
        RequestRedrawIfChanged();
    }

    public void UpdateFromState(UnitState state)
    {
        var nextPosition = new Vector2(state.Position.X, state.Position.Y);
        var direction = GetFacingDirection(state, nextPosition);
        var heading = direction is { } d && d.LengthSquared() > 0.001f
            ? Mathf.RadToDeg(Mathf.Atan2(d.X, -d.Y))
            : _lastPosition is null ? _facingAngle : _pose.Current.FacingDegrees;
        _pose.Push(new(state.Position, heading));
        if (!ModelActive)
        {
            UpdateRunAnimationState(nextPosition);
            UpdateAttackAnimationState(state);
            UpdateFacing(state, nextPosition);
        }

        var blocked = state.IsBlockedByEnergyWall || state.IsPathBlocked;
        var labelInputs = (state.Health, blocked, state.IsDestroyed);
        var labelChanged = !ReferenceEquals(state, _state) || _labelInputs != labelInputs;
        _state = state;
        if (_lastPosition is null) MoveTo(nextPosition);
        _lastPosition = nextPosition;

        if (_label is not null && labelChanged)
        {
            _labelInputs = labelInputs;
            var status = blocked
                ? _localization?.Translate("ui.unit.status.blocked_prefix", fallback: "BLOCKED ") ?? "BLOCKED "
                : string.Empty;
            var name = _localization?.ContentShortName(state.Definition.Id, state.Definition.DisplayName) ??
                state.Definition.DisplayName;
            _labelText = $"{status}{name} {HealthPercent(state):0}%";
            _label.Text = _labelText;
            _label.Modulate = state.IsDestroyed
                ? new Color(0.55f, 0.55f, 0.55f)
                : state.FactionId == ContentIds.Factions.PrivateMilitary
                    ? new Color(1.0f, 0.78f, 0.72f)
                    : new Color(0.72f, 0.9f, 1.0f);
        }

        Visible = !state.IsDestroyed;
        RequestRedrawIfChanged(state);
    }

    public void RenderInterpolated(float alpha)
    {
        var pose = _pose.Sample(alpha);
        HeadingDegrees = pose.FacingDegrees;
        MoveTo(new Vector2(pose.Position.X, pose.Position.Y));
        var angle = Mathf.PosMod(Mathf.RoundToInt(pose.FacingDegrees / 45f) * 45, 360);
        if (angle != _facingAngle)
        {
            _facingAngle = angle;
            if (!ModelActive) UpdateDirectionalTexture();
            RequestRedrawIfChanged();
        }
        if (_selected && ModelActive) _groundOrders?.QueueRedraw();
        if (_selected || _state?.AttackFlashSeconds > 0 || _state?.HitFlashSeconds > 0) QueueRedraw();
    }

    private void MoveTo(Vector2 mapPosition)
    {
        MapPosition = mapPosition;
        Position = GroundLift.ToCanvas(mapPosition);
    }

    // Only the flat sprites animate here. A 3D model gets its pose from the unit layer.
    public override void _Ready() => SetProcess(!ModelActive);

    public void UpdateHover(Vector2 pointer)
    {
        var hovered = Visible && PickDistance(pointer) <= SelectionRadius;
        if (hovered == _hovered) return;
        _hovered = hovered;
        ApplyZoomDetailVisibility();
    }

    public override void _Process(double delta)
    {
        if (ModelActive || _directionalSprite is null || _directionalAssetSlug is null)
        {
            return;
        }

        var deltaSeconds = (float)delta;
        if (_runMovementGraceSeconds > 0.0f)
        {
            _runMovementGraceSeconds = MathF.Max(0.0f, _runMovementGraceSeconds - deltaSeconds);
        }

        if (_attackEngagementGraceSeconds > 0.0f)
        {
            _attackEngagementGraceSeconds = MathF.Max(0.0f, _attackEngagementGraceSeconds - deltaSeconds);
        }

        if (_isMoving && _runMovementGraceSeconds <= 0.0f)
        {
            _isMoving = false;
            UpdateDirectionalTexture();
            RequestRedrawIfChanged();
        }

        if (_isAttacking &&
            _attackEngagementGraceSeconds <= 0.0f &&
            _state?.AttackFlashSeconds <= 0.0f &&
            _state?.AttackCooldownRemaining <= 0.0f)
        {
            _isAttacking = false;
            _attackTargetKey = null;
            UpdateDirectionalTexture();
            RequestRedrawIfChanged();
        }

        if (_isAttacking && _attackAnimationConfig is not null)
        {
            _attackAnimationSeconds += deltaSeconds;
            var nextFrameIndex = GetAnimationFrameIndex(_attackAnimationConfig, _attackAnimationSeconds);
            if (nextFrameIndex != _attackAnimationFrameIndex)
            {
                _attackAnimationFrameIndex = nextFrameIndex;
                UpdateDirectionalTexture();
                RequestRedrawIfChanged();
            }

            return;
        }

        if (_isMoving && _runAnimationConfig is not null)
        {
            _runAnimationSeconds += deltaSeconds;
            var nextFrameIndex = GetAnimationFrameIndex(_runAnimationConfig, _runAnimationSeconds);
            if (nextFrameIndex != _runAnimationFrameIndex)
            {
                _runAnimationFrameIndex = nextFrameIndex;
                UpdateDirectionalTexture();
                RequestRedrawIfChanged();
            }
        }
    }

    private void RequestRedrawIfChanged(UnitState? state = null)
    {
        state ??= _state;
        if (state is null)
        {
            QueueRedraw();
            return;
        }

        var isHitFlashing = state.HitFlashSeconds > 0.0f;
        var isAttackFlashing = state.AttackFlashSeconds > 0.0f;
        // The selected-unit path line is drawn in local space, so it must follow the unit every frame.
        var isDrawingPath = ShouldDrawPathDebug() && state.MoveTarget is not null;
        var snapshot = UnitRenderSnapshot.From(
            state,
            _facingAngle,
            _selected,
            _isMoving,
            _isAttacking,
            _runAnimationFrameIndex,
            _attackAnimationFrameIndex,
            _cameraZoom,
            _labelText);
        if (isDrawingPath ||
            isHitFlashing ||
            isAttackFlashing ||
            _wasHitFlashing ||
            _wasAttackFlashing ||
            !_hasRenderSnapshot ||
            snapshot != _lastRenderSnapshot)
        {
            QueueRedraw();
        }

        _lastRenderSnapshot = snapshot;
        _hasRenderSnapshot = true;
        _wasHitFlashing = isHitFlashing;
        _wasAttackFlashing = isAttackFlashing;
    }
}
