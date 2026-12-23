using Godot;
using Stratezone.Presentation.World3D;
using Stratezone.Simulation;

/// <summary>Any mission with hills or bridges, for tools/verify_high_ground.gd and tools/verify_bridges.gd. The script works like the player does, on the picture.</summary>
public partial class HighGroundStudy : Main
{
    private void Open(string missionId)
    {
        Call("LoadMission", missionId);
        SetProcess(false);
        GetNode<CanvasLayer>("UiRoot").Hide();
        GetNode<CanvasItem>("WorldRoot/MissionCalloutView").SelfModulate = Colors.Transparent;
    }

    private int Spawn(string id, bool enemy, Vector2 at) => Simulation!.AddUnit(id,
        enemy ? ContentIds.Factions.PrivateMilitary : ContentIds.Factions.PlayerExpedition, Sim(at)).EntityId;

    private Vector2 Place(int id)
    {
        var at = Simulation!.Units.First(unit => unit.EntityId == id).Position;
        return new Vector2(at.X, at.Y);
    }

    private void Kill(int id)
    {
        Simulation!.Units.First(unit => unit.EntityId == id).Destroy();
        Call("SyncWorldViews"); // As after a simulation step. A frame in between would hide him first.
    }

    private bool IsAlive(int id) => Simulation!.Units.Any(unit => unit.EntityId == id && !unit.IsDestroyed);

    private Vector2? _pointer;

    protected override Vector2 PointerPosition() => _pointer ?? base.PointerPosition();

    private void ClickAt(InputEvent click, Vector2 canvas)
    {
        _pointer = canvas;
        _UnhandledInput(click);
        _pointer = null;
    }

    private void Reveal(Vector2 at, float radius) => Simulation!.PlayerFog.Reveal(Sim(at), radius);

    private void Look(Vector2 at, float zoom)
    {
        var camera = GetNode<Camera2D>("GreyboxCamera");
        camera.Position = GroundLift.ToCanvas(at);
        camera.Zoom = Vector2.One * zoom * MissionUnitLayer.ScreenFactor(GetViewportRect().Size);
        Call("RefreshWorldPresentation", 0f);
    }

    private float BridgeHealth(string id) => Simulation!.FindBridge(id)!.CurrentHealth;

    private void HurtBridge(string id, float amount) => Simulation!.DebugDamageBridge(id, amount);

    private bool HasHills() => !GroundLift.IsFlat;

    private float Height(Vector2 at) => GroundLift.HeightAt(at);

    private bool IsCliff(Vector2 at) => Simulation!.Ground!.IsTooSteepToWalk(Sim(at));

    private Vector2 Drawn(Vector2 at) => GroundLift.ToCanvas(at);

    private Vector2 UnderPointer(Vector2 canvas) => GroundLift.ToMap(canvas);

    private string PlacementAnswer(string building, Vector2 at) => Simulation!.ValidatePlacement(building, Sim(at), out _).MessageKey;

    private Vector2 BuildingPlace(string building)
    {
        var at = Simulation!.Buildings.Last(candidate => candidate.Definition.Id == building).Position;
        return new Vector2(at.X, at.Y);
    }

    private static SimVector2 Sim(Vector2 at) => new(at.X, at.Y);
}
