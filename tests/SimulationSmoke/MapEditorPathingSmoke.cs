using Stratezone.Simulation;
using Stratezone.Simulation.Content;
using Stratezone.Simulation.Tools;
using static SmokeTestSupport;

internal static class MapEditorPathingSmoke
{
    private const string Player = ContentIds.Factions.PlayerExpedition;

    public static void Run(SmokeTestContext context)
    {
        var catalog = context.Catalog;
        var mission = context.FirstLandingMission;
        var source = catalog.GetMap(mission.MapId);
        var session = new MapEditorSession();
        session.Load(mission, source);
        MapEditorPathing Draft() => session.BuildPathingPreview(catalog, Player)
            ?? throw new InvalidOperationException("The edited map must be valid for a route test.");

        // Use the player side of the starting wall, then verify its owner's path.
        var from = new SimVector2(494, 30);
        var to = new SimVector2(617, 30);
        var enemy = session.BuildPathingPreview(catalog, ContentIds.Factions.PrivateMilitary)!;
        Assert(Draft().Probe(from, to)[0].Status == RouteStatus.Disconnected &&
            enemy.Probe(from, to)[0].Status == RouteStatus.Direct, "the preview respects wall ownership");
        Assert(session.SelectAt(new(650, 78)), "select the enemy forward Pylon");
        session.MoveSelectedTo(new(1100, 455));
        Assert(Draft().Probe(from, to)[0].Status == RouteStatus.Direct, "an edited power link changes starting wall clearance");
        session.Undo();

        // Isolate the synthetic openings from the authored southern outcrops.
        source = source with { TerrainRegions = [] };
        session.Load(mission, source);
        // All four paths cross the same two x coordinates, well south of the starting bases.
        // Center on a cell, then widen just the south side of the gap.
        var a = new SimVector2(-220, 404);
        var b = new SimVector2(220, 404);
        session.AddRegion("rect", new(0, 280), new(96, 204), 0);
        session.AddRegion("rect", new(0, 528), new(96, 204), 0);
        VerifyGap(MapAccess.Infantry, RouteStatus.Detour, RouteStatus.Detour);
        session.MoveSelectedTo(new(0, 560));
        a = a with { Y = 420 };
        b = b with { Y = 420 };
        VerifyGap(MapAccess.Infantry | MapAccess.Rover, RouteStatus.Direct, RouteStatus.Detour);
        session.MoveSelectedTo(new(0, 576));
        a = a with { Y = 428 };
        b = b with { Y = 428 };
        VerifyGap(MapAccess.All, RouteStatus.Direct, RouteStatus.Direct);
        session.Undo();
        session.Undo();
        a = a with { Y = 404 };
        b = b with { Y = 404 };
        VerifyGap(MapAccess.Infantry, RouteStatus.Detour, RouteStatus.Detour);

        var middle = new SimVector2(0, 404);
        session.AddRegion("circle", middle, default, 22);
        Assert(Draft().Probe(a, middle).All(route => route.Status == RouteStatus.EndBlocked),
            "a movement fallback to the edge cannot pass an exact endpoint check");
        Assert(Draft().Probe(middle, b).All(route => route.Status == RouteStatus.StartBlocked),
            "escape from an obstructed start cannot pass a route test");
        var foundation = BuildingFootprint.Place(catalog.GetBuilding(ContentIds.Buildings.Pylon).Footprint, middle);
        session.SetSelectedRegionType("rough_ground");
        Assert(session.ApplyToMap(source).BlocksBuildingAt(foundation) &&
            Draft().Probe(a, b)[0].Status == RouteStatus.Direct, "rough ground allows movement but rejects foundations");
        session.SetSelectedRegionType("visual_lane");
        Assert(!session.ApplyToMap(source).BlocksBuildingAt(foundation) &&
            Draft().Probe(a, b)[0].Status == RouteStatus.Direct, "a lane changes neither construction nor navigation");
        session.SetSelectedRegionType("water");
        Assert(session.ApplyToMap(source).BlocksBuildingAt(foundation) &&
            Draft().Probe(a, b)[0].Status == RouteStatus.Detour, "water blocks both uses");
        session.AddRegion("rect", new(0, 0), new(30, 1600), 0);
        Assert(Draft().Probe(a, b).All(route => route.Status == RouteStatus.Disconnected && route.Waypoints.Count == 0),
            "a complete barrier reports disconnection even when a substitute endpoint is nearby");
        session.SelectAt(new(650, 78));
        session.DeleteSelected();
        Assert(session.BuildPathingPreview(catalog, Player) == null, "invalid edits do not display stale or invented paths");

        session.Load(context.WellsAtTheRidgeMission, context.WellsAtTheRidgeMap);
        var bridge = session.Objects.First();
        var crossing = bridge.Center;
        var landing = crossing + new SimVector2(35, 0);
        Assert(Draft().Probe(crossing, landing)[0].Status == RouteStatus.Direct, "intact deck subtracts water cells");
        session.SelectObject(bridge.Id);
        session.MoveSelectedTo(new(0, 1000));
        Assert(Draft().Probe(crossing, landing)[0].Status == RouteStatus.StartBlocked, "moving the deck exposes the water");

        void VerifyGap(MapAccess expected, RouteStatus rover, RouteStatus tank)
        {
            var preview = Draft();
            var access = preview.Spans.Where(s => s.Corner.X <= 4 && s.Corner.X + s.Width > 4 &&
                s.Corner.Y <= a.Y && s.Corner.Y + s.Height > a.Y).Select(s => s.Access).DefaultIfEmpty(MapAccess.All).Single();
            Assert(access == expected, $"clearance spans show {expected} through the gap, got {access}");
            var paths = preview.Probe(a, b);
            Assert(paths.Select(r => r.Status).SequenceEqual([RouteStatus.Direct, rover, tank, tank]),
                $"the gap admits {expected} directly, got {string.Join(", ", paths.Select(p => p.Status))}");
            Assert(preview.Probe(b, a).Select(r => r.Status).SequenceEqual([RouteStatus.Direct, rover, tank, tank]),
                "return traffic agrees with the outward test");
            var units = new[] { ContentIds.Units.Rifleman, ContentIds.Units.Rover, ContentIds.Units.MediumTank, ContentIds.Units.Tank };
            var live = MissionRuntimeFactory.Create(catalog, mission, session.ApplyToMap(source)).Simulation;
            for (var i = 0; i < units.Length; i++)
            {
                var unit = live.AddUnit(units[i], Player, a);
                live.CommandUnitMove(unit.EntityId, b);
                Assert(!unit.IsPathBlocked && paths[i].Waypoints.SequenceEqual(unit.PathWaypoints),
                    $"{units[i]} follows the same waypoints after the edited map is loaded");
            }
        }
    }
}
