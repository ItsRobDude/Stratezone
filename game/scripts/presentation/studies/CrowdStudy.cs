using Godot;
using Stratezone.Simulation;
using Stratezone.Simulation.Content;
using System.Diagnostics;
using System.Text.RegularExpressions;
using Buildings = Stratezone.Simulation.ContentIds.Buildings;
using Factions = Stratezone.Simulation.ContentIds.Factions;
using Units = Stratezone.Simulation.ContentIds.Units;

/// <summary>
/// First Landing with a crowd fighting in the middle, up to the stress bar in docs/3d-presentation-plan.md.
/// Opened by hand it shows that fight. tools/crowd_test.ps1 measures it and tools/verify_crowd.gd checks it.
/// </summary>
public partial class CrowdStudy : Main
{
    // Changing what is staged below makes old results incomparable, so give it a new number.
    public const int Workload = 2;
    // Open ground between the player's Hub and the enemy wall.
    private static readonly Vector2 Middle = new(100, 0);
    private static readonly string[] Troops = [Units.Rifleman, Units.Cadet, Units.Guardian];

    /// <summary>A fixed pointer, so the real mouse can't change a result.</summary>
    public bool UseTestPointer { get; set; }
    public Vector2 TestPointer { get; set; }
    public int PointerReads { get; private set; }

    /// <summary>What Main did in its last frame, and the simulation's part of it.</summary>
    public double ScriptMs { get; private set; }
    public double SimulationMs { get; private set; }

    private readonly Dictionary<int, int> _attacks = [];

    public override void _Ready()
    {
        base._Ready();
        GetWindow().Title = "Stratezone - Crowd";
        Stage(300, 30, 40, 0.55f);
    }

    public override void _Process(double delta)
    {
        var start = Stopwatch.GetTimestamp();
        SimulationMs = 0;
        base._Process(delta);
        ScriptMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
    }

    protected override bool StepSimulation(RtsSimulation simulation)
    {
        var start = Stopwatch.GetTimestamp();
        var stepped = base.StepSimulation(simulation);
        SimulationMs += Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        foreach (var unit in simulation.Units)
            if (unit.JustAttacked) _attacks[unit.EntityId] = _attacks.GetValueOrDefault(unit.EntityId) + 1;
        return stepped;
    }

    protected override Vector2 PointerPosition()
    {
        PointerReads++;
        return UseTestPointer ? TestPointer : base.PointerPosition();
    }

    protected override IGameDataReader CreateGameDataReader() => new ToughData();

    /// <summary>Restarts the mission and lets both halves of the crowd walk into each other. No crowd leaves the plain mission start.</summary>
    public void Stage(int infantry, int vehicles, int buildings, float zoom)
    {
        Call("LoadMission", ContentIds.Missions.FirstLanding);
        _attacks.Clear();
        var camera = GetNode<Camera2D>("GreyboxCamera");
        if (infantry + vehicles > 0)
        {
            for (var x = -900; x <= 1900; x += 150)
                for (var y = -400; y <= 400; y += 150) Simulation!.PlayerFog.Reveal(new SimVector2(x, y), 200);
            Build(Buildings.Barracks, buildings / 2, 330, 105);
            Build(Buildings.Pylon, buildings - buildings / 2, -330, 80);
            foreach (var enemy in new[] { false, true })
            {
                Muster(Units.MediumTank, enemy, vehicles / 2, 110, 8, 56);
                for (var kind = 0; kind < Troops.Length; kind++)
                    Muster(Troops[kind], enemy, infantry / 2 / Troops.Length, 220 + kind * 85, 14, 24);
            }
            Fight();
            camera.Position = Middle;
        }
        camera.Zoom = Vector2.One * zoom;
        Call("RefreshWorldPresentation", 0f);
    }

    /// <summary>Every building and vehicle is nearly gone, which is when it smokes and burns the most.</summary>
    public void SetFire()
    {
        foreach (var building in Simulation!.Buildings) building.ApplyDamage(building.Health * 0.8f, "debug");
        foreach (var unit in Simulation.Units.Where(unit => unit.Definition.Id is Units.Rover or Units.MediumTank))
            unit.ApplyDamage(unit.Health * 0.8f, "debug");
    }

    /// <summary>As many burnt-out tanks as the game keeps, on screen behind the player's Hub, where nobody walks into them.</summary>
    public void LeaveWrecks()
    {
        var tanks = Enumerable.Range(0, 20).Select(i => Simulation!.AddUnit(Units.MediumTank, Factions.PrivateMilitary,
            new SimVector2(-1010 + i / 4 * 105, -240 + i % 4 * 160))).ToArray();
        // Only units with a view leave a wreck.
        Call("SyncWorldViews");
        foreach (var tank in tanks) tank.ApplyDamage(tank.Health, "debug");
    }

    public int WreckCount() => GetNode("WorldRoot/MissionUnits/UnitViewport").GetChildren().Count(node => node.Name.ToString().StartsWith("Wreck_"));

    public int UnitCount() => Simulation!.Units.Count(unit => !unit.IsDestroyed);

    public int BuildingCount() => Simulation!.Buildings.Count(building => !building.IsDestroyed);

    public long AllocatedBytes() => GC.GetTotalAllocatedBytes();

    public double TotalGcPauseMs() => GC.GetTotalPauseDuration().TotalMilliseconds;

    public int WorkloadVersion() => Workload;

    public bool OptimizedCode() =>
        typeof(CrowdStudy).Assembly.GetCustomAttributes(typeof(DebuggableAttribute), false)
            .OfType<DebuggableAttribute>().All(attribute => !attribute.IsJITOptimizerDisabled);

    /// <summary>How often this unit attacked since the last ResetAttacks.</summary>
    public int AttacksBy(int entityId) => _attacks.GetValueOrDefault(entityId);

    public int Attackers(bool enemy) =>
        Simulation!.Units.Count(unit => _attacks.ContainsKey(unit.EntityId) && enemy == (unit.FactionId == Factions.PrivateMilitary));

    public int Attacks() => _attacks.Values.Sum();

    public void ResetAttacks() => _attacks.Clear();

    private void Muster(string id, bool enemy, int count, float distance, int rows, float gap)
    {
        var faction = enemy ? Factions.PrivateMilitary : Factions.PlayerExpedition;
        var side = enemy ? 1 : -1;
        var grid = Simulation!.GetNavigationGrid();
        for (var i = 0; i < count; i++)
        {
            var spot = new SimVector2(
                Middle.X + side * (distance + i / rows * gap), Middle.Y + (i % rows - (rows - 1) / 2f) * gap);
            var unit = Simulation.AddUnit(id, faction, spot);
            // Trees, rocks and buildings push him to the nearest ground where he can stand.
            var radius = RtsSimulation.ToWorldRadius(unit.Definition.CollisionRadius);
            if (!grid.IsPassableAt(spot, radius, faction))
                unit.Position = grid.CellCenter(grid.FindNearestCell(spot, 30, cell => grid.IsPassable(cell, radius, faction)));
        }
    }
    private void Build(string id, int count, float y, float gap)
    {
        for (var i = 0; i < count; i++)
            Simulation!.AddStartingBuilding(id, new SimVector2(-250 + i / 2 * gap, y + (i % 2 - 0.5f) * gap));
    }

    // The player's half gets one opponent each. An enemy without a mission of his own only fights what comes
    // near, so that half gets a place to walk to on the far side.
    private void Fight()
    {
        var sides = Simulation!.Units.Where(unit => !unit.IsDestroyed && unit.Definition.CanAttack)
            .ToLookup(unit => unit.FactionId == Factions.PrivateMilitary);
        var foes = sides[true].Where(unit => unit.Position.X < Middle.X + 600).ToArray();
        var index = 0;
        foreach (var unit in sides[false].ToArray())
            Simulation.CommandUnitAttackUnit(unit.EntityId, foes[index++ % foes.Length].EntityId);
        foreach (var foe in foes)
            Simulation.CommandUnitMove(foe.EntityId, new SimVector2(foe.Position.X - 260, foe.Position.Y));
    }
    /// <summary>The shipped data with 1000 times the health, so the crowd is as big at the end as at the start.</summary>
    private sealed class ToughData : IGameDataReader
    {
        private readonly GodotGameDataReader _data = new();

        public bool FileExists(string relativePath) => _data.FileExists(relativePath);

        public IReadOnlyList<string> EnumerateFiles(string relativeDirectory, string searchPattern) =>
            _data.EnumerateFiles(relativeDirectory, searchPattern);

        public string ReadAllText(string relativePath) =>
            Regex.Replace(_data.ReadAllText(relativePath), "(\"health\": *[0-9]+)", "${1}000");
    }
}
