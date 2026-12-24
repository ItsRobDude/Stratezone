# Stratezone Product Roadmap

This document tracks milestone direction and open decisions.

It should stay practical. The roadmap exists to help Stratezone become playable, not to make the project look larger than it is.

## Product Definition

Stratezone is a mission-first colony RTS about building and defending a powered expedition outpost in fresh military-industrial battlefield scenarios.

The intended product is:

- systems-heavy enough that the base feels alive
- RTS-readable enough that the player can command quickly
- packageable as a desktop indie game
- scoped around authored missions before sandbox or procedural expansion
- shaped like a campaign arc of simulation-driven missions, not a story-heavy cutscene campaign
- presented in readable 3D through a fixed 45° orthographic, freely rotating RTS camera, with 3D assets faithful to the established 2D concept and sprite designs
- realistic about asset production:
  - a lean in-house Blender pipeline (one shared infantry body and skeleton, a modular building kit)
  - selected Mixamo clips plus custom animation
  - CC0 terrain props
  - AI-assisted concepts as reference while paid art is out of reach
- performant on the Steam Deck, which is the weakest supported target
- grounded in restrained near-future military utility rather than ancient-tech mystery
- built around limited RTS-style resource wells, not survival-game resource hauling

## Current Status

The repo is in pre-production with a playable greybox Godot 4 C# RTS slice.

Current docs in place:

- `README.md`
- `AGENTS.md`
- `docs/project-identity.md`
- `docs/technical-architecture.md`
- `docs/engineering-standards.md`
- `docs/product-roadmap.md`
- `docs/content-roadmap.md`
- `docs/scaffold-plan.md`
- `docs/first-landing-mission-spec.md`
- `docs/system-contracts.md`
- `docs/content-data-spec.md`
- `docs/implementation-checklists.md`
- `docs/release-roadmap.md`
- `docs/3d-presentation-plan.md`

The initial `game/` project, placeholder content data, and validation stack exist. The greybox slice now supports camera pan/zoom, click and box selection, right-click move and attack commands with small formation spread, idle combat-unit auto-fire against visible hostile troops and tanks, grunt-driven building placement, powered construction rules, resource extraction, short serial Barracks queues for Level 1 units, Barracks Guardian Retrofit unlock state for later missions, reusable mission start-pattern data, Mission 2 player-built-base route smoke coverage, mission trigger grace/coalescing, localized mission briefing/objective/result/retry/tactical/callout fields, quick restart/dev quit hotkeys, basic combat with outgoing and incoming fire flashes, enemy production/rebuild pressure from limited resources, strategic contested-well rebuild throttles, base-breach defensive response, fog visibility, Defense Tower wall links with hostile path blocking and end buffers, in-place armed tower upgrades, a forward enemy Pylon weak point that powers the central Extractor and tower-wall route, Commander loss, destroy-all-enemies win state, a localized bottom action bar with command costs, queued-count feedback, hover details, and a dev-only F5 in-game map editor/tuner overlay with a visible tool palette, inspector edits, marker/region creation, dependency-aware delete, resize handles, undo/redo, snap toggle, mission picker, validation panel, source diff-preview saves, and JSON snippet export. The editor's marker/region/object selection, creation/deletion/resize, materialization, validation, and guarded save behavior are covered by simulation smoke checks.

Godot .NET 4.7 and .NET SDK 8 are installed on this machine (the project moved from 4.6.2 to 4.7 on 2026-10-01). Content validation, the Godot C# build, simulation smoke checks, and a Godot headless smoke check pass locally.

The first prototype stack is locked as Godot 4 with C#.

## Settled Direction

- Grunts are important recruitable units. They are useless in combat, run when badly hurt, and replacing them costs resources and slows the outpost.
- The primary format is mission RTS, not survival sandbox.
- Each level starts as a fresh scenario, closer to a classic RTS campaign. The project can still feel like a simulator inside each mission, but the first demo should be a structured mission arc rather than an open-ended sandbox.
- Combat uses individual units with varied cost, strength, and specialty.
- Some units should perform best grouped or supported; elite/expensive units can stand alone better.
- Resource gathering uses refinery/extractor buildings placed over scarce limited wells that trickle resources and can deplete.
- The first enemy faction is a private military force using the same basic buildings and technology as the player, reskinned in red or an alternate color until later art direction proves a stronger need.
- Commander units are controllable troops, not abstract heroes. They should be used in the same practical RTS spirit as Dominion-style commanders: valuable, vulnerable, mission-relevant units on the map.
- The first mission is a small 5-10 minute RTS scenario in bright readable meadows/fields with light forest.
- Presentation moves to 3D (decided 2026-09-30):
  - a fixed 45° orthographic camera with free rotation
  - custom characters built in Blender on one shared skeleton
  - selected Mixamo clips plus custom animation
  - the Steam Deck as the performance floor
  - Plan and order of work: `docs/3d-presentation-plan.md`.
- Building footprints follow each building's real outline plus a small buffer. Buildings are physical walls that players and enemies can use to wall off routes, or trap themselves with.
- Playable elevation uses smooth hills authored in map data (decided 2026-09-30, debuting in Level 2):
  - Slopes that are too steep are impassable.
  - Height difference scales weapon range and exploration sight both ways, with a hard block for big climbs.
  - There is no uphill damage penalty.
  - Crest cover (hills blocking shots) is deferred.
  - Details: Track D of `docs/3d-presentation-plan.md`.
- Controls follow real-RTS conventions:
  - a grid command card
  - number-row control groups
  - Stop, Hold Position, Attack-move, and Shift-queued orders
  - Rally points and Patrol are not planned for now.
- Fog of war uses black unexplored areas. Explored areas stay visible after scouting instead of reverting to gray shroud, and units/buildings in explored terrain remain visible in real time.
- First prototype buildings are Colony Hub, Barracks, Power Plant, Pylon, Extractor/Refinery, and Defense Tower.
- Gun Towers and Rocket Towers are preferred as in-place upgrades from Defense Towers. They keep wall-anchor behavior while adding weaponry and higher cost.
- First prototype units are Grunt, Cadet, Rifleman, Guardian, Rover, and Commander.
- Colony Hub is where new units spawn.
- Barracks controls what can be trained by level, allowed troop count, and upgrade unlocks.
- Guardian production should be unlocked by upgrading the Barracks itself. Vehicle Bay is the powered physical Barracks add-on for Rover/heavy-armor capacity.
- Power Plant generates power in a small radius and must be built near the Colony Hub. Underpowered buildings shut off.
- Pylons link power over long distances.
- Defense Towers create energy walls between compatible tower pairs; enemies must destroy or disable a tower to open the path.
- Enemy bases should rebuild and produce from limited resources, racing the player for additional wells, but Level 1 should do this slower than normal.
- Destroying either player's or enemy's Colony Hub releases a Medium Tank occupant as a permanent rule; hostile Hub occupants must be killed before mission completion.
- The first playable target is playable ugly: placeholder shapes are acceptable, no story cutscenes are required, and art direction can wait until gameplay works. Art direction is now active through the 3D overhaul.
- Explosive friendly fire exists; normal gunfire does not.
- First-pass combat balance should follow the old-school RTS formula: basic infantry die quickly, base structures take a long time to crack with small arms, armor shrugs off ballistics, and explosives are the siege lane.
- Ancient tech is out of scope for now.
- The tone is military-industrial with restrained future utility tech, such as rocket towers and laser-armed troops.
- Missions can have varied failure criteria: commander killed, main base destroyed, transport lost, convoy failed, required Grunt/equipment lost, or combined fail states. Timer-expiry mission failures are not planned for the first demo.

## Near-Term Priorities

0. 3D presentation overhaul (decided 2026-09-30). The order of work is in `docs/3d-presentation-plan.md`.
   - **Track A:** fix building footprints and pathfinding. Real outline shapes, buildings as physical walls, spawn from the Hub exit, clearance-aware cached nav grid, separation, and a path-request budget. This is needed regardless of 3D and lands first. A0 (fixed-step simulation), A1 (shape-accurate footprints), A2 (clearance-aware nav grid, with A4 reachability labels and A5 path straightening), and A3 (authored Hub exit, safe production fallback, and AI door protection) have implemented baselines. Next: A6 separation, A6b shared group paths, A7 request budgets, and A8 attacks against blocking buildings.
   - **Track B:** overhaul controls and hotkeys to real-RTS conventions (grid command card, control groups, Stop/Hold/Attack-move/Shift-queue).
   - **Track C:** the 3D presentation, starting with a scale lineup and a crowd-performance spike on the Steam Deck, then 3D greybox parity.
     - The repeatable crowd test exists (`tools/crowd_test.ps1`, see `docs/engineering-standards.md` "Crowd Test"). Next for performance: run it on a real Steam Deck, then compare renderers, Linux/Proton and far-zoom icons as specified in `docs/3d-presentation-plan.md` "Order Of Work". Desktop runs cannot satisfy that gate.

1. First Landing tactical route closeout
   - Treat the user-completed win run as the first playable proof for the current greybox slice.
   - Keep Commander-loss verification lightweight through the F7/debug path unless natural combat loss exposes a distinct bug.
   - Prove the enemy Pylon weak point, central well retake, tower-wall route, and attack pacing from data-backed checks and manual notes.
   - Patch only controls, readability, pacing, data drift, or localization issues that block the existing mission loop.

2. Validation and scaffold upkeep
   - Keep Godot .NET and .NET SDK versions documented.
   - Keep the project compiling after each implementation pass.
   - Keep content validation passing as data grows.
   - Expand automated checks only when they protect deterministic behavior found during playability passes.
   - Keep the headless Godot interaction regressions in standard validation and use fresh art-check receipts when reviewing changing study exports.

3. Mission grammar and architecture hardening
   - Make the next authored mission cheaper to add before introducing another broad gameplay layer.
   - Keep the Barracks Guardian upgrade path data-driven enough for Level 2 without expanding into a broad research tree.
   - Keep reusable start-pattern support for deployed, player-built, partial-base, allotted-troop, and no-base missions covered by validation and smoke checks.
   - Split or justify large hand-written files that are already over the review trigger, especially `Main.cs` and broad smoke coverage.
   - Preserve the simulation/presentation boundary while adding mission templates, validation helpers, scenario-specific tests, event trigger coalescing, and localization-key paths for mission presentation.
   - Harden the F5 map editor/tuner only where it helps internal route and balance proof; keep save writes guarded by diff preview and keep modder packaging as later scope.
   - Reopen destructible bridge scope narrowly for Mission 2's island-well rebuild, with bridge data living on maps and Grunt repair using the existing repair verb.

4. Level 2 planning target
   - Build a resource-race mission with more strategic base-building terrain: cliffs, water, chokepoints, and Defense Tower wall opportunities.
   - Use Level 2 as the likely first Barracks Guardian upgrade mission if that does not overload the resource-race proof.
   - Keep the first enemy same-tech and same-building for now, using red or alternate-color presentation.
   - Use environmental layout and resource competition before adding Med Hall, Repair Pad, or Artillery.

5. Demo mission spine
   - Treat `docs/content-roadmap.md` as the working five-mission demo outline.
   - Build Level 3 around Vehicle Bay/Rover, then lock Level 4 Broken Outpost and Level 5 Frozen Breakout as greybox starts.
   - Put the demo readability/localization pass before the private playtest build.

6. Release runway
   - Keep `docs/release-roadmap.md` current as build tooling appears.
   - Add packaged-build checks before any public demo.
   - Separate prototype completeness from sellable release readiness.

## Milestone 0: Foundation Docs and Decisions

Goal: make the project understandable before code hardens.

Deliverables:

- project identity doc
- technical architecture doc
- engineering standards doc
- product roadmap
- stack decision
- scaffold plan
- First Landing mission spec
- system contracts
- content data spec
- implementation checklists
- first-mission assumptions
- grunt-importance direction
- first enemy faction direction
- commander-as-unit direction
- refinery/extractor economy direction
- fresh-scenario campaign direction

Exit criteria:

- a contributor can explain the game in one minute
- open design questions are explicit
- the first scaffold has a clear target

## Milestone 1: Greybox Prototype

Goal: prove basic RTS interaction and base construction.

Current status: the greybox base/control loop is functionally present. Remaining work here should be treated as bug fixing or evidence capture, while new gameplay direction should land under Milestone 2 unless it directly repairs controls, construction, power, resources, fog, or command readability.

Systems:

- camera pan/zoom
- selection
- move command
- simple unit/building entities
- Colony Hub spawn location
- Barracks training rules, troop cap, and powered add-on unlock path
- Power Plant radius and underpowered shutoff
- Pylon long-distance power linking
- extractor/refinery on a resource well
- Defense Tower energy wall links
- in-place Defense Tower upgrades into armed tower variants
- construction with recruitable grunt units
- first fog-of-war pass
- shape-accurate building footprints (real outline plus a small buffer) with no visible grid; buildings can wall off routes

Exit criteria:

- the player can establish a tiny outpost
- power radius affects placement or function
- resource extraction feeds construction
- unpowered buildings visibly shut off

## Milestone 2: First Landing Mission

Goal: prove the core mission loop.

Current status: active. A user playtest has completed a win run in the current slice, and deterministic smoke coverage proves the Commander-loss/debug path. The next validation target is repeatable mission routing: central well retake, forward enemy power strike, tower-wall opening, and readable pressure.

Mission arc:

1. start already landed
2. get bearings around the base and commander
3. build power plant, pylons, and barracks
4. extract resources
5. survive pressure
6. scout through black unexplored fog of war
7. destroy all enemies on the map
8. win or fail clearly

Systems:

- mission objectives
- enemy raid event
- basic combat
- building damage
- player-commanded Grunt repair for damaged friendly structures
- win/loss conditions
- at least one non-base-destruction failure criterion
- on-map commander defend condition
- enemy rebuild/production from limited resources
- central contested well
- enemy pylon weak point that can disable an enemy tower route
- permanent Colony Hub Medium Tank occupant release that blocks completion until hostile occupants are destroyed
- Guardian anti-armor infantry tuning proven against Medium and Heavy Tanks without making Guardian a better anti-infantry Rifleman
- defense tower wall path-blocking
- HUD objective tracker

Exit criteria:

- the mission can be completed start to finish
- the player understands what went wrong when failing
- the colony and combat sides both matter

## Milestone 3: Mission Grammar and Architecture Hardening

Goal: make new authored missions maintainable before the project adds more mechanics.

This milestone is intentionally not a content-expansion milestone. It exists because the first mission now proves enough runtime truth that future work needs stronger seams before Level 2 grows.

Architecture work:

- split or explicitly justify hand-written files over the 900-line review trigger
- separate broad smoke coverage into mission/scenario-focused checks when it starts slowing diagnosis
- create a repeatable mission data pattern for markers, starting entities, resource wells, objectives, failure conditions, and AI profile
- keep the Barracks Guardian upgrade schema/runtime path covered by smoke checks and mission data
- support deployed starter base, player-built base, partial damaged base, allotted/irreplaceable troops, and no-base force start patterns without scene-copying
- define first-pass map logic for terrain regions, passability, readable base/expansion pockets, resource basins, chokepoint markers, and explicit restricted-build scenarios
- define first-pass map-object logic for destructible/repairable bridges without creating a generic neutral-object content layer
- harden the in-game F5 map editor/tuner as the internal terrain and marker authoring aid, including region/marker/object inspection, visible creation tools, resize handles, legend clarity, optional pathing-blocked sampling, clipboard snippets, guarded diff-preview source saves, validation, undo/redo, mission switching, and in-memory mission re-init
- add event trigger grace/cooldown/coalescing so normal early build milestones cannot fire stacked immediate raids
- define localization-key paths for briefings, objectives, warnings, map callouts, failure/success text, retry hints, and tactical notes
- keep all new mission rules in simulation/data layers rather than Godot scene-only code
- add or document root-level validation commands so future runs do not depend on remembered command sequences
- keep localization keys mandatory for new objective, warning, command, and blocked-action text

Exit criteria:

- Level 2 can be added mostly through data plus narrow simulation/presentation seams
- map data can express blocked terrain, readable base/expansion areas, resource basins, tower-wall chokepoint candidates, and explicit restricted-build maps without relying on scene-only placement, and the F5 editor/tuner can inspect those authored facts during a running mission
- map object data can express Mission 2 bridge crossings, and smoke coverage proves intact/broken/repaired bridge passability
- Barracks Guardian upgrade is the Level 2 Guardian unlock path in runtime, data, and smoke coverage
- mission starts can support the approved demo shapes without duplicating scene setup logic
- `Main.cs` and smoke coverage have clear ownership, split points, or a documented reason to stay together; current code has command-panel helpers split to `Main.CommandPanel.cs` and mission smoke grouped into scenario files
- scenario checks can prove a mission route without replaying every unrelated system assertion; current smoke coverage proves a Mission 2 base/Extractor/Barracks/Pylon-corridor/Guardian route
- event triggers have grace/cooldown or coalescing rules before Level 2 relies on multiple base-building pressure triggers; current Mission 2 data coalesces Barracks and first Extractor into one small pressure beat
- mission-presentation fields have a localization-ready data path; current mission data carries briefing, start objective, success, and failure keys
- no new major mechanic has been added just to make the roadmap look larger

## Milestone 4: Level 2 - Wells at the Ridge

Goal: prove player-built strategic base pressure through terrain and resource competition, with a Barracks Guardian upgrade as the likely first powered unlock if the mission can carry it.

Mission shape:

- same-tech human opponent using player-like structures and units with red or alternate-color presentation
- the player builds and places the base instead of starting with a finished base
- scarce resource wells that force a race for expansion timing
- a central island well with destructible bridges on its west and east approaches. Either side can secure a crossing and send a Grunt to repair it
- cliffs, water, or other impassable terrain that create readable chokepoints without requiring complex terrain simulation
- larger battlefield spacing than Level 1, with the enemy base far enough away that expansion and scouting matter before the base assault
- central bridge fights plus northern and southern exploration lanes that can reveal enemy movement instead of making the mission a straight middle-lane push
- authored clearings and resource basins that make base expansion readable without becoming hidden build whitelists
- Defense Tower wall placement that matters because of the terrain, not because a tutorial says so
- enemy power dependencies and extractor routes that can be scouted and attacked
- early enemy patrols can visit two or three authored exploration areas before the main attack timer, with no omniscient HUD warning about their plan
- likely first Barracks Guardian upgrade, justified by enemy armor, hardened defense, or tower-anchor pressure; enemy Guardian production must use the same runtime upgrade gate instead of pre-granted access
- pressure triggers do not stack immediate raids when normal base-building milestones happen close together
- quick RTS failure/retry expectations rather than persistent campaign consequences
- no Vehicle Bay requirement
- no Med Hall, Logistics / Repair Pad, or Artillery unless one is clearly needed to make the mission work

Exit criteria:

- the player makes a real choice between expanding, walling, repairing, or attacking
- the resource race is legible before it becomes punishing
- at least one chokepoint can be shaped with Defense Tower walls
- a collapsed bridge changes the fight. The enemy can take an open flank, secure a bank and repair the bridge with a Grunt, or pursue another reachable goal until conditions change
- blocked terrain affects placement and/or movement in a way smoke checks can prove
- early patrols make top/bottom scouting worthwhile without replacing the main resource-race pressure
- Guardian production remains a specialist answer if the Barracks upgrade enters this mission
- infrastructure strikes matter without requiring a new faction or story system
- the mission proves a second repeatable level-design pattern after First Landing

## Milestone 5: Level 3 - Mobile Response

Goal: prove Vehicle Bay / Rover production through a mission where mobility, scouting distance, route pressure, or response timing matters without replacing infantry.

Deliverables:

- an authored mission where the Vehicle Bay matters as a powered physical add-on
- Rover production or Rover access earned through mission setup rather than assumed globally
- route, scouting, transport, crush, or vehicle-pressure design that makes Rover access useful without invalidating infantry
- at most one support/siege system from Med Hall, Logistics / Repair Pad, or Artillery Battery if the mission proves a hard need
- enemy use of the same tech family unless a later art/design pass deliberately changes that

Exit criteria:

- the player understands why the Vehicle Bay exists
- Rover remains utility/mobile pressure, not a replacement for the infantry roster
- power disruption can affect the unlock path
- the mission adds tactical identity without broad roster bloat

## Milestone 6: Level 4/5 Greybox Lock

Goal: lock the last two demo mission starts and proof loops before packaging/readability work dominates.

Deliverables:

- Level 4 Broken Outpost greybox start: partial damaged base, broken power, Grunt repair, powered hack/control of defense equipment
- Level 5 Frozen Breakout greybox start: no-base force, snow route, extraction/siege objective, authored siege equipment or Artillery Battery scenario object
- preferred support/siege pair only: powered Grunt-hacked defense equipment in Mission 4 and Artillery/authored siege equipment in Mission 5
- Med Hall, Logistics / Repair Pad, Neutral Repair Platform, timer-loss missions, player loadouts, broad campaign tech tree, and broad tank roster remain cut from the first demo
- per-mission failure conditions are clear before implementation expands the missions

Exit criteria:

- Broken Outpost proves recovery/equipment-takeover shape without becoming a long escort slog
- Frozen Breakout proves no-base finale shape without temperature survival or full-mission timer failure
- each Level 4/5 mission has one primary proof target, start state, failure rule, enemy pressure note, and presentation need
- no new support/siege system is added outside the approved pair
- no mission depends on lore or cutscenes to explain its mechanical purpose

## Milestone 7: Demo Readability and Localization Pass

Goal: make the five-mission demo understandable without developer narration.

Presentation/readability work:

- concise field-command briefing for each mission
- objective tracker text that uses verbs and names critical fail objects before they can fail the mission
- classic RTS warnings for known events only
- sparse map callouts for wells, ridges, chokes, equipment, and extraction/siege areas
- truthful success/failure text with short tactical retry hints where useful
- localization keys for briefing, objective, warning, map callout, failure, success, retry, and tactical-note strings
- quick restart/quit flow checked across the demo

Exit criteria:

- a player can understand the current objective and failure cause in each mission
- hidden enemy plans are not announced through UI copy
- all new player-facing mission-presentation copy is localizable
- the demo can be read as a five-mission arc without story cutscene dependency

## Milestone 8: Playtest Build

Goal: let a small private tester play without the developer narrating.

Code and tool work:

- package a Windows build from Godot
- expose repeatable build/run commands or documented steps
- add basic settings for resolution/window mode, input basics, and volume
- add restart/quit flow
- add visible version/build info
- document log or crash-report location
- add a playtest feedback template

Exit criteria:

- a tester can launch, play, fail, restart, and quit without editor access
- one 20-30 minute session produces useful feedback
- known issues are tracked in writing

## Milestone 9: Public Demo / Itch Build

Goal: prepare a public or semi-public downloadable build through itch.io.

Current public-build decision: the first public artifact should be a demo covering the first five levels. The project is still pre-demo; the current greybox First Landing work should not be marketed as the public demo, and repeatable level-design proof is still missing.

Code and tool work:

- create repeatable Windows export steps
- create a release folder layout that contains only shippable files
- version build filenames and in-game build display
- prepare an itch upload path using `butler push`
- test a clean download/install/run path

Store/page work:

- itch page draft
- screenshots from the actual build
- short description that matches the build
- install notes and known issues
- minimum supported OS/hardware notes

Exit criteria:

- the Windows build can be downloaded and run outside the repo
- the itch page does not claim features missing from the build
- strangers can give gameplay feedback instead of setup feedback

## Milestone 10: Steam Page Candidate

Goal: prepare for Steam visibility before a full release claim.

Code and tool work:

- keep a stable demo or playtest branch
- ensure the build includes every feature claimed on the page
- add a release checklist that separates store-page readiness from build readiness
- decide whether Steam starts with a demo, playtest, Early Access candidate, or full release candidate

Store/page work:

- capsule/key art plan
- screenshots from current build
- short trailer or gameplay capture plan
- truthful feature list
- Steam tags and genre positioning
- Coming Soon timing plan

Exit criteria:

- store claims match the playable build
- Steam submission work has a checklist
- missing features are not hidden inside marketing copy

## Milestone 11: Steam Demo or Early Access Candidate

Goal: submit a build and page that can survive platform review.

Code and tool work:

- packaged Windows build on a release branch
- repeatable Steam build upload steps
- clean first-run flow
- settings, restart, credits, license notes, and support info
- crash/log capture documented
- release notes and known issues

Store/platform work:

- complete Steam store presence checklist
- complete Steam game build checklist
- submit store page before build review
- account for review time and Coming Soon visibility

Exit criteria:

- the store page and build describe the same game
- the build launches and plays outside the editor
- remaining blockers are platform/process issues, not missing basics

## Milestone 12: Sellable Release Candidate

Goal: make a build that can reasonably be sold.

Code and tool work:

- final release branch
- versioned build artifact
- clean install/uninstall behavior
- save/load or clearly documented mission-run expectations
- stable performance on target hardware, with the Steam Deck as the floor
- final credits and license audit, including Mixamo and CC0 asset provenance
- post-launch patch process

Store/business work:

- final screenshots and trailer
- final store copy that matches the build
- price decision
- support/contact path
- launch discount decision if applicable
- first-patch plan

Exit criteria:

- a buyer can install, play, understand, quit, relaunch, and get support
- the repo can reproduce the release build
- the build is honest enough to sell, not just useful for feedback

## Later Tracks

These are not first-prototype commitments:

- missions beyond the first five-level demo
- second faction
- campaign layer
- persistent expedition progression, only if mission-first structure earns it
- sandbox/skirmish
- modder-facing map editor distribution and safe map-pack loading after the internal editor/tuner proves useful
- hand-authored terrain art beyond the data-generated 3D terrain (`docs/3d-presentation-plan.md`)
- mod support
- multiplayer

## Open Decisions

- Final footprint outlines and buffer value (first-pass sprite-based outlines and a uniform 0.25 buffer landed in Track A1; retune them when 3D models export real outlines), plus unit `collision_radius` values (current movement radii are 0.60 for infantry, 1.30 for the Rover, 1.51 for the Medium Tank and 1.80 for the Heavy Tank).
- Grunt replacement cost relative to basic combat units.
- Exact Level 3 route/map shape for making Vehicle Bay/Rover matter without replacing infantry.
- Exact Guardian Retrofit cost, build time, and Grunt-count tuning after Level 2 playtests.
- Exact Mission 2 bridge durability, repair rate, repair cost and when the enemy should invest in a repair instead of taking a detour.
- Exact Artillery/authored siege implementation for Mission 5. Current first-demo support/siege direction is powered Grunt-hacked defense equipment in Mission 4 plus Artillery/authored siege equipment in Mission 5. Med Hall, Logistics / Repair Pad, and Neutral Repair Platform are cut from the first demo unless playtests deliberately reopen them.
- Exact Level 4 and Level 5 encounter layouts and failure-condition details.
- Whether Steam starts with the public five-level demo, a separate playtest branch, or a later Early Access candidate.
- Whether the first paid release targets itch.io first, Steam first, or both after the demo proves itself.
- Exact elevation numbers after Level 2 playtests: range/sight scaling per meter, the clamps, the hard-block height, and the maximum walkable slope. Also whether crest cover (hill crests blocking shots) is worth adding.
- When buildings start blocking shots, and what a soldier does when a wall is in his way. Today shots pass through buildings. [Kneeling and cover](system-contracts.md#combat-system) are in, and seeing over low cover from high ground waits for elevation.
- Whether the optional Gaea terrain dressing pass becomes the standard for map shorelines, cliffs, and borders after a side-by-side trial on Wells at the Ridge in P2.
