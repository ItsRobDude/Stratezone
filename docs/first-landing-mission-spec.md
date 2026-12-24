# First Landing Mission Spec

This document defines the first playable Stratezone mission target.

First Landing is a small, ugly, playable RTS proof. It should make the player say, "this feels like a real RTS" within the first 10 minutes, even with placeholder shapes.

## Documentation Role

- **Doc role:** Active source of truth for Level 1 mission behavior.
- **Owns:** Level 1 pacing, start state, objectives, failure conditions, map beats, enemy behavior, and first-pass unit/building availability.
- **Does not own:** engine layout, final art, final balance, long-term campaign structure, or detailed implementation architecture.
- **Read when:** building or testing the first playable mission.
- **Do not read for:** Godot project setup or broad product scope.

## Mission Summary

- **Internal name:** First Landing
- **Target length:** 5-10 minutes
- **Pacing:** tame but active
- **Mode:** mission RTS, 45° orthographic rotatable camera (3D presentation; see `docs/3d-presentation-plan.md`)
- **Visual target:** bright, readable meadows or fields with light forest
- **Art requirement:** placeholder shapes are acceptable
- **Story requirement:** no cutscenes for this pass
- **Primary goal:** destroy all enemies on the map
- **Primary fail condition:** commander dies

The mission begins after landing. The player is already on the ground and has time to get bearings, but should not sit in a long safe tutorial.

## Player Start

The player starts with:

- one Colony Hub or deployed starting base
- one controllable Commander at the base
- enough starting resources to begin a small build order
- initial vision around the base
- black unexplored fog beyond the starting area

The player should quickly learn:

- the commander is fragile and important
- power matters immediately
- grunts and construction matter
- scouting reveals the enemy edge
- the mission is won by destroying the enemy

## Commander Rules

The Commander is:

- controllable
- fragile
- armed only with a pistol
- a mission fail-condition unit
- best kept near the home base by default
- a valid enemy target

Enemies may target the Commander when they can reach or see him. The Commander should die fast if exposed.

The Commander should not provide buffs in Level 1.

## Economy Rules

Level 1 uses one limited resource.

Resource wells:

- are scarce
- trickle income while an Extractor/Refinery is active
- can deplete
- can be contested by the enemy

Level 1 should include:

- one safer starting well or early-access well for the player
- one contested central well that both sides care about
- a chain of three enemy Pylons, ending in a forward Pylon that powers the enemy's central Extractor and tower-wall route, creating a concrete infrastructure-strike option

Extractors/Refineries should have normal building durability, with enough durability that the player can react before losing one instantly.
Open resource wells are reserved for Extractor/Refinery placement; other buildings should not be placeable over them.
When an Extractor/Refinery is destroyed, its resource well becomes open again; a destroyed building wreck or silhouette must not keep the well claimed.

## Build and Production Rules

Buildings are constructed by grunts.

Buildings need power immediately to function. Power affects both:

- where the player can reasonably expand
- whether powered buildings remain active

Destroyed buildings should disappear from the active playfield rather than leaving blocking-looking footprint outlines. Barracks release three same-faction Cadets and Power Plants release one same-faction Cadet when destroyed, so cracking either side's infrastructure can still produce a short closeout fight. These Cadet releases are intentionally not called out through HUD, briefing, or map-callout text.

Unit production rule for Level 1:

- Colony Hub is the spawn location.
- Barracks controls what can be trained, the allowed troop count, and level-based unlocks.
- A powered Barracks accepts a small serial training queue so repeated Rifleman/Cadet clicks are not lost; one unit trains at a time per Barracks.
- Guardian production is planned as a later Barracks upgrade. Vehicle Bay remains the preferred later physical add-on for Rover/heavy-armor capacity.
- Current Level 1 mission data exposes Grunt, Cadet, and Rifleman training to both the player and first enemy AI. Guardian, Rover, and Commander records may exist and may be scenario-start units, but they are not trainable in Level 1.
- Cadets should recruit in only a few seconds. They are the fastest to build, cheapest combat troop, weakest troop, and easiest troop to kill.
- Riflemen should still train quickly, only slightly slower and stronger than Cadets. First-pass target is roughly 3-4 seconds for the player-facing build/recruit feel.
- Guardians should be slower and more expensive than Riflemen because they are specialized anti-armor / anti-defense troops, not the default infantry upgrade.
- Level 1's training restrictions are slice rules, not global roster rules. Later authored missions may enable Guardian, Rover, or other upgraded/add-on production by changing mission availability and support deliberately.

Grunts are expensive, recruitable, non-combat units. They require player command for construction and repair. Repair should work in First Landing: it spends materials based on the target's missing health percentage, so lightly damaged assets are cheap to patch while badly damaged assets cost meaningfully more to restore.

## Available Buildings

Level 1 should use:

- Colony Hub
- Barracks
- Power Plant
- Pylon
- Extractor/Refinery
- Defense Tower
- Vehicle Bay remains later add-on support and is not player-buildable in the current Level 1 slice
- Vehicle Bay is silently locked and hidden from the Level 1 player, not shown as a disabled tease
- Gun Tower, if the first armed-tower pass is ready
- Rocket Tower, only if explosive friendly-fire behavior is ready

Any tower-class building can act as a wall anchor if the system supports it.

Tower walls should be an investment. In Level 1, the central choke should be blockable with Defense Towers if the player saves for them. If armed towers are included, they should be upgraded in place from existing Defense Towers so the wall line can stay active during the investment.

## Available Units

Level 1 player units:

- one Grunt at mission start, with more Grunts trainable
- Cadet and Rifleman trainable from a powered Barracks
- one Guardian at mission start as scenario support; no extra Guardian training in Level 1
- one provided Rover at mission start for scouting; no extra Rover training in Level 1
- one Commander at mission start; no Commander training in Level 1

Level 1 tank rule:

- tanks are not normally trainable in Level 1
- destroying either player's or enemy's Colony Hub releases a Medium Tank occupant from that hub
- enemy Hub occupants are required hostile targets; a mission cannot complete while one is still alive

First-pass unit intent:

- Riflemen die very quickly and work best with support, numbers, or harassment timing.
- Grouped infantry should spread into a small formation on move and attack orders; the greybox should not teach players to stack ten Riflemen on one impact point.
- Cadets are cheaper and weaker than Riflemen, giving the player and enemy a disposable early infantry option.
- Guardians are beefier than Riflemen and deal slightly less raw damage, but their energy fire is the first infantry anti-armor proof role: worse than Riflemen into basic infantry, meaningfully better into Medium and Heavy Tanks. In later missions, Guardian production should come from a powered/upgraded Barracks.
- Rovers scout and cannot shoot, but can run over and instantly kill exposed basic infantry; if Barracks add-ons are active, they require a powered Vehicle Bay.
- Medium Tanks are the Hub-destruction occupant vehicle: lower damage, smaller splash, and roughly half the anti-infantry time-to-kill burden of the old heavy tank record. A released Medium Tank should also be a better anti-armor answer than Rifleman fire.
- Heavy Tanks are the promoted version of the old tank record and should stay later/heavier than the Hub occupant tank.
- Tanks can run over enemy infantry on direct move orders, preserving vehicle micro instead of stopping to auto-fire before impact.
- Tanks survive more punishment than infantry but are not part of normal Level 1 production.
- Heavy Tanks should shrug off Rifleman fire and fire slowly as heavy burst weapons; the player should need Guardian energy fire, explosive towers, another tank, or infrastructure play to answer heavy armor cleanly.

Explosive friendly fire exists. Normal gunfire does not cause friendly fire.

## Enemy Setup

The first enemy is a private military force.

The enemy should:

- use the same broad technology and building types as the player
- appear with different color, skin, or faction styling
- be visible near the edge of fog early
- be intentionally simple in Level 1
- still demonstrate basic RTS tactics
- rebuild destroyed structures when it has resources
- spend limited resources to rebuild and produce
- attack slowly with small committed groups instead of sending the whole base at once: one attacker, then two, two, and three from then on, with 75 seconds of rest after each
- answer a player who brings the fight to it: while his armed troops stand at the enemy's buildings and beat the next group, the enemy gathers, then comes with up to three men, even for its first attack. A player who stays away gets the single attacker
- help its buildings when they are shot, but only with a group that can win: up to two men, about four seconds after the first hit, with somebody left at home
- react when its base is raided: while it would lose to the raiders it has seen, it trains a Cadet every 15 seconds past its usual five men, repairs only the Barracks and its power, and sends nobody away as long as it can train more. It calms down eight seconds after the last hit
- take lost ground back later with up to three men, then rebuild there, including both towers of its wall
- leave attackers out when its base is hit, so a feint works
- choose between mission-available combat troops it can afford and satisfy requirements for, not hardcode a single unit type
- train Cadets and Riflemen in Level 1, while Guardian and Rover production stay locked until a later mission explicitly enables the relevant Barracks upgrade or add-on
- send a limited scout/rally movement before the first committed attack if it has a suitable unit
- let badly damaged committed attackers retreat toward base when a base still exists
- keep badly damaged returned attackers out of new attack waves until they are above the recovery threshold, so retreat does not become back-and-forth indecision
- delay new attack commitment briefly after a committed group is wiped
- keep a small internal rival-officer memory of visible battlefield facts, without surfacing enemy adaptation text or hidden-plan alerts
- post two of its Riflemen behind the wall once it holds 460 materials: enough to rebuild a tower and train one replacement without touching the price of a Pylon. It starts with 450, so that is about 30 seconds after it takes the central well. A strike before then meets no guards, and an enemy kept off the well never sends any
- keep some defenders near its base so scouting finds a defended position, not an empty spawn point
- reveal intent through visible units, combat, scouting, and power/building state rather than omniscient HUD messages

The enemy normally uses this target order. A [learned power strike](system-contracts.md#learning-from-attack-losses) can take priority over the ordinary building choices.

1. the Commander within 9 m
2. the closest player troop within 9 m
3. the Commander anywhere else the enemy sees him
4. Pylon
5. Refinery/Extractor
6. Power Plant
7. Barracks
8. Colony Hub

The enemy now aims for three Riflemen to two Cadets among its mobile troops. With Riflemen guarding the wall and another staying home, the first attacker in the quiet opening is a Cadet at about two minutes. After losses to two groups in the same area, the next group can take a wider turn around the player's line. The 7.5 m radius gives the lighter troops room to do that.

In the [scripted openings](engineering-standards.md#campaign-pressure), the idle Commander fell at 6:36. A player who built power, the home Extractor and a Barracks and posted two new Riflemen in front of him lasted 12:06. Three held for all 15 minutes, as did ordering one every 150 seconds. All five tested seeds gave the same results to the nearest second. The scripts make no attempt to win or move the Commander. The [Ridge comparison](wells-at-the-ridge-playtest-notes.md#campaign-pressure-comparison) uses the same training orders.

The 15 seconds are measured with scripted raids that started between minutes 4 and 7:30 and took the enemy's buildings one by one, 16 for each force. A script plays worse than a person, so compare the rows and don't read them as odds:

| Raiders | Missions won before the enemy reacted | At 15 seconds |
|---|---|---|
| 6 Cadets, 2 Riflemen | 0 | 0 |
| 6 Cadets, 5 Riflemen | 11 | 2 |
| the same and the starting Guardian | 16 | 15 |
| 6 Cadets, 8 Riflemen | 16 | 15 |

Without a pause between buildings the second force wins about half. If the mission turns out too hard, raise `emergency_production_cooldown_seconds` first.

The enemy should compete for the central well, but Level 1 should run slower than the normal baseline so the player can understand what is happening. The greybox demo should give the player roughly two minutes before the first committed attack group, and that first committed group should be a single attacker, unless the player already has armed troops at the enemy's buildings, until playtests show the opening is too passive.

The enemy may take the central well after 75 seconds at the earliest. The player can take it sooner. The delay is measured, not guessed: a player who gives one order every five seconds, builds a Power Plant, home Extractor and Barracks, trains two Riflemen, breaks the wall and runs the Pylon chain claims it at 70 seconds. The delay is that time plus five seconds. Playing fast takes under 30 seconds. Skipping the Barracks at the slow pace does not work: the enemy sends help to its Pylon and a lone Guardian loses. `FirstLandingMissionSmoke` replays the 70-second opening, so a change to the map, costs or speeds that moves it fails the check and means measuring again.

The enemy carries power forward through three Pylons: one at the base, a relay in the open ground, and a forward Pylon beside the contested well. The forward Pylon is the marked weak point, but losing any of the three has the same effect until the enemy rebuilds it. A broken chain should shut off the enemy central Extractor and drop the powered tower-wall route, allowing the player to attack through the opening or retake the well after destroying the enemy Extractor. This route does not need to be tutorial-obvious in Level 1; it is acceptable if players discover it through scouting and experimentation rather than a heavy-handed prompt.

Player alerts should feel like classic RTS command warnings: direct and frequent for player-known events such as enemy spotted, base under attack, extractor under attack, unit under attack, power offline, construction complete, and training complete. Hidden enemy production, rebuilding, or attack planning should not be announced unless a future radar/scanner system explicitly earns that information.

## Map Beats

Level 1 should be small, but the two bases should not feel like neighbors. A Rifleman takes about 20 seconds to walk from one Hub to the other, about 8 seconds to reach the first enemy tower, and between 11 and 12 seconds to reach the contested well.

The contested well is three Pylons away from a Power Plant beside the landing, or two from one pushed as far forward as the Hub allows, so taking it means building and guarding a power line. Nothing can be built behind the enemy wall while it stands, unless one of the player's units is already over there, so the wall comes first.
Required map elements:

- bright readable starting meadow/field area
- groups of trunks and solid outcrops define the impassable, unbuildable edges. Low meadow growth and the ore apron stay traversable. Leave the landing clearing and both Hub exits open.
- the enemy wall is the example that teaches walls. Each tower stands against rock, woods close the rest of the line from map edge to map edge, and no unit of any size can walk around it. The way through is to cut the wall's power or destroy one of its towers.
- the forward Pylon stands behind the wall, within reach of Cadets, Riflemen and Guardians shooting over it from the near side, and clear of the road through the opening
- black unexplored fog outside starting vision
- enemy visible at the fog edge or shortly after scouting
- central choke between player and enemy
- contested resource well near or beyond the choke
- enemy pylon weak point that can cut power to the enemy tower-wall route and central Extractor

The pylon weak point should teach infrastructure strikes. Destroying it should create a clear tactical opening for players who do not want to brute force the enemy defense.

## Fog of War

Fog uses black unexplored areas.

When explored:

- terrain becomes visible
- the black fog is removed
- enemies and structures in explored terrain remain visible in real time
- enemies that move into never-explored black fog are hidden
- no last-known ghost markers are required

## Win and Loss

Win condition:

- all enemy forces and required enemy structures are destroyed

Loss condition:

- Commander dies

Destroying the player's Colony Hub can reveal a tank but does not itself end the mission for this pass.

The player should clearly understand whether they won, lost, or are still missing an enemy target.

## Placeholder Balance

These values are tunable placeholders for scaffolding and early tests:

- target mission length: 5-10 minutes
- first enemy pressure: after the player has had time to start power and production
- contested well pressure: visible early, not instantly fatal
- infantry durability: meatgrinder-low; Rifleman health starts around 45
- player-facing infantry recruitment should feel Dominion / classic RTS fast: Cadet fastest, Rifleman only slightly slower, Guardian slower because it is specialized
- grunt cost: expensive relative to Rifleman
- tower cost: high enough to make wall placement a choice
- Barracks Guardian upgrade cost: meaningful enough to create a power/production decision in later missions; Level 1 hides Vehicle Bay and should not require add-on learning
- Colony Hub siege ratio: keep 1200 health and 0.25 ballistic resistance so Riflemen alone are slow base-crackers
- Level 1 enemy economy: slower than normal

Do not treat these as final balance.

## Deferred From Level 1

Med Hall, Logistics / Repair Pad, and Artillery Battery are later-mission systems for now. First Landing should get grunt repair working before it introduces dedicated healing, vehicle maintenance pads, or static siege infrastructure.
