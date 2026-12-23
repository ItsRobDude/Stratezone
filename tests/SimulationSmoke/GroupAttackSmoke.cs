using Stratezone.Simulation;
using static SmokeTestSupport;

// Everybody who is told to attack gets to shoot, and nobody looks for a new route on every step.
internal static class GroupAttackSmoke
{
    private const string Player = ContentIds.Factions.PlayerExpedition;
    private const string Enemy = ContentIds.Factions.PrivateMilitary;
    private static readonly SimVector2 Target = new(-100, 0);

    public static void Run(SmokeTestContext context)
    {
        ValidateEverybodyGetsInRange(context);
        ValidateSomebodyElsesSpotIsNoExcuse(context);
        ValidateUnreachableTargetIsNotSearchedForever(context);
        ValidateSealedBuildingIsNotSearchedForever(context);
        ValidateStoppedAtAWall(context, isBuilding: true);
        ValidateStoppedAtAWall(context, isBuilding: false);
        ValidateGroupAttacksABridge(context);
    }

    private static RtsSimulation Field(SmokeTestContext context)
    {
        var sim = new RtsSimulation(context.Catalog, 3000, [], 0);
        sim.AddStartingBuilding(ContentIds.Buildings.ColonyHub, new SimVector2(-700, 0));
        sim.AddStartingBuilding(ContentIds.Buildings.ColonyHub, EnemyAiMarkers.FirstLanding.HubPosition, Enemy);
        return sim;
    }

    // The formation Main.Selection.cs gives a group.
    private static SimVector2 Slot(int index, int count)
    {
        var columns = (int)MathF.Ceiling(MathF.Sqrt(count));
        var rows = (int)MathF.Ceiling(count / (float)columns);
        return new SimVector2((index % columns - (columns - 1) * 0.5f) * 52, (index / columns - (rows - 1) * 0.5f) * 52);
    }

    private static void ValidateEverybodyGetsInRange(SmokeTestContext context)
    {
        foreach (var unitId in new[] { ContentIds.Units.Rifleman, ContentIds.Units.Guardian })
        foreach (var isBuilding in new[] { true, false })
        foreach (var count in new[] { 1, 2, 3, 4, 6, 9, 25 }) // The corners of a 25-man formation are out of a Guardian's range.
        foreach (var side in new SimVector2[] { new(-400, 0), new(400, 0), new(0, -400), new(0, 400) })
        {
            var sim = Field(context);
            // Kept alive, so that everybody has the time to get there. Neither of them shoots back.
            var building = isBuilding ? sim.AddStartingBuilding(ContentIds.Buildings.PowerPlant, Target, Enemy) : null;
            var rover = isBuilding ? null : sim.AddUnit(ContentIds.Units.Rover, Enemy, Target);
            var squad = Enumerable.Range(0, count)
                .Select(index => sim.AddUnit(unitId, Player, Target + side + new SimVector2(index % 3 * 30, index / 3 * 30))).ToArray();
            for (var index = 0; index < count; index++)
            {
                if (building is not null) sim.CommandUnitAttackBuilding(squad[index].EntityId, building.EntityId, Slot(index, count));
                if (rover is not null) sim.CommandUnitAttackUnit(squad[index].EntityId, rover.EntityId, Slot(index, count));
            }

            var shots = new HashSet<int>();
            var searches = 0;
            for (var step = 0; step < 20 * 16; step++)
            {
                building?.Repair(9999);
                if (rover is not null)
                {
                    rover.Position = Target;
                    typeof(UnitState).GetProperty(nameof(UnitState.Health))!.SetValue(rover, rover.Definition.Health);
                }

                if (step == 20 * 12) searches = sim.DebugPathRequestCount;
                sim.Step();
                foreach (var man in squad.Where(man => man.LastAttackTargetId is not null)) shots.Add(man.EntityId);
            }

            var name = $"{count} {unitId} from {side} at a {(isBuilding ? "building" : "unit")}";
            Assert(shots.Count == count, $"{name}: only {shots.Count} got to shoot");
            Assert(sim.DebugPathRequestCount - searches <= count, $"{name}: {sim.DebugPathRequestCount - searches} routes searched in 2 s after everybody had arrived");
        }
    }

    // His own buildings stand where he would shoot from. There is always another place to shoot from, so he finds it.
    private static void ValidateSomebodyElsesSpotIsNoExcuse(SmokeTestContext context)
    {
        void ShootsAnyway(string name, UnitState man, RtsSimulation sim, Action keepAlive)
        {
            var searches = sim.DebugPathRequestCount;
            for (var step = 0; step < 20 * 20 && man.LastAttackTargetPosition is null; step++) { keepAlive(); sim.Step(); }
            Assert(man.LastAttackTargetPosition is not null, $"{name}: he never shoots, stands at {man.Position}");
            Assert(sim.DebugPathRequestCount - searches <= 40, $"{name}: {sim.DebugPathRequestCount - searches} routes searched");
        }

        // The case from First Landing: his own Pylon is on the spot, 167 px from a target he can hit from 144.
        var runtime = EnemyKnowledgeSmoke.Quiet(context);
        foreach (var unit in EnemyCommandSmoke.Troops(runtime.Simulation)) unit.ApplyDamage(9999, "debug");
        runtime.Simulation.AddStartingBuilding(ContentIds.Buildings.PowerPlant, new SimVector2(-32, -80), Player);
        runtime.Simulation.AddStartingBuilding(ContentIds.Buildings.Pylon, new SimVector2(195, -20), Player);
        runtime.Simulation.AddStartingBuilding(ContentIds.Buildings.Pylon, new SimVector2(500, 76), Player);
        var weak = runtime.Simulation.Buildings.Single(building => building.Position == runtime.Markers["enemy_pylon_weak_point"]);
        var rifleman = runtime.Simulation.AddUnit(ContentIds.Units.Rifleman, Player, new SimVector2(400, 76));
        runtime.Simulation.CommandUnitAttackBuilding(rifleman.EntityId, weak.EntityId);
        ShootsAnyway("a Pylon in front of the wall", rifleman, runtime.Simulation, () =>
        {
            foreach (var unit in EnemyCommandSmoke.Troops(runtime.Simulation)) unit.ApplyDamage(9999, "debug");
        });

        foreach (var unitId in new[] { ContentIds.Units.Cadet, ContentIds.Units.Rifleman, ContentIds.Units.Guardian })
        foreach (var inTheWay in new[] { ContentIds.Buildings.Pylon, ContentIds.Buildings.PowerPlant, ContentIds.Buildings.Barracks })
        foreach (var side in new SimVector2[] { new(-1, 0), new(0, 1) })
        foreach (var further in new[] { -40, -20, 0, 20, 40 })
        {
            var sim = Field(context);
            var target = sim.AddStartingBuilding(ContentIds.Buildings.PowerPlant, Target, Enemy);
            var range = RtsSimulation.ToWorldRadius(context.Catalog.GetUnit(unitId).AttackRange);
            var edge = target.Footprint.ClosestPoint(Target + side * 400);
            sim.AddStartingBuilding(inTheWay, edge + side * (range + further), Player);
            var squad = Enumerable.Range(0, 4).Select(index => sim.AddUnit(unitId, Player, Target + side * 420 + new SimVector2(side.Y, side.X) * (index * 30))).ToArray();
            for (var index = 0; index < squad.Length; index++) sim.CommandUnitAttackBuilding(squad[index].EntityId, target.EntityId, Slot(index, squad.Length));
            foreach (var man in squad) ShootsAnyway($"{unitId} with a {inTheWay} {further} px behind his spot, from {side}", man, sim, () => target.Repair(9999));
        }

        foreach (var which in new[] { 0, 1 })
        foreach (var side in new[] { -1, 1 })
        foreach (var further in new[] { -40, 0, 40 })
        {
            var sim = MissionRuntimeFactory.Create(context.Catalog, ContentIds.Missions.WellsAtTheRidge).Simulation;
            foreach (var unit in EnemyCommandSmoke.Troops(sim)) unit.ApplyDamage(9999, "debug");
            var bridge = sim.Bridges[which];
            var man = sim.AddUnit(ContentIds.Units.Rifleman, Player, bridge.Center + new SimVector2(side * 330, 0));
            var range = RtsSimulation.ToWorldRadius(man.Definition.AttackRange);
            sim.AddStartingBuilding(ContentIds.Buildings.Pylon, bridge.Center + new SimVector2(side * (range + further), 0), Player);
            sim.CommandUnitAttackBridge(man.EntityId, bridge.Id);
            ShootsAnyway($"{bridge.Id} from side {side} with a Pylon {further} px behind his spot", man, sim, () => bridge.Repair(9999));
        }
    }

    // The same for a building nobody can get in range of. He gets as close as he can, waits, and goes in once there is a gap.
    private static void ValidateSealedBuildingIsNotSearchedForever(SmokeTestContext context)
    {
        var sim = Field(context);
        var ring = Enumerable.Range(0, 48).Select(index => MathF.SinCos(index * MathF.PI / 24))
            .Select(turn => sim.AddStartingBuilding(ContentIds.Buildings.Pylon, new SimVector2(turn.Cos, turn.Sin) * 230, Player)).ToArray();
        var target = sim.AddStartingBuilding(ContentIds.Buildings.Pylon, default, Enemy);
        var man = sim.AddUnit(ContentIds.Units.Cadet, Player, new SimVector2(-420, 0));
        sim.CommandUnitAttackBuilding(man.EntityId, target.EntityId);
        TickFor(sim, 10);
        Assert(man.LastAttackTargetId is null && man.TargetBuildingEntityId == target.EntityId, "setup: he still has the order and cannot hit it from outside");
        var searches = sim.DebugPathRequestCount;
        TickFor(sim, 5);
        Assert(sim.DebugPathRequestCount - searches <= 2, $"a building nobody can get at is not searched for on every step, {sim.DebugPathRequestCount - searches} in 5 s");
        foreach (var pylon in ring.Where(pylon => pylon.Position.X > 0 && MathF.Abs(pylon.Position.Y) < 80)) pylon.ApplyDamage(9999, "debug");
        TickFor(sim, 20);
        Assert(man.LastAttackTargetId == target.EntityId, $"he goes in through the gap on the far side, stands at {man.Position}");
    }

    // Somebody behind a closed ring of buildings. The soldier gets as close as he can and waits there.
    private static void ValidateUnreachableTargetIsNotSearchedForever(SmokeTestContext context)
    {
        var sim = Field(context);
        var center = new SimVector2(0, 0);
        for (var index = 0; index < 48; index++)
        {
            var (sin, cos) = MathF.SinCos(index * MathF.PI / 24);
            sim.AddStartingBuilding(ContentIds.Buildings.Pylon, center + new SimVector2(cos, sin) * 200, Player);
        }

        var hidden = sim.AddUnit(ContentIds.Units.Rover, Enemy, center);
        var soldier = sim.AddUnit(ContentIds.Units.Guardian, Player, center + new SimVector2(-420, 0));
        sim.Step();
        Assert(!sim.IsReachableForFaction(Player, soldier.Position, center), "setup: nobody can get in");
        sim.CommandUnitAttackUnit(soldier.EntityId, hidden.EntityId);
        TickFor(sim, 10);
        Assert(soldier.TargetUnitEntityId == hidden.EntityId, "setup: he still has the order");
        Assert(soldier.LastAttackTargetId is null, "setup: he cannot hit it from outside");
        var searches = sim.DebugPathRequestCount;
        TickFor(sim, 5);
        Assert(sim.DebugPathRequestCount - searches <= 2, $"a target nobody can reach is not searched for on every step, {sim.DebugPathRequestCount - searches} in 5 s");

        // Once the target comes out, he goes for it again.
        hidden.Position = center + new SimVector2(-420, 260);
        TickFor(sim, 15);
        Assert(soldier.LastAttackTargetId == hidden.EntityId, "he goes after it when it comes out");
    }

    // Sent after something behind the enemy's closed wall, he walks up to the wall, knows what stops him, and goes on once it is down.
    private static void ValidateStoppedAtAWall(SmokeTestContext context, bool isBuilding)
    {
        var runtime = EnemyKnowledgeSmoke.Quiet(context);
        var sim = runtime.Simulation;
        TickFor(sim, 1);
        foreach (var unit in EnemyCommandSmoke.Troops(sim)) unit.ApplyDamage(9999, "debug");
        var barracks = sim.Buildings.Single(building => building.Position == runtime.Markers["enemy_barracks"]);
        var soldier = sim.AddUnit(ContentIds.Units.Guardian, Player, new SimVector2(300, 60));
        Assert(sim.EnergyWalls.Count > 0 && !sim.IsReachableForFaction(Player, soldier.Position, barracks.Position), "setup: the wall is closed");
        if (isBuilding) sim.CommandUnitAttackBuilding(soldier.EntityId, barracks.EntityId);
        else sim.CommandUnitAttackUnit(soldier.EntityId, sim.AddUnit(ContentIds.Units.Rover, Enemy, new SimVector2(1000, 197)).EntityId);
        TickFor(sim, 15);
        var stoppedAt = soldier.Position;
        Assert(stoppedAt.X > 400 && soldier.IsPathBlocked && soldier.IsBlockedByEnergyWall, $"he walks up to the wall and knows it is in his way, at {stoppedAt}");
        var searches = sim.DebugPathRequestCount;
        TickFor(sim, 5);
        Assert(soldier.Position == stoppedAt && sim.DebugPathRequestCount - searches <= 2, $"he waits there without searching on every step, {sim.DebugPathRequestCount - searches} in 5 s");
        sim.Buildings.Single(building => building.Position == runtime.Markers["enemy_pylon_weak_point"]).ApplyDamage(9999, "debug");
        sim.Step();
        Assert(sim.EnergyWalls.Count == 0, "setup: without its Pylon the wall is down");
        TickFor(sim, 5);
        Assert(soldier.Position.X > stoppedAt.X + 60, $"then he goes on, from {stoppedAt} to {soldier.Position}");
    }

    private static void ValidateGroupAttacksABridge(SmokeTestContext context)
    {
        foreach (var which in new[] { 0, 1 })
        foreach (var side in new[] { -1, 1 })
        foreach (var count in new[] { 4, 25 })
        {
            var sim = MissionRuntimeFactory.Create(context.Catalog, ContentIds.Missions.WellsAtTheRidge).Simulation;
            foreach (var unit in EnemyCommandSmoke.Troops(sim)) unit.ApplyDamage(9999, "debug");
            var bridge = sim.Bridges[which];
            var squad = Enumerable.Range(0, count)
                .Select(index => sim.AddUnit(ContentIds.Units.Guardian, Player, bridge.Center + new SimVector2(side * (300 + index % 5 * 30), index / 5 * 30 - 30))).ToArray();
            for (var index = 0; index < count; index++) sim.CommandUnitAttackBridge(squad[index].EntityId, bridge.Id, Slot(index, count));
            for (var step = 0; step < 20 * 16; step++)
            {
                bridge.Repair(9999); // Until everybody has had his turn.
                sim.Step();
            }

            var shots = squad.Count(man => man.LastAttackTargetPosition == bridge.Center);
            Assert(shots == count, $"{count} Guardians at {bridge.Id} from side {side}: only {shots} got to shoot");
        }
    }
}
