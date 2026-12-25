# Stratezone System Contracts

This document defines first-pass behavior contracts for the prototype systems.

The contracts are implementation-ready enough to prevent guessing, but intentionally not final balance. Placeholder numbers are tunable and should be replaced by content data once the first scaffold exists.

## Documentation Role

- **Doc role:** Active source of truth for first-pass system behavior.
- **Owns:** system responsibilities, boundaries, inputs, outputs, and prototype acceptance checks.
- **Does not own:** final code layout, final stats, final art, or mission-specific pacing.
- **Read when:** implementing simulation systems, writing tests, or checking whether a scene script owns too much gameplay logic.
- **Do not read for:** player promise, broad roadmap, or Godot setup.

## Global Rule

Simulation owns game truth. Presentation reads it.

Simulation owns resources, power, grunts, jobs, combat outcomes, fog truth, mission objectives, enemy production, and saveable state. Presentation owns 3D models, animation, selection visuals, particles, camera, audio, and UI rendering.

Scene scripts may submit commands and display results. They should not secretly become the only place where rules live.

## Simulation Timing and Commands

- Gameplay advances in whole 50 ms steps (20 Hz baseline) on all machines. `Step()` and `Advance(seconds)` share this behavior; no caller supplies a variable gameplay delta.
- The integer step index owns elapsed simulation time. Offline advancement carries the remainder and does not skip steps.
- Player commands capture IDs and values at submission, execute FIFO at the next step boundary, and revalidate against current resources and entity validity. Queueing is not success; command receipts report the result. Placement also rechecks the captured builder is alive and can construct.
- Cancelling placement removes its unexecuted command without spending resources or disturbing other queued orders. A replacement placement can be submitted immediately; receipts from cancelled placements cannot change the new placement state. Executed commands cannot be cancelled retroactively.
- The real-time host runs at most four catch-up steps per frame. Severe excess wall time is discarded with a developer diagnostic; no combat, production, or economy time is silently fast-forwarded. Editor pauses and mission replacement do not accrue gameplay debt.
- Rendering interpolates copies of successive step positions/headings. Health, damage, fog knowledge, resources, and command legality use current simulation truth. Picking uses displayed positions, then commands operate on entity IDs.
- New entities start with matching previous/current poses. Mission changes clear history and pending commands. Terminal missions reject new commands and stop the clock. Editor exit still reinitializes the mission from current edits.
- Movement consumes its full distance budget across waypoint transitions, including crush checks on each traversed segment. Each vehicle damages a given crush target at most once per simulation step, even when both segments of a corner touch it. Separate vehicles and later steps can each deal damage again.
- The final tick rate remains subject to Deck performance and responsiveness testing. Higher display refresh rates do not increase simulation frequency.

## Power System

Owns:

- powered territory
- building power requirements
- Power Plant radius
- Pylon links
- power shutoff state
- build-radius support where relevant

Prototype behavior:

- buildings that require power shut off when unpowered
- Power Plants create local powered area
- a Power Plant must be built near its faction's live Colony Hub, so remote sites depend on a Pylon chain; losing the Hub later does not shut existing plants down
- Pylons extend or link power over longer distances
- power affects both placement strategy and building function
- power state must be visible to UI/debug surfaces

Tunable placeholders:

- Power Plant local radius: one starter base with room for a Heavy Tank between buildings; current prototype value is 10 content units
- Power Plant distance from the Hub: current prototype value is 16 content units, from the Hub's center to the nearest part of the plant's outline
- Pylon link range: short enough that a remote site takes a chain of two or more Pylons, each one a target; current prototype value is 20 content units at 60 materials per Pylon
- power update cadence: immediate or near-immediate after construction/destruction

Player feedback:

- every live link between a player's power sources is drawn as a cable, including spare links that keep a chain running when one Pylon dies
- enemy cables follow the same visibility rule as enemy buildings
- while placing, the preview shows existing power fields, the reach of the building in hand, and a dashed line to every source or tower it would connect to
- the preview uses the same rules as the finished building, so it never promises a link that does not form
- selecting a powered Pylon shows how far it can link
- while placing a Power Plant, the preview shows the ground around the Hub where it may go
- a red preview says why beside it. The land and the player's own base are checked first: terrain, clearing, Hub distance, required neighbor and power. What stands on the spot comes after that. When the cause is something the player has not scouted, it only says to scout first, unless he could work out a reason of his own. A click on a red spot gives the same reason as the preview. An unscouted well therefore looks and reads the same before and after the enemy takes it
- the preview also shows links that come back: a new Pylon or Power Plant is drawn connected to the dark Pylons it would feed again

Acceptance checks:

- destroying or disabling a Pylon can unpower downstream buildings
- a Power Plant cannot be built away from the Hub, and one plant does not extend the limit for the next; both factions follow the rule
- an unpowered Barracks cannot provide production/unlock function
- an unpowered Barracks add-on stops contributing its unlock or capacity effect
- an unpowered tower wall anchor drops its wall segment

## Construction and Placement

Owns:

- build legality
- shape-accurate building footprints and the small placement buffer
- Barracks add-on adjacency legality
- in-place tower upgrade legality
- grunt construction jobs
- repair jobs
- powered expansion constraints

Prototype behavior:

- placement should feel freeform, with no visible grid
- **Construction needs access.** On either side, the Hub's exit or a living friendly unit has to be able to reach the outline of the new building, by the smallest unit's radius. Power can cross a wall. A builder needs a way around it or a foothold on the other side. Rebuilding at a marker follows the same rule.
- **Footprint shape.** Each building's footprint follows its real ground outline (convex polygons plus circles for round parts) plus a small uniform buffer that keeps models from touching. Generic circles or squares are not acceptable stand-ins.
- **One shape everywhere.** Placement, pathing, the placement ghost, click-picking, and weapon/repair ranges to buildings all use the same footprint. Range to a building is measured to the nearest point on its outline.
  - The same applies to splash damage, a tower's own reach, power fields (a building is powered when a power field reaches any part of its outline), resource-well reservation, and add-on adjacency.
  - Pylon links and energy-wall links still measure center to center.
  - Building sight reaches the fallback distance past the farthest point of the outline.
  - The 2D sprite view also accepts clicks on the drawn sprite, because a tall sprite extends past its footprint. The 3D view picks the model.
  - Implemented in Tracks A1 and A2. Pathing uses an 8 px clearance field, so visible gaps and walkable gaps agree within about one cell.
- **Buildings are physical walls.**
  - Units cannot pass through a footprint. Reject foundations outside the playable bounds or on a live unit. Check the full deployment radius to protect a vehicle's nose and tail. Recheck active paths when obstacles change. Friendly units steer around one another on open ground and spread at arrival. Treat crowding as soft in tight passages so allies cannot permanently seal a route. Enemy crush contacts still apply.
  - A gap between buildings is passable only if the unit's `collision_radius` fits.
  - Players and enemies may wall off routes with buildings or trap themselves with a bad layout. There is no guaranteed walking lane.
  - The enemy AI must not wall off its own Colony Hub exit by accident. It skips any candidate placement that would block the authored exit or cut its path to the internal AI rally point for the smallest unit. If that route was already cut, rebuilding may continue.
- **Spawning.** Units produced at the Colony Hub spawn at its authored `exit_point` outside the footprint and take a short step away from the door.
  - Both factions use the same fixed building orientation. The ramp toe stays fixed. A long vehicle shifts forward enough to clear its rear. Crowding can move a spawn to a nearby opening.
  - The spawn must fit the produced unit's `collision_radius`. A blocked exit uses the nearest safe cell within 32 square navigation rings (256 px along either grid axis), with a legal escape segment from the exit. It cannot cross another obstacle to put the unit outside a sealed pocket.
  - If no safe spawn exists, the paid, completed order stays at the front of its producer's queue and retries when navigation obstacles change. A crowd alone causes a periodic retry. Reserve room for the whole hull at rest, live units of either side and other departures, then fan out to separate reachable stops. Training-complete events fire only when the unit appears.
  - A unit spawned in a walled pocket stays there until a route opens. Destruction releases units from the vacated site onto nearby free ground. Defer a blocked release and keep any required enemy occupant outstanding until it appears.
- The implementation plan for these rules is Track A of `docs/3d-presentation-plan.md`.
- grunts construct buildings by player command
- grunts construct Barracks add-ons adjacent to the Barracks by player command
- grunts can upgrade a Defense Tower into an armed tower variant in place when the player pays the cost and requirements
- grunts can repair during danger if the player commands them. The order wins over running away, also from a hit that landed just before it. The next hit can make a badly hurt Grunt run again
- a repairing Grunt works from just outside the building's nearest wall. A Grunt that cannot get within reach, for example a building sealed in by others, drops the order instead of retrying forever.
- repair spends materials based on missing health; the cost scales with percent destroyed instead of being free or flat-priced
- construction should fail clearly if unaffordable, blocked, or outside legal support

Tunable placeholders:

- building buffer: small and uniform (starting proposal 0.25 content units). It only keeps models from touching; it is not an anti-cramming or walkway rule.
- unit `collision_radius`: per unit type, so a gap a Rifleman fits through can still stop a tank. First pass: infantry 0.6, Rover 1.30, Medium Tank 1.51, Heavy Tank 1.80.
- build time: short enough for a 5-10 minute Level 1
- repair rate: useful but not combat-dominating
- repair cost: proportional to missing health and cheaper than full replacement unless playtests prove repair is too safe

Acceptance checks:

- a grunt can start and complete a build job
- a Barracks add-on must be adjacent to a valid Barracks
- a Defense Tower can upgrade in place without losing its wall-anchor identity during the upgrade
- repairing a lightly damaged building or unit costs less than repairing a nearly destroyed one
- repair cannot spend materials below zero
- blocked placement is rejected
- the player cannot build behind a standing wall, and can as soon as it falls
- an unpowered or unsupported build decision is rejected or clearly marked inactive according to the final implementation choice

### Destroyed-Building Reveals

Prototype behavior:

- destroying either faction's Colony Hub releases one same-faction Medium Tank marked as a Hub occupant; hostile Hub occupants block mission completion until killed
- destroying either faction's Barracks quietly releases three same-faction Cadets
- destroying either faction's Power Plant quietly releases one same-faction Cadet
- Barracks and Power Plant Cadets are not Hub occupants and should only gate victory as normal live enemies
- Barracks and Power Plant material trade should still favor the attacker; the reveal creates a closeout fight, not an economic punishment for infrastructure strikes
- these reveals are on-map consequences only, with no HUD copy, briefing mention, map callout, localization key, or reveal event

Acceptance checks:

- each configured destroyed-building reveal spawns the configured same-faction unit count once
- Hub Medium Tanks are marked as occupants and hostile occupants block mission completion
- Barracks and Power Plant Cadets are not marked as occupants
- buildings without a destroyed-reveal rule spawn nothing
- destroyed-building reveals do not emit a player-facing simulation event

## Resource System

Owns:

- one limited resource for the prototype
- resource well capacity
- extraction rate
- storage or available balance
- spending on buildings, grunts, and troops

Prototype behavior:

- wells are scarce and can deplete
- open wells are reserved for Extractor/Refinery placement; other buildings cannot cover them
- An overlapping Extractor preview snaps to the nearest compatible well, free or not. Snapping only to free ones would give away a claim the player has not seen. Validate power, clearance and terrain at that center and build there. Destroying the machine leaves the terrain and the well in place.
- active Extractor/Refinery buildings trickle income
- destroyed or unpowered extractors stop income
- destroyed extractors release their resource well claim so either side can rebuild on the well
- the enemy spends from limited resources too
- Level 1 includes one contested central well

Tunable placeholders:

- starting resources: enough for first power and production
- well capacity: enough to matter in a short mission
- trickle rate: readable, not bursty

Acceptance checks:

- income stops when a well depletes
- non-extractor buildings cannot be placed over an open resource well
- income stops when the extractor is destroyed or unpowered
- a destroyed extractor no longer blocks placement on that well
- spending cannot go below zero

## Grunt System

Owns:

- grunt units
- build jobs
- repair jobs
- flee behavior
- grunt loss consequences

Prototype behavior:

- grunts are expensive recruitable units
- grunts have no combat utility
- grunts require player command for construction and repair
- a badly hurt grunt drops its work and runs from whoever shot it. A direct move order still wins
- losing all grunts is recoverable if the player can afford replacements
- grunts spawn from the Colony Hub when Barracks rules allow training

Tunable placeholders:

- grunt cost: expensive relative to Rifleman
- grunt health: low to medium
- flee trigger: shot at or below 55% health. Lower values left no time to escape a First Landing raider
- flee distance: about 9 m, straight away from the shot where the ground allows

Acceptance checks:

- a grunt does not attack enemies
- a badly hurt grunt runs when shot, and a healthy one does not
- a grunt can build and repair when commanded
- a grunt can build a Barracks add-on or tower upgrade when commanded and requirements are met

## Barracks Upgrade and Add-on System

Owns:

- Barracks upgrade state
- Barracks adjacency requirements for physical add-ons
- powered add-on state
- training unlock effects
- troop capacity effects
- level-specific add-on availability

Prototype behavior:

- Guardian training is unlocked by upgrading the Barracks itself where the mission allows it
- Vehicle Bay unlocks Rover training and expands heavy-armor capacity where the mission allows it
- Level 1 silently hides and locks Vehicle Bay; it should not appear as a disabled player command in the first mission
- physical add-ons require power; unpowered add-ons stop providing unlocks or capacity until power returns
- the Guardian unlock requires the Barracks to stay powered
- expanding the Barracks should create a power and production decision rather than a broad abstract research tree

Tunable placeholders:

- Guardian Barracks upgrade cost: meaningful but not mission-stalling
- Vehicle Bay footprint: small enough to fit near a starter Barracks but large enough to create placement pressure
- Vehicle Bay cost: meaningful but not mission-stalling
- heavy-armor capacity delta: mission-specific

Acceptance checks:

- a powered upgraded Barracks unlocks Guardian training where the mission allows it
- a powered Vehicle Bay unlocks its allowed vehicle/heavy-armor capacity effect
- unpowering the Barracks or add-on removes its effect without destroying trained units
- destroying a required add-on removes its effect and makes the Barracks visibly degraded in UI/debug output

## Combat System

Owns:

- attack legality
- damage
- cooldowns
- range
- death
- target selection
- friendly fire rules

Prototype behavior:

- basic infantry follow the meatgrinder rule: they die quickly when caught out of position
- the simulation resolves hits and cooldowns at attack time and records the incoming source ID and origin for presentation. A visible 3D Rifleman can show the shot and impact in place of the old tracer overlay. Animation timing and visual surface intersections never change damage, range or visibility.
- Medium and Heavy Tanks are resistant to ballistic fire and force energy, explosive, crush, or other anti-armor answers
- Cadet is the cheapest and fastest trainable combat unit, with lower cost, health, and damage than Rifleman
- Rifleman is the baseline basic combat unit, still fast to train but a small step up from Cadet in cost, durability, and damage
- Guardian is beefier, slower to train, more expensive, and specialized for anti-armor / anti-defense work; it should not become the default answer to basic infantry
- Rover scouts and cannot shoot, but can run over enemy infantry
- Medium and Heavy Tanks can run over enemy infantry on direct move orders
- Commander is fragile, controllable, pistol-only, and mission-critical
- buildings preserve siege pacing: basic infantry can harass weak infrastructure, but base-cracking should require explosives, heavy units, or a major numbers advantage
- idle combat-capable units auto-fire at visible hostile units, including vehicles/tanks, in range; buildings require an explicit attack command
- idle armed units on both sides go after whoever shoots them, even from beyond their own range. If they cannot see the shooter they walk to where the shot came from. They give up about 9 m after the last hit. Troops on both sides then stay where the fight left them. The enemy's can be lured out this way, but after `lured_wait_seconds` (15) without a fight they walk back to their post. Until then no new attack or patrol takes them, but they can be sent to help a building
- idle armed player troops also go to help when a friendly unit or building is shot within their own sight range. Someone who is already fighting or following an order carries on with that. The Commander defends himself but never runs to help others. The enemy sends its own help by its doctrine instead
- a helper who finds a friend parked where he wants to shoot a building from takes the nearest free place beside him that is in range, and keeps it. A vehicle that attacks a building without a place in a formation does the same
- friendly splash starts no reaction, and units without a gun do not react
- the player's troops who shot a building down take on whoever comes out of it, from any side. Anyone with another order keeps to it, and the Commander stays out of it
- an enemy soldier on his way back to a post in cover walks all the way to it, not just near it. The player's troops stay out of cover until he moves them
- a group ordered to attack spreads out; whoever reaches his place and cannot shoot from there leaves it and goes straight for the target
- a unit that is as close to its target as it can get waits there until the target moves or the map changes. It does not search for the same route again
- direct move commands override idle auto-fire and fighting back until the move order finishes
- enemy committed attackers use the same weapon range as the player version of that unit; pursuit radius is only for choosing whether to chase
- explosive damage is strong against structures
- normal gunfire does not cause friendly fire
- explosive damage can cause friendly fire

Kneeling and cover, on both sides and on every map:

- Cadets, Riflemen and Commanders can kneel. The Guardian and the Grunt cannot. There is no prone
- the player's men kneel only on order, with `K` or the Kneel button. The same order gets them up again. Someone who is on his way finishes the walk and goes down there
- a man the player told to kneel holds his ground. He shoots whoever comes into range, but he does not chase, does not run to help and lets a target go that leaves his range. The next order to move gets him up, and he stays up where he arrives. An attack order for something in range keeps him down, and for anything farther away gets him up
- the enemy's men kneel by themselves once they have stood still for `kneel_delay_seconds`, which each enemy doctrine sets (2 today). A mission can override it, so an enemy can get better at this from level to level
- cover is any map region with a `cover` number. It helps infantry within 1.5 m of it, and only against shots that have to cross it, so walking around the side beats it. A region that soldiers can stand in, such as a crater, covers them from every side
- troops do not look for cover. It works when they are put there. A small shield above a soldier shows that he stands at some
- kneeling makes 25% of aimed shots miss and today's rocks 40%. Together they make 50% miss, which is the limit
- only ballistic and energy shots can miss, from units and towers alike. Explosions, running people over, vehicles and buildings are not affected
- misses are rolled with a memory: each hit makes the next miss likelier and each miss the next hit. Over time exactly the promised share misses, without long lucky or unlucky streaks. The same orders always give the same battle
- a miss still counts as being shot at: he fights back, and nearby friends help
- buildings do not block shots or give cover yet, and high ground does not see over cover yet

The rules are in `RtsSimulation.Cover.cs`, the numbers in `game/data/combat/combat_rules.json`.

Tunable placeholders:

- Rifleman health: about 45, enough for roughly 2-3 seconds of Rifleman-vs-Rifleman time-to-kill
- Cadet health and damage stay below Rifleman so it reads as a cheaper, weaker early troop
- Cadet recruit time: only a few seconds
- Rifleman recruit time: roughly 3-4 seconds in the intended fast classic-RTS feel, or only slightly slower than Cadet if final pacing changes
- Guardian recruit time: slower than Rifleman because it is a specialist
- Guardian health: medium
- Guardian damage: slightly below Rifleman as raw damage, worse than Rifleman into basic infantry, and more than twice as effective as Rifleman into Medium or Heavy Tanks because armor resists ballistics much harder than energy
- Commander health: low
- Medium Tank health: below Heavy Tank, with roughly half the practical Rifleman time-to-kill burden of the old heavy tank record
- Medium Tank shell: lower damage and smaller splash than Heavy Tank, leaving a full-health Rifleman near 30 percent health on direct hit
- Heavy Tank health: high
- Heavy Tank ballistic resistance: about 0.8 so Riflemen are nearly useless against heavy armor
- Heavy Tank energy resistance: -0.75, so it beats one Guardian and loses to three, which cost slightly less
- building explosive resistance: negative, while building ballistic resistance stays high enough to protect the siege ratio
- Colony Hub siege ratio: keep 1200 health and 0.25 ballistic resistance until playtests prove the base cracks too slowly or too quickly
- destroyed Barracks release three same-faction Cadets and destroyed Power Plants release one same-faction Cadet before final mission-state evaluation

Mission availability contract:

- Mission `available_unit_ids` is the trainable-unit truth for the slice, not just a UI hint.
- Level 1 trains Grunt, Cadet, and Rifleman only. The player may start with a Guardian, Rover, and Commander, but cannot train more of those units in Level 1.
- Level 1 does not expose Vehicle Bay to the player; it is silently locked and hidden.
- Enemy AI production uses the same mission trainable-unit list and should choose between valid affordable combat units instead of hardcoding one unit type.
- Later missions may enable Guardian production through a Barracks upgrade and Rover production through a powered Vehicle Bay where mission data allows it.

Acceptance checks:

- a Rover cannot shoot
- Rovers and tanks can instantly kill basic infantry with crush damage when moved through exposed enemy infantry
- a small Rifleman group cannot efficiently destroy a Colony Hub without siege support
- Riflemen perform poorly against Heavy Tanks because of high ballistic resistance
- Guardian energy fire, released Medium Tank shells, and Rocket Tower explosives outperform their ballistic counterparts against armored vehicles
- explosive damage can harm friendly units in range
- commander death triggers mission loss
- idle player combat units fire at hostile troops and tanks in range, but do not auto-target buildings
- direct move commands pull units out of building attacks and idle firefights instead of letting stale attacks trap the unit
- enemy Riflemen cannot deal damage from outside Rifleman weapon range just because a target is inside pursuit range

## Support and Siege Infrastructure

Owns:

- infantry healing rules
- vehicle repair-pad rules
- resource spending for active healing or repair
- artillery target legality
- artillery minimum range
- artillery friendly fire

Prototype behavior:

- Med Hall heals infantry within a radius, requires power, and spends resources only while actually healing.
- Logistics / Repair Pad repairs mechanical units parked on it, requires power, and spends resources only while actually repairing.
- Vehicle repair belongs to the Repair Pad or another dedicated infrastructure system. Grunts repair buildings only and cannot repair vehicles.
- Artillery Battery is fragile, expensive, powered, static, and cannot target enemies inside its minimum range.
- Artillery Battery is a siege tool for cracking bases and forcing assaults, not a self-defending turret.
- Artillery explosive damage can cause friendly fire.

Tunable placeholders:

- Med Hall heal radius: 5
- Med Hall heal rate: 4 health per second
- Repair Pad repair radius: 2
- Repair Pad repair rate: 5 health per second
- Artillery range: 16
- Artillery minimum range: 5
- Artillery damage: 95 explosive with area radius 3

Acceptance checks:

- an unpowered Med Hall or Repair Pad provides no healing or repair
- Med Hall spends resources only when healing damaged infantry
- Repair Pad repairs vehicles only when they are parked within the pad's authored repair radius
- Artillery Battery cannot fire at targets inside its minimum range
- Artillery Battery can damage buildings at long range and can harm friendly units in its blast radius

## Tower and Wall System

Owns:

- tower anchor compatibility
- wall link creation
- wall segment blocking
- wall removal when anchors are destroyed, disabled, or unpowered

Prototype behavior:

- Defense Towers create wall links with compatible nearby towers
- Gun Towers and Rocket Towers keep Defense Tower wall-anchor behavior
- Gun Towers and Rocket Towers are normally created by upgrading an existing Defense Tower in place
- upgrading a Defense Tower preserves its wall-anchor identity while the upgrade is underway, unless the tower is destroyed or unpowered
- tower walls block enemy pathing
- hostile tower walls block with enough clearance that units cannot slip directly between anchors
- hostile tower walls use a short end-cap buffer so an authored chokepoint can seal against nearby cliffs/water/blocked terrain instead of being bypassed by walking around the tower. The buffer is drawn as a faded end past each tower, in the preview and on the live wall.
- tower walls block movement, not line-of-fire; units may shoot through a wall if their weapon range reaches the target
- building placement cannot cut through an active wall gap
- pathing uses a cached 8 px clearance field around live building footprints, blocking terrain, and hostile wall segments. A unit passes where the clearance is at least its `collision_radius`. When a building appears or goes, only the ground around it is measured again.
- a unit standing in blocked space, such as a building placed on top of it, walks to its nearest passable cell with a legal escape segment. The escape may leave a blocker already intersecting the unit, but cannot cross another obstacle or hostile wall.
- a blocked or unreachable destination resolves to the nearest reachable point near it, and paths are straightened wherever the unit has line of sight
- attackers spread out around the point they shoot from. A place that water, a cliff or a wall cuts off from that point is not used, or the man would run around the lake to reach it.
- an order to somewhere sealed off by a hostile energy wall takes the unit up to the wall. An attack order carries on by itself when the wall falls; a move order ends at the wall.
- movement fallback does not count as reachability for AI dispatch or placement checks. Those checks require the requested point's component, or a reachable approach to a building's outline.
- straightening checks every crossed grid cell and diagonal corner; swept segments clear building outlines by the full unit radius and stay outside hostile wall bands
- tower placement should be expensive enough to matter
- Level 1 central choke can be blocked by tower-wall play

Tunable placeholders:

- wall link range: content-driven and short enough to require deliberate placement; current prototype value is 10 content units, about half a Pylon hop
- tower cost: meaningful investment
- wall update cadence: immediate or near-immediate after anchor state changes

Acceptance checks:

- two compatible powered towers create a blocking segment
- a Defense Tower can upgrade into a Gun Tower or Rocket Tower without opening a powered wall link
- destroying or unpowering either tower removes the segment
- enemies path around or attack through the opened route after a wall drops
- live wall gaps reject new building placement that would occupy the barrier lane
- authored wall chokepoints prove that the buffered wall ends overlap nearby impassable terrain and block the intended walk-around lanes
- a unit ordered to attack an enemy structure behind a wall stops at a reachable firing point instead of trying to path through the wall if the target is in range from that side
- if his place in the group and the straight way both end out of range, because another building or a wall is in the way, he walks to the nearest spot he can shoot from

## Bridge / Map Object System

Owns:

- map-owned bridge state
- bridge health and collapse events
- bridge passability contribution to pathfinding
- Grunt timed bridge repair/rebuild commands
- mission-level starting-health overrides for map objects

Prototype behavior:

- bridges are authored on `MapDefinition.map_objects`; they are not separate neutral-infrastructure records
- water or ravine terrain remains blocked, and an intact bridge creates the passable crossing through that blocked terrain
- when a bridge reaches zero health, it becomes broken, emits a `bridge_collapsed` simulation event, and no longer subtracts passability from the blocked terrain beneath it
- attackers of a bridge walk up to the part of it nearest to them, not to its middle
- bridge damage is explicit: only Ctrl + right-click orders it, and a plain right-click walks onto the bridge. Idle unit auto-fire should not target bridges as if they were normal hostile units or buildings
- a falling bridge kills every unit that stands on the part over blocked terrain, on both sides. Its ends on the bank stay solid ground.
- a Grunt can repair or rebuild a bridge by physically reaching its geometry and working over time. A collapsed bridge opens again only at full health. Work done so far is kept when the Grunt leaves.
- bridge repair chooses a reachable work point within 1.5 content units of that geometry. It may use the other bank when the nearest bank is sealed; if no work point is reachable, it drops the order rather than retrying every tick.
- bridge repair spends materials based on missing health percentage, matching the existing building repair cost shape
- until bridges have authored build costs or per-bridge repair overrides, full bridge repair costs 60% of bridge max health in materials
- Enemy attacks use an open detour straight away. On a rebuild round, consider a collapsed crossing if reopening it restores a profitable mission well route or reconnects an otherwise unreachable known target. Leave a redundant or unexplored crossing alone. The island claim timer, attempt limit and ownership checks still apply.
- Use one healthy Grunt at a time. Train one through ordinary production if needed. Budget the outstanding repair and any new Grunt, protect rebuilding funds and keep the Pylon reserve. The worker uses the same path, range, rate, material cost and full reopening threshold as the player's Grunt.
- If the bank is defended, spare troops can secure it when the odds support that fight. Keep the home defense and leave other routes available to attacks. Pull the worker back under fire or when the base is threatened. Reconsider on later rounds if the worker dies, the route changes or the bank clears. Either side can finish the work.
- the first pass must avoid bridge soft-locks: Mission 2 needs at least one player-repairable route to the enemy island/base objective
- the enemy should compare a detour with holding the approaches and sending a Grunt. It pays and works under the same rules as the player. This decision is still to be implemented

Tunable placeholders:

- bridge health: high enough that a few infantry shots do not delete the route instantly, low enough that a deliberate strike can collapse it
- bridge repair rate: similar to Grunt structure repair until bridge-specific feel tuning exists
- bridge repair cost: proportional to missing bridge health and cheaper than treating the crossing as a permanent loss; until bridges have an authored build cost, full bridge repair costs 60% of `max_health` in materials

Acceptance checks:

- intact bridge pathing can cross blocked water terrain
- broken bridge pathing cannot cross the same blocked water terrain
- Grunt repair can restore a broken bridge and pathing updates without restarting the mission
- a collapsed bridge at 90% health is still closed
- a falling bridge kills player and enemy units on it and nobody on the bank
- bridge collapse produces a stable simulation event key for localization
- Mission 2 remains completable after a bridge collapse if the player has a live Grunt and resources

## Fog and Scouting

Owns:

- unexplored areas
- explored terrain
- current vision
- scout reveal state

Prototype behavior:

- unexplored ground stays opaque under dark clouds, with a soft edge on the explored side
- explored terrain stays revealed
- enemies and structures in explored terrain remain visible in real time
- enemies that move into never-explored black fog are hidden
- no last-known enemy ghost markers are required
- Rover is the primary Level 1 scouting unit

Acceptance checks:

- black fog is removed after scouting
- terrain remains visible after exploration
- an enemy in explored terrain remains visible after the scout leaves
- an enemy in never-explored black fog is hidden

## Elevation

Decided 2026-09-30, debuting in Level 2. Height, slopes and building on slopes are built. **Height does not change weapon range or sight yet.** The implementation plan is Track D of `docs/3d-presentation-plan.md`, the map format is in [Land shapes](content-data-spec.md#land-shapes).

Owns:

- the ground height field built from authored map shapes (hill, ridge, plateau)
- slope passability
- height-scaled weapon range and exploration sight

Built:

- **Height is simulation truth.** Terrain art (including any Gaea dressing) follows the height field and never defines it. A map without height shapes has no height field and plays as before.
- **Slope passability:** ground steeper than 30° blocks movement for everyone, like a rock. There are no slope speed modifiers. A unit that ends up on a cliff anyway may climb off it.
- **Placement:** every part of the footprint needs ground of at most 8°. Otherwise the preview says it is too steep to build there.
- **Clicks go to the ground under the pointer.** Where a cliff hides something behind it, that is the cliff.

Planned:

- **Weapon range** scales with height difference Δh (shooter minus target, in meters). Starting proposal:
  - effective range = base × (1 + 0.06 × Δh), clamped to 0.6×–1.25×
  - a target more than 6 m above the shooter can only be hit from within 2 m horizontally
  - This applies to units and armed towers. There is no uphill damage penalty.
- **Exploration sight** scales the same way per fog cell. Cells more than 6 m above the viewer reveal only within 2 m. So plateau tops stay unexplored, and enemies there stay hidden, until scouted.
- **Hill crests do not block shots yet.** Crest cover is a possible upgrade after Level 2 playtests.
- **Tunables** live in content data (`elevation_rules`), not code constants.

Acceptance checks (the ones for range and sight wait for that step):

- effective range and sight match the formula at sample height differences, including both clamps and the hard block
- paths climb gentle slopes and route around steep faces
- an unexplored plateau top stays unrevealed from below until a unit climbs or gets within the close-reveal distance
- maps without hill shapes behave exactly as before

## Mission Objective System

Owns:

- active objectives
- win/loss checks
- mission-critical units
- mission state display

Prototype behavior:

- Level 1 win condition is destroy all enemies
- Level 1 loss condition is commander death
- destroying either Colony Hub releases a Medium Tank occupant; enemy Hub occupants are required hostile targets and prevent mission completion while alive
- objective state should be readable in HUD/debug output

Acceptance checks:

- commander death loses the mission
- destroying all required enemy targets wins the mission
- destroying a Colony Hub can release a Medium Tank without ending the mission before that occupant is killed

## Enemy Production and AI

Owns:

- enemy rebuild decisions
- enemy production spending
- simple target priorities
- basic pressure timing
- competition for resource wells

### Campaign decisions

See [Enemy Doctrine Direction](content-roadmap.md#enemy-doctrine-direction) for the difficulty curve. Both missions share scouting, defense and recovery. Wells at the Ridge sends pairs, regroups for at least 36 seconds and prefers known Extractors. Its one-soldier probe waits for discovery of a Barracks or Extractor, then the coalescing window and opening grace.

- A building priority gives no coordinates. An attack group can investigate a likely approach, switch to a discovered target, or stand down when it runs out of leads. If the opening search comes up empty, a spare soldier explores reachable ground around the approach. Patrols and attacks leave a defender at home. Patrol telemetry counts an area once it has been explored.
- Closing a crossing removes that route. Attackers can use the mainland flanks. The east bridge still gates the island mining route. The enemy can pay to restore the home well Pylon, home Extractor and both wall towers once the sites are clear.
- A paid Grunt can [restore a useful crossing](#bridge--map-object-system). Campaign balance still needs playtesting.

### Learning from attack losses

Keep the opening, attack schedule, emergency orders, home defenders and group limits intact. The officer can change the route, objective or soldiers of an ordinary attack using [mission settings](content-data-spec.md#enemy-doctrine-definition).

- Count the first player-caused combat death in each finished attack group once. Several deaths in one engagement give one observation. Bridge collapses, friendly fire and unrelated casualties provide no evidence of a player defense. Remember the casualty location. Identify a tower only on explored ground and armor only on sight.
- After repeated losses to a tower or near the same spot, try to send the next group around the danger. If bypassing it would cut off the destination, keep the route available. Local fights, a visible Commander and blocking walls still matter.
- A known armed tower can prompt a strike at exposed power infrastructure feeding it. Trace only connections the enemy could see. Lose that target when it falls or the tower goes offline. Against towers or armor a mission can favor a small number of Guardians from normal training and send them with the next wave. All unlocks, costs and training times apply.
- Forget old losses and start every run with a fresh officer. No pressure boost, hidden intelligence or adaptation alert. The response is visible in what the troops do.

### Enemy construction and power

The authored base, mission objectives, opening timers and wall crossings stay in place. Rebuild markers describe what the base needs and where it worked before. When a site is obstructed, the enemy can choose another legal location for a Barracks or Power Plant near home. Keep paired wall anchors on their crossing and Extractors on wells. A lost site under fire still needs to be cleared.

- Use live, powered sources and the same reach, placement, power and material rules as the player. Leave room for the Hub exit, other planned structures and well foundations. Restore an affordable direct link first. If the usual line cannot do the job, find a path for Pylons on explored ground, check the cost through the destination, build one new link per rebuild round and reconsider from the live network.
- Restore production, income and the authored defenses before spending on another well. Respect the existing raid response, island bridge, claim delay and rebuild limits. Do not extend a chain toward a well that has been claimed or exhausted.
- Once its home well runs dry, the Wells at the Ridge enemy can also seek income at other scouted, open wells. A spare soldier can check a well on a mission scouting route. Its reserves and ownership stay unknown until the scout gets there. The enemy needs a reachable line that can earn back its remaining cost, including the Extractor. A player who still holds the well denies the expansion. First Landing keeps its single contested route.

### Prototype behavior

- every mission uses the same enemy brain. It follows one goal at a time: build up, contest lost ground, attack, defend or recover. `RtsSimulation.EnemyCommand.cs` is the only place that picks the goal, and all its numbers and priorities come from the mission's doctrine (`docs/content-data-spec.md`)
- the enemy acts on what its own troops and buildings see, or on who shot them. It can remember buildings and who was holding a lost site, as healthy as they were when it last saw them, until somebody looks again or sees them somewhere else
- on expeditions, hidden buildings cannot change waypoints or steering choices ahead of time. Test each actual step against the physical map and replan as the enemy discovers obstacles
- scouts, attackers and relief squads plan using the buildings their side has discovered. If something unseen is in the way, they walk up to it and then go around it or attack it. Only known wall anchors can be targeted
- a shot gives away who fired it for 4.5 seconds, longer than any weapon takes to reload. After that, helpers drop a raider they cannot see, and the enemy no longer counts him when it decides whom to send or train
- first enemy faction is private military
- enemy uses player-like tech with different color/skin
- enemy resources are limited
- enemy rebuilds only when it can afford to
- mission profiles may separate normal rebuild timing from the first central-well claim delay so a resource race does not become an instant enemy claim. Set that delay from a measured player opening at an unhurried pace plus a few seconds, and keep the opening as a smoke check. Level 1 does; Level 2 still carries an unmeasured delay
- mission profiles may throttle and cap contested-well rebuilds so the enemy does not single-mindedly replace a destroyed midfield Extractor every rebuild tick
- enemy forward expansion pylons should only be maintained while their linked well route is still strategically contestable
- during a base breach, enemy rebuilds should prioritize defensive/production structures and defensive wall power over pylons or expansion infrastructure
- a raid starts when the player's shots hit an enemy building and ends a few seconds after the last hit. Troops who only stand at the wall are no raid, so they cannot make the enemy waste its money
- during a raid the enemy compares the raiders it has seen with its troops at home. While it would lose, it keeps training quick, cheap troops past its usual army, one at a time at the pace the doctrine sets, and starts no new attack. Once it cannot train anyone else, waiting gains it nothing, so it may still send a last attack. Its materials and a powered Barracks are the only limits, so hitting either one is a good plan
- during a raid it rebuilds only the Barracks and what powers it. Front Pylons, towers and Extractors wait until the shooting stops
- it knows only what it has seen. A raider who leaves or dies out of its sight stays on its mind until the memory runs out
- troops left over from a raid stay as defenders. Attacks keep the sizes the mission sets
- it does not rebuild a site that a player tower shot empty until it has seen that the tower is gone or has no power
- all of this is off for a mission whose doctrine remembers no raids. Level 2 is one
- during a base breach, idle enemy defenders should pursue player combat units inside the base-defense radius instead of waiting for those units to enter weapon range. A chase that leads them away ends with the same `lured_wait_seconds` wait and walk back
- during a base breach, enemy combat production may start immediately even when the first scheduled attack timer has not arrived
- a nearby replacement must preserve the connections of the building it replaces. When that fails, the enemy can plan a different layout as described above
- a mission can make the enemy keep the price of a Pylon at all times. Only a Pylon, a Power Plant or an Extractor may use that money. Troops, towers and a Barracks may not, even in an emergency, because an enemy that cannot repair its power line earns nothing for the rest of the mission
- a bridge dependency applies to the crossing that needs it. Recheck reachability for other routes and objectives when the crossing changes
- Level 1 enemy is slower than normal baseline
- enemy competes for the central well
- Level 1's forward enemy Pylon powers the central Extractor and tower-wall route, so destroying it should visibly shut off that infrastructure route
- Level 1 attacks commit only a small group of 1-3 units and leave defenders at the enemy base
- enemy can dispatch a small scout/rally movement before the first committed attack
- a mission profile may list wall guard posts and the materials the enemy must hold before it fills them. Only Riflemen are sent, the scout included, and only while the wall is up and the Barracks can train replacements. One defender always stays home, and attack groups take neither the guards nor that last defender. An armed intruder at the base calls the guards back. They go home afterwards, and the posts are filled again once the base and the wall are safe. Guards attack a player tower that covers their post only if they can beat it. Otherwise they leave, and the post stays empty until the tower is gone. A tower that only reaches the wall does not move them. They never follow a soldier under a tower they cannot beat.
- if a mission explicitly enables Guardian production, enemy AI must earn that production by staffing and completing the Barracks Guardian upgrade before training Guardians
- when deciding whether to hire another Grunt, allow for the one assigned to a bridge or walking home from it. The retrofit still needs both workers within the normal staffing range. Reconsider hiring if the worker dies or cannot get back
- base-building pressure triggers must respect mission grace windows, cooldowns, or trigger groups so normal early actions such as Barracks built and first Extractor built do not fire back-to-back raids
- first-pass mission triggers are data-authored, simulation-owned, and can coalesce watched player building completions into one small enemy pressure commitment without creating player-facing hidden-plan alerts
- damaged committed attackers may retreat toward base instead of fighting to the last hit point
- every attack is followed by a regroup delay, whether the group was wiped or came home
- when an enemy building is shot, the enemy compares the fight before it sends anyone. If it can win, it sends enough men together and keeps somebody home. If it cannot, it trains more and waits. If the building will fall before help arrives, it lets it go
- armed player troops near the enemy Hub are the exception: everyone at home fights, whatever the odds. `recall_attackers` decides whether troops who are already out attacking come back. In Level 1 they do not, so a feint works
- lost ground is taken back later by a group that can win, and rebuilt after that. Nothing is rebuilt while the player's troops hold the site, and the enemy looks again before it pays for each building
- an attack does not march into a stronger group the enemy knows about while more troops are coming. Once nobody else is coming, it goes with the largest group the mission allows, but a single man left over stays home
- so armed player troops who stand at the enemy's buildings make the next attack bigger. That is meant as an answer to the player, also for the first attack of a mission
- a target that is walled off is replaced by the nearest building attackers have seen and can reach
- a group gives up after 20 seconds plus three times what the straight walk to its goal should take, wall guards included, so one stuck group cannot stop the enemy for the rest of a mission
- without a working Barracks the enemy rebuilds first and attacks later, for up to three rebuild rounds. After that it fights with the troops it has left
- turning on `STRATEZONE_DEBUG_LABELS` prints every change of goal with its reason to the log. This is for tuning and never reaches the player
- a small internal rival-officer state may remember battlefield facts such as lost attack groups, exposed Commander sightings, power strikes, wall blocks, scouting, and retreats
- rival-officer state may tune enemy behavior only through visible simulation actions; it must not produce player-facing adaptation text or omniscient alerts
- normal player HUD must not announce hidden enemy production, rebuilding, or attack planning
- player-facing alerts are allowed for player-known events: enemy spotted, own assets under attack, own power loss, construction complete, and training complete

Level 1 target priority follows this order. A [learned power strike](#learning-from-attack-losses) takes precedence over the ordinary building choices after the first three entries.

1. the Commander within 9 m
2. the closest player troop within 9 m
3. the Commander anywhere else the enemy sees him
4. Pylon
5. Refinery/Extractor
6. Power Plant
7. Barracks
8. Colony Hub

Level 1 defense priority: Colony Hub, then Power Plant and Barracks, then Pylons, then the Extractor, then towers.

Acceptance checks:

- enemy cannot rebuild for free
- enemy can pressure the contested well
- destroying an enemy pylon can disable an enemy tower path and shut off the central Extractor route when mission data wires that Pylon as the forward power source
- enemy attack commitment is capped to the mission profile instead of sending the whole enemy base
- early pressure triggers can coalesce or queue behind a cooldown rather than stacking immediate raids
- Mission 2's Barracks/Extractor trigger commits at most one small pressure beat after its grace/coalescing window
- enemy target selection favors visible tactical targets before simple Colony Hub base-cracking
- the enemy never sends help or a retaking group into a fight it expects to lose
- one stuck or blocked enemy group does not stop later attacks
- a mission without a player Hub, without an enemy Hub, or with a different target still gets a working enemy
- with the east bridge down, a force can still reach a known target by land. With no route, the enemy can resume after a repair. A dead Grunt, unsafe bank or lack of funds cannot tie up an attack group indefinitely
- compare two runs that differ only in construction on never-explored ground. Before discovery the enemy receives no new target, alarm or earlier dispatch from the hidden building
- losing the Level 2 home well Pylon stops income from that well and shuts down the Barracks. With materials and access, the enemy can restore both at its own expense
- exposed Commander sightings are internal AI knowledge only and do not create adaptation alerts
- alerts are fog-safe and do not reveal hidden enemy intent
