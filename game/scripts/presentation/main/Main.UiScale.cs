using System.Globalization;
using Godot;
using Stratezone.Presentation.World3D;
using Stratezone.Simulation;

public partial class Main
{
    private const float DefaultUiScale = 1.1f;
    private const float MinUiScale = 0.8f;
    private const float MaxUiScale = 3.5f;
    private const float TvUiScale = 3.0f;
    private const float ScaleIndicatorVisibleSeconds = 2.0f;
    private const string UiScaleEnvironmentVariable = "STRATEZONE_UI_SCALE";

    private float _uiScale = DefaultUiScale;
    private float _autoUiScale = DefaultUiScale;
    private bool _uiScaleTvPresetActive;
    // What the player asked for. Nothing means the automatic size. A small window may show less of it.
    private float? _uiScaleByHand;
    private Vector2 _lastViewportSize;
    private Theme? _plainTheme;
    private Label? _uiScaleIndicator;
    private float _uiScaleIndicatorSecondsRemaining;
    private bool _showingLighting;

    // The project's 1280x720 window is a postage stamp on a 4K television. Scripts and the editor size their own.
    private void FillScreen()
    {
        if (GetTree().CurrentScene != this || Engine.IsEmbeddedInEditor() || DisplayServer.GetName() == "headless") return;
        if (GetWindow().Mode == Window.ModeEnum.Windowed) GetWindow().Mode = Window.ModeEnum.Maximized;
    }

    private void InitializeUiScaleDefault()
    {
        _autoUiScale = ResolveDefaultUiScale();
        _uiScale = _autoUiScale;
    }

    private float ResolveDefaultUiScale()
    {
        var overrideValue = System.Environment.GetEnvironmentVariable(UiScaleEnvironmentVariable);
        if (!string.IsNullOrWhiteSpace(overrideValue) &&
            float.TryParse(overrideValue, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed))
        {
            return Mathf.Clamp(parsed, MinUiScale, MaxUiScale);
        }

        var screen = DisplayServer.WindowGetCurrentScreen();
        var wide = DisplayServer.ScreenGetSize(screen).X;
        var byResolution = wide >= 3840 ? 2.0f : wide >= 2560 ? 1.5f : wide >= 1920 ? 1.1f : 1.0f;
        // Windows scaling says how far away somebody sits: 100% at a desk, 250% for a television across the room.
        var byDistance = 1.2f * DisplayServer.ScreenGetDpi(screen) / 96.0f;
        return Mathf.Clamp(Mathf.Max(byResolution, byDistance), MinUiScale, BiggestUiScale());
    }

    // Never bigger than it is on a 1280x720 screen, where everything just fits.
    private float BiggestUiScale() => Mathf.Min(MaxUiScale, Mathf.Max(1.0f, MissionUnitLayer.ScreenFactor(GetSafeHudSize())));

    // Boxes are laid out in scaled sizes, so the writing in them has to grow by the same amount.
    private void ScaleTheme()
    {
        if (_uiLayoutRoot is null) return;
        _plainTheme ??= _uiLayoutRoot.Theme;
        var theme = (Theme)_plainTheme.Duplicate();
        foreach (var type in _plainTheme.GetFontSizeTypeList())
            foreach (var name in _plainTheme.GetFontSizeList(type))
                theme.SetFontSize(name, type, Mathf.RoundToInt(_plainTheme.GetFontSize(name, type) * _uiScale));
        theme.DefaultFontSize = Mathf.RoundToInt(UiPalette.FontSizeBody * _uiScale);
        _uiLayoutRoot.Theme = theme;
    }

    private void SetupUiScaleIndicator()
    {
        if (_uiLayoutRoot is null)
        {
            return;
        }

        _uiScaleIndicator = new Label
        {
            Name = "UiScaleIndicator",
            ThemeTypeVariation = "LabelSecondary",
            HorizontalAlignment = HorizontalAlignment.Right,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            MouseFilter = Control.MouseFilterEnum.Pass,
            Visible = false
        };
        _uiLayoutRoot.AddChild(_uiScaleIndicator);
        RefreshSettingsIndicator();
    }

    private bool HandleUiScaleHotkey(Key keycode)
    {
        if (keycode == Key.F9)
        {
            _uiScaleTvPresetActive = false;
            SetUiScale(_uiScale - 0.2f);
            return true;
        }

        if (keycode == Key.F10)
        {
            _uiScaleTvPresetActive = false;
            SetUiScale(_uiScale + 0.2f);
            return true;
        }

        if (keycode == Key.F8)
        {
            _uiScaleTvPresetActive = false;
            SetUiScale(null);
            return true;
        }

        if (keycode == Key.F11)
        {
            _uiScaleTvPresetActive = !_uiScaleTvPresetActive;
            SetUiScale(_uiScaleTvPresetActive ? TvUiScale : null);
            return true;
        }

        return false;
    }

    private void SetUiScale(float? byHand)
    {
        _uiScaleByHand = byHand;
        ChooseUiScale();
        ApplyUiScale();
        ShowSettingsIndicator(lighting: false);
        _lastActionMessage = L("ui.action.ui_scale_set", SimulationMessage.Args(("scale", $"{_uiScale:0.0}")));
    }

    private void ChooseUiScale() =>
        _uiScale = _uiScaleByHand is { } wanted ? Mathf.Clamp(wanted, MinUiScale, BiggestUiScale()) : _autoUiScale;

    private void ApplyUiScale()
    {
        ScaleTheme();
        LayOutHud();
        // A label only gives up the room for its old, bigger writing a moment later.
        Callable.From(LayOutHud).CallDeferred();
    }

    private void LayOutHud()
    {
        if (_uiLayoutRoot is null)
        {
            return;
        }

        var viewportSize = GetSafeHudSize();
        _hudResourceBar?.ApplyUiScale(_uiScale);
        _hudCommander?.ApplyUiScale(_uiScale);
        _hudAlertsTicker?.ApplyUiScale(_uiScale);
        PlaceObjective(viewportSize);

        if (_commandPanel is not null)
        {
            _commandPanel.ApplyUiScale(_uiScale, viewportSize);
        }

        _briefingOverlay?.ApplyUiScale(_uiScale, viewportSize);
        _missionRadio?.ApplyUiScale(_uiScale, viewportSize);
        ApplyMissionResultScale();
        ApplyMapEditorPanelScale();
        ApplyUiScaleIndicatorLayout(viewportSize);
    }

    // In the middle of the screen, or beside the Commander's box where the middle would run into it.
    private void PlaceObjective(Vector2 viewportSize)
    {
        if (_hudObjective is null || _hudCommander is null)
        {
            return;
        }

        var left = _hudCommander.OffsetRight + (16.0f * _uiScale);
        var right = viewportSize.X - (16.0f * _uiScale);
        var width = _hudObjective.GetThemeFont("font").GetStringSize(
            _hudObjective.Text, fontSize: _hudObjective.GetThemeFontSize("font_size")).X;
        var centered = (viewportSize.X - width) * 0.5f >= left;
        _hudObjective.HorizontalAlignment = centered ? HorizontalAlignment.Center : HorizontalAlignment.Left;
        _hudObjective.SetAnchorsPreset(Control.LayoutPreset.TopLeft);
        _hudObjective.OffsetLeft = left;
        _hudObjective.OffsetRight = centered ? viewportSize.X - left : right;
        _hudObjective.OffsetTop = 24.0f * _uiScale;
        _hudObjective.OffsetBottom = 54.0f * _uiScale;
    }

    private void ApplyUiScaleIfViewportChanged()
    {
        var viewportSize = GetSafeHudSize();
        if (viewportSize == _lastViewportSize)
        {
            return;
        }

        // Only noted here, where the camera follows too. Noted anywhere else, the camera would keep the old size.
        _lastViewportSize = viewportSize;
        FollowScreenSize(viewportSize);
        _autoUiScale = ResolveDefaultUiScale();
        ChooseUiScale();
        ApplyUiScale();
        RefreshSettingsIndicator();
    }

    private void ApplyUiScaleIndicatorLayout(Vector2 viewportSize)
    {
        if (_uiScaleIndicator is null)
        {
            return;
        }

        var width = 300.0f * _uiScale;
        var margin = 16.0f * _uiScale;
        _uiScaleIndicator.AnchorLeft = 1.0f;
        _uiScaleIndicator.AnchorTop = 0.0f;
        _uiScaleIndicator.AnchorRight = 1.0f;
        _uiScaleIndicator.AnchorBottom = 0.0f;
        _uiScaleIndicator.OffsetLeft = -Mathf.Min(width, viewportSize.X - (margin * 2.0f)) - margin;
        _uiScaleIndicator.OffsetRight = -margin;
        _uiScaleIndicator.OffsetTop = margin;
        _uiScaleIndicator.OffsetBottom = margin + (24.0f * _uiScale);
    }

    private void RefreshSettingsIndicator()
    {
        if (_uiScaleIndicator is null)
        {
            return;
        }

        _uiScaleIndicator.Text = _showingLighting
            ? L(HighLighting ? "ui.hud.lighting_high" : "ui.hud.lighting_standard")
            : L("ui.hud.scale_indicator", SimulationMessage.Args(("percent", $"{Mathf.RoundToInt(_uiScale * 100.0f)}")));
        _uiScaleIndicator.TooltipText = L("ui.tooltip.ui_scale");
    }

    private void ShowSettingsIndicator(bool lighting)
    {
        if (_uiScaleIndicator is null)
        {
            return;
        }

        _showingLighting = lighting;
        RefreshSettingsIndicator();
        _uiScaleIndicatorSecondsRemaining = ScaleIndicatorVisibleSeconds;
        _uiScaleIndicator.Visible = true;
    }

    private void UpdateUiScaleIndicator(float deltaSeconds)
    {
        if (_uiScaleIndicator is null || _uiScaleIndicatorSecondsRemaining <= 0.0f)
        {
            return;
        }

        _uiScaleIndicatorSecondsRemaining = Mathf.Max(0.0f, _uiScaleIndicatorSecondsRemaining - deltaSeconds);
        if (_uiScaleIndicatorSecondsRemaining <= 0.0f)
        {
            _uiScaleIndicator.Visible = false;
        }
    }

    private Vector2 GetSafeHudSize()
    {
        return GetViewport().GetVisibleRect().Size;
    }
}
