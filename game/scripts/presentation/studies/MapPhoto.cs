using Godot;
using Stratezone.Presentation.World3D;
using Stratezone.Simulation;
using Stratezone.Simulation.Content;

/// <summary>The stage for tools/map_photo.gd: any mission with everything revealed, nothing on top and nobody moving.</summary>
public partial class MapPhoto : Main
{
    public void Open(string missionId)
    {
        Call("LoadMission", missionId);
        SetProcess(false);
        Simulation!.PlayerFog.EditorReveal = true;
        GetNode<CanvasLayer>("UiRoot").Hide();
        GetNode<CanvasItem>("WorldRoot/MissionCalloutView").SelfModulate = Colors.Transparent;
        Call("SyncWorldViews");
    }

    public void BreakBridges()
    {
        foreach (var bridge in Simulation!.Bridges) Simulation.DebugDamageBridge(bridge.Id, bridge.MaxHealth);
        Call("SyncWorldViews");
        GetNode<MissionUnitLayer>("WorldRoot/MissionUnits").AdvanceEffects(60); // Let the smoke clear.
    }

    /// <summary>Everything worth a look: where the player lands, the wells, the bridges and the high ground.</summary>
    public Godot.Collections.Dictionary Places()
    {
        var places = new Godot.Collections.Dictionary();
        void Add(string name, SimVector2 at) => places[name] = new Vector2(at.X, at.Y);
        Add("hub", Simulation!.Buildings.FirstOrDefault(building => building.FactionId == ContentIds.Factions.PrivateMilitary)?.Position ?? default);
        foreach (var unit in Simulation.Units.Where(unit => unit.Definition.Id == ContentIds.Units.Commander)) Add("landing", unit.Position);
        foreach (var well in Simulation.ResourceWells) Add(well.Definition.Id, well.Position);
        foreach (var bridge in Simulation.Bridges) Add(bridge.Id, bridge.Center);
        foreach (var shape in Simulation.Map!.HeightShapes) Add(shape.Id, shape.Kind == "hill" ? shape.Center : shape.Points[shape.Points.Count / 2].Position);
        return places;
    }

    /// <param name="zoom">The player's own zoom, from 0.55 to 1.8. Zero fits the whole map.</param>
    public void Look(Vector2 at, float zoom)
    {
        var camera = GetNode<Camera2D>("GreyboxCamera");
        var screen = GetViewportRect().Size;
        if (zoom <= 0)
        {
            var map = Simulation!.Map!.PlayableBounds;
            at = new Vector2(map.MinX + map.MaxX, map.MinY + map.MaxY) / 2;
            zoom = Mathf.Min(screen.X / map.Width, screen.Y / (map.Height * MissionUnitLayer.MapScale.Y)) / MissionUnitLayer.ScreenFactor(screen);
        }
        camera.Position = at;
        camera.Zoom = Vector2.One * zoom * MissionUnitLayer.ScreenFactor(screen);
        Call("RefreshWorldPresentation", 0f);
    }
}
