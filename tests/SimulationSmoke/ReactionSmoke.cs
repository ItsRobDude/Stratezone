using Stratezone.Simulation;
using static SmokeTestSupport;

internal static class ReactionSmoke
{
    private const string Player = ContentIds.Factions.PlayerExpedition;
    private const string Enemy = ContentIds.Factions.PrivateMilitary;

    public static void Run(SmokeTestContext context)
    {
        ValidateOutrangedInfantryFightsBackAndReturns(context);
        ValidateTankFightsBackAgainstTower(context);
        ValidateUnseenShooterIsInvestigated(context);
        ValidateMoveOrderBeatsReaction(context);
        ValidateEnemyDefenderFightsBack(context);
        ValidateFriendlyFireIsIgnored(context);
        ValidateGruntRunsOnlyWhenHurt(context);
        ValidateGruntEscapesFirstLandingRaider(context);
        ValidateHurtGruntDropsRepair(context);
        ValidateGruntMoveOrderBeatsFlight(context);
        ValidateNearbyTroopsHelp(context);
        ValidateWhoStaysOutOfIt(context);
        ValidateShotBuildingGetsHelp(context);
        ValidateNobodyWalksToAShooterHeCannotHit(context);
        ValidateRepairOrderBeatsFlight(context);
    }

    // Both Hubs, with the player's far from the action.
    private static RtsSimulation Field(SmokeTestContext context)
    {
        var sim = new RtsSimulation(context.Catalog, 1000, [], 0);
        sim.AddStartingBuilding(ContentIds.Buildings.ColonyHub, new SimVector2(-700, 0));
        sim.AddStartingBuilding(ContentIds.Buildings.ColonyHub, EnemyAiMarkers.FirstLanding.HubPosition, Enemy);
        return sim;
    }

    private static float Meters(float content) => RtsSimulation.ToWorldRadius(content);

    private static void ValidateOutrangedInfantryFightsBackAndReturns(SmokeTestContext context)
    {
        var sim = Field(context);
        var post = new SimVector2(-100, 0);
        var guardian = sim.AddUnit(ContentIds.Units.Guardian, Player, post);
        var raider = sim.AddUnit(ContentIds.Units.Rifleman, Enemy, post + new SimVector2(Meters(6) - 1, 0));
        TickFor(sim, 0.1f);
        Assert(guardian.Health < guardian.Definition.Health, "setup: a Rifleman outranges the Guardian");
        TickFor(sim, 12.0f);
        // Wounded raiders retreat faster than he can follow, so beating him off is enough.
        Assert(raider.HealthRatio <= 0.32f, $"an idle Guardian goes after the Rifleman outranging him (raider at {raider.Health})");
        Assert(!guardian.IsDestroyed, "the Guardian survives a lone Rifleman");
        TickFor(sim, 6.0f);
        Assert(guardian.Position.DistanceTo(post) <= Meters(1.6f), $"the Guardian walks back to his post (off by {guardian.Position.DistanceTo(post)})");
    }

    private static void ValidateTankFightsBackAgainstTower(SmokeTestContext context)
    {
        var sim = Field(context);
        var tower = sim.AddStartingBuilding(ContentIds.Buildings.RocketTower, new SimVector2(60, 0), Enemy);
        sim.AddStartingBuilding(ContentIds.Buildings.PowerPlant, new SimVector2(160, 0), Enemy);
        Assert(tower.IsPowered, "setup: the tower is powered");
        var tank = sim.AddUnit(ContentIds.Units.MediumTank, Player, new SimVector2(0, 0));
        while (tower.Footprint.DistanceTo(tank.Position) < Meters(7.6f)) tank.Position += new SimVector2(-4, 0);
        TickFor(sim, 6.0f);
        Assert(tank.Health < tank.Definition.Health, "setup: the tower outranges the tank");
        Assert(tower.Health < tower.Definition.Health, "an idle tank fires back at a tower that outranges it");
    }

    private static void ValidateUnseenShooterIsInvestigated(SmokeTestContext context)
    {
        var sim = Field(context);
        var battery = sim.AddStartingBuilding(ContentIds.Buildings.ArtilleryBattery, new SimVector2(400, 0), Enemy);
        sim.AddStartingBuilding(ContentIds.Buildings.PowerPlant, new SimVector2(500, 0), Enemy);
        Assert(battery.IsPowered, "setup: the battery is powered");
        var tank = sim.AddUnit(ContentIds.Units.Tank, Player, new SimVector2(60, 0));
        Assert(!sim.IsVisibleToFaction(Player, battery.Position), "setup: the battery is hidden");
        var start = tank.Position;
        TickFor(sim, 1.5f);
        Assert(tank.Health < tank.Definition.Health, "setup: the battery hits the tank");
        Assert(tank.Position.X > start.X + 20, "a tank hit from the dark drives toward the shot");
        TickFor(sim, 8.0f);
        Assert(battery.Health < battery.Definition.Health, "the tank finds the hidden battery and fires on it");
    }

    private static void ValidateMoveOrderBeatsReaction(SmokeTestContext context)
    {
        var sim = Field(context);
        var guardian = sim.AddUnit(ContentIds.Units.Guardian, Player, new SimVector2(-100, 0));
        sim.AddUnit(ContentIds.Units.Rifleman, Enemy, new SimVector2(-100 + Meters(6) - 1, 0));
        sim.CommandUnitMove(guardian.EntityId, new SimVector2(-400, 0));
        TickFor(sim, 0.5f);
        Assert(guardian.Health < guardian.Definition.Health, "setup: he is shot while moving");
        Assert(guardian.Position.X < -120, "a move order wins over fighting back");

        // An order given mid-chase also takes over.
        var chase = Field(context);
        var chaser = chase.AddUnit(ContentIds.Units.Guardian, Player, new SimVector2(-100, 0));
        chase.AddUnit(ContentIds.Units.Rifleman, Enemy, new SimVector2(-100 + Meters(6) - 1, 0));
        TickFor(chase, 0.3f);
        Assert(chaser.Position.X > -100, "setup: he is chasing");
        chase.CommandUnitMove(chaser.EntityId, new SimVector2(-300, 0));
        TickFor(chase, 3.0f);
        Assert(chaser.Position.DistanceTo(new SimVector2(-300, 0)) < 30, $"a new order ends the chase (at {chaser.Position})");
    }

    private static void ValidateEnemyDefenderFightsBack(SmokeTestContext context)
    {
        var sim = Field(context);
        // The unit nearest the enemy Hub commits to the attack. The Guardian stays a defender.
        sim.AddUnit(ContentIds.Units.Cadet, Enemy, EnemyAiMarkers.FirstLanding.HubPosition + new SimVector2(0, 160));
        var post = new SimVector2(-100, 0);
        var defender = sim.AddUnit(ContentIds.Units.Guardian, Enemy, post);
        var sniper = sim.AddUnit(ContentIds.Units.Rifleman, Player, post + new SimVector2(-Meters(6) + 1, 0));
        TickFor(sim, 2.0f);
        Assert(!defender.IsEnemyAttackCommitted, "setup: the enemy Guardian is a defender");
        Assert(defender.Position.X < post.X - 5, "an idle enemy defender goes after a soldier outranging him");
        Assert(sniper.Health < sniper.Definition.Health, "the enemy defender hits back");
    }

    private static void ValidateFriendlyFireIsIgnored(SmokeTestContext context)
    {
        var sim = Field(context);
        var tank = sim.AddUnit(ContentIds.Units.Tank, Player, new SimVector2(-300, 0));
        var target = sim.AddUnit(ContentIds.Units.MediumTank, Enemy, new SimVector2(-300 + Meters(7.5f), 0));
        var bystander = sim.AddUnit(ContentIds.Units.Guardian, Player, target.Position + new SimVector2(0, Meters(1.8f)));
        target.ApplyDamage(target.Definition.Health - 1, "debug");
        sim.CommandUnitAttackUnit(tank.EntityId, target.EntityId);
        var start = bystander.Position;
        TickFor(sim, 3.0f);
        Assert(target.IsDestroyed && bystander.Health < bystander.Definition.Health, "setup: friendly splash hits the Guardian");
        Assert(bystander.Position.DistanceTo(start) < 1, "friendly splash starts no chase");
    }

    private static void ValidateGruntRunsOnlyWhenHurt(SmokeTestContext context)
    {
        var sim = Field(context);
        var start = new SimVector2(-100, 0);
        var grunt = sim.AddUnit(ContentIds.Units.Grunt, Player, start);
        var raider = sim.AddUnit(ContentIds.Units.Rifleman, Enemy, start + new SimVector2(Meters(6) - 1, 0));
        TickFor(sim, 0.4f);
        Assert(grunt.Health < grunt.Definition.Health && grunt.Position.DistanceTo(start) < 1, "a healthy Grunt stands his ground");
        TickFor(sim, 1.2f);
        Assert(!grunt.IsDestroyed && grunt.Position.X < start.X - 20, $"a hurt Grunt runs from the shooter (at {grunt.Position})");
        Assert(raider.Health == raider.Definition.Health, "a Grunt never shoots");
    }

    // Raiders move slower in First Landing, so running from one has to work there.
    private static void ValidateGruntEscapesFirstLandingRaider(SmokeTestContext context)
    {
        var profile = context.FirstLandingMission.EnemyAiProfile!;
        var sim = new RtsSimulation(context.Catalog, 1000, [], 0, null, profile);
        sim.AddStartingBuilding(ContentIds.Buildings.ColonyHub, new SimVector2(-700, 0));
        sim.AddStartingBuilding(ContentIds.Buildings.ColonyHub, EnemyAiMarkers.FirstLanding.HubPosition, Enemy);
        TickFor(sim, profile.FirstAttackDelaySeconds + 1);
        var grunt = sim.AddUnit(ContentIds.Units.Grunt, Player, new SimVector2(-100, 0));
        var raider = sim.AddUnit(ContentIds.Units.Rifleman, Enemy, new SimVector2(-100 + Meters(5), 0));
        raider.IsEnemyAttackCommitted = true;
        TickFor(sim, 8.0f);
        Assert(raider.IsEnemyAttackCommitted && grunt.Health < grunt.Definition.Health, "setup: a raider shoots the Grunt");
        Assert(!grunt.IsDestroyed, "a Grunt who runs escapes a lone First Landing raider");
    }

    private static void ValidateHurtGruntDropsRepair(SmokeTestContext context)
    {
        var sim = Field(context);
        var plant = sim.AddStartingBuilding(ContentIds.Buildings.PowerPlant, new SimVector2(-100, 0));
        plant.ApplyDamage(200, "explosive");
        var grunt = sim.AddUnit(ContentIds.Units.Grunt, Player, new SimVector2(-40, 0));
        Assert(sim.CommandUnitRepairBuilding(grunt.EntityId, plant.EntityId).Success, "setup: the Grunt starts a repair");
        TickFor(sim, 1.0f);
        grunt.ApplyDamage(35, "debug");
        sim.AddUnit(ContentIds.Units.Rifleman, Enemy, grunt.Position + new SimVector2(Meters(5.5f), 0));
        TickFor(sim, 1.0f);
        Assert(grunt.RepairTargetBuildingEntityId is null, "a hurt Grunt drops his repair when shot");
        Assert(grunt.MoveTarget is not null, "a hurt Grunt runs from his repair");
    }

    private static void ValidateGruntMoveOrderBeatsFlight(SmokeTestContext context)
    {
        var sim = Field(context);
        var grunt = sim.AddUnit(ContentIds.Units.Grunt, Player, new SimVector2(-100, 0));
        grunt.ApplyDamage(35, "debug");
        sim.AddUnit(ContentIds.Units.Rifleman, Enemy, new SimVector2(-100 + Meters(6) - 1, 0));
        var order = new SimVector2(-100, 260);
        sim.CommandUnitMove(grunt.EntityId, order);
        TickFor(sim, 0.6f);
        Assert(grunt.Health < 25, "setup: he is shot while moving");
        Assert(grunt.MoveTarget is { } target && target.DistanceTo(order) < 1, "a Grunt with a move order follows it");
    }
    private static void ValidateNearbyTroopsHelp(SmokeTestContext context)
    {
        // The Rifleman stands behind the Guardian, too far away to hit the shooter from his post.
        var sim = Field(context);
        var post = new SimVector2(-100 - Meters(5), 0);
        var victim = sim.AddUnit(ContentIds.Units.Grunt, Player, new SimVector2(-100, 0));
        var helper = sim.AddUnit(ContentIds.Units.Rifleman, Player, post);
        var raider = sim.AddUnit(ContentIds.Units.Rifleman, Enemy, new SimVector2(-100 + Meters(6) - 1, 0));
        TickFor(sim, 1.0f);
        Assert(victim.Health < victim.Definition.Health && helper.Health == helper.Definition.Health, "setup: only the Grunt is shot");
        Assert(helper.Position.X > post.X + 5, "an idle Rifleman goes to help a friend who is shot in his view");
        TickFor(sim, 14.0f);
        Assert(raider.HealthRatio <= 0.32f, $"the helper beats the raider off (raider at {raider.Health})");
        Assert(helper.Position.DistanceTo(post) <= Meters(1.6f), $"then he walks back to his post (off by {helper.Position.DistanceTo(post)})");

        // A friend who falls to a single shot is still noticed.
        sim = Field(context);
        victim = sim.AddUnit(ContentIds.Units.Grunt, Player, new SimVector2(-100, 0));
        victim.ApplyDamage(victim.Health - 1, "debug");
        helper = sim.AddUnit(ContentIds.Units.Rifleman, Player, post);
        sim.AddUnit(ContentIds.Units.Rifleman, Enemy, new SimVector2(-100 + Meters(6) - 1, 0));
        TickFor(sim, 1.0f);
        Assert(victim.IsDestroyed && helper.Position.X > post.X + 5, "a friend killed by one shot still brings help");
    }

    private static void ValidateWhoStaysOutOfIt(SmokeTestContext context)
    {
        var sim = Field(context);
        var shot = new SimVector2(-100, 0);
        sim.AddUnit(ContentIds.Units.Grunt, Player, shot);
        sim.AddUnit(ContentIds.Units.Rifleman, Enemy, shot + new SimVector2(Meters(6) - 1, 0));
        var tooFar = sim.AddUnit(ContentIds.Units.Rifleman, Player, shot + new SimVector2(-Meters(7.5f), 0));
        var commander = sim.AddUnit(ContentIds.Units.Commander, Player, shot + new SimVector2(-Meters(4), Meters(3)));
        var rover = sim.AddUnit(ContentIds.Units.Rover, Player, shot + new SimVector2(-Meters(4), -Meters(3)));
        var ordered = sim.AddUnit(ContentIds.Units.Rifleman, Player, shot + new SimVector2(-Meters(5), 0));
        sim.CommandUnitMove(ordered.EntityId, new SimVector2(-500, 0));
        var before = new[] { tooFar, commander, rover }.Select(unit => unit.Position).ToArray();
        TickFor(sim, 1.0f);
        Assert(tooFar.Position == before[0], "nobody helps a friend he cannot see");
        Assert(commander.Position == before[1], "the Commander does not run into someone else's fight");
        Assert(rover.Position == before[2], "a Rover without a gun does not help");
        Assert(ordered.Position.X < shot.X - Meters(5) - 10, "a move order comes before helping");
    }

    private static void ValidateShotBuildingGetsHelp(SmokeTestContext context)
    {
        var sim = Field(context);
        var pylon = sim.AddStartingBuilding(ContentIds.Buildings.Pylon, new SimVector2(-100, 0));
        var post = new SimVector2(-100 - Meters(5), 0);
        var helper = sim.AddUnit(ContentIds.Units.Rifleman, Player, post);
        var tower = sim.AddStartingBuilding(ContentIds.Buildings.RocketTower, new SimVector2(-100 + Meters(6), 0), Enemy);
        sim.AddStartingBuilding(ContentIds.Buildings.PowerPlant, tower.Position + new SimVector2(100, 0), Enemy);
        while (pylon.Health == pylon.Definition.Health && sim.ElapsedSeconds < 10) sim.Step();
        Assert(pylon.Health < pylon.Definition.Health && helper.Health == helper.Definition.Health, "setup: only the Pylon is shot");
        TickFor(sim, 1.0f);
        Assert(helper.Position.X > post.X + 5, "an idle Rifleman goes after whoever shoots a building in his view");

        // The enemy's own rules decide who helps on its side.
        sim = Field(context);
        var grunt = sim.AddUnit(ContentIds.Units.Grunt, Enemy, new SimVector2(-100, 0));
        var bystander = sim.AddUnit(ContentIds.Units.Guardian, Enemy, new SimVector2(-100 + Meters(4), Meters(3)));
        var cadet = sim.AddUnit(ContentIds.Units.Cadet, Enemy, EnemyAiMarkers.FirstLanding.HubPosition + new SimVector2(0, 160));
        sim.AddUnit(ContentIds.Units.Rifleman, Player, new SimVector2(-100 - Meters(6) + 1, 0));
        var stood = bystander.Position;
        TickFor(sim, 1.0f);
        Assert(grunt.Health < grunt.Definition.Health && !cadet.IsDestroyed && bystander.Position == stood, "the call goes out to the player's troops only");
    }

    // A closed ring of Pylons. Nobody gets in.
    private static SimVector2 Ring(RtsSimulation sim, float radius)
    {
        var center = new SimVector2(-200, 0);
        for (var index = 0; index < 36; index++)
        {
            var (sin, cos) = MathF.SinCos(index * MathF.PI / 18);
            sim.AddStartingBuilding(ContentIds.Buildings.Pylon, center + new SimVector2(cos, sin) * radius, Enemy);
        }

        return center;
    }

    private static void ValidateNobodyWalksToAShooterHeCannotHit(SmokeTestContext context)
    {
        // A tank inside shells a Grunt outside. It outranges everybody, so walking up to the ring is certain death.
        foreach (var helperId in new[] { ContentIds.Units.Guardian, ContentIds.Units.Rifleman, ContentIds.Units.Cadet })
        {
            var sim = new RtsSimulation(context.Catalog, 1000, [], 0); // No Hub, or the tank drives home until the ring stops it.
            var center = Ring(sim, 160);
            var victim = sim.AddUnit(ContentIds.Units.Grunt, Player, center + new SimVector2(-185, 0));
            var post = center + new SimVector2(-285, 0);
            var helper = sim.AddUnit(helperId, Player, post);
            sim.AddUnit(ContentIds.Units.Tank, Enemy, center);
            Assert(!sim.IsReachableForFaction(Player, post, center), "setup: nobody can walk to the tank");
            for (var step = 0; step < 20 * 20 && sim.Step(); step++)
            {
                Assert(!helper.IsDestroyed && helper.Position.DistanceTo(post) < Meters(1), $"a {helperId} who cannot get a shot at the tank stays at his post");
            }

            Assert(victim.Health < victim.Definition.Health, "setup: the Grunt is shot");
        }

        // The shooter was in the open, and gets behind the ring while the helper is on his way.
        {
            var sim = Field(context);
            var center = Ring(sim, 200);
            var scout = sim.AddUnit(ContentIds.Units.Grunt, Player, center);
            sim.Step();
            scout.ApplyDamage(9999, "debug");
            var post = center + new SimVector2(-380, 0);
            var shooter = sim.AddUnit(ContentIds.Units.Rifleman, Enemy, center + new SimVector2(-240, 0));
            sim.AddUnit(ContentIds.Units.Grunt, Player, center + new SimVector2(-330, 0));
            var helper = sim.AddUnit(ContentIds.Units.Guardian, Player, post);
            while (helper.Reaction != UnitReaction.Fight && sim.ElapsedSeconds < 5) sim.Step();
            Assert(helper.Reaction == UnitReaction.Fight, "setup: the Guardian goes to help");
            shooter.Position = center;
            sim.Step();
            Assert(sim.IsVisibleToFaction(Player, center) && !sim.IsReachableForFaction(Player, post, center), "setup: he can be seen but not reached");
            for (var step = 0; step < 20 * 15 && sim.Step(); step++) shooter.Position = center;
            Assert(!shooter.IsDestroyed && helper.Reaction == UnitReaction.None && helper.Position.DistanceTo(post) < Meters(1.6f),
                $"a helper who cannot get any closer goes back to his post ({helper.Reaction}, {helper.Position.DistanceTo(post) / 24:0.0} m off)");
        }
    }
    private static void ValidateRepairOrderBeatsFlight(SmokeTestContext context)
    {
        var sim = Field(context);
        var plant = sim.AddStartingBuilding(ContentIds.Buildings.PowerPlant, new SimVector2(-100, 120));
        plant.ApplyDamage(200, "explosive");
        var grunt = sim.AddUnit(ContentIds.Units.Grunt, Player, new SimVector2(-100, 0));
        grunt.ApplyDamage(35, "debug");
        var raider = sim.AddUnit(ContentIds.Units.Rifleman, Enemy, new SimVector2(-100 + Meters(6) - 1, 0));
        while (grunt.Reaction != UnitReaction.Flee && sim.ElapsedSeconds < 5) sim.Step();
        Assert(grunt.Reaction == UnitReaction.Flee, "setup: the Grunt runs");
        raider.ApplyDamage(9999, "debug");
        Assert(sim.CommandUnitRepairBuilding(grunt.EntityId, plant.EntityId).Success && grunt.Reaction == UnitReaction.None, "a repair order ends the running");
        var from = grunt.Position.DistanceTo(plant.Position);
        var health = plant.Health;
        TickFor(sim, 1.5f);
        Assert(grunt.Position.DistanceTo(plant.Position) < from - 10, "he goes straight to work");
        TickFor(sim, 10);
        Assert(plant.Health > health, "and repairs it");

        // The last hit landed just before the order, and the shooter is still there. That hit is not a reason to run again.
        sim = Field(context);
        plant = sim.AddStartingBuilding(ContentIds.Buildings.PowerPlant, new SimVector2(-100, 200));
        plant.ApplyDamage(200, "explosive");
        grunt = sim.AddUnit(ContentIds.Units.Grunt, Player, new SimVector2(-100, 0));
        grunt.ApplyDamage(25, "debug");
        var friend = sim.AddUnit(ContentIds.Units.Rifleman, Player, new SimVector2(-100 - Meters(5), 0));
        raider = sim.AddUnit(ContentIds.Units.Cadet, Enemy, new SimVector2(-100 + Meters(3), 0));
        while (!grunt.WasShot && sim.ElapsedSeconds < 5) sim.Step();
        Assert(grunt.WasShot && !grunt.IsDestroyed && !raider.IsDestroyed, "setup: a hit he has not answered yet");
        grunt.ApplyDamage(MathF.Max(0, grunt.Health - 12), "debug");
        Assert(friend.Reaction == UnitReaction.None, "setup: his friend has not heard yet");
        Assert(sim.CommandUnitRepairBuilding(grunt.EntityId, plant.EntityId).Success, "setup: the order is accepted");
        Assert(friend.Reaction == UnitReaction.Fight, "his friend still goes after the shooter");
        raider.Position = new SimVector2(2000, 2000); // No second shot.
        sim.Step();
        Assert(grunt.Reaction == UnitReaction.None && grunt.RepairTargetBuildingEntityId == plant.EntityId, $"a hit from before the order does not cancel it ({grunt.Reaction})");
    }
}