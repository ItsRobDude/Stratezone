using System.Collections.Generic;
using System.IO;
using Godot;
using Stratezone.Localization;
using Stratezone.Presentation.World3D;
using Stratezone.Simulation;
using Stratezone.Simulation.Content;

public partial class GreyboxBuilding : Node2D
{
    private const float DirectionalSpriteScale = 0.5f;
    private const float PylonDirectionalSpriteScale = 0.42f;
    private const int DirectionalSpriteAngle = 180;
    private const int DirectionalAtlasColumns = 4;
    private const float BuildingLabelZoomThreshold = 0.78f;
    private const float PowerRadiusZoomThreshold = 0.92f;

    private static readonly int[] DirectionalAngles = [0, 45, 90, 135, 180, 225, 270, 315];
    private static readonly Dictionary<string, Texture2D> DirectionalTextureCache = [];

    private BuildingState? _state;
    internal BuildingState? State => _state;
    private ResourceWellState? _well;
    internal bool WellDepleted => _well?.IsDepleted == true;
    private Sprite2D? _directionalSprite;
    private string? _spriteId;
    private BuildingSilhouette? _model;
    private Vector2 _billboard = Vector2.One;
    private Label? _label;
    private (BuildingDefinition? Definition, float Health, bool Powered, float? Remaining) _labelInputs;
    private string _labelText = string.Empty;
    private LocalizationCatalog? _localization;
    private bool _selected;
    private bool _hovered;
    private bool _showAlwaysOnLabel = string.Equals(
        System.Environment.GetEnvironmentVariable("STRATEZONE_DEBUG_LABELS"),
        "1",
        StringComparison.Ordinal);
    private bool _labelsSuppressed;
    private BuildingRenderSnapshot _lastRenderSnapshot;
    private bool _hasRenderSnapshot;
    private bool _wasFlashing;
    private float _cameraZoom = 1.0f;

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

    public void Initialize(BuildingState state, LocalizationCatalog? localization = null, ResourceWellState? well = null)
    {
        _well = well;
        _localization = localization;
        _label = new Label
        {
            Position = new Vector2(-54, -72),
            HorizontalAlignment = HorizontalAlignment.Center,
            Size = new Vector2(well == null ? 108 : 250, 24),
            ZIndex = 20
        };
        AddChild(_label);
        UpdateFromState(state);
    }

    internal void SetModel(BuildingSilhouette? model, bool editing)
    {
        var scale = editing ? Vector2.One : MissionUnitLayer.BillboardScale;
        if (_model == model && _billboard == scale) return;
        _model = model;
        _billboard = scale;
        if (_state != null) UpdateFromState(_state);
        QueueRedraw();
    }

    public void UpdateFromState(BuildingState state)
    {
        var inputs = (state.Definition, state.Health, state.IsPowered, _well?.Remaining);
        bool labelChanged = !ReferenceEquals(_state, state) || _labelInputs != inputs;
        _state = state;
        Position = GroundLift.ToCanvas(state.Position);
        if (_spriteId != state.Definition.Id)
        {
            _spriteId = state.Definition.Id;
            if (_directionalSprite != null)
            {
                _directionalSprite.Visible = false;
                _directionalSprite.QueueFree();
                _directionalSprite = null;
            }
            InitializeDirectionalSprite(_spriteId);
        }

        if (_directionalSprite is not null)
        {
            _directionalSprite.Visible = !state.IsDestroyed && _model == null;
            _directionalSprite.Modulate = GetSpriteModulate(state);
            UpdateDirectionalSpriteLayout(state);
        }

        if (_label is not null)
        {
            if (labelChanged)
            {
                _labelInputs = inputs;
                var powerPrefix = ShouldShowPoweredBolt(state) ? "⚡ " : string.Empty;
                var factionPrefix = state.FactionId == ContentIds.Factions.PrivateMilitary ? "E " : string.Empty;
                var remaining = _well == null ? string.Empty : $" · {_well.Remaining:0}";
                _labelText = $"{factionPrefix}{powerPrefix}{ShortName(state)}{remaining}{HealthSuffix(state)}";
                _label.Text = _labelText;
                _label.Modulate = state.IsDestroyed
                    ? new Color(0.62f, 0.62f, 0.62f)
                    : state.IsPowered ? Colors.White : new Color(1.0f, 0.45f, 0.35f);
            }
            UpdateLabelPosition();
        }

        ApplyZoomDetailVisibility();
        RequestRedrawIfChanged(state);
    }

    public void SetSelected(bool selected)
    {
        _selected = selected;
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
        ApplyZoomDetailVisibility();
        RequestRedrawIfChanged();
    }

    public bool ContainsInteractionPoint(Vector2 worldPosition, float padding = 8.0f)
    {
        if (_state is null || _state.IsDestroyed)
        {
            return false;
        }

        if (_state.Footprint.IsWithin(ToSim(OnMyGround(worldPosition)), padding)) return true;
        var local = ToLocal(worldPosition);
        if (_model != null) return _model.RowDistance(local) <= padding;
        return GetSpriteRect() is { } rect && rect.Grow(padding).HasPoint(local);
    }

    // The pointer is on the canvas. A building stands on level ground, so all of it is lifted by the same amount.
    private Vector2 OnMyGround(Vector2 pointer) => pointer + ToGodot(_state!.Position) - Position;

    public void UpdateHover(Vector2 pointer)
    {
        var hovered = Visible && ContainsInteractionPoint(pointer, padding: 4.0f);
        if (hovered == _hovered)
        {
            return;
        }

        _hovered = hovered;
        ApplyZoomDetailVisibility();
    }

    public float DistanceToInteractionBounds(Vector2 worldPosition)
    {
        if (_state is null)
        {
            return float.MaxValue;
        }

        var footprintDistance = _state.Footprint.DistanceTo(ToSim(OnMyGround(worldPosition)));
        if (_model != null) return Mathf.Min(footprintDistance, _model.RowDistance(ToLocal(worldPosition)));
        if (GetSpriteRect() is not { } rect)
        {
            return footprintDistance;
        }

        var localPoint = ToLocal(worldPosition);
        var clamped = new Vector2(
            Mathf.Clamp(localPoint.X, rect.Position.X, rect.End.X),
            Mathf.Clamp(localPoint.Y, rect.Position.Y, rect.End.Y));
        return Mathf.Min(footprintDistance, localPoint.DistanceTo(clamped));
    }

    public override void _Draw()
    {
        if (_state is null || _state.IsDestroyed)
        {
            return;
        }

        var fill = GetBodyFill(_state);
        var outline = _state.FactionId == ContentIds.Factions.PrivateMilitary
            ? new Color(0.18f, 0.04f, 0.04f)
            : new Color(0.05f, 0.12f, 0.16f);
        if (_model == null) DrawFootprintOutline(_state);
        if (_model == null && _directionalSprite is null)
        {
            DrawBuildingSilhouette(_state, fill, outline);
        }

        if (ShouldDrawPowerRadius(_state))
        {
            DrawArc(Vector2.Zero, RtsSimulation.ToWorldRadius(_state.Definition.PowerRadius), 0, Mathf.Tau, 96, new Color(0.35f, 0.8f, 1.0f, 0.35f), 2.0f);
        }

        if (_selected && _state.IsPowered && _state.Definition.PylonLinkRange > 0)
        {
            DrawArc(Vector2.Zero, RtsSimulation.ToWorldRadius(_state.Definition.PylonLinkRange), 0, Mathf.Tau, 96, new Color(0.35f, 0.8f, 1.0f, 0.6f), 2.0f);
        }

        if (_model == null && _state.Definition.WallAnchor)
        {
            DrawCircle(Vector2.Zero, 6.0f, new Color(0.8f, 0.95f, 1.0f));
        }

        if (!HasIncomingTracer || _model == null) DrawIncomingAttackFlash();

        if (_selected)
        {
            FootprintDrawing.DrawOutline(this, _state.Definition.Footprint, Vector2.Zero, new Color(1.0f, 0.95f, 0.25f), 4.0f, grow: 10.0f);
        }
    }

    private void InitializeDirectionalSprite(string buildingId)
    {
        var assetSlug = buildingId switch
        {
            ContentIds.Buildings.Barracks => "barracks",
            ContentIds.Buildings.ColonyHub => "colony_hub",
            ContentIds.Buildings.DefenseTower => "defense_tower",
            ContentIds.Buildings.ExtractorRefinery => "extractor_refinery",
            ContentIds.Buildings.GunTower => "gun_tower",
            ContentIds.Buildings.LogisticsRepairPad => "logistics_repair_pad",
            ContentIds.Buildings.MedHall => "med_hall",
            ContentIds.Buildings.PowerPlant => "power_plant",
            ContentIds.Buildings.Pylon => "pylon",
            ContentIds.Buildings.RocketTower => "rocket_tower",
            ContentIds.Buildings.VehicleBay => "vehicle_bay",
            _ => null
        };

        if (assetSlug is null)
        {
            return;
        }

        var texture = LoadDirectionalTexture(assetSlug);
        if (texture is null)
        {
            GD.PushWarning($"No directional building sprite found for {buildingId}; using greybox placeholder.");
            return;
        }

        _directionalSprite = new Sprite2D
        {
            Texture = texture,
            Centered = true,
            ZIndex = 1
        };
        AddChild(_directionalSprite);
    }

    private void UpdateDirectionalSpriteLayout(BuildingState state)
    {
        if (_directionalSprite?.Texture is null)
        {
            return;
        }

        var scale = GetDirectionalSpriteScale(state.Definition.Id);
        var textureHeight = _directionalSprite.Texture.GetSize().Y;

        _directionalSprite.Scale = _billboard * scale;
        // The sprite's bottom stands on the footprint's south edge. Offset is in unscaled
        // texture pixels, so convert the edge into that space.
        var southEdge = RtsSimulation.ToWorldRadius(state.Definition.Footprint.SouthExtent);
        _directionalSprite.Offset = new Vector2(0, (southEdge / _directionalSprite.Scale.Y) - (textureHeight / 2.0f));
    }

    // The sprite's drawn rectangle in this building's local space.
    private Rect2? GetSpriteRect()
    {
        if (_directionalSprite?.Texture is null)
        {
            return null;
        }

        return _directionalSprite.Transform * _directionalSprite.GetRect();
    }

    private Rect2 GetVisualBounds()
    {
        if (_state is null)
        {
            return new Rect2();
        }

        var footprint = FootprintDrawing.GetBounds(_state.Definition.Footprint);
        return GetSpriteRect() is { } spriteRect
            ? footprint.Merge(spriteRect)
            : footprint;
    }

    private static Texture2D? LoadDirectionalTexture(string assetSlug)
    {
        if (DirectionalTextureCache.TryGetValue(assetSlug, out var cached))
        {
            return cached;
        }

        var atlas = LoadTexture($"res://assets/buildings/{assetSlug}/{assetSlug}_directional_atlas.png");
        if (atlas is not null)
        {
            var atlasSize = atlas.GetSize();
            var rows = Mathf.CeilToInt(DirectionalAngles.Length / (float)DirectionalAtlasColumns);
            var frameWidth = atlasSize.X / DirectionalAtlasColumns;
            var frameHeight = atlasSize.Y / rows;
            if (frameWidth > 0 && frameHeight > 0)
            {
                for (var index = 0; index < DirectionalAngles.Length; index++)
                {
                    if (DirectionalAngles[index] != DirectionalSpriteAngle)
                    {
                        continue;
                    }

                    var column = index % DirectionalAtlasColumns;
                    var row = index / DirectionalAtlasColumns;
                    var texture = new AtlasTexture
                    {
                        Atlas = atlas,
                        Region = new Rect2(column * frameWidth, row * frameHeight, frameWidth, frameHeight)
                    };
                    DirectionalTextureCache[assetSlug] = texture;
                    return texture;
                }
            }
        }

        var looseTexture = LoadTexture($"res://assets/buildings/{assetSlug}/directional/{assetSlug}_{DirectionalSpriteAngle:000}.png");
        if (looseTexture is not null)
        {
            DirectionalTextureCache[assetSlug] = looseTexture;
        }

        return looseTexture;
    }

    private static Texture2D? LoadTexture(string resourcePath)
    {
        if (ResourceLoader.Exists(resourcePath))
        {
            return GD.Load<Texture2D>(resourcePath);
        }

        var filePath = ProjectSettings.GlobalizePath(resourcePath);
        if (!File.Exists(filePath))
        {
            return null;
        }

        var image = Image.LoadFromFile(filePath);
        return image is null || image.IsEmpty()
            ? null
            : ImageTexture.CreateFromImage(image);
    }

    private void UpdateLabelPosition()
    {
        if (_label is null)
        {
            return;
        }

        _label.Scale = _billboard;
        var top = _model?.Top ?? GetVisualBounds().Position.Y;
        _label.Position = new Vector2(-_label.Size.X / 2, top - 24.0f * _billboard.Y);
    }

    private void ApplyZoomDetailVisibility()
    {
        if (_label is not null)
        {
            _label.Visible = ShouldShowLabel();
        }
    }

    private void RequestRedrawIfChanged(BuildingState? state = null)
    {
        state ??= _state;
        if (state is null)
        {
            QueueRedraw();
            return;
        }

        var isFlashing = state.HitFlashSeconds > 0.0f;
        var snapshot = BuildingRenderSnapshot.From(
            state,
            _selected,
            _cameraZoom,
            _labelText);
        if (isFlashing || _wasFlashing || !_hasRenderSnapshot || snapshot != _lastRenderSnapshot)
        {
            QueueRedraw();
        }

        _lastRenderSnapshot = snapshot;
        _hasRenderSnapshot = true;
        _wasFlashing = isFlashing;
    }

    private bool ShouldShowLabel()
    {
        return !_labelsSuppressed &&
            (_selected ||
                _hovered ||
                (ShowAlwaysOnLabel && _cameraZoom >= BuildingLabelZoomThreshold) ||
                _state?.IsDamaged == true || WellDepleted ||
                _state?.IsPowered == false);
    }

    private bool ShouldDrawPowerRadius(BuildingState state)
    {
        return !state.IsDestroyed &&
            state.Definition.ProvidesPower &&
            state.IsPowered &&
            state.Definition.PowerRadius > 0 &&
            (_selected || _cameraZoom >= PowerRadiusZoomThreshold);
    }

    private static Color GetSpriteModulate(BuildingState state)
    {
        if (state.IsDestroyed)
        {
            return new Color(0.45f, 0.45f, 0.45f, 0.8f);
        }

        if (state.FactionId == ContentIds.Factions.PrivateMilitary)
        {
            return state.IsPowered || !state.Definition.RequiresPower
                ? new Color(1.0f, 0.72f, 0.68f)
                : new Color(0.72f, 0.48f, 0.44f);
        }

        return state.IsPowered || !state.Definition.RequiresPower
            ? Colors.White
            : new Color(0.64f, 0.58f, 0.52f);
    }

    private static float GetDirectionalSpriteScale(string buildingId)
    {
        return buildingId == ContentIds.Buildings.Pylon
            ? PylonDirectionalSpriteScale
            : DirectionalSpriteScale;
    }

    internal bool HasIncomingTracer { get; set; }

    private void DrawIncomingAttackFlash()
    {
        if (_state?.LastIncomingAttackOrigin is null || _state.HitFlashSeconds <= 0.0f)
        {
            return;
        }

        var alpha = Mathf.Clamp(_state.HitFlashSeconds / 0.28f, 0.0f, 1.0f);
        var origin = ToLocal(GroundLift.ToCanvas(_state.LastIncomingAttackOrigin.Value));
        var direction = origin.Length() > 0.001f ? origin.Normalized() : new Vector2(-1, 0);
        var radius = _state.Footprint.BoundingRadius;
        var edge = direction * (radius + 12.0f);
        var impact = direction * MathF.Min(radius, 34.0f);
        var color = _state.FactionId == ContentIds.Factions.PrivateMilitary
            ? new Color(0.55f, 0.92f, 1.0f, alpha)
            : new Color(1.0f, 0.55f, 0.28f, alpha);

        DrawLine(edge, impact, color, 5.0f);
        FootprintDrawing.DrawOutline(this, _state.Definition.Footprint, Vector2.Zero, new Color(1.0f, 0.92f, 0.36f, alpha), 3.0f, grow: 7.0f);
    }

    private void DrawFootprintOutline(BuildingState state)
    {
        var color = state.IsPowered || !state.Definition.RequiresPower
            ? new Color(0.55f, 0.9f, 1.0f, 0.34f)
            : new Color(1.0f, 0.38f, 0.24f, 0.42f);
        if (state.FactionId == ContentIds.Factions.PrivateMilitary)
        {
            color = new Color(1.0f, 0.42f, 0.34f, 0.34f);
        }

        FootprintDrawing.DrawOutline(this, state.Definition.Footprint, Vector2.Zero, color, 2.0f);
    }

    private void DrawBuildingSilhouette(BuildingState state, Color fill, Color outline)
    {
        switch (state.Definition.Id)
        {
            case ContentIds.Buildings.ColonyHub:
                DrawColonyHub(fill, outline);
                break;
            case ContentIds.Buildings.Barracks:
                DrawBarracks(fill, outline);
                break;
            case ContentIds.Buildings.VehicleBay:
                DrawVehicleBay(fill, outline);
                break;
            case ContentIds.Buildings.PowerPlant:
                DrawPowerPlant(fill, outline);
                break;
            case ContentIds.Buildings.Pylon:
                DrawPylon(fill, outline);
                break;
            case ContentIds.Buildings.ExtractorRefinery:
                DrawExtractor(fill, outline);
                break;
            case ContentIds.Buildings.DefenseTower:
            case ContentIds.Buildings.GunTower:
            case ContentIds.Buildings.RocketTower:
                DrawTower(state.Definition.Id, fill, outline);
                break;
            default:
                DrawGenericBuilding(fill, outline);
                break;
        }
    }

    private void DrawColonyHub(Color fill, Color outline)
    {
        DrawRect(new Rect2(new Vector2(-42, -30), new Vector2(84, 60)), fill);
        DrawRect(new Rect2(new Vector2(-42, -30), new Vector2(84, 60)), outline, false, 3.0f);
        DrawRect(new Rect2(new Vector2(-22, -43), new Vector2(44, 18)), new Color(0.22f, 0.34f, 0.36f));
        DrawRect(new Rect2(new Vector2(-22, -43), new Vector2(44, 18)), outline, false, 2.0f);
        DrawLine(new Vector2(-28, 0), new Vector2(28, 0), new Color(0.76f, 0.92f, 0.95f), 2.0f);
        DrawLine(new Vector2(0, -22), new Vector2(0, 22), new Color(0.76f, 0.92f, 0.95f), 2.0f);
    }

    private void DrawBarracks(Color fill, Color outline)
    {
        DrawRect(new Rect2(new Vector2(-38, -23), new Vector2(76, 46)), fill);
        DrawRect(new Rect2(new Vector2(-38, -23), new Vector2(76, 46)), outline, false, 3.0f);
        for (var x = -24; x <= 24; x += 16)
        {
            DrawLine(new Vector2(x, -21), new Vector2(x, 21), new Color(0.78f, 0.84f, 0.78f), 1.5f);
        }

        DrawRect(new Rect2(new Vector2(-11, 6), new Vector2(22, 17)), new Color(0.12f, 0.17f, 0.18f));
    }

    private void DrawVehicleBay(Color fill, Color outline)
    {
        DrawRect(new Rect2(new Vector2(-36, -26), new Vector2(72, 52)), fill);
        DrawRect(new Rect2(new Vector2(-36, -26), new Vector2(72, 52)), outline, false, 3.0f);
        DrawRect(new Rect2(new Vector2(-22, -10), new Vector2(44, 26)), new Color(0.16f, 0.2f, 0.18f));
        DrawLine(new Vector2(-28, 22), new Vector2(28, 22), new Color(0.95f, 0.82f, 0.36f), 4.0f);
        DrawLine(new Vector2(-26, -18), new Vector2(26, -18), new Color(0.74f, 0.86f, 0.9f), 2.0f);
    }

    private void DrawPowerPlant(Color fill, Color outline)
    {
        DrawRect(new Rect2(new Vector2(-32, -25), new Vector2(64, 50)), fill);
        DrawRect(new Rect2(new Vector2(-32, -25), new Vector2(64, 50)), outline, false, 3.0f);
        DrawCircle(new Vector2(-18, -4), 11.0f, new Color(0.22f, 0.34f, 0.36f));
        DrawCircle(new Vector2(18, -4), 11.0f, new Color(0.22f, 0.34f, 0.36f));
        DrawLine(new Vector2(4, -16), new Vector2(-7, 2), new Color(0.55f, 0.92f, 1.0f), 3.0f);
        DrawLine(new Vector2(-7, 2), new Vector2(8, 2), new Color(0.55f, 0.92f, 1.0f), 3.0f);
        DrawLine(new Vector2(8, 2), new Vector2(-4, 18), new Color(0.55f, 0.92f, 1.0f), 3.0f);
    }

    private void DrawPylon(Color fill, Color outline)
    {
        DrawPolygon(
            [new Vector2(0, -28), new Vector2(20, 18), new Vector2(-20, 18)],
            [fill]);
        DrawPolyline(
            [new Vector2(0, -28), new Vector2(20, 18), new Vector2(-20, 18), new Vector2(0, -28)],
            outline,
            3.0f);
        DrawLine(new Vector2(0, -18), new Vector2(0, 17), new Color(0.55f, 0.92f, 1.0f), 2.0f);
        DrawLine(new Vector2(-10, 4), new Vector2(10, 4), new Color(0.55f, 0.92f, 1.0f), 2.0f);
    }

    private void DrawExtractor(Color fill, Color outline)
    {
        DrawRect(new Rect2(new Vector2(-34, -22), new Vector2(68, 44)), fill);
        DrawRect(new Rect2(new Vector2(-34, -22), new Vector2(68, 44)), outline, false, 3.0f);
        DrawCircle(Vector2.Zero, 15.0f, new Color(0.12f, 0.18f, 0.18f));
        DrawArc(Vector2.Zero, 22.0f, 0, Mathf.Tau, 32, new Color(0.98f, 0.78f, 0.24f), 3.0f);
        DrawLine(new Vector2(-26, -16), new Vector2(-9, -4), new Color(0.98f, 0.78f, 0.24f), 3.0f);
        DrawLine(new Vector2(9, 4), new Vector2(26, 16), new Color(0.98f, 0.78f, 0.24f), 3.0f);
    }

    private void DrawTower(string buildingId, Color fill, Color outline)
    {
        DrawPolygon(
            [new Vector2(0, -34), new Vector2(28, -10), new Vector2(20, 28), new Vector2(-20, 28), new Vector2(-28, -10)],
            [fill]);
        DrawPolyline(
            [new Vector2(0, -34), new Vector2(28, -10), new Vector2(20, 28), new Vector2(-20, 28), new Vector2(-28, -10), new Vector2(0, -34)],
            outline,
            3.0f);
        DrawCircle(Vector2.Zero, 9.0f, new Color(0.16f, 0.2f, 0.2f));

        if (buildingId == ContentIds.Buildings.GunTower)
        {
            DrawLine(Vector2.Zero, new Vector2(30, -8), outline, 5.0f);
        }
        else if (buildingId == ContentIds.Buildings.RocketTower)
        {
            DrawLine(new Vector2(-4, -4), new Vector2(27, -15), new Color(0.95f, 0.82f, 0.36f), 4.0f);
            DrawLine(new Vector2(4, 4), new Vector2(31, 1), new Color(0.95f, 0.82f, 0.36f), 4.0f);
        }
        else
        {
            DrawArc(Vector2.Zero, 18.0f, 0, Mathf.Tau, 36, new Color(0.62f, 0.9f, 1.0f), 2.0f);
        }
    }

    private void DrawGenericBuilding(Color fill, Color outline)
    {
        DrawRect(new Rect2(new Vector2(-30, -24), new Vector2(60, 48)), fill);
        DrawRect(new Rect2(new Vector2(-30, -24), new Vector2(60, 48)), outline, false, 3.0f);
        DrawLine(new Vector2(-20, -10), new Vector2(20, -10), new Color(0.76f, 0.86f, 0.86f), 2.0f);
        DrawLine(new Vector2(-20, 8), new Vector2(20, 8), new Color(0.76f, 0.86f, 0.86f), 2.0f);
    }

    private static Color GetBodyFill(BuildingState state)
    {
        if (state.IsDestroyed)
        {
            return new Color(0.18f, 0.18f, 0.18f, 0.75f);
        }

        if (state.FactionId == ContentIds.Factions.PrivateMilitary)
        {
            return state.IsPowered || !state.Definition.RequiresPower
                ? new Color(0.58f, 0.22f, 0.2f, 0.92f)
                : new Color(0.36f, 0.2f, 0.18f, 0.82f);
        }

        if (!state.Definition.RequiresPower)
        {
            return new Color(0.28f, 0.42f, 0.32f, 0.92f);
        }

        return state.IsPowered
            ? new Color(0.18f, 0.42f, 0.56f, 0.92f)
            : new Color(0.38f, 0.24f, 0.22f, 0.82f);
    }

    private static Vector2 ToGodot(SimVector2 vector)
    {
        return new Vector2(vector.X, vector.Y);
    }

    private static SimVector2 ToSim(Vector2 vector)
    {
        return new SimVector2(vector.X, vector.Y);
    }

    private string ShortName(BuildingState state)
    {
        return _localization?.ContentShortName(state.Definition.Id, state.Definition.DisplayName) ??
            state.Definition.DisplayName;
    }

    private static bool ShouldShowPoweredBolt(BuildingState state)
    {
        return state.IsPowered && (state.Definition.RequiresPower || state.Definition.ProvidesPower);
    }

    private string HealthSuffix(BuildingState state)
    {
        if (state.IsDestroyed)
        {
            return _localization?.Translate("ui.building.destroyed_suffix", fallback: " X") ?? " X";
        }

        if (state.Health >= state.Definition.Health)
        {
            return string.Empty;
        }

        return $" {Mathf.CeilToInt((state.Health / state.Definition.Health) * 100.0f)}%";
    }
}
