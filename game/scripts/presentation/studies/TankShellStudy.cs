using Godot;
using Stratezone.Simulation;
using Units = Stratezone.Simulation.ContentIds.Units;

/// <summary>First Landing with both tanks and targets to shoot. Tanks aren't placed in a mission yet.</summary>
public partial class TankShellStudy : Main
{
    public override void _Ready()
    {
        base._Ready();
        GetWindow().Title = "Stratezone - Tank shells (F2: reset)";
        Stage();
    }

    public override void _UnhandledInput(InputEvent inputEvent)
    {
        if (inputEvent is InputEventKey { Pressed: true, Echo: false, Keycode: Key.F2 })
        {
            Call("LoadMission", ContentIds.Missions.FirstLanding);
            Stage();
            GetViewport().SetInputAsHandled();
            return;
        }
        base._UnhandledInput(inputEvent);
    }

    private void Stage()
    {
        Spawn(Units.Tank, false, new Vector2(-250, 330));
        Spawn(Units.MediumTank, false, new Vector2(-250, 440));
        for (var i = 0; i < 6; i++) Spawn(Units.Rifleman, true, new Vector2(-20 + i % 3 * 34, 350 + i / 3 * 34));
        GetNode<Camera2D>("GreyboxCamera").Position = new Vector2(-120, 380);
    }

    // Called by tools/verify_tank_shells.gd as well.
    private int Spawn(string id, bool enemy, Vector2 at) => Simulation!.AddUnit(id,
        enemy ? ContentIds.Factions.PrivateMilitary : ContentIds.Factions.PlayerExpedition, new SimVector2(at.X, at.Y)).EntityId;

    private void Move(int unit, Vector2 to) => Simulation!.CommandUnitMove(unit, new SimVector2(to.X, to.Y));

    private Vector2 Place(int id)
    {
        var at = Simulation!.Units.First(u => u.EntityId == id).Position;
        return new Vector2(at.X, at.Y);
    }

    /// <summary>Whether the player has discovered this place.</summary>
    private bool IsKnown(Vector2 at) => Simulation!.IsVisibleToFaction(ContentIds.Factions.PlayerExpedition, new SimVector2(at.X, at.Y));

    private void Attack(int unit, int target) => Simulation!.CommandUnitAttackUnit(unit, target);

    private void AttackBuilding(int unit, int target) => Simulation!.CommandUnitAttackBuilding(unit, target);

    private int Build(string id, Vector2 at) => Simulation!.AddStartingBuilding(id, new SimVector2(at.X, at.Y), ContentIds.Factions.PrivateMilitary).EntityId;

    private int EnemyBuilding(string id) => Simulation!.Buildings
        .First(b => b.Definition.Id == id && b.FactionId == ContentIds.Factions.PrivateMilitary).EntityId;

    private float Health(int id) => Simulation!.Units.FirstOrDefault(u => u.EntityId == id)?.Health ?? 0;

    private float MaxHealth(int id) => Simulation!.Units.First(u => u.EntityId == id).Definition.Health;

    private int ShotAt(int id) => Simulation!.Units.First(u => u.EntityId == id).LastAttackTargetId ?? 0;

    private void Repair(int unit, int building) => Simulation!.CommandUnitRepairBuilding(unit, building);

    private int OwnHub() => Simulation!.Buildings
        .First(b => b.Definition.Id == ContentIds.Buildings.ColonyHub && b.FactionId == ContentIds.Factions.PlayerExpedition).EntityId;

    private float BuildingHealth(int id) => Simulation!.Buildings.FirstOrDefault(b => b.EntityId == id)?.Health ?? 0;

    private void Damage(int building, float amount) => Simulation!.Buildings.First(b => b.EntityId == building).ApplyDamage(amount, "debug");

    private float BuildingFlash(int id) => Simulation!.Buildings.First(b => b.EntityId == id).HitFlashSeconds;

    /// <summary>Ends the mission.</summary>
    private void KillCommander() => Simulation!.DebugKillPlayerCommander();

    private bool Working(int id) => Simulation!.Units.First(u => u.EntityId == id).ActiveRepair != null;

    private float Flash(int id) => Simulation!.Units.First(u => u.EntityId == id).AttackFlashSeconds;

    /// <summary>Does this unit draw the flat marker for the hit it just took?</summary>
    private bool DrawsFlatHit(int id)
    {
        var view = GetNode("WorldRoot").GetChildren().OfType<GreyboxSimUnit>().First(v => v.State.EntityId == id);
        return view.State.HitFlashSeconds > 0 && !view.HasIncomingTracer;
    }

    private int _dying;

    /// <summary>This one is killed in the very step in which it fires.</summary>
    private void DiesFiring(int id) => _dying = id;

    protected override bool StepSimulation(RtsSimulation simulation)
    {
        var stepped = base.StepSimulation(simulation);
        if (simulation.Units.FirstOrDefault(u => u.EntityId == _dying) is { JustAttacked: true } tank) tank.ApplyDamage(99999, "debug");
        return stepped;
    }

    private float BlastRadius(int id) => Simulation!.Units.First(u => u.EntityId == id).Definition.AreaRadius;
}
