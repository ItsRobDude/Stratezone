using System.Text.RegularExpressions;
using Godot;
using Stratezone.Presentation.World3D;
using Stratezone.Simulation;
using Stratezone.Simulation.Content;
using Units = Stratezone.Simulation.ContentIds.Units;

/// <summary>First Landing with a row of small rocks to fight behind. No mission has rocks this small yet.</summary>
public partial class CoverStudy : Main
{
    private static readonly Vector2 Row = new(230, 60);
    private const float Gap = 56;
    private const float RockRadius = 18;

    public override void _Ready()
    {
        base._Ready();
        GetWindow().Title = "Stratezone - Cover (F2: reset)";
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

    protected override IGameDataReader CreateGameDataReader() => new RockyData();

    private void Stage()
    {
        // The player's men are down behind the rocks before the others walk in.
        for (var i = 0; i < 4; i++) Kneel(Spawn(i == 3 ? Units.Guardian : Units.Rifleman, false, Behind(i)), true);
        for (var i = 0; i < 6; i++)
        {
            var raider = Find(Spawn(i % 2 == 0 ? Units.Rifleman : Units.Cadet, true, Row + new Vector2(270, (i - 2.5f) * 34)));
            raider.IsEnemyAttackCommitted = true;
        }
        for (var x = -200; x <= 500; x += 100)
            for (var y = -300; y <= 300; y += 100) Simulation!.PlayerFog.Reveal(new SimVector2(Row.X + x, Row.Y + y), 200);
        var camera = GetNode<Camera2D>("GreyboxCamera");
        camera.Position = Row;
        camera.Zoom = Vector2.One * 1.6f * MissionUnitLayer.ScreenFactor(GetViewportRect().Size);
    }

    // Called by tools/verify_cover.gd as well.
    private Vector2 Rock(int index) => Row + new Vector2(0, (index - 1.5f) * Gap);

    private Vector2 Behind(int index) => Rock(index) + new Vector2(-RockRadius - 13, 0);

    private int Spawn(string id, bool enemy, Vector2 at) => Simulation!.AddUnit(id,
        enemy ? ContentIds.Factions.PrivateMilitary : ContentIds.Factions.PlayerExpedition, new SimVector2(at.X, at.Y)).EntityId;

    private void Attack(int unit, int target) => Simulation!.CommandUnitAttackUnit(unit, target);

    private void Move(int unit, Vector2 to) => Simulation!.CommandUnitMove(unit, new SimVector2(to.X, to.Y));

    private void Kneel(int unit, bool down) => Simulation!.CommandUnitKneel(unit, down);

    private UnitState Find(int id) => Simulation!.Units.First(u => u.EntityId == id);

    private bool Kneels(int id) => Find(id).IsKneeling;

    private bool InCover(int id) => Find(id).IsInCover;

    private bool Fired(int id) => Find(id).JustAttacked;

    private bool Missed(int id) => Find(id).LastShotMiss != null;

    private float Health(int id) => Simulation!.Units.FirstOrDefault(u => u.EntityId == id)?.Health ?? 0;

    private void Heal(int id) => Find(id).RestoreHealth();

    private int _dying;

    /// <summary>He dies in the next step, as he would from a shot.</summary>
    private void Kill(int id) => _dying = id;

    protected override bool StepSimulation(RtsSimulation simulation)
    {
        var stepped = base.StepSimulation(simulation);
        simulation.Units.FirstOrDefault(u => u.EntityId == _dying)?.ApplyDamage(99999, "debug");
        _dying = 0;
        return stepped;
    }

    private sealed class RockyData : IGameDataReader
    {
        private readonly GodotGameDataReader _data = new();

        public bool FileExists(string relativePath) => _data.FileExists(relativePath);

        public IReadOnlyList<string> EnumerateFiles(string relativeDirectory, string searchPattern) =>
            _data.EnumerateFiles(relativeDirectory, searchPattern);

        public string ReadAllText(string relativePath)
        {
            var text = _data.ReadAllText(relativePath);
            if (!relativePath.EndsWith("maps.json", StringComparison.Ordinal)) return text;
            var rocks = string.Concat(Enumerable.Range(0, 4).Select(i => FormattableString.Invariant(
                $$"""{ "id": "study_rock_{{i}}", "region_type": "low_cover", "shape": "circle", "center": { "x": {{Row.X}}, "y": {{Row.Y + (i - 1.5f) * Gap}} }, "radius": {{RockRadius}}, "blocks_movement": true, "blocks_building": true, "allows_building": false, "cover": 0.4, "tags": ["rocks"] }, """)));
            // First Landing comes first in the file.
            return new Regex("\"terrain_regions\": *\\[").Replace(text, match => match.Value + rocks, 1);
        }
    }
}
