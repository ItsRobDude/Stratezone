# Stratezone Content Data Spec

This document defines the first-pass content data shape for Stratezone.

It exists to keep units, buildings, factions, resources, missions, and events out of hardcoded scene logic. Combat stats live directly on unit and building records for now; Stratezone does not use separate weapon records in the first prototype.

## Documentation Role

- **Doc role:** Active source of truth for prototype content data shape.
- **Owns:** stable content IDs, first-pass data categories, required fields, relationships between content records, and validation expectations.
- **Does not own:** final balance, final file format, scene layout, art production, save-state shape, or release packaging.
- **Read when:** adding unit/building/resource/faction/mission data, creating content validation, or deciding whether a value belongs in content data instead of code.
- **Do not read for:** broad product vision, engine setup, or mission pacing.

## Core Rules

- Content data defines tunable facts.
- Simulation systems interpret content data.
- Presentation displays content data.
- Scene scripts should not be the source of unit stats, costs, attack rules, resource behavior, or mission objectives.
- Save data should store stable IDs and current simulation state, not display names or Godot node paths.
- Placeholder numbers are allowed, but must be labeled as tunable.
- Player-facing names and UI copy should resolve through localization keys; `display_name` is English fallback only.

## Storage Direction

The current first-pass storage format is JSON under `game/data/`.

This is intentionally simple and text-reviewable. Godot resources can replace or wrap this later only if they make authoring, validation, or runtime loading meaningfully better.

Schema versioning is intentionally absent from the current JSON envelope. When the first incompatible format change requires migration gating, reintroduce `schema_version` with real loader and validation behavior.

Acceptable future options:

- Godot resources under `game/data/`
- CSV only for flat balance tables where relationships stay simple

Avoid:

- stats embedded only in `.tscn` scenes
- display names as identifiers
- separate data copies for UI and simulation
- separate weapon records before the game actually needs equipment/modular weapons
- opaque binary-only data while the schemas are still changing

## Localization Data

First-pass localization lives under `game/data/i18n/`.

Current file:

- `game/data/i18n/en.json`

Rules:

- content name keys are derived from stable IDs, such as `unit.unit_grunt.name`, `building.building_power_plant.name`, `resource.resource_materials.name`, and `faction.faction_private_military.name`
- mission, objective, command, HUD, warning, validation, and result text should use explicit localization keys
- mission presentation fields such as briefing title/body, objective HUD text, warning text, map callouts, failure messages, success messages, retry hints, and tactical notes must be localizable once wired
- localized strings must not be used as save IDs, content references, test identity, or gameplay rule inputs
- existing `display_name` fields remain English fallback during the prototype
- missing player-facing keys should be treated as validation failures once a surface is wired to localization

## Stable ID Rules

Use lowercase snake_case IDs.

Initial IDs are defined here and repeated in `docs/implementation-checklists.md` for checklist convenience.

Rules:

- IDs are stable once referenced by code, save data, tests, or mission data.
- Display names may change without changing IDs.
- New IDs should be added to this document before broad implementation use.
- IDs should describe role and content type, not current balance.
- Do not encode level-specific tuning in the ID.

Examples:

- Good: `unit_grunt`
- Good: `building_power_plant`
- Bad: `cheap_grunt_v2`
- Bad: `Node2D_EnemyBuilding`

## Data Categories

The first prototype should support these content categories:

- units
- buildings
- resources
- resource wells
- maps
- factions
- missions
- mission events
- objectives
- Barracks upgrades

Future categories such as campaign progression, achievements, broad abstract upgrade trees, and store metadata should wait until the related milestone requires them. Vehicle Bay add-ons and armed tower upgrades should be represented as building records first, because they are physical map objects or in-place building conversions. Guardian production is represented by one explicit Barracks upgrade record.

## Unit Definition

Required fields:

- `id`
- `display_name`
- `faction_availability`
- `role`
- `cost`
- `train_time_seconds`
- `health`
- `damage_resistances`
- `movement_speed`
- `sight_range`
- `collision_radius`: content units, greater than 0 and at most 2.5 (the navigation grid tracks clearance up to 64 px). Pathing treats a cell as passable when its clearance is at least this radius, so a gap admits infantry (0.6) but stops a Rover (1.30), Medium Tank (1.51) or Heavy Tank (1.80). Movement segments also sweep the full radius against building outlines. It is a first-pass tunable.
- `train_requirements`
- `can_kneel` optionally lets a unit go down on one knee: the player's on order, the enemy's by itself. Defaults to false. The unit's model needs the kneeling clips, or he keeps standing on screen while his shots still miss him.
- `spawn_radius` optionally increases clearance at deployment to cover half the vehicle hull length, excluding the barrel. Defaults to `collision_radius`. Maximum 2.6 m within the 64 px clearance field.
- `spawn_rule`
- `attack_damage`
- `attack_range`
- `attack_cooldown`
- `damage_type`
- `area_radius`
- `friendly_fire`
- `target_filters`
- `can_construct`
- `can_repair`
- `can_attack`
- `can_capture`
- `can_run_over_infantry`
- `tags`

Optional train requirement fields:

- `required_addon_building_id`
- `required_barracks_upgrade_id`

First-pass unit IDs:

- `unit_grunt`
- `unit_cadet`
- `unit_rifleman`
- `unit_guardian`
- `unit_rover`
- `unit_commander`
- `unit_medium_tank`
- `unit_tank`

Prototype rules:

- Every unit carries `infantry` or `vehicle` in `tags`. Weapon `target_filters` match those tags, so a unit without one takes no damage. Content validation rejects it. Only filters of things that shoot count, and a weapon without filters hits every unit.
- `unit_grunt` is expensive, non-combat, can construct, can repair, and runs when badly hurt. The `flees` tag turns that on.
- `unit_cadet` is the cheapest and fastest trainable infantry. It should cost less than Rifleman, have lower health and damage, and recruit in only a few seconds.
- `unit_rifleman` is intentionally fragile. First-pass health should stay around 40-50 so infantry caught out of position die fast. It should train quickly, roughly 3-4 seconds in the intended fast classic-RTS feel, and only slightly slower than Cadet.
- `unit_commander` is controllable, fragile, pistol-only, and mission-critical in First Landing.
- `unit_rover` scouts, cannot shoot, and may run over enemy infantry.
- `unit_guardian` is the anti-armor infantry proof role: slower and more expensive than Rifleman, lower raw damage than Rifleman, but energy damage that performs meaningfully better against Medium and Heavy Tanks than Rifleman ballistics.
- `unit_guardian` requires `barracks_upgrade_guardian_retrofit` where the mission enables Guardian production.
- `unit_rover` should require `building_vehicle_bay` where Barracks add-ons are enabled by the mission.
- In First Landing, `unit_guardian`, `unit_rover`, and `unit_commander` may be authored as starting/scenario units but must not be listed as trainable mission units.
- `unit_medium_tank` is the permanent Hub-destruction occupant tank for every mission. It is not normally trainable in the early demo, has lower health and smaller splash than the Heavy Tank, and its shell should leave a full-health Rifleman near 30 percent health.
- `unit_tank` is now the Heavy Tank record. It is the promoted old tank profile, is not the Colony Hub occupant, and should remain a heavier later answer with stronger explosive splash, high ballistic resistance and a weakness to energy.
- Troop training time varies by unit. Cadet is fastest, Rifleman is only slightly slower, and Guardian is slower because it is a specialized anti-armor / anti-defense unit.
- Unit attack speed, damage, range, damage type, area, and friendly-fire behavior live directly on the unit record.
- Units have health and resistances; armor is not a pickup or separate equipment system in the first prototype.

Tunable placeholder example:

```text
id: unit_grunt
display_name: Grunt
role: builder_repair
cost: 150
train_time_seconds: 18
health: 60
damage_resistances: ballistic 0.0, energy 0.0, explosive -0.15, crush 0.0
movement_speed: 1.0
sight_range: 6
train_requirements: building_barracks allows grunt training, spawn at building_colony_hub
attack_damage: 0
attack_range: 0
attack_cooldown: 0
damage_type: none
area_radius: 0
friendly_fire: false
target_filters: none
can_construct: true
can_repair: true
can_attack: false
can_capture: false
can_run_over_infantry: false
tags: infantry, grunt, non_combat, flees
```

The example is not final balance.

First-pass resistance intent:

- Basic infantry should die fast against other infantry.
- Heavy armor should feel nearly impenetrable to ballistic infantry fire, while Medium Tanks should be meaningfully faster to kill than Heavy Tanks.
- Guardian energy fire should be worse than Rifleman fire against basic infantry but more than twice as effective as Rifleman fire against Medium and Heavy Tanks.
- Released Medium Tanks and Rocket Tower explosives should also outperform Rifleman/Gun Tower ballistics against armored vehicles.
- Buildings should resist casual ballistic damage enough to preserve siege pacing.
- Buildings should have negative explosive resistance so Rocket Towers, Tanks, and later siege weapons are the base-cracking lane.
- The Colony Hub should keep its early siege ratio of 1200 health and 0.25 ballistic resistance unless playtests prove the ratio wrong.
- Rover and tank crush damage should remain high enough to instantly kill basic infantry when the player micros vehicles into exposed infantry.

## Building Definition

Required fields:

- `id`
- `display_name`
- `role`
- `cost`
- `build_time_seconds`
- `health`
- `damage_resistances`
- `footprint` (the building's real ground outline; see Footprint Shape below)
- `placement_buffer` (a small model-separation buffer, uniform across buildings; not an anti-cramming or walkway rule)
- `requires_power`
- `provides_power`
- `power_radius`
- `max_hub_distance`: optional; the farthest this building may stand from its Colony Hub. Omit it for buildings that may go anywhere
- `pylon_link_range`
- `wall_link_range`
- `provides_training_rules`
- `provides_spawn_location`
- `exit_point`: required for spawn locations; a content-unit x/y offset outside the footprint
- `provides_resource_extraction`
- `extractor_resource_id`
- `wall_anchor`
- `attack_damage`
- `attack_range`
- `attack_cooldown`
- `damage_type`
- `area_radius`
- `friendly_fire`
- `target_filters`
- `tags`

Optional relationship fields for physical add-ons and in-place upgrades:

- `requires_adjacent_building_id`
- `training_unlock_unit_ids`
- `troop_capacity_delta`
- `heavy_armor_capacity_delta`
- `upgrade_from_building_id`
- `upgrade_preserves_wall_anchor`
- `destroyed_reveal`

Optional `destroyed_reveal` fields:

- `unit_id`
- `count`
- `occupant`

First-pass building IDs:

- `building_colony_hub`
- `building_barracks`
- `building_power_plant`
- `building_pylon`
- `building_extractor_refinery`
- `building_defense_tower`
- `building_gun_tower`
- `building_rocket_tower`
- `building_vehicle_bay`
- `building_med_hall`
- `building_logistics_repair_pad`
- `building_artillery_battery`

Prototype rules:

- `building_colony_hub` is the spawn location for trained units.
- `building_barracks` controls what can be trained by level, troop capacity, and unlocks.
- `building_vehicle_bay` is a powered Barracks add-on that unlocks Rover training and heavy-armor capacity where the mission allows it. In First Landing it is silently locked and hidden from the player.
- `building_colony_hub` has a destroyed reveal of one `unit_medium_tank` with `occupant: true`.
- `building_barracks` has a quiet destroyed reveal of three `unit_cadet` with `occupant: false`.
- `building_power_plant` has a quiet destroyed reveal of one `unit_cadet` with `occupant: false`.
- `building_power_plant` provides local power and must stand within `max_hub_distance` (`16`) of its Colony Hub. Keep each mission's enemy Power Plant marker inside that range so the enemy can rebuild it.
- `building_pylon` extends or links power.
- prototype Pylon link range is `20` content units at a cost of `60`, so a remote site needs a short chain the enemy can cut.
- `building_extractor_refinery` extracts from a resource well and stops when unpowered, destroyed, or depleted.
- `building_med_hall` heals infantry in a radius, requires power, and spends resources while actively healing.
- `building_logistics_repair_pad` repairs parked vehicles, requires power, and spends resources while actively repairing.
- tower-class buildings can be wall anchors when powered and compatible.
- powered wall anchors create energy wall segments with nearby powered wall anchors within `wall_link_range`.
- `building_gun_tower` and `building_rocket_tower` should normally be created by upgrading `building_defense_tower` in place and should preserve wall-anchor behavior.
- `building_artillery_battery` is fragile static siege infrastructure with long range, explosive damage, friendly fire, and a minimum range.
- Building construction is instant for now: `build_time_seconds` should be `0` for first-pass buildings.
- Armed tower attack stats live directly on the building record.

### Footprint Shape

Implemented in Track A1 of `docs/3d-presentation-plan.md`. `footprint` is a list of convex parts in content units relative to the building origin, with fixed orientation (+Y is south). The parts together are the building's ground outline. Placement, pathing, power reach, resource-well reservation, add-on adjacency, picking, the placement ghost, and weapon, repair, and splash range to buildings all measure against it.

Each part has a `shape`:

- `rect`: `center` and `size` objects (`{ "x": ..., "y": ... }`); loaded as a four-point polygon
- `circle`: `center` and `radius`, for round parts such as silos and tower bases
- `polygon`: `points`, a list of at least three `{ "x": ..., "y": ... }` objects that form a strictly convex shape in either winding

```json
"footprint": [{ "shape": "rect", "center": { "x": 0, "y": 0 }, "size": { "x": 4, "y": 5.5 } }],
"placement_buffer": 0.25
```

Validation (`tools/validate_content.py`):

- parts are well-formed and polygons are strictly convex
- the footprint covers the building origin
- in-place upgrades (`upgrade_from_building_id`) keep the base building's footprint
- `placement_buffer` is positive and the same for every building
- the retired `footprint_radius` field is rejected

Author footprints from the model's solid ground outline, using sprite estimates for buildings awaiting a model. Keep ramps, aprons and dirt pads walkable. The Hub uses a convex 12-point outline spanning 8.39 × 7.81 m, including low corner armor. The building art checks compare content to imported foundations. Blender export does not yet write gameplay data.

A placed building is legal when every existing footprint is at least the larger of the two buildings' `placement_buffer` away. Two buildings at that minimum gap form a wall.

- **`exit_point`** is required when `provides_spawn_location` is true and omitted or null otherwise. It is a finite numeric `{ "x": ..., "y": ... }` offset in content units from the building origin (+Y = south), outside every footprint part including its boundary. For both factions the Colony Hub uses `{ "x": 0, "y": 5.6 }` at the ramp toe. Vehicle centers start farther along the exit direction when they need extra clearance for the rear of the hull.
- Production uses the authored point when it fits the unit's `collision_radius`, or the nearest safe navigation cell within 32 square navigation rings (256 px along either grid axis) with a legal escape segment from the exit. A fully blocked exit holds the completed order until navigation obstacles change. Spawned units take a short step away from the Hub along a valid path; a sealed pocket remains a trap.

Tunable placeholder example:

```text
id: building_barracks
display_name: Barracks
role: training_control
cost: 250
build_time_seconds: 0
health: 400
damage_resistances: ballistic 0.2, energy 0.1, explosive 0.0, crush 0.4
footprint: rect centered on the origin, 4 x 5.5
placement_buffer: 0.25
requires_power: true
provides_power: false
power_radius: 0
pylon_link_range: 0
wall_link_range: 0
provides_training_rules: true
provides_spawn_location: false
provides_resource_extraction: false
extractor_resource_id: none
requires_adjacent_building_id: none
training_unlock_unit_ids: none
troop_capacity_delta: 0
heavy_armor_capacity_delta: 0
upgrade_from_building_id: none
upgrade_preserves_wall_anchor: false
wall_anchor: false
attack_damage: 0
attack_range: 0
attack_cooldown: 0
damage_type: none
area_radius: 0
friendly_fire: false
target_filters: none
tags: production, powered
```

The example is not final balance.

Barracks upgrade example:

```text
id: barracks_upgrade_guardian_retrofit
display_name: Guardian Retrofit
cost: 350
duration_seconds: 25
required_grunt_count: 2
required_grunt_range: 10
requires_powered_barracks: true
requires_colony_hub: true
unlock_unit_ids: unit_guardian
tags: barracks, upgrade, guardian_unlock
```

This is a concrete Barracks upgrade record, not the start of a broad research tree. The runtime requires a powered live Barracks, live Colony Hub, enough nearby Grunts, clear Barracks training queue, and materials before it starts the timed retrofit.

In-place tower upgrade placeholder example:

```text
id: building_rocket_tower
display_name: Rocket Tower
role: explosive_wall_anchor
cost: 420
build_time_seconds: 0
requires_power: true
requires_adjacent_building_id: none
training_unlock_unit_ids: none
troop_capacity_delta: 0
heavy_armor_capacity_delta: 0
upgrade_from_building_id: building_defense_tower
upgrade_preserves_wall_anchor: true
wall_anchor: true
wall_link_range: 10
attack_damage: 55
attack_cooldown: 2.4
damage_type: explosive
area_radius: 2
friendly_fire: true
tags: tower, wall_anchor, armed, explosive, powered, upgrade
```

Support and siege building placeholder intent:

- `building_med_hall` heals infantry within a radius, slowly spends resources while healing, and requires power.
- `building_logistics_repair_pad` is a powered platform that repairs mechanical units parked on it. Grunts repair buildings only; vehicle repair belongs to the pad or another dedicated system, not the Grunt repair command.
- `building_artillery_battery` is a fragile, expensive static siege emplacement with long range, explosive damage, friendly fire, and a minimum range that prevents close self-defense.

## Resource and Well Definitions

Resource required fields:

- `id`
- `display_name`
- `storage_behavior`
- `shown_in_hud`

Resource well required fields:

- `id`
- `resource_id`
- `capacity`
- `extraction_rate`
- `starts_claimed_by`
- `depletes`
- `tags`

First-pass resource ID:

- `resource_materials`

Prototype rules:

- First Landing uses one limited resource.
- Wells are scarce, trickle income, and can deplete.
- Extractor/Refinery income stops when the well depletes, the building is unpowered, or the building is destroyed.
- Open resource wells are reserved for Extractor/Refinery placement; non-extractor buildings should not cover usable wells.
- Destroyed Extractor/Refinery buildings release their well claim; wrecks must not prevent a new Extractor from being placed on the same well.

## Map Definition

Required fields:

- `id`
- `display_name`
- `biome`
- `target_size`
- `required_features`
- `tags`

Planned first-pass map logic fields:

- `terrain_regions`: authored rectangles, polygons, or circles with stable IDs, terrain kind, and gameplay flags
- `map_objects`: authored map-owned objects such as bridges, with stable IDs, shape, geometry, health, starting intact state, passability flags, and tags
- `height_shapes` and `roads`: see [Land shapes](#land-shapes)
- `requires_buildable_regions`: optional boolean; default false. When false, base missions allow building anywhere except blocked terrain, resource-well reservations, power/support limits, footprint overlap, and mission-specific rules. Set true only for an explicitly restricted scenario.
- `buildable_regions`: authored base/expansion readability hints where normal footprint/buffer rules still apply if `requires_buildable_regions` is true
- `blocked_regions`: impassable terrain such as cliffs, ridges, deep water, wreck fields, or map-edge blockers
- `resource_basins`: visual/logical pockets around important wells
- `chokepoint_markers`: authored spots intended for Defense Tower wall play, attack lanes, or route proof
- `visual_lanes`: roads, dirt paths, or open corridors that guide the player visually before any movement-speed bonus exists

### Biome

`biome` picks the plants, see [what grows where](../art/props/meadow/README.md#what-grows-where). `lake_pine_forest` is dark pine forest. Any other value, such as `meadow_light_forest`, gets the mixed trees of First Landing. It does not change the ground colors or any rule.

Trees grow wherever a round region that blocks movement and building has the tag `forest`. Let neighboring woods overlap or leave at least 100 units between them, so tanks don't get stuck. For Level 2, `TerrainSmoke.cs` checks that a heavy tank fits on every road and that no open ground is cut off.

### Land shapes

Everything here is in map units: 24 to a meter, +Y is south. `python tools/validate_content.py` checks all of it.

**Polygon regions.** A terrain region with `"shape": "polygon"` has `points`, measured from its `center`, and optional `holes`, each a list of points inside it. The Level 2 lake is one polygon with the island as its hole. The outline may bend inward but not cross itself. Moving `center` moves everything. The map editor can move, copy and delete such a region, and keeps its outline when it saves. It cannot reshape it. For a shoreline, trace it from a picture with [map_from_picture.py](engineering-standards.md#maps-from-a-picture).

**Height shapes.** `height_shapes` is a list of raised pieces of ground. Where several overlap, the highest wins. Without any the map is flat. Heights are in meters, all other sizes in map units.

| `kind` | Fields | Shape |
| --- | --- | --- |
| `hill` | `center`, `radius` (`x` and `y`), `height` | A round or oval hill |
| `plateau` | `points`, `height`, `falloff` | Level on top. The edge falls to zero over `falloff`, measured inward from the outline |
| `ridge` | `points` (each with its own `height`), `width`, `falloff` | A band that rises and falls from point to point. Flat across `width`, then down over `falloff`. Laid against a plateau it is a road up the cliff |

A 5 m plateau with a `falloff` of 50 has cliffs nobody can climb. A ridge that gains 1 m of height every 80 to 130 units is an easy road.

**Roads.** `roads` is a list of `id`, `width` and `points`. They are only drawn and grant no bonus. The ground keeps grass off them.

**Rules.** `game/data/maps/elevation_rules.json` has the steepest ground troops can walk on (`max_walkable_slope_degrees`, 30) and build on (`max_building_slope_degrees`, 8).

The map editor keeps height shapes and roads when it saves. It cannot show or edit them yet.

### Cover

Give any terrain region a `cover` number and infantry beside it are harder to hit from the other side. The number is the share of aimed shots that miss, from 0 to `max_miss_chance`. Leave it out for no cover. The map editor has a Cover field in the region panel. It works with rectangles and circles, not with polygons, and does not change movement or building:

- on a region that blocks movement, soldiers take cover behind it
- on a region they can walk into, such as a crater or a trench, whoever stands inside is covered from every side

All `rocks` regions have 0.4 today. Forests have none.

### Terrain clearance and dressing

Author collision before scattering art. Use the same map for both factions. Region flags own movement and foundation placement separately. Names and tags guide the artist. They never override the flags.

| Authoring choice | Movement | Foundations | Visual treatment |
| --- | --- | --- | --- |
| Meadow or `visual_lane` | Open | Normal placement rules | Short grass, tire tracks, flush stones and low brush |
| `rough_ground` | Open | Blocked | Disturbed or soggy soil, low reeds, no solid props |
| `blocked_terrain` | Blocked | Blocked | Dense stands of trees, outcrops, boulders or an individual solid trunk |
| `low_cover` | Blocked | Blocked | Something waist-high to fight behind: a boulder, sandbags, a wreck. Comes with `cover` 0.4 |
| `water` | Blocked except at intact crossings | Blocked | Water and banks with a visible bridge deck where passable |
| `resource_basin` | Open until occupied | Normal well reservation rules | Shallow ore seam, low rim and loose stone |

The table describes editor presets. In build-restricted scenarios the existing clearing requirement still applies. Give trunks and solid rock a matching blocked core, using several circles or rectangles to outline a grove. Place tall foliage inside that core and keep overhanging crowns away from traffic. Leave gaps as actual open ground. Roads grant no movement bonus. Scattered cosmetic grass, pebbles and shadows never change a route. An exhausted, unoccupied well leaves no extra blocker.

Use **F5 → P** to inspect the edited mission's starting layout. Check the four unit sizes in the actual clearance grid and use Shift-click twice to test an exact route. Shift-P switches sides for energy walls. A unit fitting at one point does not guarantee a connected route. Test both directions and leave extra room for formation traffic on main lanes. Use short gaps between solid obstacles for infantry shortcuts. Check each gap after moving it because rasterization depends on grid alignment. No hidden vehicle bans or individual leaf collisions.

The preview samples the Rifleman, Rover, Medium Tank and Heavy Tank radii from content. The bands describe clearance for the unit center at the 8 px cell centers. A route that would stop at a substitute destination counts as disconnected. The preview includes starting structures, power links and bridge overrides. It excludes construction and destruction later in the match.

**Art clearance.** At 24 px per metre, the Rover's pathing diameter is 2.60 m and the tanks use 3.02 and 3.60 m. The [rendered widths](../art/units/vehicles_rts/README.md) are 2.60, 3.02 and 3.598 m. Start with about 0.5 m of low shoulder inside each blocked edge next to traffic. Fill that margin with gravel or brush. Set the hard faces of rocks and trunks farther back at turns, where the full hull swings wider. This is a dressing guideline. Check approaches in motion at the gameplay camera. For an example, two straight openings of 44 px and 76 px in the test layout admit infantry and a Rover respectively. Rotation, alignment and neighboring obstacles matter.

First-pass `map_objects` bridge shape:

```json
{
  "id": "bridge_central_isle_west",
  "object_type": "bridge",
  "shape": "rect",
  "center": { "x": -466, "y": 0 },
  "size": { "x": 262, "y": 176 },
  "max_health": 600,
  "starts_intact": true,
  "blocks_movement_when_broken": true,
  "tags": ["bridge", "central_isle"]
}
```

Bridge prototype rules:

- Bridge objects are geographic facts of the map, not a generic neutral-infrastructure framework.
- Intact bridges subtract passable geometry from blocked water/cliff terrain for pathfinding.
- Rasterization preserves blocking regions smaller than an 8 px cell. A bridge subtracts a blocking cell only when its geometry covers the whole cell; partially covered edges remain conservative within the grid resolution.
- Broken bridges add no passable geometry, so underlying blocked terrain applies normally.
- The [bridge model](../art/props/bridge/README.md) stretches to the size of the rectangle, with the road along the longer side. Both ends should lie on the bank.
- Bridge IDs must be stable because missions, editor exports, smoke tests, and future saves may refer to them.

First-pass map ID:

- `map_first_landing_greybox`

Prototype rules:

- First Landing retains its original map ID and uses an authored meadow with circular forest and rock cores. Both flags must block movement and construction for the `forest` or `rocks` tag to replace a circle with 3D scenery.
- The map should include a player start, enemy edge-of-fog reveal, central choke, contested well, and enemy pylon weak point.
- The F5 map shows the exact blocker shapes. An open resource seam stays walkable. An installed Extractor blocks its own footprint.
- Milestone 3 should make terrain regions real enough to support Level 2 route proof, with the F5 in-game map editor/tuner used as an internal Stratezone-shaped authoring aid for mission markers, terrain regions, and map objects. It may create, move, resize, delete, inspect, validate, export snippets, and guarded-save owned marker/region/object arrays, but content JSON remains the canonical reviewable data store.
- Milestone 4 should prove at least one blocked terrain feature, one readable base/expansion pocket, one resource basin, and one Defense Tower wall chokepoint. Base missions should not use buildable pockets as a hidden whitelist unless explicitly specified.

## Faction Definition

Required fields:

- `id`
- `display_name`
- `color_key`
- `available_unit_ids`
- `available_building_ids`
- `economy_modifiers`
- `production_modifiers`
- `ai_profile_id`
- `tags`

First-pass faction IDs:

- `faction_player_expedition`
- `faction_private_military`

Prototype rules:

- The private military faction uses player-like technology with different color/skin.
- Level 1 private military production should be slower than normal baseline.
- Enemy rebuild and production must spend limited resources.

## Mission Definition

Required fields:

- `id`
- `display_name`
- `target_duration_minutes`
- `map_id`
- `start_pattern`
- `player_faction_id`
- `enemy_faction_ids`
- `starting_entities`
- `starting_resources`
- `resource_wells`
- `available_unit_ids`
- `available_building_ids`
- `objectives`
- `failure_conditions`
- `event_ids`
- `fog_rules`
- `special_rules`
- `tags`

First-pass mission ID:

- `mission_first_landing`

Allowed `start_pattern` values:

- `deployed_base`: the player begins with an authored live base.
- `player_places_colony_hub`: the player starts with a force and must place the first Colony Hub.
- `partial_damaged_base`: the player begins with a damaged or disrupted authored base.
- `no_base_force`: the player begins with units/equipment and no normal base.
- `allotted_force`: the mission starts from a fixed authored force, with limited or no production assumptions.

Mission presentation fields:

- `presentation.briefing_title_key`, `briefing_body_key`, `start_objective_key`, `success_key`, and `failure_key` are localized text hooks for the core mission flow.
- The briefing body is read over the radio once when its mission starts. The recording is `game/assets/audio/voice/en/<briefing_body_key>.wav`: a clean mono voice, because `MissionRadio.cs` adds the radio sound. Without a file only the words appear. Record it again whenever the text changes; [Voice Lines](voice-lines.md) says how.
- `voice.dispatch.<warning>.<number>` texts are what the dispatcher says for the alerts, with recordings named the same way. They belong to no mission.
- `presentation.retry_hint_key` is an optional localized hint shown on mission failure.
- `presentation.tactical_note_key` is an optional localized HUD/debug note for player-known tactical framing.
- `presentation.map_callouts` is an optional list of sparse callouts with `marker` and `text_key`; each marker must match an authored mission marker and each text key must exist in localization.
- Presentation fields must not reveal hidden enemy plans. They should name known terrain, known risks, or concise retry advice.

Mission marker fields:

- `mission_markers` use stable `id` plus `position`.
- `mission_markers.tags` is optional, and should be used for required-feature validation when the marker's role is broader than its exact ID, such as `player_start`, `contested_well`, or `enemy_edge_of_fog`.
- Required-feature validation should prefer exact IDs and tags over marker-name substring guesses.

Prototype rules:

- starts already landed
- lasts about 5-10 minutes
- uses bright readable meadow/field terrain with light forest
- includes a controllable Commander at base
- includes one contested central well
- includes a central choke that can be blocked with tower-wall play
- includes an enemy pylon weak point that can disable an enemy tower route
- includes authored mission markers for base positions, wells, AI build slots, rally points, and choke points
- includes an enemy AI profile for first rebuild delay, first central-well claim delay, first attack delay, optional early patrol delay/interval/count, rebuild cadence, production cadence, `attack_group_sizes`, patrol group size, central-well interest, contested-well rebuild cooldown/limit, pressure slowdown, train-time multiplier, authored patrol marker list, and optional `wall_guard_markers` with `wall_guard_min_materials`, the materials the enemy must hold before it fills those posts
- names an enemy doctrine in the profile and overrides single fields of it, see "Enemy Doctrine Definition"
- may include `presentation` keys for briefing title/body, start objective, success, failure, retry hints, tactical notes, and map callouts; these keys must exist in localization once wired
- may include `mission_triggers` for authored pacing beats such as coalesced base-building pressure
- may include `mission_object_overrides`, each with `object_id` and `starting_health_percent`, so a later mission can start with a damaged map object without duplicating the map record
- uses `available_unit_ids` as the trainable-unit truth for both player production and enemy AI production in that mission
- uses `available_building_ids` to hide or lock mission-inappropriate build and upgrade commands without deleting future content records
- future first-demo missions should use authored `starting_entities`, `starting_resources`, `available_unit_ids`, and `available_building_ids` rather than a player-selected loadout system
- future first-demo missions may use partial bases, allotted or irreplaceable troops, or no-base starts when the mission proof target needs that shape
- starts the player with exactly one `unit_grunt`, one `unit_guardian`, one `unit_rover`, and one `unit_commander`
- exposes `unit_grunt`, `unit_cadet`, and `unit_rifleman` as Level 1 trainable units; `unit_guardian`, `unit_rover`, and `unit_commander` stay scenario/start-only for Level 1
- hides `building_vehicle_bay` in Level 1 rather than presenting it as a disabled command
- wins by destroying all required enemy targets
- loses if the Commander dies
- destroying either Colony Hub releases a Medium Tank occupant; hostile Hub occupants are required targets and prevent mission completion while alive

## Combat Rules Definition

`game/data/combat/combat_rules.json` holds one record, `combat_rules_default`, with the numbers behind kneeling and cover. [System contracts](system-contracts.md#combat-system) describe what they do.

- `kneel_miss_chance`: share of aimed shots that miss a kneeling unit
- `cover_reach`: how close to a piece of cover a soldier has to be, in content units from his center to its edge
- `max_miss_chance`: the most that kneeling and cover can add up to. They combine as separate chances, so 0.25 and 0.4 make 0.55 before this limit
- `miss_memory`: how strongly the last results push the next roll. 0 is plain dice. 1 leaves almost no luck
- `aimed_damage_types`: the damage types that can miss. A weapon with an `area_radius` never does

`tools/combat_rules_checks.py` checks the ranges.

## Enemy Doctrine Definition

`game/data/ai/enemy_doctrines.json` holds the shared settings for how an enemy force thinks. A mission's `enemy_ai_profile` uses them like this:

- A mission that starts with enemies on the map needs a profile. Without one it does not load.
- `id` names the profile and is required. Leave an optional field out to get its default. `null` is refused.
- `doctrine_id` picks the shared record. First Landing and Wells at the Ridge use `ai_doctrine_standard`. The simpler `ai_doctrine_basic` remains available to bare simulation fixtures.
- `doctrine_overrides` lists only the fields this mission changes. A misspelled field is refused.
- `attack_group_sizes` is the size of each attack in turn. The last number repeats.
- `rebuild_sites` lists what the enemy rebuilds and where, in order: `building_id`, `marker`, and optional `only_for_well` for a building that only serves the contested well. Leave it out and the enemy rebuilds what it started with, plus the contested Extractor.
- `expand_after_home_well_depletion` (boolean, default false) enables [independent well expansion](system-contracts.md#enemy-construction-and-power) after the home supply runs out. The home wells are those with enemy Extractors at mission start. The contested well retains its own rules. No extra positions need to be authored.
- `hub_marker`, `extractor_marker` and `rally_marker` default to `enemy_base`, `enemy_extractor` and `enemy_rally`. Every marker a profile uses has to exist in the mission. A missing one stops the mission from loading.

Mission objectives are separate from `attack_focus`, `hunt_unit_ids` and `defend_buildings`. Both missions can switch to other known targets if the Hub is missing. The Level 2 `central_island_attack_via_bridge_id` gates the island mining route. Attacks can still use open land routes.

Distances are content units (1 is 1 m). Priority lists are lists of groups: earlier groups matter more, and buildings in one group matter equally.

Home and troops:

- `home_radius`: armed player troops this close to the enemy Hub make everyone at home fight. `recall_attackers` decides about troops who are out attacking
- `home_alarm_needs_sight`: true for campaign missions. An intruder must be seen or give their position away by shooting
- `pursuit_range`: how far attackers and helpers turn aside for a player unit
- `retreat_health_ratio`, `recover_health_ratio`: hurt troops go home at the first, and are sent out again only above the second
- `scout_delay_seconds`: when the first scout leaves

Money:

- `income_multiplier`: enemy income compared with the player's
- `save_for_rebuilds`: hold back the price of missing buildings before training
- `pylon_reserve`: how many Pylons' price is never spent on anything but a Pylon, a Power Plant or an Extractor. 0 keeps nothing back
- `army_limit`: the usual army. Stop training at this many fit troops, wall guards not counted. A raid it would lose lifts the limit until the raid is over. 0 means no limit
- `troop_mix`: unit IDs with weights. Empty means train whatever fits
- `emergency_unit_ids`, `emergency_production_cooldown_seconds`: what to train, and how often, when defenders are outnumbered. The first order goes out at once. This pace is the main difficulty dial for a raid on the enemy base
- `raid_memory_seconds`: how long it remembers a raider it no longer sees. 0 turns the whole reaction to raids off
- `raid_rebuild_radius`: during a raid it only rebuilds the Barracks, Power Plants and Pylons this close to its Hub
- `guard_unit_ids`: who may stand at wall guard posts
- `rebuild_order`: priority list for rebuilding when the mission has no `rebuild_sites`

Attacking:

- `attack_in_waves`: send whole groups, wait for the last one to finish, and rest in between. Scouts and attackers plan on the ground they know in either mode
- `regroup_seconds`: that rest
- `home_defenders`: how many always stay home
- `recall_attackers`: `never`, `home` (when home is attacked) or `always` (when anything is attacked)
- `attack_focus` lists priorities in order. A building ID or `any_known_building` needs explored ground. A unit ID or `any_known_unit` needs current sight. A marker gives a place to investigate once. After an empty search, a mission with markers and `any_known_building` can send a spare scout to unexplored ground around its first search marker. Each entry must be valid and unique
- `attack_targets`: priority list for which known player building to hit on the way
- `adapt_after_lost_groups` counts separate attack groups that lost troops to one known tower or in one area. Zero disables learning
- `adapt_memory_seconds` sets the rolling evidence window. The response expires as soon as too few observations remain. Zero disables learning
- `adapt_loss_radius` groups nearby casualties in meters and sets the area to try to bypass. A known tower also has its own firing range
- `adapt_cut_power` lets attackers choose an exposed source in a known tower's supply line
- `adapt_guardians` is the number of Guardians to favor against observed towers and armor. Zero leaves the usual unit mix alone. Production, home defense and group limits still apply
- `remembers_buildings`: buildings seen once stay known
- `hunt_unit_ids`: units worth chasing wherever they are seen

Defending:

- `defend_buildings`: priority list of what gets help. Empty turns help off
- `held_ground_radius`: player troops this close to a place hold it
- `reaction_seconds`: how long until orders go out after the first hit
- `alarm_quiet_seconds`: how long after the last hit or sighting an alarm ends. A raid ends this long after the last hit on a building
- `help_size`: the most troops sent to help. 0 sends nobody
- `retake_size`: the most troops sent to take lost ground back, even when attacks are bigger. 0 never tries
- `retake_delay_seconds`: how long after losing it
- `hold_seconds`: how long they stay once the place is clear
- `lured_wait_seconds`: how long a defender who was lured from his post stands where the fight ended before he walks back
- `kneel_delay_seconds`: how long enemy troops with `can_kneel` stand still before they kneel. Applies to attackers as well
- `confidence`: how far ahead a group must be before it is sent. 1 is an even fight. In 200 simulated fights, groups at 1.25 or better won 94 of 95

`tools/enemy_ai_rules.py` checks all of this. To read what one mission ends up with, run the mission truth report.

## Mission Event Definition

Required fields:

- `id`
- `display_name`
- `trigger`
- `warning_text`
- `spawn_rules`
- `targeting_rule`
- `resource_cost`
- `repeat_behavior`
- `tags`

Prototype rules:

- events should be inspectable and tunable
- Level 1 pressure should be tame but active
- event warnings should appear before danger when practical
- `mission_triggers` now support first-pass pacing guards through watched player building IDs, minimum elapsed time, coalescing window, cooldown, max fire count, and enemy attack group size
- the coalescing window starts when the enemy first discovers a watched building. A Barracks or Extractor destroyed before discovery never starts the clock. The minimum elapsed time still runs from mission start
- new warning text should use localization keys; current `warning_text` fields are English prototype fallbacks until older event records are migrated to the keyed presentation path

## Objective Definition

Required fields:

- `id`
- `display_name`
- `objective_type`
- `target_filters`
- `success_condition`
- `failure_condition`
- `hud_text`
- `completion_behavior`
- `tags`

Prototype objective types:

- destroy required enemy targets
- protect mission-critical unit
- survive event pressure, if needed for a mission beat

Localization guidance:

- new objective HUD text should use localization keys; current `hud_text` fields are English prototype fallbacks until objective presentation is fully keyed
- failure and success messages should use stable result keys plus arguments, not raw localized strings in simulation rules

First-demo failure-condition guidance:

- authored missions may fail on declared critical units, Colony Hub/base loss, transport/extraction loss, required Grunt/equipment loss, or combinations that remain readable
- timer-expiry mission failure is not planned for the first demo unless the roadmap is explicitly reopened
- countdown-style events may exist for warnings, arrivals, extraction pacing, or optional pressure, but not as hidden mission-loss timers

## Validation Expectations

Once content files exist, validation should check:

- all IDs are lowercase snake_case
- all referenced IDs exist
- no duplicate IDs exist
- required English localization keys exist
- required fields are present
- numeric values are in sane ranges, and amounts the game counts in whole numbers (costs, health, unit counts, group sizes, `random_seed`) are whole
- a mission that starts with enemies on the map has an `enemy_ai_profile`
- no unit or building uses separate `weapon_ids`
- combat-capable units and armed buildings include direct attack stats
- no mission references missing factions, objectives, events, resources, or map IDs
- First Landing includes the required units, buildings, resource rules, commander fail state, and enemy faction
- placeholder values are clearly marked or tracked until balanced

Validation should be callable from a documented command once tooling exists.

## Content Data Done Means

A content data change is done when:

- the changed records use stable IDs
- references resolve
- values are not duplicated in scene/UI logic
- relevant system contracts still match
- validation passes once validation exists
- manual closeout reports any placeholder values or assumptions
