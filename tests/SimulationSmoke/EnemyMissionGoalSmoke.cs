using System.Text.Json;
using Stratezone.Simulation;
using Stratezone.Simulation.Content;
using static SmokeTestSupport;

// Missions will not all be "destroy the Hub". The same enemy has to work from whatever a mission gives it.
internal static class EnemyMissionGoalSmoke
{
    private const string Player = ContentIds.Factions.PlayerExpedition;
    private const string Enemy = ContentIds.Factions.PrivateMilitary;

    public static void Run(SmokeTestContext context)
    {
        ValidateEscortIsHunted(context);
        ValidateMarkerIsAttacked(context);
        ValidateNothingToAttack(context);
        ValidateEnemyWithoutHub(context);
        ValidateMissionChoosesWhatToDefend(context);
        ValidateOverrides(context);
        ValidateMarkersHaveToExist(context);
    }

    // A typo in a mission file has to stop it from loading, not send the enemy to another level's coordinates.
    private static void ValidateMarkersHaveToExist(SmokeTestContext context)
    {
        const string typo = "enemy_bsae";
        foreach (var misspell in new Func<EnemyAiProfileDefinition, EnemyAiProfileDefinition>[]
        {
            profile => profile with { HubMarkerId = typo },
            profile => profile with { ExtractorMarkerId = typo },
            profile => profile with { RallyMarkerId = typo },
            profile => profile with { WallGuardMarkerIds = [typo] }
        })
        {
            var message = "";
            try { EnemyCommandSmoke.Start(context, edit: mission => mission with { EnemyAiProfile = misspell(mission.EnemyAiProfile) }); }
            catch (InvalidDataException error) { message = error.Message; }
            Assert(message.Contains(typo) && message.Contains(ContentIds.Missions.FirstLanding), $"a misspelled marker is reported by name, got '{message}'");
        }

        // The same for what a mission sends them after. Buildings, units and the two keywords are no markers, but fine.
        {
            var message = "";
            try { EnemyCommandSmoke.Start(context, doctrine => doctrine with { AttackFocus = ["central_choke", "central_chokee"] }); }
            catch (InvalidDataException error) { message = error.Message; }
            Assert(message.Contains("central_chokee") && message.Contains(ContentIds.Missions.FirstLanding), $"a misspelled target is reported by name, got '{message}'");
            Assert(EnemyCommandSmoke.Start(context, doctrine => doctrine with
            {
                AttackFocus = [ContentIds.Units.Rover, ContentIds.Buildings.Pylon, EnemyDoctrineDefinition.AnyKnownBuilding, EnemyDoctrineDefinition.AnyKnownUnit]
            }).Simulation.Step(), "every kind of target loads");
        }

        // A mission's own profile is used whatever it is called.
        var named = EnemyCommandSmoke.Start(context, edit: mission => mission with { EnemyAiProfile = mission.EnemyAiProfile with { Id = EnemyAiProfileDefinition.Default.Id } });
        var markers = EnemyAiMarkers.FromMission(named.Mission, context.Catalog);
        Assert(markers.HubPosition == named.Markers["enemy_base"], $"a profile with the default name keeps its own Hub, not {markers.HubPosition}");

        // Naming the same target twice is harmless.
        var focus = EnemyCommandSmoke.Start(context, doctrine => doctrine with { AttackFocus = ["central_choke", "central_choke"] });
        Assert(focus.Simulation.Step(), "a target listed twice does not stop the mission");
    }

    private static MissionDefinition Without(MissionDefinition mission, string faction, params string[] contentIds) => mission with
    {
        ObjectiveIds = [ContentIds.Objectives.DestroyAllEnemies],
        StartingEntities = mission.StartingEntities
            .Where(entity => entity.FactionId != faction || (contentIds.Length > 0 && !contentIds.Contains(entity.ContentId)))
            .ToArray()
    };

    // Get the transport through: no player base, and the Rover matters more than its escort.
    private static void ValidateEscortIsHunted(SmokeTestContext context)
    {
        var runtime = EnemyCommandSmoke.Start(context,
            doctrine => doctrine with { HuntUnitIds = [ContentIds.Units.Rover], AttackFocus = [ContentIds.Units.Rover, "player_base"] },
            mission => Without(mission, Player));
        var sim = runtime.Simulation;
        var rover = sim.AddUnit(ContentIds.Units.Rover, Player, new SimVector2(200, 50));
        var escort = sim.AddUnit(ContentIds.Units.Guardian, Player, new SimVector2(230, 0));
        var aimed = 0;
        var reach = RtsSimulation.ToWorldRadius(runtime.Mission.EnemyAiProfile.Doctrine!.PursuitRange);
        while (!rover.IsDestroyed && !escort.IsDestroyed && sim.ElapsedSeconds < 400)
        {
            var choosing = sim.IsCurrentlyObservedByFaction(Enemy, rover.Position)
                ? EnemyCommandSmoke.Troops(sim).Where(unit => unit.Position.DistanceTo(rover.Position) <= reach).ToArray()
                : [];
            sim.Step();
            if (rover.IsDestroyed) break; // Whoever comes next in the same step may turn on the escort.
            foreach (var attacker in choosing.Where(unit => !unit.IsDestroyed && unit.IsEnemyAttackCommitted && !unit.IsEnemyRetreating))
            {
                Assert(attacker.TargetUnitEntityId != escort.EntityId, "attackers in reach of the transport ignore its escort");
                if (attacker.TargetUnitEntityId == rover.EntityId) aimed++;
            }
        }

        Assert(aimed > 0, "attackers go for the transport");
    }

    private static void ValidateMarkerIsAttacked(SmokeTestContext context)
    {
        var runtime = EnemyCommandSmoke.Start(context,
            doctrine => doctrine with { AttackFocus = ["player_start_well"] },
            mission => Without(mission, Player));
        var sim = runtime.Simulation;
        var reached = float.MaxValue;
        while (sim.ElapsedSeconds < 240)
        {
            sim.Step();
            foreach (var unit in EnemyCommandSmoke.Troops(sim)) reached = MathF.Min(reached, unit.Position.DistanceTo(runtime.Markers["player_start_well"]));
        }

        Assert(reached <= RtsSimulation.ToWorldRadius(3), $"a mission can send attackers to a place, got within {reached / RtsSimulation.ContentUnitScale:0.0} m");
        Assert(EnemyCommandSmoke.Troops(sim).All(unit => unit.Position.DistanceTo(runtime.Markers["player_start_well"]) > 100 || unit.IsEnemyAttackCommitted), "they go home when nobody is there");
    }

    private static void ValidateNothingToAttack(SmokeTestContext context)
    {
        var runtime = EnemyCommandSmoke.Start(context, edit: mission => Without(mission, Player));
        var sim = runtime.Simulation;
        TickFor(sim, 300);
        Assert(sim.StepIndex == 300 * RtsSimulation.StepsPerSecond && !sim.Units.Any(unit => unit.IsEnemyAttackCommitted), "an enemy that knows of nothing to attack stays home");
        sim.AddUnit(ContentIds.Units.Rover, Player, runtime.Markers["enemy_wall_guard_north"] + new SimVector2(-150, 0));
        TickFor(sim, 1);
        Assert(sim.Units.Any(unit => unit.IsEnemyAttackCommitted) || sim.Units.Any(unit => unit.FactionId == Player && unit.IsDestroyed), "it attacks once it sees somebody");
    }

    private static void ValidateEnemyWithoutHub(SmokeTestContext context)
    {
        var runtime = EnemyCommandSmoke.Start(context, edit: mission => Without(mission, Enemy, ContentIds.Buildings.ColonyHub, ContentIds.Buildings.Barracks));
        var sim = runtime.Simulation;
        var before = EnemyCommandSmoke.Troops(sim).Length;
        TickFor(sim, runtime.Mission.EnemyAiProfile.FirstAttackDelaySeconds + 5);
        Assert(sim.Units.Count(unit => unit.FactionId == Enemy) == before, "an outpost without a Hub trains nobody");
        Assert(sim.Units.Any(unit => unit.IsEnemyAttackCommitted), "it still attacks with the troops it was given");
        TickFor(sim, 200);
    }

    // Two Pylons and a tower are hit together. The mission's list says which one matters.
    private static void ValidateMissionChoosesWhatToDefend(SmokeTestContext context)
    {
        foreach (var (first, second, name) in new[]
        {
            (ContentIds.Buildings.Pylon, ContentIds.Buildings.DefenseTower, "Pylon"),
            (ContentIds.Buildings.DefenseTower, ContentIds.Buildings.Pylon, "Defense Tower")
        })
        {
            var runtime = EnemyCommandSmoke.Start(context, doctrine => doctrine with { DefendBuildings = [[first], [second]] });
            var sim = runtime.Simulation;
            TickFor(sim, 60);
            foreach (var marker in new[] { "enemy_defense", "enemy_pylon_weak_point" })
            {
                var target = sim.Buildings.Single(building => building.Position == runtime.Markers[marker]);
                sim.CommandUnitAttackBuilding(sim.AddUnit(ContentIds.Units.Cadet, Player, target.Position + new SimVector2(-110, 0)).EntityId, target.EntityId);
            }

            TickFor(sim, 2);
            Assert(sim.EnemyDecisions.Entries[^1].Reason.StartsWith(name, StringComparison.Ordinal), $"the enemy looks after its {name} first when the mission says so, got: {sim.EnemyDecisions.Entries[^1].Reason}");
        }
    }

    private static void ValidateOverrides(SmokeTestContext context)
    {
        var shared = context.Catalog.GetEnemyDoctrine("ai_doctrine_standard");
        var level1 = context.FirstLandingMission.EnemyAiProfile.Doctrine!;
        Assert(level1.RegroupSeconds != shared.RegroupSeconds && level1.HelpSize == shared.HelpSize, "a mission changes only the settings it lists");
        var ridge = context.WellsAtTheRidgeMission.EnemyAiProfile.Doctrine!;
        Assert(ridge.Id == shared.Id && ridge.HomeAlarmNeedsSight && ridge.HomeDefenders > 0 &&
            ridge.HelpSize > 0 && ridge.RetakeSize > 0, "Level 2 shares sight, defense and recovery rules with First Landing");

        using var record = JsonDocument.Parse(File.ReadAllText(Path.Combine(context.GameRoot, "data", "ai", "enemy_doctrines.json")));
        using var typo = JsonDocument.Parse("""{ "help_sise": 3 }""");
        var refused = false;
        try { EnemyDoctrineDefinition.Read(record.RootElement.GetProperty("records")[0], typo.RootElement); }
        catch (InvalidDataException) { refused = true; }
        Assert(refused, "a misspelled setting is refused instead of ignored");
    }
}
