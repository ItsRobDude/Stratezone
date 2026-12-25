# 3D Presentation Overhaul Plan

Status: **accepted; all blocking decisions locked** (2026-09-30).

Rob has decided to move presentation to 3D, with custom characters and real animation. The work is split into three tracks:
- **Track A:** fix building footprints and pathfinding. This is needed regardless of 3D.
- **Track B:** overhaul controls and hotkeys to real-RTS conventions.
- **Track C:** the 3D presentation itself.
- **Track D:** playable elevation (smooth hills that scale weapon range and sight), debuting in Level 2.

The pivot-rule docs pass is done (2026-09-30): `AGENTS.md`, `README.md`, `docs/technical-architecture.md`, `docs/scaffold-plan.md`, and the related lines in the other docs now describe the 3D direction.

What the assets should look like, and how armored characters are rigged and animated, lives in `docs/3d-art-direction.md`. The existing sprites are the design bible.

## Locked Decisions (Rob, 2026-09-30)

- **3D presentation** with real animation. The simulation stays 2D and Godot-free.
- **Camera:** fixed 45° pitch, **orthographic** projection, **free rotation** on middle-mouse drag, `Home` resets to north, wheel zooms.
- **Hardware:** the Steam Deck is the weakest target and sets the performance floor. The desktops (Radeon RX 6900-class, RTX 5090) are not a constraint.
- **Characters are built in full by us.** No stock characters ship. Only *some* animations come from Mixamo. Custom animations are expected for anything Mixamo lacks.
- **Hotkeys get a full overhaul** modeled on real RTS conventions. The current bindings are not preserved.
- **Building footprint and pathing problems are fixed as their own workstream.** Buildings look roughly the right size today; the invisible blocking shapes are the problem.
- **Footprints follow each building's real shape plus a small buffer.** They are not generic circles or squares: an L-shaped building blocks an L, and a round silo blocks a circle.
- **Buildings are physical objects made of walls and a roof.** They block movement exactly where they stand. Players (and the enemy) can wall off routes with buildings, or trap themselves with a bad layout. There is no guaranteed walking lane. The old rule, "spacing buffer to prevent over-cramming", is retired.
- **Grid hotkeys.** Command-bar keys match button positions (`Q W E R T` / `A S D F G` / `Z X C V B`), like the StarCraft II and Age of Empires IV grid presets.
- **New unit commands:** Stop, Hold Position, Attack-move, and Shift-queued orders.
  - Rally points are not wanted for now.
  - Patrol may come later.
- **Playable elevation: smooth hills** (Company of Heroes / Total Annihilation style), not discrete cliff levels. See Track D.
  - Units walk anywhere that isn't too steep.
  - **Height difference scales weapon range both ways.**
    - Shooting downhill reaches farther and shooting uphill reaches shorter, scaled by the height difference.
    - Past a big climb, targets above can't be hit until the shooter is almost on top of them.
  - **Height difference scales sight (exploration) the same way.**
    - Ridges reveal farther.
    - Looking uphill reveals less, so plateau tops stay unexplored, and enemies up there stay hidden, until scouted.
  - There is no uphill damage penalty; range carries the rule.
  - **Hill crests blocking shots (line-of-fire cover) is deferred** as a possible upgrade if Level 2 playtests ask for it.
  - **Debuts in Level 2** (Wells at the Ridge).

## Open Decisions

Values to tune during implementation:
- footprint buffer size
- unit `collision_radius`
- zoom range
- hero scale
- elevation numbers (maximum walkable slope, range/sight scaling, hard-block height; starting proposals in Track D)

Deferred on purpose (possible upgrade after Level 2 playtests):
- **Crest cover:** hill crests blocking shots between shooter and target.
  - It is cheap to compute at our short ranges (a few height-grid samples per shot).
  - The real cost is unit behavior: repositioning until a clear shot exists. It also needs a player-facing "no line of fire" cue.

## Goal

The game presents the same simulation as:
- animated custom infantry
- rigid-part vehicles
- modular 3D buildings
- terrain generated from map data

It uses an orthographic 45° camera that rotates freely, stays readable, and holds frame rate on the Steam Deck with a full battle on screen.

The durable rule does not change: *RimWorld for colony stakes, Dominion/C&C-style RTS for battlefield control.*

## What Stays The Same

- **The simulation rules don't change for 3D.** Nothing under `game/scripts/simulation/` references Godot. It works on a flat plane (`SimVector2`, pixels, +Y = south). Track A changes sim pathing and placement because they're broken, not because of 3D.
- **Terrain art never becomes gameplay truth.** The 3D terrain is generated *from* map data.
- **The HUD stays a `CanvasLayer` Control tree** over the 3D viewport.
- **The F5 map editor stays a 2D top-down data tool**, with a "preview in 3D" toggle later.

## Current State (facts the plan is built on)

- **Scene:** `Main` is a Node2D with `WorldRoot` (Node2D) and `UiRoot` (CanvasLayer). Views are layered by ZIndex.
- **Camera:** Camera2D with WASD/arrow pan and wheel zoom 0.55–1.8. No rotation.
  - Zoom 1 shows 1280×720 of ground on every screen. A bigger screen draws the same ground bigger (`MissionUnitLayer.ScreenFactor`), and never shows more of it. A screen with another shape than 16:9 fills up with a little extra ground instead of black bars: 80 units more in height on the Steam Deck, a third more in width on an ultrawide.
  - The interface picks its size from the screen's resolution and the Windows scaling, and all its writing grows with it. F9/F10 change it, F11 picks a size for televisions, F8 resets it. It never gets bigger than what fits the window.
- **Mission view.** Both missions render the five infantry types, Rover, Medium Tank and Heavy Tank through [MissionUnitLayer](../game/scripts/presentation/world3d/MissionUnitLayer.cs). One transparent orthographic viewport tilted at 45° handles units, buildings, shadows and depth. Camera2D scales ground Y by sin(45°). A model metre spans 24 world pixels along either ground axis before projection. Text and sprite art compensate for the tilt. The editor uses a top-down map and directional sprites.
- **Buildings.** The Hub, Barracks, Power Plant, Pylon, Extractor, Defense Tower, Gun Tower and Rocket Tower share this pass. Other buildings and missing GLBs use the existing sprite fallback. The simulation determines visibility before instantiation. Known roofs draw over fog at the edge of explored ground. The map shows the wall line, and a beam connects powered tower models for each live wall. Cables join the tops of linked Pylons and Power Plants. Both stay drawn when one end is off screen.
- **Wells.** The simulation snaps the preview and final Extractor to the well center and checks the centered footprint. The map owns the pit and ground beneath the open bore. First Landing keeps the seam visible through the bore and after demolition. The ore turns grey when depleted. The remaining amount appears in the Extractor label.
- **Map.** The ground is drawn beneath the fog in a separate viewport that redraws for camera changes, new ground scuffs or depleted wells ([MissionTerrain](../game/scripts/presentation/world3d/MissionTerrain.cs)). First Landing keeps its own flat meadow. Every other map with water, roads or hills in its data gets its ground from that data ([MissionLand](../game/scripts/presentation/world3d/MissionLand.cs)): the land, the water, tire tracks, and rock walls wherever it is too steep to walk. The editor and missing art use the 2D regions.
- **Height on screen.** At 45° ground one meter up is drawn one meter further north. [GroundLift](../game/scripts/presentation/world3d/GroundLift.cs) turns a place on the map into a place on the picture and back. Units, buildings, rings, order lines, fog and clicks all go through it.
- **Fog:** 64 px cells.
- **Picking:** Canvas clicks cover the projected unit body and its ground anchor. Box selection accepts either point.
- **Scale:** 1 content unit = 24 px.
  - Level 1 is about 141×64 units.
  - Level 2 is about 142×92 units.
- **Renderer:** Godot 4.7 .NET, Forward+.

### Reviewing mission models

The [lineup](../game/scenes/studies/MissionUnitLineup.tscn) draws both factions with the same models, lighting, scale and pose code as the missions. Its grass is a review backdrop. The scene has no AI or training rules. Use **1** and **2** for each faction, **Home** for both, middle drag to pan and the wheel to zoom. Hover over a unit for its label.

With the RTS GLBs present through Git LFS, run from the repository root in PowerShell.

```powershell
dotnet build game/Stratezone.csproj
pwsh -NoProfile -File tools/godot.ps1 -Import
pwsh -NoProfile -File tools/godot.ps1 -Check -Script res://../tools/verify_mission_units.gd
pwsh -NoProfile -File tools/godot.ps1 -Check -Script res://../tools/verify_rifleman_action.gd
pwsh -NoProfile -File tools/godot.ps1 -Check -Script res://../tools/verify_mission_buildings.gd
pwsh -NoProfile -File tools/godot.ps1 -Check -Script res://../tools/verify_hits.gd
pwsh -NoProfile -File tools/godot.ps1 -Check -Script res://../tools/verify_tank_shells.gd
pwsh -NoProfile -File tools/godot.ps1 -Check -Script res://../tools/verify_cover.gd
& .\tools\godot.ps1 -GodotArgs @('res://scenes/studies/MissionUnitLineup.tscn','--resolution','1600x900')
```

The [Cadet, Guardian and Rifleman](../art/units/infantry_rts/README.md#cadet-and-guardian-actions) have authored running, raising, aiming and firing clips shared across teams. The Cadet carries his compact weapon low, then extends both arms. The Guardian braces his energy cannon at the hip. The Rifleman shoulders his bullpup. The simulation owns hit timing and damage. A short presentation windup prepares the first shot, then the soldier stays in position between shots. Flash and tracer start at the animated barrel. The [Commander](../art/units/infantry_rts/README.md#commander-and-grunt-actions) runs with his pistol low and fires one-handed.

The [cover study](../game/scenes/studies/CoverStudy.tscn) is First Landing with a row of small rocks and six raiders, playable by hand. **F2** starts it over. No mission has rocks that small yet.

The Grunt runs with a cable-fed welder. He turns toward the nearest wall or bridge edge and works while repairs restore health. Placement is instantaneous, so a stationary Grunt makes one short pass after a successful build. Running, including flight, takes priority. Both roles use distance-driven run clips.

Vehicle movement drives wheels, steering and tracks, with a scanning radar on the Rover and independent turret and barrel motion on tanks. Every infantry role falls from the killing shot, leaves a body for about six seconds and a bloodstain for the rest of the mission. Tanks keep a steady hull: it follows the way of the last meter, backs up for trips under 5 m and turns round for longer ones. The turret already looks at the target on the way there. A tank shot is a large muzzle flash, a glowing shell with a smoke trail and a blast with smoke over it. The simulation hurts everyone when the gun fires, and whatever dies of it, a bridge included, falls when the shell arrives, up to about a third of a second later. A shell from a gun in the black fog is only drawn from the edge of the fog on. The ring on the ground shows the real blast radius. Shots and shells end on the model they hit, a building's walls included when that shot destroys it. After a mission ends, the last shots and hits fade out and nobody goes on working. A crushed clip, terrain height, camera rotation and Deck frame times remain open. This is an intermediate step toward P1.

## Track A: Footprints And Pathfinding

### Original diagnosis

This records the problems that motivated Track A; code line references are historical. The implemented baselines below distinguish completed fixes from remaining work.

**1. New troops spawn inside the Colony Hub and walk through buildings.**
- Units spawn at `hub.Position + (70 + 34 × row, …)` px (`RtsSimulation.Production.cs:299-307`).
- The Hub footprint radius is 96 px, so the first six spawns are *inside* it.
- Pathfinding then ignores every building within footprint + clearance of a unit's start point **for the entire path** (`PathfindingSystem.cs:205-209, 304`). So fresh troops, Grunts repairing, and defenders parked next to buildings path straight through them.

**2. Blocking shapes don't match the buildings, so visible gaps aren't real gaps.**
- Every building blocks a circle (`FootprintWorldRadius` + 18 px clearance), whatever its shape.
- Placement spacing uses a different, larger circle (footprint + buffer on both buildings, `RtsSimulation.cs:193`).
- Pathing runs on a coarse 32 px grid.
- Result: two Barracks at minimum spacing *look* like they have a gap, but only a 12 px band is left open. That is narrower than one grid cell, so the grid sees a solid wall.
- The reverse also happens: a box-shaped building's corners stick out past its circle, and units walk through them.

**3. Staircase paths.**
- The 8-direction grid path is "smoothed" only by removing collinear points (`PathfindingSystem.cs:124-149`), so units zigzag across open ground.

**4. Units stack and ghost through each other.**
- Movement is a straight line between waypoints, with no unit-to-unit separation (`RtsSimulation.Movement.cs:101-104`).

**5. Pathing cost explodes with troop count.**
- Every `FindPath` builds a fresh grid and tests each cell against every building, wall, and region with LINQ (`PathfindingSystem.cs:291-306`).
- An unreachable target tries up to about 168 fallback cells, each a full A* search (`:23-31, 226-260`).
- A blocked unit re-requests a path every tick (`RtsSimulation.Movement.cs:136-139`).
- Chasers repath every 32 px of target movement.

**6. What you see is not what blocks.**
- The 2D sprite extends above the collision circle.
- The placement ghost is a square (`PlacementGhost.cs`).
- The building click area merges sprite bounds with the footprint (`GreyboxBuilding.cs:255-273`).

**7. Fixed-step timing is implemented (A0 baseline).**
- Gameplay previously ran once per rendered frame. It now runs at 20 Hz with interpolated rendering and queued player commands.
- The baseline passes controlled 30/40/60/120/144/240 FPS schedules. Final tick-rate selection, physical high-refresh feel checks, and comparisons between simulation rates on the Deck remain open.

**8. Every unit plans its own path, even when a whole group gets one order.**
- A 20-unit move order runs 20 independent searches toward 20 formation spots, with 20 repaths when things change.
- The classic RTS answer is one search per group, with members following offsets. Company of Heroes and Dawn of War pathfind per squad; Supreme Commander 2 used shared flow fields.

### Fix plan

The rule this track delivers: **buildings block exactly where their walls are.** If a soldier visibly fits through a gap, it walks through. If the gap is too tight, it's a wall, and that's the player's layout choice.

- **A0. Fixed-rate simulation with smooth rendering — implemented baseline.**
  - The sim owns `StepsPerSecond = 20` and `TickSeconds = 0.05`; rendering remains independent. Rate selection is provisional pending responsiveness/performance comparison at 20/30/60 Hz.
  - `Step()` executes a whole step; `Advance(seconds)` carries fractional time for tests. Integer step count owns elapsed time, with double-precision accumulation.
  - Player commands enter a typed FIFO queue and validate/execute at the next step. Receipts update UI messages after execution; setup and AI retain immediate helpers.
  - `Main` uses `FixedStepClock`, runs at most four steps per frame, logs/discards excess whole wall-time steps after severe hitches, and keeps the remainder. Simulation time is never fast-forwarded past gameplay.
  - Views copy each step's pose and interpolate position/shortest-arc facing per rendered frame. Sprite orientation still has eight directions. Camera, animation, selection, and culling continue at render frequency. Picking follows the visible unit position.
  - New entities, mission reloads, editor transitions, and terminal states reset or settle interpolation without stale commands. Alerts are consumed for each step, including catch-up.
  - Movement carries unused distance through waypoint transitions instead of wasting a step at every corner. This does not implement A1/A2 pathfinding changes.
  - Tests now use `Advance`; the depletion fixture starts near depletion rather than simulating an unnecessary 1,000 seconds. `FixedStepSmoke.cs` checks identical commands on identical ticks across frame schedules, resource revalidation, lifecycle, interpolation, and movement budgets.
  - `tools/verify_fixed_step_presentation.gd` exercises the real 2D adapter at 30/40/60/120/144/240 FPS schedules and through both mission scenes. Hardware playtesting and Deck profiling remain required before rate finalization.
  - Exact loop ownership and hitch policy are documented in `docs/technical-architecture.md`, "Game Loop Direction".
- **A1. Shape-accurate footprints.**
  - Each building's footprint is its real ground outline: one or more convex polygons, plus circles for round parts such as silos and tower bases. Coordinates are content units relative to the building origin, with fixed orientation.
  - It lives in `buildings.json`, so content data stays the sim's source of truth.
  - A small uniform placement buffer (proposed 0.25 content units, about 6 px) keeps models from touching or clipping. It is not a spacing rule.
  - **Sources:**
    - Until 3D models exist, outlines are hand-authored to match the current building art.
    - The current models use measured foundation outlines authored in content. The Hub and field building art checks compare imported ground geometry to these outlines. Automatic export of simplified convex parts remains future work.
  - **Everything uses the same shape:**
    - placement overlap
    - pathing
    - the placement ghost
    - click-picking
    - **weapon and repair range to buildings, measured to the nearest point on the outline.**
  - This closes the open footprint/buffer item in `docs/product-roadmap.md`.
  - **Implemented baseline (2026-10-11).**
    - `footprint` parts (`rect`, `circle`, `polygon`) replace `footprint_radius` in `buildings.json`. `placement_buffer` is 0.25 for every building. Schema and validation are in `docs/content-data-spec.md`.
    - **Current outlines** use measured foundations where models exist and sprite estimates elsewhere.
      - Hub: 8.39 × 7.81 m, clipped corners, excluding the south ramp
      - Barracks: 4 × 5.5, long axis north–south
      - Vehicle Bay: 5.75 × 4.5
      - Power Plant: 3.5 × 3.25
      - Pylon: 1.25 × 1.25
      - Extractor: an octagon 5 across
      - Defense, Gun, and Rocket Towers: one shared 2.5 × 2.5 square
      - Med Hall: 4.75 × 5.25
      - Logistics Pad: 4.75 × 4.5
      - Artillery Battery: a radius-2 circle, until it has art
    - `BuildingFootprint` and `ConvexShape` own the geometry. The old circle uses are gone: placement, pathing blockers, power reach, resource wells, add-on adjacency (a gap of at most 1.5 units), energy-wall placement, attack and repair range and approach, tower reach, splash damage, and building sight.
    - Placement shows the blocking outline and buffer under a translucent model. Ground picking uses the footprint. A cached projected silhouette adds wall and roof clicks, excluding the low ramp. A fallback sprite stands on the south edge and accepts clicks in its drawn rectangle.
    - **Pathing cannot always bring a unit right up to a wall.**
      - `PathfindingSystem.MaxApproachGap(radius)` is the unit's radius plus one cell diagonal: the farthest a unit sent toward a wall may stop.
      - Grunts repair from a point just inside `max(1.5 units, MaxApproachGap)` of the nearest wall. With A2's 8 px grid, that is 1.5 units again. A Grunt that ends its path still out of reach drops the order.
      - A retreating enemy stands down within one unit of its Hub's outline, or where its path toward the Hub ends.
    - Units headed for a blocked point no longer repath every tick: `NeedsNewPath` compares against the requested target, not the substituted fallback.
    - **A8's placement guard is pulled forward,** because A1 removed the old spacing that left walkways between buildings. The AI skips a candidate placement that would cut its production route to the internal AI rally point. A3 now checks the authored exit. Unreachable-target attack handling remains A8.
    - **Still open:**
      - The Barracks-upgrade Grunt range still measures from building centers.
    - **Coverage:**
      - `tests/SimulationSmoke/FootprintSmoke.cs`
      - `tests/Tooling/test_validate_content_footprints.py`
      - the sprite-anchor and sprite-picking checks in `tools/verify_fixed_step_presentation.gd`
- **A2. "Fits if it looks like it fits".**
  - **Cached obstacle grid:** building shapes, terrain blockers, energy walls, and broken bridges are drawn into a cached 8 px grid (1/3 content unit).
  - **Clearance field:** from that grid, compute a distance-to-nearest-obstacle field. A cell is passable for a unit when that distance is at least the unit's radius. Visible gaps and real gaps then agree to within about 4 px.
  - **Per-unit radius:** units get a `collision_radius` in content data. Ground travel radii follow body and hull widths.
    - infantry 0.60
    - Rover 1.30
    - Medium Tank 1.51 and Heavy Tank 1.80
  - So a gap that lets a Rifleman through can still stop a tank.
  - The grid and field update locally when a building, wall, or bridge changes (a revision counter, like the power dirty flag), not on every path request.
  - **Navmesh fallback:** if the grid proves too slow or imprecise with many building shapes, the fallback is a navigation mesh, for example DotRecast (a pure C#, zlib-licensed library). That is a new dependency and needs approval first.
  - **Implemented baseline (2026-10-11),** together with the parts of A3, A4, and A5 an 8 px grid needs.
    - **Without them, A2 alone would regress:** the 6-ring blocked-destination fallback becomes about 600 searches, and grid paths zigzag.
    - **`NavigationGrid`** caches three things over the playable bounds:
      - a terrain clearance layer: every cell intersecting a blocking region is rasterized, including regions smaller than a cell. An intact bridge removes a blocker only when it covers the whole cell. The exact Euclidean distance transform then measures distance to blocked centers, minus half a cell.
      - a building clearance layer: exact distance from each cell center to each footprint, up to 64 px
      - per-owner energy-wall masks: hard 28 px bands that block every other faction, as before
    - **Rebuilds:**
      - Each layer rebuilds only when its inputs change: live building footprints, wall anchors and owners, or bridge integrity.
      - Re-stamping every building is cheap, so "local" updates are whole-layer re-stamps for now.
    - **`collision_radius`:** infantry 0.6, Rover 1.30, Medium Tank 1.51 and Heavy Tank 1.80. A cell is passable when its clearance is at least the unit's radius. A cell-aligned gap needs about twice the radius plus one 8 px cell.
    - **A4:**
      - Connected-region labels per (radius, faction) answer reachability without A*. Repeated point queries are cached until obstacles change. A free destination must belong to the start's component; a building target may be reached at its outline. A movement fallback is not proof that the requested point is reachable.
      - AI placement candidates use a temporary read-only footprint overlay and a goal-directed connectivity search with reused scratch buffers. They do not copy the grid, relabel the entire map, or construct an A* path.
      - A blocked or unreachable destination resolves to the nearest reachable cell within 32 square navigation rings (256 px along either grid axis) and costs one A* search.
    - **A5:** grid corners are dropped wherever the unit has line of sight. Supercover traversal checks every crossed cell and both orthogonal cells at diagonal crossings; segment sweeps enforce the full unit radius around footprints and the hard hostile-wall band. A* and component labels use the same swept edge checks. Open-ground moves are one straight segment.
    - **A3 (part):** the whole-path start exemption is gone. A unit standing in blocked space walks to its nearest passable cell with a legal escape segment. It may leave blockers already intersecting it, but cannot tunnel through another building, terrain region, or hostile wall. Authored production exits follow in the A3 baseline below.
    - **Approaches:** building repair aims just inside range of the nearest wall, and attacks go to the nearest wall. Bridge repair chooses a reachable point within repair range of the bridge's geometry, including the other bank when the nearest bank is sealed, and drops the order when no work point is reachable. A collapsed bridge's center is open water.
    - **Cost after the collision/reachability fixes:** 100 cross-map Level 2 paths take about 0.23 s in a desktop Release build, against about 0.79 s for the old 32 px pathfinder on the same workload. Twenty warmed AI candidate checks allocate about 39 KB rather than 65.9 MB. Group pathing (A6b) and request budgets (A7) remain the planned answer for crowds. Steam Deck profiling is still required.
    - Smoke coverage is `tests/SimulationSmoke/NavigationSmoke.cs` and `NavigationRegressionSmoke.cs`: gap admission by unit size, a sealed ring, straight open-ground paths, rebuild caching, terrain clearance accuracy, escape and segment collision checks, thin terrain, strict reachability, bridge work points, candidate allocations, and the crowd timing guard.
- **A3. Spawn from the door.**
  - Spawning buildings (the Colony Hub) get an authored `exit_point` just outside their footprint. Units spawn there and step clear of the door.
  - If a bad layout walls the exit, units spawn at the nearest free cell. If that's inside a walled pocket, they're stuck until the player opens it. That is intended.
  - The whole-path "ignore buildings near my start" exemption is removed. A unit that starts inside blocked space paths out from its nearest free cell.
  - **Implemented baseline (2026-10-12).**
    - The Hub uses `exit_point` at `(0, 5.6)`, at the south ramp toe with 1.68 m of clearance from the front wall. Both factions use the same orientation.
    - Production uses that point for infantry. Long vehicles start farther out to clear the wall with the rear of their hull. A blocked spawn uses the nearest safe cell within 32 square navigation rings (256 px along either grid axis) with a legal escape segment from the exit. At a map edge, it searches inward from the boundary. A spawn never crosses another obstacle to escape a sealed pocket.
    - A completed, paid order with no safe spawn stays at the front of its producer's queue. It retries when the navigation revision changes, or every quarter second for a crowd. It announces completion only when its unit appears.
    - Each departure reserves a separate stop on a clear short segment. Both sides check live units and departing traffic, including the longer deployment radius of a vehicle.
    - The AI guard checks that the authored exit is passable and connects to its internal rally for the smallest unit, including candidate placements that cover the exit itself. Already disconnected routes do not freeze rebuilding.
    - Destroyed structures release occupants from the vacated site using the same clearance checks. Pending releases keep victory from firing early.
    - Coverage: `HubSpawnSmoke.cs` exercises both factions, repeated production, all current radius classes, a different authored door offset, blocked exits, sealed pockets, waiting/retry behavior, map edges, the AI guard, and both missions' enemy exits. `test_validate_content_exit_points.py` rejects missing, malformed, non-finite, or inside-footprint exits.
- **A4. Reachability.**
  - Connected-region labels (per unit-radius class) answer "can I get there?" instantly.
  - When a target is walled off, the unit moves to the nearest reachable point with one search. Today that can mean about 168 full searches.
- **A5. Straight paths.** Line-of-sight string-pulling over the grid path, using the clearance field, so open-ground moves are 1–2 straight segments.
- **A6. Separation.** A local spatial hash supports friendly steering. Check both the step and the return to the waypoint against navigation. Preserve passage through crowded chokes and reserve separate stops at shared destinations. Group orders keep their existing formation offsets.
- **A6b. Group moves path once.**
  - A move or attack order for several units runs **one search per radius class** (infantry together, vehicles together) from the group's center to the destination.
  - Each member follows the shared path plus its formation offset, with separation steering (A6) handling the crowding.
  - A member re-paths on its own only when it's blocked or has strayed too far from the shared route, for example after being split by a wall.
  - Chase and attack groups share the path to the target area too, then break into individual approach points near the target.
  - **Flow fields** are the next step if large groups still stutter on the Deck: one "which way to go" grid per destination, shared by every unit headed there, as Supreme Commander 2 did. They're listed as an open architecture option in `docs/technical-architecture.md` and are not built unless profiling asks for them.
- **A7. Request budget.**
  - Blocked units retry on a timer or when the nav revision changes.
  - Chase repaths run on a timer.
  - A per-tick cap limits path searches.
- **A8. AI and building walls.**
  - **Placement:** the enemy AI rejects a placement that would disconnect its own Hub exit from its internal AI rally position. The player is allowed to wall themselves in; the AI shouldn't do it by accident. Implemented early with A1 (`RtsSimulation.EnemyPlacement.cs`), then switched to the authored exit with A3.
  - **Attack:** when an attack target is unreachable because of *building* walls, attackers pick the nearest blocking building on their route and destroy it. This extends today's energy-wall-blocked handling (`RtsSimulation.Combat.cs:529-560`), which only checks energy walls along a straight line.
- **A9. Tests** in `tests/SimulationSmoke`:
  - A soldier passes a gap exactly one soldier wide but a tank does not.
  - A sealed ring of buildings blocks everything.
  - No spawn lands inside a footprint.
  - A walled-off target resolves with a bounded search count.
  - Open-field paths have at most 2 waypoints.
  - Range to an L-shaped building is measured to its nearest wall.
  - The AI never walls off its own Hub exit.
  - 100 units re-pathing in one tick stays within a set time budget.
  - The same command script gives identical unit positions when run as 20 separate `Step()` calls or as one `Advance(1.0)`.
  - A 20-unit group move runs at most 2 path searches (one per radius class), not 20.

Track A changes the pure sim, content data, tests, and the presentation adapters needed to keep the current 2D view working. After A0, the placement ghost and outline will switch to drawing real footprint shapes. Contract changes go into `docs/system-contracts.md`. Schema changes go into `docs/content-data-spec.md`: footprint shape, `exit_point`, and `collision_radius`.

## Track B: Controls And Hotkeys Overhaul

### Principles

These follow StarCraft II, Age of Empires IV, and C&C Remastered conventions.

- **The number row is control groups only.** Today 1–6 are build keys whose meaning shifts per mission, because unavailable buildings are filtered out of the list.
- **A context command card with fixed slots.** A slot never shifts when something is unavailable; it greys out. Buttons show their key.
- **F-keys are player navigation.** Developer tools move to `Ctrl+Shift` in dev builds only.
- **Every binding is a named Godot input action** defined in one keymap file. Buttons read their labels from it, which enables a rebinding UI later (Steam players expect one) and a shipped Steam Input config for the Deck.
- **WASD camera pan is removed.** It collides with command keys.

### Command-card layout: grid (locked)

When you select something, the bottom command bar shows its buttons: train Cadet, upgrade tower, and so on.

- **Layout.** The buttons sit in a 3-row block that mirrors the left side of the keyboard: `Q W E R T` on top, `A S D F G` in the middle, `Z X C V B` on the bottom.
- **Keys follow position, not name.** The top-left button is always `Q` and the one below it is always `A`, whatever the button does.
- **Why:**
  - Every card works the same way.
  - No two buttons share a key. Today `G` means both Guardian and Gun Tower, and `W` trains a Grunt *and* pans the camera.
  - Translation can't break it.
  - It maps cleanly to a Steam Deck layout.
- **Universal habits stay:** `A` = attack-move, number row = control groups, `Esc` = cancel.

### Keymap

**Mouse**

| Input | Action |
| --- | --- |
| Left click / drag | Select / box select |
| Shift + click or drag | Add to or remove from selection |
| Ctrl + click, or double-click | Select all of that type on screen |
| Right click | Smart command: move, attack or repair (existing behavior) |
| Ctrl + right click | Shoot at a bridge (existing behavior) |
| Shift + right click | Queue the command (new) |
| Middle drag | Rotate camera |
| Wheel | Zoom |
| Screen edge | Pan |

**Camera and navigation**

| Key | Action |
| --- | --- |
| Arrow keys | Pan |
| `Home` | Reset rotation to north |
| `Space` | Jump to last alert |
| `Backspace` | Center on Colony Hub |
| `F1` | Select next idle Grunt (double-tap centers) |
| `F2` | Select all combat units |
| `F3` | Select Commander (double-tap centers) |

**Control groups**

| Key | Action |
| --- | --- |
| `Ctrl + 1–0` | Set group |
| `Shift + 1–0` | Add selection to group |
| `1–0` | Recall group; double-tap centers the camera |

**Command cards**

| Selection | Q | W | E | R | T | A |
| --- | --- | --- | --- | --- | --- | --- |
| Units | Move | Stop | Hold | (Patrol, later) | | Attack-move |
| Barracks | Grunt | Cadet | Rifleman | Guardian | Rover (with Vehicle Bay) | Guardian retrofit |
| Defense Tower | Gun Tower upgrade | Rocket Tower upgrade | | | | |
| Build card | Colony Hub | Power Plant | Pylon | Barracks | | Extractor |

- **Units card:** the S/D slots hold context actions, such as Grunt Repair and Kneel. Kneel is on `K` until this card exists.
- **Barracks card:** Shift + key queues 5.
- **Build card:** S = Defense Tower; D = Vehicle Bay (hidden until unlocked, slot reserved). `B` opens the build card from anything; with nothing selected it is the default card. Shift + place keeps placing.

**System**

| Key | Action |
| --- | --- |
| `Esc` | Cancel mode, then deselect, then pause menu |
| `F10` | Game menu |
| `Pause` | Pause |
| `O` | Objectives / briefing (was F1) |

- UI scale moves into an options menu (it was F8–F11).
- Dev-only, under `Ctrl+Shift`: restart (F4), map editor (F5), next mission (F6), commander debug (F7), quit (F12).
- Map editor keys stay modal inside the editor.

**Steam Deck.** Ship a Steam Input layout:
- right trackpad = mouse
- R2 = left click, L2 = right click
- L1/R1 = Shift/Ctrl
- D-pad or left stick = pan
- back grips = control groups
- a touch or radial menu for the grid slots

The grid layout is what makes this mapping clean.

**Sim work implied:** Stop, Hold Position, Attack-move, and the Shift command queue. Control groups, idle-Grunt and army selection, and camera jumps are presentation-only.

## Track C: 3D Presentation

### World scale

- **1 content unit = 1 Godot unit ("1 m").** The sim maps as `(x / 24, 0, y / 24)`. Sim +Y maps to Godot +Z, so the default yaw looks north like today's screen.
- **RTS "hero scale".** Ranges are short (a Rifleman shoots 6 m; a Barracks is 4 m wide), so infantry are modeled at about 2.0–2.3 m and vehicles at 3–5 m. A building mesh base matches its footprint exactly (Track A1). Upper structure may overhang slightly.
- **Lock with a scale-lineup scene** before modeling: Hub, Barracks, Pylon, Defense Tower, Rifleman, Rover, and Medium Tank at sim footprints. View it through the gameplay camera at close, default, and far zoom, and also at Steam Deck resolution (1280×800).

### Camera

- **Setup:** orthographic `Camera3D`, 45° pitch.
- **Zoom:** matches today's framing, about 30 m (close) to about 95 m (far) of ground across the screen.
- **Controls:**
  - Free yaw on middle-drag, with `Home` to reset to north.
  - Pan with arrows, the screen edge, and the minimap.
  - The focus point is clamped to `playable_bounds`.
- **Minimap:** moves earlier than "later", because rotation makes orientation loss real. It shows a rotated view trapezoid and supports click-to-pan.

### Gameplay ground height

- **The sim owns ground height** (Track D). Walkable ground is a smooth height field; maps without hills are simply height 0 everywhere.
- **One seam, `GroundHeightAt(simPoint)`.** Presentation reads height only through it, and it calls the sim's height field. The sim and the visuals can't disagree, and no presentation code assumes y = 0.
- **Picking:** the mouse ray marches against the height grid (cheap at our map sizes) instead of intersecting one plane.
- **Units and buildings** sit at the sampled height. Units tilt slightly to the slope for vehicles only; infantry stay upright.
- **Selection rings, the placement ghost, and footprint outlines conform to the terrain:** flat quads offset and tilted by the surface normal, or Godot `Decal`s where a quad would visibly float.
- **Visual terrain may add fine detail** on walkable ground only within a small tolerance of the gameplay height (Gaea section). It may rise or drop freely inside blocked regions and under water.
- **Bridge decks** are authored at the height of the banks they connect.

### Presentation architecture

- **Node tree.** `Main` becomes a plain `Node` with three children:
  - `World3D`
  - `World2D` (legacy greybox, used by the editor and the fallback)
  - `UiRoot`
- **New code goes in `game/scripts/presentation/world3d/`, one owner per file:**

| File | Owns |
| --- | --- |
| `RtsCamera3D` | camera controls and the ground footprint of the view |
| `GroundPicker` | mouse ray to the ground plane |
| `UnitView3D` | position, smoothed yaw, animation state, team color |
| `BuildingView3D` | power, damage, and upgrade-module visuals |
| `EnergyWallView3D` | energy wall visuals |
| `TerrainBuilder` | terrain generated from map data |
| `FogOfWar3D` | fog post-process |
| `WorldOverlay2D` | screen-space health bars, labels, callouts |
| `SelectionRings3D` | selection rings |

- **Picking seam.** An `IWorldPicker` does three things: screen to sim point, entities under a point, and entities in a screen rect. The 2D and 3D worlds each implement it, so selection logic is shared.
  - 3D click-select projects each unit's body center to the screen and tests a screen radius, so clicking a soldier's head works.
  - Box select tests projected positions against the screen rectangle.
  - Hover is one query per frame, not a poll in every view.
- **Health bars and labels:** one screen-space `_Draw` pass using `Camera3D.UnprojectPosition`. They stay crisp at any rotation and cost one canvas draw.
- **Selection rings:** one `MultiMeshInstance3D` of flat ring quads.
- **Fog of war** uses a map-aligned cloud bank between the ground and the known models. Keep the unexplored side opaque and dark. Feather the edge over the explored side, with billows that drift slowly in world space. Follow the projected hills and cliffs. The simulation still owns permanent exploration and which enemies are visible. Reuse the exploration mask until the player discovers more ground.
  - Project the fog cells into an R8 texture once per map. Refill its coverage on changes to `ExploredRevision`. The full-resolution mask blocks the ground while lower mip levels shape the clouds.
  - One canvas shader covers ground, wells and links. The existing visibility rules still hide units and buildings.
- **Energy walls:** chains of glowing columns and beams, plus a ground-line decal. A single ribbon plane vanishes edge-on under rotation, and walls are path-blocking gameplay.
- **Placement ghost:** the exact sim footprint shape plus the building mesh, in green or red.
- **Small sim-side additions** (facts only):
  - `UnitRenderSnapshot` exposes explicit activity (moving, attacking, fleeing, working/repairing), replacing the delta and timer guessing.
  - `UnitState` keeps the origin of the killing shot (`LastIncomingAttackOrigin`) or vehicle (`CrushedFrom`). Death clips on short-lived corpses read those instead of a separate event.
  - `CameraZoom` leaves the sim snapshots.

## Track D: Elevation (Smooth Hills)

Decided 2026-09-30:
- smooth hills, walkable wherever the slope isn't too steep
- height difference scales weapon range and sight both ways
- a hard block for big climbs
- no uphill damage penalty
- crest cover deferred
- debuts in Level 2

**Status (2026-12-23):** Level 2 has its land: cliffs, the road up them, the lake, roads and a hill in the south. Built are D1, D3 and the shapes of D2 with their save round trip. Not built: height changing range and sight (D4, D5), depressions and water levels, contour lines, and drawing or editing hills in the F5 editor. The pine forest and the [bridges](../art/props/bridge/README.md) are in too. More rocks are still to come. The format as built is in [Land shapes](content-data-spec.md#land-shapes).

**Height is gameplay truth, so it lives in map data and the sim, not in art.** "Terrain art never becomes gameplay truth" still holds: the 3D terrain and any Gaea dressing follow the sim's height field.

- **D1. Height field in the sim.**
  - A Godot-free `HeightField` is built at mission load from map data.
  - The grid is 1 content unit (1 m, 24 px) per cell with bilinear sampling. Heights are in content units, and the grid is deterministic.
  - It exposes `GroundHeightAt(SimVector2)` and `SlopeAt(SimVector2)` on `RtsSimulation`.
  - It is rebuilt on map load and on F5 editor edits only.
  - Maps without hill shapes are height 0 everywhere, so Level 1 is unaffected.
- **D2. Authoring in map data and the F5 editor.**
  - New terrain-shape entries in `maps.json`:
    - `hill`: center, x/y radii, peak height, falloff
    - `ridge`: polyline, width, crest height, falloff
    - `plateau`: polygon, top height, edge slope width
    - `depression`: negative height
  - Positive shapes combine by maximum; depressions then cut below it.
  - Water regions get a `water_level` (default 0). The shoreline is where the height field meets it.
  - The F5 editor creates, moves, and resizes these like regions.
  - The 2D greybox view and the editor draw **contour lines plus slope-blocked cells**, so elevation is visible and playable in 2D before 3D exists.
  - The schema goes into `docs/content-data-spec.md` when implemented.
- **D3. Slopes and pathing.**
  - Cells steeper than the maximum walkable slope become blockers in Track A's cached nav grid. This is just one more obstacle source.
  - Start with one threshold for everyone (proposal 30°). Separate vehicle thresholds only if playtests ask.
  - **No slope speed modifiers** (not requested).
  - **Building placement** requires near-flat ground under the footprint (proposal: at most 8°). A building sits at its footprint's average height, with a visual foundation plinth hiding small gaps.
- **D4. Height scales weapon range, both ways.** These are deterministic multipliers with no randomness. Tunables live in a content data block (`elevation_rules`).
  - **Height difference:** Δh = shooter ground height − target ground height, in meters. Buildings use their base height.
  - **Effective range** = base range × (1 + 0.06 × Δh), clamped to 0.6×–1.25×. That's +6% per meter downhill and −6% per meter uphill (proposal).
    - Example: a Rifleman's 6 m range becomes 7.4 m shooting from 4 m up, and 4.6 m shooting 4 m uphill.
  - **Hard block (proposal):** a target more than 6 m above the shooter can only be hit from within 2 m horizontally. This is the "you can't shoot up a cliff" case.
  - **Scope:** it applies to units and armed towers alike, so a Gun Tower on a hill really does outrange attackers below, and attackers must close in to hit it.
  - **No uphill damage penalty.** Range carries the rule.
  - **Where it applies:** auto-targeting, attack approach points, and chase logic all use effective range. Attackers climbing toward a target naturally close the distance.
  - **Enemy AI** gets the rule automatically but does not seek high ground yet. Authored AI markers can place defenders on hills.
  - **Readability:**
    - The selected unit's range ring is drawn as the *effective* boundary over the terrain: it bulges downhill, pulls in uphill, and collapses at cliffs.
    - The boundary is found by sampling directions against the height field.
    - Any new player-facing text goes through localization.
- **D5. Height scales sight for exploration, the same way.**
  - Fog reveal uses a per-cell effective sight radius: base sight × (1 + 0.06 × (viewer height − cell height)), clamped to 0.6×–1.25×.
  - Cells more than 6 m above the viewer are revealed only within 2 m.
  - **Effects:**
    - Ridges become lookout posts, which is good for Wells at the Ridge's unproven flank-lane scouting.
    - Plateau tops stay unexplored until someone climbs or scouts them.
  - **This works with the existing fog rule, not against it.** Enemies are visible in real time only inside explored ground and can slip back into unexplored fog to hide. An unexplored plateau top stays black, and enemies up there stay hidden, until it's revealed.
  - The cost is small: each viewer checks only the cells within 1.25× its sight radius against the height grid, and only when it moves.
- **D6. Level 2 debut.**
  - Rework Wells at the Ridge with a ridge that matters: the north cliffs, with a road up them (see [Mockup Review](#mockup-review-wells-at-the-ridge), item 6).
  - Use gentle climbable slopes and steep blocked faces.
  - Do it together with the mockup-review data fixes (base clearings, bridge width, flank wells).
  - Level 1 stays flat.
- **D7. Tests** in `tests/SimulationSmoke`:
  - Height sampling is deterministic.
  - Steep faces produce slope-blocked cells.
  - Paths climb a gentle slope and route around a steep face.
  - Effective range matches the formula at sample Δh values, including both clamps.
  - The hard block holds beyond 6 m up and releases within 2 m.
  - Sight reveals farther downhill and less uphill.
  - An unexplored plateau top stays unrevealed from below until a unit climbs.
  - Building placement is rejected on steep ground.
  - Hill shapes survive an F5 editor save/load round trip.

**Presentation side.** This lands with P1 (the picking seam, conforming rings and ghost) and P2 (the terrain mesh from the height field). See "Gameplay ground height" in Track C.
- **Visibility.** With a 45° camera and a maximum walkable slope below 45°, **a unit standing on walkable ground can never be hidden by the hill it's on.** Only faces steeper than 45° (blocked cliffs) and props (trees) can occlude. So keep steep faces short or away from lanes.
- **Reading height through an orthographic camera.** Orthographic projection flattens depth cues, so hills must read through:
  - lighting and shadows
  - slope-based texturing (rock on steep faces, grass on gentle ones)
  - possibly a subtle elevation tint
- Put a test hill in the P0 scale lineup to check this at Deck size.

## Asset Pipeline

### Characters (custom, built by us)

- **One shared base body and proportions** for all infantry: Grunt, Cadet, Rifleman, Guardian, Commander.
  - Unit identity comes from the gear kit (helmet, armor plates, pack, weapon) and silhouette.
  - Team color comes from a mask channel times a per-instance shader uniform, so the enemy "reskin in red" is the same mesh.
- **Rig** (researched 2026-09-30; details in `docs/3d-art-direction.md`, "Armored Characters").
  - Mixamo's auto-rigger rigs the unarmored base body once, with the "No Fingers (25)" skeleton. That is the only game skeleton.
  - Armor and gear are **rigid-weighted**: 100% to one bone, inside one merged mesh per unit. Smooth weights only on the undersuit at joints.
  - 2–4 baked helper bones (pauldrons, maybe thigh plates), 28 bones or fewer in total.
- **All clips are baked onto that one skeleton in Blender:**
  - Mixamo downloads for our uploaded character (no retargeting needed)
  - custom clips authored on the Mixamo Rig control rig
  - mocap or asset-pack clips, retargeted in Blender with the free Retarget extension
- **Shared library.** Helper-bone motion is baked into every clip. Godot imports one shared `anims.glb` as an `AnimationLibrary`, used by every infantry unit's `AnimationPlayer`.
- **No import-time retargeting for our own skeleton.** Godot's humanoid retargeting (BoneMap → `SkeletonProfileHumanoid`) would freeze the helper bones. It stays in reserve for third-party libraries only.
- **Mixamo (partial):** locomotion and common combat clips.
  - Download settings: FBX, 30 fps, **In Place** for locomotion, "without skin", with one fixed Arm-Space value chosen for the bulky Guardian.
  - Rob downloads them (Adobe account) in one batched session from a clip list.
  - Mixamo animations are royalty-free for commercial games but may not be redistributed as raw files. Record them in the asset provenance notes.
- **Custom clips.** Expected, because Mixamo likely lacks these:
  - Grunt build/repair work loop with a tool
  - Guardian energy-weapon firing stance
  - crushed-by-vehicle death
  - Commander-specific idles
- **Authoring routes for custom clips:**
  - Hand keyframing in Blender with an IK control rig.
  - Video-to-motion capture tools (record reference, convert, clean up).
  - Claude-scripted procedural clips for mechanical motion: recoil, breathing idle, tool swings, weapon bob. Scripted clips are serviceable for loops, but not for expressive acting.
- **Blender pipeline scripts** (Claude writes and runs them headless or through Blender MCP):
  - batch-import clips
  - delete leaf bones and add helper bones
  - rigid-weight the plates and join the mesh
  - run a clearance check and NLA arm corrections
  - bake with visual keying
  - export one GLB per unit plus `anims.glb` and a clip manifest
  - The full step table is in `docs/3d-art-direction.md`.
- **Crowd spike exception:** the P0 performance spike may use any stock Mixamo character as a throwaway stand-in. It never ships.

### Clip list (first pass)

| Unit | Clips |
| --- | --- |
| Grunt | unarmed idle, run, fleeing run, work loop (custom), death |
| Cadet, Rifleman | rifle idle, rifle run, rifle fire, 2 death variants |
| Guardian | heavy idle, heavy run, energy-weapon fire (custom), death |
| Commander | pistol idle, pistol run, pistol fire, death |
| Shared | crushed death (custom); hit react (later) |

### Vehicles

- Rover, Medium Tank, and later Heavy Tank are rigid part hierarchies:
  - Rover: hull and wheels.
  - Tanks: hull, turret, and barrel.
- The turret yaws to the target. A UV-scroll shader handles tracks and wheels.
- No skeleton.

### Buildings

- **A modular military-industrial kit** (panels, vents, pipes, catwalks, lights, antennas). It shares one trim sheet and a team-color mask.
- **The mesh base equals the sim footprint** (Track A1). The export script writes the ground outline into `buildings.json`, and a validator flags drift.
- **States come from instance uniforms and small child nodes:**
  - **Powered vs. unpowered:** lights, fans, radar spin, desaturation, sparks.
  - **Damaged and destroyed:** see [Damage and destruction](#damage-and-destruction).
  - **Tower upgrades:** Gun and Rocket modules mount on the Defense Tower base, a literal in-place upgrade.
  - **Barracks Guardian retrofit:** add-on module.
  - **Construction** stays instant; an optional 0.5–1 s deploy rise is presentation only.
- **Level 1 set first:** Hub, Barracks, Power Plant, Pylon, Extractor, Defense Tower with Gun and Rocket modules. Then Vehicle Bay.

### Damage and destruction

Rob wants buildings, tanks and the Rover to show how badly they are hurt before they go (2026-12-23). Not infantry. The first pass is built. The second is not started.

| Stage | Health (first numbers) | What you see |
| --- | --- | --- |
| Damaged | below 75% | Scorch marks with bare metal in them |
| Half destroyed | below 50% | Smoke as well |
| Nearly gone | below 25% | Fire as well. Second pass: broken parts on the big buildings |
| Destroyed | 0 | An explosion, then rubble or a burnt wreck that stays for the rest of the mission |

- **It only shows health.** Nothing gets slower or weaker from it.
- **Repair takes the stages back** in the same steps.
- **Rubble and wrecks stay** so you can see where the fights were (Rob, 2026-12-23). Only the newest 20 of both together. Past that the oldest fades.
- **Rubble and wrecks are decoration.** They don't block the way, give cover or stop anyone from building there. They must not hide the troops that come out of a destroyed building.
- **Smoke stays thin** enough to see units, selection rings and health behind it.
- **Fog rules apply.** Smoke, fire or an explosion must not give away anything the player has not found.
- **First pass (built 2026-12-23):** scorch marks, smoke, fire, explosions and rubble for every building and vehicle, plus dust behind moving vehicles.
  - The building models are unchanged. A second skin draws the marks over them. Vehicles have the marks in their own shader.
  - Rubble is made of [five new pieces](../art/props/rubble/README.md). Building on rubble or a wreck clears it away.
  - A wreck fades when somebody walks into it, or he would be hidden inside. It also fades when another vehicle dies on top of it.
  - Both burn for 5 seconds and smoke for 14. A wreck on a bridge goes down with it.
  - All smoke, fire and dust is one draw call. With 40 buildings and 30 tanks burning in the 330-unit fight, a frame takes about 0.1 to 0.2 ms longer on the desktop. 20 wrecks on screen cost nothing that can be measured there. The Steam Deck runs below include both cases.
- **Second pass:** broken parts, starting with the Colony Hub, Barracks and Power Plant.
- **Mission 4 needs it too.** Broken Outpost starts with a damaged base.
- Run the crowd test before and after. Many burning things at once is the worst case.

### Terrain and props

- **`TerrainBuilder`** generates the ground at mission load from `maps.json` regions, deterministic per map:
  - **Ground:** 32 m chunks with a 4-layer splat shader (grass, dirt, rock, mud).
  - **Water:** sunken bed, water plane, and a shoreline foam band.
  - **Cliff and rock regions:** raised rock kit meshes.
  - **Forest regions:** `MultiMesh` tree and undergrowth scatter, with edge falloff. Place trunks and solid stone within authored blockers. Reserve traversable margins for low dressing. Verify gaps using the [terrain clearance rules](content-data-spec.md#terrain-clearance-and-dressing) and the F5 route preview. Changing the art seed must preserve the same paths.
  - **Resource basins:** orange dirt splat and ore rocks.
  - **Bridges:** one [road bridge](../art/props/bridge/README.md), whole and collapsed, stretched to the size of each map bridge.
  - **A 20–30 m border skirt**, so rotation never shows the void.
- **Roads are decoration,** derived from lane centerlines, bridges, and base markers. An explicit non-gameplay `decor` list is added to map data only if needed.
- **First Landing.** The meadow uses a procedural ground shader and [adapted Crimson Moon props](../art/props/meadow/README.md). The 18 groves and 11 outcrops follow the blocking circles tagged `forest` and `rocks`. The northern pass, southern spur and outside tank lane have regression coverage in `LandingClearanceSmoke.cs`.
- **Wells at the Ridge.** Dark pine forest around the edges, along the lake and on the cliffs, laid out after the reference picture. The map's biome [picks the plants](../art/props/meadow/README.md#what-grows-where). Grey crags stand in the woods, around the island and along the shore, with small rock islands in the lake. They are `rocks` regions, so they block the way and give cover.
- This closes the "editor can't show the vibe" gap: regions drawn in the F5 editor become real terrain in 3D.
- **Water look:** color comes from water depth (shallow turquoise to deep blue, as in the mockup), with foam where the water surface meets the bank. The shape of the bed is what sells it, which is where Gaea helps (next section).

### Optional Gaea dressing pass (P2)

Rob owns a QuadSpinner Gaea Professional license, currently installed on his other machine.

- **What Gaea is for:** making the *non-playable* terrain look like the mockup:
  - shorelines and lake beds
  - cliffs, rock outcrops, and ridges inside blocked regions
  - the map border skirt
  - natural texture-blend masks (erosion flow, deposits, slope rock, wet banks)
- **What Gaea is not for:** it never authors map layout or playable ground. `maps.json` stays the only gameplay truth.
- **Round trip:**
  1. **Mask export (script in `tools/`).**
     - Rasterize one map's regions from `maps.json` into grayscale PNG masks over playable bounds plus the skirt, at a fixed meters-per-pixel. Masks: water, blocked/cliff, forest, walkable, lanes/roads, resource basins.
     - Also export the sim's **gameplay height field** (Track D) as a 32-bit EXR.
  2. **Gaea template graph (built once by Rob).**
     - File nodes read the masks and the gameplay height field.
     - Cliffs and rocks appear only inside blocked masks, and lake and river beds are carved only inside water masks.
     - Walkable ground follows the gameplay height field. Gaea adds only fine detail there (erosion streaks, small bumps) within ±0.25 m.
     - **Hills and ridges themselves are authored in map data (Track D2), never in Gaea.** Gaea dresses them.
     - Outputs: a 16/32-bit heightmap plus splat masks (rock, dirt/deposits, sand/wet bank, grass) and a shoreline mask for foam and scatter density.
  3. **Scripted builds.** The Professional edition's command-line automation (variables plus batch builds) rebuilds the template per map. This needs Gaea installed on the machine running the script.
  4. **`TerrainBuilder` uses Gaea output when present.**
     - It uses the heightmap for cliffs, beds, and the skirt, and the masks for splat blending and prop scatter density (boulders, reeds, lily pads along shorelines).
     - Without Gaea output it falls back to the procedural-from-regions terrain, so the game never depends on Gaea being available.
  5. **Validation (automated, fails the build):**
     - Every walkable cell's visual height is within ±0.25 m of the gameplay height field.
     - Every water-region cell is below that region's `water_level`.
     - **The waterline is the water region's edge in map data.** Bank slopes happen only below it, so land stays walkable, at its gameplay height, right up to where gameplay says water begins.
- **Outputs are committed per map** as derived art assets under `game/assets/terrain/<map_id>/`. When a map's layout changes, re-export the masks and re-run the graph. A stale output fails validation instead of silently lying.
- **When to adopt:** build the procedural terrain first. Then do one Gaea pass on Wells at the Ridge (shorelines, top and bottom cliffs, border) and compare side by side at the gameplay camera. Adopt it as the standard dressing pass only if it clearly wins.
- **Mountains beside roads:** visual-only cliffs next to a lane are fine. Keep the tallest mass back from the lane edge, because the rotating 45° camera can hide units behind it. Walkable hills and ridges that troops can stand on are gameplay terrain from Track D. Gaea only dresses them.
- **License:** Professional is Gaea's commercial tier. Skim the EULA once before shipping Gaea-derived output, and record Gaea in the asset provenance notes.

### Budgets (set by the Steam Deck)

| Asset | Triangles (LOD0) | Texture | Draw calls |
| --- | --- | --- | --- |
| Infantry | 2k–4k | 512²–1k², team mask | 1 (+ shadow) |
| Vehicle | 3k–6k | 1k² | 2–4 parts |
| Small building | 2k–6k | shared 2k² trim sheet | 1–3 |
| Colony Hub | 6k–12k | shared trim sheet | 2–4 |
| Tree / rock | 200–800 | shared atlas | MultiMesh, 1 per species |

Godot generates mesh LODs on import. On the Deck an infantry model is roughly 20–60 px tall, so silhouette, pose, and team color matter far more than detail.

### Character rendering tech

- **`Skeleton3D` + `AnimationPlayer` per unit:**
  - about 25 runtime bones
  - one merged mesh and material per unit (gear merged at export)
  - offscreen units don't animate
  - at far zoom (camera zoom below 0.75), animation advances at a staggered 20 Hz (`AnimationMixer` manual callback). Positions still update every frame, and so do soldiers who are firing or welding. `tools/verify_crowd.gd` checks this.
  - At normal zoom in a large crowd, stagger ordinary running, ready and aiming poses at up to 60 Hz. Keep movement, turning, stride distance and shot timing at frame rate. Sample every frame for close views, small squads, transitions, flashes and recoil. Preserve the original models and animation clips.
  - no per-frame allocations in C# sync
- **Fallback if the Deck misses the bar:** vertex animation textures with one `MultiMeshInstance3D` per unit type. Both sit behind one `UnitVisual` seam.
  - Research shows CPU-side animation evaluation, not GPU skinning, is Godot's crowd bottleneck. One reported case was about 100 animated characters at 60 fps on desktop hardware.
  - The Deck's CPU is weaker. Treat VAT as a likely need at the 300-infantry stress bar, not a remote one.
  - Mitigations: a manual `advance()` scheduler and no `AnimationTree`.
- **Far-zoom strategic icons (optional, decided in the P0 scale lineup).**
  - At the farthest zoom band, units swap from animated models to flat team-colored type icons. Supreme Commander's strategic zoom is the reference.
  - The icons are one `MultiMeshInstance3D` of camera-facing quads, or glyphs in the screen-space overlay. Either way that's one draw call and zero animation cost.
  - Two payoffs:
    - **Readability on a 7" Deck screen,** where a crisp icon may beat a 20 px soldier.
    - **Performance,** because the worst case for animation cost (the whole army on screen at far zoom) is exactly when models are replaced.
  - Buildings, terrain, and VFX keep rendering normally.
  - Test it on the Deck next to the plain far-zoom view before deciding. If adopted, it may make the VAT fallback unnecessary.

## Performance Targets

| Target | Value |
| --- | --- |
| Floor device | Steam Deck (LCD and OLED), 1280×800 |
| Deck, typical battles | 60 fps on a "Deck" quality preset |
| Deck, stress bar | at least 40 fps (Deck 40 Hz mode), never below 30 |
| Stress bar content | 300 animated infantry, 30 vehicles, 40 buildings, about 5k tree/rock instances |
| Desktop | RX 6900-class and RTX 5090 are not constraints. A "High" preset may raise shadows, ambient occlusion, anti-aliasing, and foliage density. |
| Deck OS | Measure a native Linux export and the Windows build under Proton in P0; pick the ship path from the numbers |
| Deck renderer | Measure Forward+ vs. the Mobile renderer in the P0 spike |
| Textures | VRAM-compressed with mipmaps. Godot extracts a new GLB's textures uncompressed, so set VRAM Compressed and High Quality once in the import settings. `tests/Tooling/test_model_textures.py` checks the compression and mipmaps. |
| Shadows (Deck preset) | 1 directional light, 1–2 short cascades; blob decals for units at far zoom if needed |

## Mockup Review (Wells at the Ridge)

Rob picked this picture as what Level 2 should look like (2026-12-23): [reference.jpg](../art/maps/wells_at_the_ridge/reference.jpg). It is AI-made concept art, for reference only. He also wants a road that goes up the cliffs.

The mockup is effectively Level 2: two bases, a central island well, two bridges, and north/south flank lanes. The visual direction is right. Layout notes:

1. **It is top-down, not 45°.** With rotation, cliffs and tall trees beside lanes will hide units, so keep tall features at map edges and deep in blocked regions, with low shrubs and rocks at lane borders.
2. **The roads read as single-file.** The data lanes are about 13 m wide, but the art pinches forest onto a 3 m track. Draw the road as a 3–4 m decal inside a 12–16 m open lane.
3. **The base clearings are tight.** Built: they grew from 17 m to 20 m for the player and 18 m for the enemy.
4. **The bridges are too narrow.** At 5 m, a Medium Tank plugs the crossing. Built: both are 7.3 m wide now.
5. **There are only three wells.** One small flank well per lane would make the long routes worth contesting.

6. **A road climbs the cliffs** (Rob, 2026-12-23).
   - Built: it leaves the north road at each end, where the picture already shows a fork, and runs along the clifftop. See the [sketch](../art/maps/wells_at_the_ridge/cliff_road_sketch.jpg). Two ways up mean neither side can be sealed in on top, and either can be flanked.
   - The map grew to the north to make room for the clifftop.
   - The clifftop controls the north road, not the bridges. The bridges are about 40 m away, and a Rover sees 11 m, or 13.75 m with the full height bonus.
   - The cliff is 5 m high. Above 6 m the hard block stops the men below from shooting back.

Items 3, 4 and 6 are built. Item 5 is open. Items 1–2 are `TerrainBuilder` rules.

## Order Of Work

1. **Docs lock pass.** Update AGENTS, README, technical-architecture, and scaffold-plan (plus the other lines listed below) to the locked decisions.
2. **Track A: footprints and pathing.** Start with A0 (fixed-rate simulation and render interpolation), then footprints, the nav grid, and group paths. Sim plus tests; the 2D view keeps working. The nav grid is built to accept slope blockers from Track D.
   - **Track D sim side (D1–D5, D7)** follows right after: the height field, hill authoring in the F5 editor, slope blocking, height-scaled range and sight, and 2D contour drawing. It's testable in the 2D build before 3D exists.
3. **P0 spikes** (can run alongside step 2):
   - the scale lineup, including the far-zoom strategic-icon A/B
   - the crowd spike: 300 animated stand-ins, rotating ortho camera, profiled **on the Steam Deck** for Forward+ vs. Mobile, Linux vs. Proton, and with and without far-zoom icons
   - `tools/crowd_test.ps1` and `tools/deck.py` run the same [crowd test](engineering-standards.md#crowd-test) in the editor and exported games. See [Steam Deck builds and automated runs](engineering-standards.md#steam-deck-builds-and-automated-runs) for pairing, deployment and evidence.
   - The first 1280×800 Gaming Mode runs on a Galileo Deck used Godot 4.7.2, with V-Sync forced on. Native Linux with Forward+ and Standard lighting averaged 59.5–60.1 FPS across the 12 scenes, worst frame 29.55 ms. Proton with Forward+ reached 54.8 FPS in the normal-zoom fire scene and had a 39.80 ms frame in the distant battle. Both initial Mobile runs hit a frame over 100 ms in the 40-unit scene. A repeat on Linux stayed below 30 ms per frame. Use native Forward+ as the comparison baseline for now.
   - High on native Forward+ stayed near 60 FPS with a worst frame of 27.63 ms. Ultra ran the terrain and model ray passes. It held 60 FPS in the wide 330-unit fight with a stationary camera but dropped to 27.5 FPS when scrolling over it. High held 59.7 FPS on the same scroll. The terrain pass alone cost 24.08 ms during the Ultra scroll.
   - Reusing terrain lighting and grouping new terrain samples brought that same Ultra scroll to 41.0 FPS on native Linux and 40.2 FPS on Proton. The mission-start pan reached 60 FPS on both. These are four-second samples. The 330-unit fire scene at normal zoom still drops below 40 FPS, with most GPU time in the model viewport. Keep Ultra optional.
   - Keep the shipping decision open. Repeat on longer sessions, check lake reflections and camera rotation, and compare strategic icons if built. Desktop runs may diagnose problems but cannot satisfy the Deck gate.
4. **Track B: input layer and keymap,** plus the new sim verbs. The keymap is renderer-agnostic, so it lands in the 2D build first.
5. **P1: 3D greybox parity.**
   - Primitive stand-ins sized from sim footprints.
   - Camera, picking seam, fog, overlays, rings, walls, ghost, minimap.
   - A 2D/3D toggle.
   - **Exit:** Levels 1 and 2 are playable end to end in 3D.
6. **P2: terrain generator** (the terrain mesh from the height field), Level 1 regions, the Level 2 data fixes, and **Level 2's elevation debut** (D6). Then the optional Gaea dressing pass, trialed on Wells at the Ridge.
7. **P3: characters.**
   - The base body and rig first, then the Rifleman end to end.
   - Then Cadet, Grunt, Commander, Guardian.
   - The custom clips.
8. **P4: vehicles.**
9. **P5: buildings kit,** with the Level 1 set first.
10. **P6: retire 2D.** Remove the sprite views and atlas tools, and update asset READMEs and provenance notes.

### From here (Rob, 2026-12-23)

1. **Damage, explosions, smoke and dust** as one job. It helps both levels. The first pass is built, see [Damage and destruction](#damage-and-destruction).
2. **Sound.** The [effects](sound-effects.md) are built. Music is still missing. Rob makes it with Adobe Firefly, whose terms for games are not checked yet.
3. **Level 2's enemy.** Both missions share [scouting, defense and recovery](system-contracts.md#campaign-decisions), [independent construction and power routing](system-contracts.md#enemy-construction-and-power) and [learning from attack losses](system-contracts.md#learning-from-attack-losses). Wells at the Ridge also allows expansion to other scouted wells and [Grunt repairs at useful crossings](system-contracts.md#bridge--map-object-system). The [first difficulty pass](wells-at-the-ridge-playtest-notes.md#campaign-pressure-comparison) has scripted comparisons on both missions. Hands-on feedback is still open.
4. **Lighting and water.** Compare [Standard and High lighting](#mission-daylight-and-water) at playing distance with Ctrl+F8. Ctrl+Shift+F8 compares High and experimental Ultra.

Rob plays when he feels like it, and what he says goes into whatever is being worked on. None of these steps waits for a playtest.

Not placed in the order yet: minimap, pause and main menu, height changing range and sight, and freely rotating the camera. Level 2 is finished before new sceneries start. Snow comes with Level 5, and desert is not in the five-level demo.

### Mission daylight and water

**Standard** is the default. **Ctrl+F8** switches between Standard and High without restarting the mission. Normal play remembers the choice in `user://lighting.cfg`. The plain F8 key still resets UI scale. Studies and automated runs start on Standard and leave the player's file alone.

**High** keeps the same sun direction. It fits the shadow map more tightly around the part of the world on screen and keeps the canopy and vehicle detail that otherwise disappears from shadows. It adds contact shading around boots, wheels and foundations, shades creases on the models and uses four terrain antialiasing samples per pixel. Over water a half-resolution camera looks up at the banks from beneath the lake. It shares only the scenery world, so units and buildings never appear in the reflection. The camera redraws with the ground, and the ripples distort that image each frame. Switching back to Standard releases the reflection viewport.

**Ultra** is optional on devices with hardware ray tracing in Forward+. **Ctrl+Shift+F8** switches between High and Ultra. Unsupported devices use High. Share the ray budget between the landscape, lake and visible models. Keep terrain bounce and occlusion cached with the ground. Let visible units and buildings receive indirect light and environmental reflections in their own viewport. Use the shared scene for half-resolution lake reflections and keep the moving waves below the fog.

Only models already visible to the player enter the ray scene. Update their transforms after presentation, including turret rotation and infantry stance. Use simple infantry volumes for secondary rays, and keep the animated meshes for what the player sees directly. A moving tank should update its reflection without redrawing the entire ground. A bridge collapse, repair or depleted well must update the corresponding geometry. Measure the cost while panning, while idle and during a crowded fight.

During an orthographic pan, reuse raw terrain lighting where depth and surface direction still match the original sample. Trace newly exposed and mismatched surfaces, then filter the current view at full resolution. Changes to zoom, projection, viewport size, orientation or terrain geometry invalidate the grid. Keep moving models and lake reflections independent. At 1280×800 the terrain cache and work list use about 15.6 MiB extra.

Keep scenery and moving models in separate acceleration structures so a moving unit never forces a rebuild of the landscape. For model lighting and lake reflections, use the nearer hit across both structures. Reuse the shader pipelines across missions and quality changes, and release the mission's geometry when leaving Ultra. Check the result against matched views of both maps, including the water beneath a moving tank.

[MissionDaylight](../game/scripts/presentation/world3d/MissionDaylight.cs) gives the terrain and the moving models the same world-space sun, sky and fill. First Landing has a high warm sun. Light comes across Wells at the Ridge from the other side, with longer shadows and cooler fill. Mission changes reapply the profile to the persistent unit layer. The lineup and new missions default to the meadow. Adjust the profiles together with a view of the Commander, both factions and a hillside. The terrain caches contact shading under rocks and trees.

The 3D pass still draws the lake bed, shallows, shadows and submerged debris. A second pass over the water mesh marks visible water in the cached texture's alpha channel, with less strength along the banks. The [terrain sprite](../game/scripts/presentation/world3d/ripples.gdshader) adds moving crests and glints in world coordinates below the fog. Rocks, lilies and intact spans hide the water. A bridge changing state updates the cache. A wave does not. Dry maps skip both water passes. See [Map Photos](engineering-standards.md#map-photos) for the rendered checks.

## Docs And Tools To Update

- **`AGENTS.md`**
  - Visual style lock (line 89)
  - Art pipeline (58)
  - "Presentation owns sprites" (135)
  - "top-down" wording
  - Hardware and camera locks
- **`README.md`**: line 28.
- **`docs/technical-architecture.md`**
  - Visual mode (36)
  - Renderer remarks (52, 61)
  - Camera (440–447)
  - The "Avoid ... full 3D modeling, complex animation" guidance (465–478)
  - Performance targets (497–510)
  - Platforms (514–525): the Steam Deck makes Linux/Proton testing required
- **`docs/scaffold-plan.md`**: lines 23, 25, 81, 105.
- **`docs/project-identity.md`**: art pipeline (137–139); keep the readability pillar in 3D terms.
- **`docs/product-roadmap.md`**
  - Art lines (18–19)
  - Footprint and buffer open item: closed by Track A
- **`docs/engineering-standards.md`**: lines 89–91.
- **`docs/first-landing-mission-spec.md`**: "Mode: top-down mission RTS" (line 20).
- **Building-wall rule** (Track A decisions). Replace "spacing buffer to prevent over-cramming" with "footprints follow the building shape plus a small buffer; buildings are physical walls; players can wall off routes or trap themselves" in:
  - `AGENTS.md` line 105
  - `docs/technical-architecture.md` lines 66, 254, 531
  - `docs/system-contracts.md` lines 70, 80
  - `docs/product-roadmap.md` lines 168, 493
- **`docs/system-contracts.md`**: pathing, placement, spawn/exit point, unit radius, range-to-outline, AI wall handling, and new unit-verb contracts (Tracks A and B). Also elevation: slope blocking, height-scaled range and sight, the hard block (Track D).
- **`docs/content-roadmap.md`**: the Cliffs and Ridges terrain grammar ("Do not add height bonuses yet" is superseded by Track D).
- **`docs/content-data-spec.md`**
  - Footprint shape (polygons and circles)
  - `exit_point` and `collision_radius`
  - Hill/ridge/plateau/depression shapes, `water_level`, and `elevation_rules`
  - `placement_buffer` meaning (217, 300)
  - The stale bridge example (437–438)
  - `decor`, only if added
- **`docs/release-roadmap.md`**: Steam Deck verification, Steam Input config, rebinding UI.
- **`game/assets/units/README.md` and `game/assets/buildings/README.md`**: replaced by 3D asset conventions.

## Risks

- **Art and animation throughput is the real bottleneck.** Building characters in full plus custom clips is the largest cost in this plan. Mitigations:
  - one base body
  - rigid gear
  - a lean clip list
  - shared animation libraries
  - a modular building kit
  - CC0 terrain props
  - greybox primitives that keep the game playable at every step
- **Readability on a 7" Deck screen.** Guarded by hero scale, strong team color, overlay health bars, and the orthographic camera.
- **Occlusion from rotation.** Handled by terrain-generator placement rules first.
- **Crowd performance on the Deck.** Front-loaded as the P0 spike, with VAT as the known fallback. Godot's CPU animation cost makes VAT a realistic outcome for large battles on the Deck.
- **Mixamo is no longer actively updated by Adobe** *(indirect report)*. Download the full clip list early, in batched sessions, and keep the source FBX files archived outside the repo.
- **Elevation readability and tuning.**
  - Height-scaled range and sight only work if players can read which ground is higher through an orthographic camera. Guard this with the effective range ring, slope-based texturing, lighting, and a test hill in the P0 lineup.
  - The numbers (6% per meter, the 0.6–1.25 clamps, the 6 m hard block, the 30° walkable slope) are starting proposals for Level 2 playtests.
- **Behavior changes from Track A.** Small buffers, building walls, per-unit radius, and separation change how bases pack and how fights flow.
  - Re-run the Level 1 and Level 2 playtest checks after Track A.
  - Check that authored missions don't start with the player or enemy already walled in.
- **Scope creep into "3D features"** (height advantage, destructible terrain, physics ragdolls): out of scope unless the design docs reopen them.
