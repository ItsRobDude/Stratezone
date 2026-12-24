using Stratezone.Simulation;
using Stratezone.Simulation.Content;
using static SmokeTestSupport;
using Buildings = Stratezone.Simulation.ContentIds.Buildings;
using Units = Stratezone.Simulation.ContentIds.Units;

// Repeatable player openings for comparing mission settings. Run with --pressure.
internal static class CampaignPressureReport
{
    private const string Player = ContentIds.Factions.PlayerExpedition;
    private enum Opening { Hub, Economy, Two, Three, Reinforce, Tower, Island, GuardWell, Split }

    public static void Run(SmokeTestContext context)
    {
        // The same investment should buy time on both maps. Check pacing without locking in kills or a winner.
        var landing = Measure(context, context.FirstLandingMission, Opening.Three);
        var ridge = Measure(context, context.WellsAtTheRidgeMission, Opening.Three);
        foreach (var (mission, result) in new[] { (context.FirstLandingMission, landing), (context.WellsAtTheRidgeMission, ridge) })
        {
            Assert(result.RecruitsBeforeAttack == 3 && result.Waves >= 2,
                $"{mission.Id} gives a home opening time for three Riflemen before sustained pressure. {result.Summary}");
            Assert(result.Rest >= mission.EnemyAiProfile.Doctrine!.RegroupSeconds - RtsSimulation.TickSeconds,
                $"even a probe respects regroup time. {result.Summary}");
        }
        Assert(landing.Rest > ridge.Rest, $"First Landing gives more recovery time. {landing.Summary} / {ridge.Summary}");
    }

    public static void Print(SmokeTestContext context, int runs)
    {
        if (runs < 1) throw new ArgumentOutOfRangeException(nameof(runs));
        Console.WriteLine("Seconds from deployment, up to 900. Active means the mission is still running.");
        Console.WriteLine("Waves give dispatch time and roster (C Cadet, R Rifleman, G Guardian). Rest starts when the previous group finishes.");
        foreach (var mission in new[] { context.FirstLandingMission, context.WellsAtTheRidgeMission })
        for (var offset = 0; offset < runs; offset++)
        {
            var profile = mission.EnemyAiProfile with { RandomSeed = checked(mission.EnemyAiProfile.RandomSeed + offset) };
            Console.WriteLine($"{mission.Id} seed {profile.RandomSeed}");
            Console.WriteLine("Opening     Status   End  Hit  First building lost  Trained  Unit losses  Building losses  Min rest  Waves");
            foreach (var opening in Openings(mission))
                Console.WriteLine(Measure(context, mission with { EnemyAiProfile = profile }, opening).Summary);
        }
    }

    private static IEnumerable<Opening> Openings(MissionDefinition mission)
    {
        yield return Opening.Hub;
        yield return Opening.Economy;
        yield return Opening.Two;
        yield return Opening.Three;
        yield return Opening.Reinforce;
        if (mission.Id == ContentIds.Missions.WellsAtTheRidge)
        {
            yield return Opening.Tower;
            yield return Opening.Island;
            yield return Opening.GuardWell;
            yield return Opening.Split;
        }
    }

    private static Queue<Action> Prepare(MissionRuntime runtime, Opening opening)
    {
        var sim = runtime.Simulation;
        var ridge = runtime.Mission.Id == ContentIds.Missions.WellsAtTheRidge;
        var markers = runtime.Markers;
        UnitState Mine(string id) => sim.Units.First(unit => unit.FactionId == Player && unit.Definition.Id == id);
        void Build(string id, SimVector2 at)
        {
            Assert(id == Buildings.ColonyHub || sim.IsExploredByFaction(Player, at), $"{opening} must see {id} at {at}");
            var result = sim.TryPlaceBuilding(id, at);
            Assert(result.Success, $"{opening} at {sim.ElapsedSeconds} placing {id} at {at}: {result.Message}");
        }

        if (ridge) Build(Buildings.ColonyHub, markers["player_landing_zone"]);
        var orders = new Queue<Action>();
        void Place(string id, SimVector2 at) => orders.Enqueue(() => Build(id, at));
        if (opening == Opening.Tower)
        {
            Place(Buildings.PowerPlant, new(-1100, -220));
            Place(Buildings.Pylon, new(-890, -145));
            Place(Buildings.DefenseTower, new(-815, 0));
            orders.Enqueue(() =>
            {
                var tower = sim.Buildings.Single(b => b.FactionId == Player && b.Definition.Id == Buildings.DefenseTower);
                Assert(sim.TryUpgradeBuilding(tower.EntityId, Buildings.RocketTower).Success, "buy the Rocket Tower");
            });
        }
        else if (opening == Opening.Island)
        {
            Place(Buildings.PowerPlant, new(-1100, -220));
            orders.Enqueue(() => sim.CommandUnitMove(Mine(Units.Cadet).EntityId, new(-115, 0)));
            Place(Buildings.Pylon, new(-1020, -240));
            Place(Buildings.Pylon, new(-620, -120));
            Place(Buildings.Pylon, new(-180, -20));
            Place(Buildings.ExtractorRefinery, markers["central_island_well"]);
        }
        else if (opening != Opening.Hub)
        {
            if (ridge)
            {
                Place(Buildings.PowerPlant, new(-1360, -120));
                Place(Buildings.Barracks, new(-1280, -260));
                orders.Enqueue(() => sim.CommandUnitMove(Mine(Units.Grunt).EntityId, new(-875, 315)));
                Place(Buildings.Pylon, new(-1340, 60));
                Place(Buildings.Pylon, new(-960, 190));
                Place(Buildings.Pylon, new(-750, 380));
                Place(Buildings.ExtractorRefinery, markers["player_start_well"]);
            }
            else
            {
                Place(Buildings.PowerPlant, new(-135, 25));
                Place(Buildings.ExtractorRefinery, markers["player_start_well"]);
                Place(Buildings.Barracks, new(-210, 160));
            }
        }

        return orders;
    }

    private sealed record Result(string Summary, float? Rest, int RecruitsBeforeAttack, int Waves);

    private static Result Measure(SmokeTestContext context, MissionDefinition mission, Opening opening)
    {
        var runtime = MissionRuntimeFactory.Create(context.Catalog, mission, context.Catalog.GetMap(mission.MapId));
        var sim = runtime.Simulation;
        var initial = sim.Units.Max(unit => unit.EntityId);
        var orders = Prepare(runtime, opening);
        var home = mission.Id == ContentIds.Missions.FirstLanding ? new SimVector2(-70, -40) : new SimVector2(-955, 115);
        var recruits = opening switch
        {
            Opening.Two => 2,
            Opening.Three or Opening.GuardWell => 3,
            Opening.Reinforce or Opening.Split => 6,
            _ => 0
        };
        var ordered = 0;
        var deployed = 0;
        var nextOrder = 5f;
        var waves = new List<string>();
        var attacking = false;
        float? firstHit = null;
        float? firstBuildingLost = null;
        var recruitsBeforeAttack = 0;
        int Trained() => sim.Units.Count(u => u.FactionId == Player && u.EntityId > initial && u.Definition.Id == Units.Rifleman);
        var end = 0f;
        var gaps = new List<float>();
        while (sim.ElapsedSeconds < 900 && sim.MissionState.Status == MissionStatus.Active)
        {
            sim.Step();
            if (sim.ElapsedSeconds >= nextOrder && sim.MissionState.Status == MissionStatus.Active)
            {
                nextOrder += 5;
                if (orders.TryDequeue(out var order)) order();
                else if (ordered < recruits && sim.ElapsedSeconds >= 60 + ordered * (opening == Opening.Reinforce ? 150 : 10))
                {
                    if (sim.TryQueueUnit(Units.Rifleman).Success) ordered++;
                }
                else if (deployed < ordered)
                {
                    var unit = sim.Units.Where(u => u.EntityId > initial && u.Definition.Id == Units.Rifleman &&
                        u.FactionId == Player).Skip(deployed).FirstOrDefault();
                    if (unit is not null)
                    {
                        var coverWell = opening == Opening.GuardWell || (opening == Opening.Split && deployed >= 3);
                        var post = coverWell ? new SimVector2(-875, 270) : home;
                        sim.CommandUnitMove(unit.EntityId, post + new SimVector2(0, 33 * (deployed % 3)));
                        deployed++;
                    }
                }
            }

            var committed = sim.Units.Any(u => u.IsEnemyAttackCommitted && !u.IsDestroyed);
            if (!attacking && committed)
            {
                if (waves.Count > 0) gaps.Add(sim.ElapsedSeconds - end);
                else recruitsBeforeAttack = Trained();
                var group = sim.Units.Where(u => u.IsEnemyAttackCommitted && !u.IsDestroyed);
                var roster = string.Concat(group.Select(u => u.Definition.Id switch
                    { Units.Cadet => "C", Units.Rifleman => "R", Units.Guardian => "G", _ => u.Definition.Id }));
                waves.Add($"{sim.ElapsedSeconds:0}{roster}");
            }
            if (attacking && !committed) end = sim.ElapsedSeconds;
            attacking = committed;
            if (firstHit is null && (sim.Units.Any(u => u.FactionId == Player && u.Health < u.Definition.Health) ||
                sim.Buildings.Any(b => b.FactionId == Player && b.Health < b.Definition.Health)))
                firstHit = sim.ElapsedSeconds;
            if (firstBuildingLost is null && sim.Buildings.Any(b => b.FactionId == Player && b.IsDestroyed))
                firstBuildingLost = sim.ElapsedSeconds;
        }
        Assert(orders.Count == 0, "completed the opening");
        var lost = sim.Units.Count(u => u.FactionId == Player && u.IsDestroyed);
        var structures = sim.Buildings.Count(b => b.FactionId == Player && b.IsDestroyed);
        float? rest = gaps.Count > 0 ? gaps.Min() : null;
        static string Time(float? seconds) => seconds?.ToString("0") ?? "-";
        var summary = $"{opening,-11} {sim.MissionState.Status,-6} {sim.ElapsedSeconds,5:0} {Time(firstHit),4} " +
            $"{Time(firstBuildingLost),20} {Trained(),8} {lost,12} {structures,16} {Time(rest),9}  {string.Join(" ", waves)}";
        return new Result(summary, rest, recruitsBeforeAttack, waves.Count);
    }
}
