using Godot;
using Stratezone.Simulation;

/// <summary>Compare the live player Hub against its original sprite with the same camera and units.</summary>
public partial class ColonyHubMissionStudy : Main
{
    private bool _showModel = true;

    protected override bool UseBuildingModel(BuildingState building) =>
        _showModel || building.Definition.Id != ContentIds.Buildings.ColonyHub ||
        building.FactionId != ContentIds.Factions.PlayerExpedition;

    public override void _Ready()
    {
        base._Ready();
        GetWindow().Title = "Stratezone - Colony Hub scale comparison (F2: sprite / model)";
        GetNode<Camera2D>("GreyboxCamera").Position += new Vector2(120, 80);
    }

    public override void _UnhandledInput(InputEvent inputEvent)
    {
        if (inputEvent is InputEventKey { Pressed: true, Echo: false, Keycode: Key.F2 })
        {
            _showModel = !_showModel;
            GetViewport().SetInputAsHandled();
            GD.Print($"[HubStudy] showing {(_showModel ? "3D model" : "original 2D sprite")}");
            return;
        }
        base._UnhandledInput(inputEvent);
    }
}
