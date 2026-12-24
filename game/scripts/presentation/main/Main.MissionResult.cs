using Godot;
using Stratezone.Simulation;

public partial class Main
{
    private void SetupMissionResultOverlay()
    {
        _missionResultPanel = new Panel
        {
            Name = "MissionResultPanel",
            Visible = false
        };
        (_gameHudRoot ?? _uiLayoutRoot)?.AddChild(_missionResultPanel);

        _missionResultLabel = new Label
        {
            Name = "MissionResultLabel",
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            ThemeTypeVariation = "LabelTitle"
        };
        _missionResultPanel.AddChild(_missionResultLabel);
        ApplyMissionResultScale();
    }

    private void UpdateMissionResultOverlay()
    {
        if (_simulation is null || _missionResultPanel is null || _missionResultLabel is null)
        {
            return;
        }

        if (_simulation.MissionState.Status == MissionStatus.Active)
        {
            _missionResultPanel.Visible = false;
            return;
        }

        if (!_missionResultPanel.Visible) _sounds?.Beep();
        _missionResultPanel.Visible = true;
        _missionRadio?.Silence();
        _dispatcher?.Silence();
        var titleKey = _simulation.MissionState.Status == MissionStatus.Won
            ? "ui.mission_result.won_title"
            : "ui.mission_result.lost_title";
        var lines = new List<string>
        {
            L(titleKey),
            LocalizedMissionResultText(_simulation.MissionState)
        };

        var retryHint = LocalizedMissionRetryHint();
        if (_simulation.MissionState.Status == MissionStatus.Lost && !string.IsNullOrWhiteSpace(retryHint))
        {
            lines.Add(L("ui.mission_result.retry_hint", SimulationMessage.Args(("hint", retryHint))));
        }

        lines.Add(L("ui.mission_result.controls_hint"));
        _missionResultLabel.Text = string.Join("\n", lines);
    }

    private void ApplyMissionResultScale()
    {
        if (_missionResultPanel is null || _missionResultLabel is null)
        {
            return;
        }

        var viewportSize = GetViewport().GetVisibleRect().Size;
        var margin = 24.0f * _uiScale;
        var desiredPanelSize = new Vector2(620, 210) * _uiScale;
        var maxPanelSize = new Vector2(
            Mathf.Max(260.0f, viewportSize.X - (margin * 2.0f)),
            Mathf.Max(120.0f, viewportSize.Y - (margin * 2.0f)));
        var panelSize = new Vector2(
            Mathf.Min(desiredPanelSize.X, maxPanelSize.X),
            Mathf.Min(desiredPanelSize.Y, maxPanelSize.Y));
        var padding = 24.0f * _uiScale;

        _missionResultPanel.AnchorLeft = 0.5f;
        _missionResultPanel.AnchorTop = 0.5f;
        _missionResultPanel.AnchorRight = 0.5f;
        _missionResultPanel.AnchorBottom = 0.5f;
        _missionResultPanel.OffsetLeft = panelSize.X * -0.5f;
        _missionResultPanel.OffsetTop = panelSize.Y * -0.5f;
        _missionResultPanel.OffsetRight = panelSize.X * 0.5f;
        _missionResultPanel.OffsetBottom = panelSize.Y * 0.5f;
        _missionResultLabel.Position = new Vector2(padding, padding);
        _missionResultLabel.Size = new Vector2(
            Mathf.Max(120.0f, panelSize.X - (padding * 2.0f)),
            Mathf.Max(48.0f, panelSize.Y - (padding * 2.0f)));
    }
}
