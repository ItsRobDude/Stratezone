# AGENTS.md

Guidance for Codex and other coding agents working in this repository.

## Project Identity

Stratezone is a mission-first colony RTS, not a pure base-builder and not a pure Command & Conquer clone.

The strongest old-game inspiration is Dominion: Storm Over Gift 3, with useful secondary lessons from classic Command & Conquer-style RTS pacing. Borrow the fast, readable build-and-command feel; do not copy exact factions, units, art, maps, names, or story.

The durable design rule is:

> RimWorld for colony stakes. Dominion/C&C-style RTS for battlefield control.

Keep the base alive, readable, and tactically relevant. Avoid adding deep simulation just because it is interesting.

Current locked vision choices:

- Grunts are important recruitable units. They are useless in combat, should run when badly hurt, and losing them should hurt because replacing them costs resources.
- Levels are fresh authored scenarios, closer to a classic RTS campaign than a persistent colony sim.
- Combat uses individual units with varied strength, specialty, and cost. Some units should perform best in groups; elite or expensive units can stand alone better.
- First-pass combat balance should make basic infantry die fast, make base structures slow to crack with small arms, make armor highly resistant to ballistics, and make explosives the siege lane.
- Resource gathering uses Dominion-style limited wells: place a refinery/extractor over a resource node, protect it, and expect it to eventually run out.
- The first enemy faction is a private military force with similar technology/troops, reskinned and tuned differently.
- The first mission has a controllable on-map commander troop who must be defended. He is a fragile fail-condition unit with a pistol, and keeping him at home base should be a sensible strategy.
- Fog of war uses classic black unexplored areas. Once explored, an area stays visible rather than returning to gray shroud; enemies and structures in explored areas remain visible in real time, while enemies that move into never-explored black fog are hidden.
- First prototype buildings are Colony Hub, Barracks, Power Plant, Pylon, Extractor/Refinery, and Defense Tower.
- First prototype units are Grunt, Cadet, Rifleman, Guardian, Rover, and Commander.
- Cadets should be the fastest, cheapest, weakest, easiest-to-kill combat troop. Riflemen should train only slightly slower and be a small step up. Guardians should be slower, more expensive specialist anti-armor / anti-defense infantry.
- Kneeling and cover are general rules for every map. The player's infantry with `can_kneel` kneel only when ordered (`K` or the button) and hold their ground until the next order. The enemy's kneel by themselves after standing still, with the delay set in the enemy doctrine. There is no prone. Cover only helps against shots that cross it. Troops never look for cover on their own. Explosions ignore both. Misses are dice with a memory, so they average out to the number in the data.
- Colony Hub is where new units spawn.
- Barracks controls what can be trained by level, allowed troop count, and upgrade unlocks.
- Guardian production should be unlocked by upgrading the Barracks itself. Vehicle Bay remains a powered physical Barracks add-on for Rover/heavy-armor capacity.
- Vehicle Bay is silently locked and hidden in Level 1.
- Power Plant generates power in a small radius and must be built near the Colony Hub, so remote sites need a Pylon chain. Underpowered buildings shut off.
- Pylons link power over long distances.
- Defense Towers create an energy wall when placed near another compatible Defense Tower, blocking enemy pathing until a tower is destroyed.
- Gun Towers and Rocket Towers are preferred as in-place upgrades from Defense Towers; they can still act as wall anchors, but cost more because they are armed.
- Med Hall, Logistics / Repair Pad, and Artillery Battery have prototype content records, but should only enter missions when their support/siege roles improve tactical clarity.
- Neutral Repair Platform is cut from the first demo.
- Enemy bases should rebuild and produce from limited resources, racing the player for additional wells, but Level 1 should do this slower than normal.
- Level 1 enemy pressure should be slow and readable: small groups of 1-3 attackers, some defenders left at base, and no omniscient HUD warnings about hidden enemy plans.
- Future base-building pressure triggers should have grace, cooldown, or coalescing rules so normal early actions such as Barracks built and first Extractor built do not fire back-to-back raids.
- Enemy rival-officer behavior should stay internal and mission-local: it may remember events and adjust actions, but it must not create player-facing adaptation text or alerts.
- Level 1 trainable troop rules are slice-specific: the player and first enemy AI may train Grunt, Cadet, and Rifleman; the player starts with exactly one Guardian, one Commander, one Grunt, and one provided Rover; the player cannot train more Guardians, Rovers, or Commanders in Level 1.
- Mission starts are authored, with no player-selected loadouts for now. Later missions may start with partial bases, allotted or irreplaceable troops, or no base at all.
- Barracks Guardian upgrade is the likely Level 2 unlock if the resource-race mission can carry it. Mission 2 should still have the player build/place their base rather than starting with a finished base. Vehicle Bay / Rover production should enter the first five-level demo, likely Mission 3 or Mission 4, and never Level 1.
- Do not use command-link restoration as the default explanation for unit or building unlocks.
- Repair should work in First Landing and cost materials based on missing health percentage.
- Player alerts should feel like classic RTS command warnings, but only for player-known events such as enemy spotted, own assets under attack, power offline, construction complete, and training complete.
- Mission presentation should use short field-command briefings, direct objective verbs, sparse map callouts, truthful success/failure messages, and localizable player-facing strings.
- Level 1 is a small 5-10 minute mission in bright readable meadows/fields with light forest.
- Destroying either player's or enemy's Colony Hub releases a Medium Tank occupant as a permanent rule; enemy Hub occupants must be killed before a mission can complete.
- Destroyed Barracks quietly release three same-faction Cadets, and destroyed Power Plants quietly release one same-faction Cadet; these are intentionally undocumented in-game flavor surprises inspired by Dominion: Storm Over Gift 3.
- Static fallback positions for AI markers, such as `EnemyAiMarkers.FirstLanding`, exist only for legacy test fixtures and are not a second source of truth. Mission data wins.
- Ancient-tech mystery is out of scope for now.
- Med Hall, Logistics / Repair Pad, and Neutral Repair Platform are cut from the first demo unless the roadmap is explicitly reopened. Artillery Battery remains a preferred Mission 5 siege candidate.
- Visual tone is military-industrial with restrained near-future utility tech.
- Presentation is 3D with real animation. The camera is a fixed 45° orthographic RTS camera that rotates freely: middle-mouse drag rotates, `Home` resets to north. The simulation stays 2D and Godot-free underneath.
- 3D assets should stay faithful to the established 2D concept and sprite designs (silhouettes, gear, proportions, color schemes) as closely as practical. The old hand-drawn/cel rendering look is not itself a requirement.
- Characters and buildings are built by us in Blender. No stock characters ship.
  - All infantry share one base body and skeleton; unit identity comes from gear and silhouette.
  - Animation mixes selected Mixamo clips with custom clips.
  - AI-assisted concept art remains acceptable as design reference.
- The Steam Deck is the weakest target and sets the performance floor. The development desktops are not a constraint.
- Playable elevation uses smooth hills authored in map data, debuting in Level 2.
  - Slopes too steep to climb are impassable.
  - Height difference scales weapon range and exploration sight both ways, with a hard block for big climbs.
  - There is no uphill damage penalty.
  - Hill crests do not block shots for now.
  - Height is gameplay truth in the sim. Terrain art and Gaea dressing follow it.
- Building footprints follow each building's real outline plus a small buffer, not generic circles or squares. Buildings are physical walls: players and the enemy can wall off routes with buildings or trap themselves with a bad layout.
- Controls follow real-RTS conventions:
  - a grid command card (`Q W E R T` / `A S D F G` / `Z X C V B` by button position)
  - the number row for control groups
  - Stop, Hold Position, Attack-move, and Shift-queued orders
  - Rally points and Patrol are not planned for now.
- The first public build target is a five-level demo. The project is still pre-demo and should not be marketed from the current greybox mission.
- Failure criteria can vary per mission: commander killed, main base destroyed, convoy failed, transport failed, required Grunt/equipment lost, or combinations of those. Timer-expiry failures are not planned for the first demo unless the user explicitly reopens that scope.

## Source of Truth

Read the focused docs before making broad changes:

1. `docs/project-identity.md` for player promise, design pillars, and scope boundaries.
2. `docs/technical-architecture.md` for stack direction and system ownership.
3. `docs/system-contracts.md` for first-pass prototype behavior contracts.
4. `docs/content-data-spec.md` for stable IDs and content data shapes.
5. `docs/engineering-standards.md` for coding, validation, and contribution standards.
6. `docs/first-landing-mission-spec.md` for Level 1 details.
7. `docs/product-roadmap.md` for milestone direction and unresolved decisions.
8. `docs/content-roadmap.md` for mission archetypes, map-content direction, and first-demo content-shape decisions.
9. `docs/implementation-checklists.md` for acceptance checks, done rules, and baseline content IDs.
10. `docs/release-roadmap.md` for public build, itch.io, and Steam readiness.
11. `docs/3d-presentation-plan.md` for the 3D presentation overhaul, the building footprint/pathfinding fix, and the controls/hotkey overhaul.
12. `docs/3d-art-direction.md` for what 3D assets should look like (the existing sprites are the design bible) and how armored characters are rigged and animated.
13. `docs/story.md` for what is true in the game's world: who is there, why they fight and what is still open.
14. Code and assets once implementation begins.

`docs/idea-pile.md` holds undecided ideas. It is not a source of truth, and nothing gets built from it.

If code and docs drift, fix the drift deliberately. Do not silently turn current implementation accidents into product truth.

## Current Stage

This repo is in pre-production / prototype planning. The first Godot project scaffold exists, compiles, and passes a headless smoke check on this machine. Prefer small implementation steps until the first greybox RTS loop is proven end to end.

Locked first prototype technical direction:

- Engine: Godot 4
- Language: C#
- Target platforms: Windows first, the Steam Deck as the performance floor (Linux native or Proton, decided by measurement), then itch.io/Steam-friendly desktop packaging
- Visual style: readable 3D military-industrial sci-fi through an orthographic 45° rotatable camera, over a 2D simulation (see `docs/3d-presentation-plan.md`)

If this direction changes, update this file and the README in the same pass.

## Product Guardrails

- Start with one playable mission, not a full sandbox.
- Keep colony systems light and legible.
- Make power/build radius central to base expansion.
- Underpowered buildings should shut off, not merely lose bonuses.
- Power Plants generate local power; Pylons extend/link it over long distances.
- Vehicle Bay and future physical production add-ons should require power so expanding production creates new power-network vulnerabilities. Barracks upgrades should require the Barracks to stay powered.
- Treat Defense Tower wall links as path-blocking gameplay, not cosmetic VFX.
- Prefer in-place armed tower upgrades from existing Defense Towers so players can establish walls quickly, then invest in weapons without losing the wall role.
- Make grunts valuable as expensive recruitable units, not life-sim colonists.
- Grunts must not be given combat utility in the first prototype; running when badly hurt is their defensive behavior.
- Building placement should not show a visible grid.
  - Each footprint is the building's real outline plus a small buffer.
  - Pathing, placement, picking, and ranges to buildings all use that same shape.
  - Buildings block movement exactly where their walls are, so walling with buildings is allowed.
- Prefer infrastructure strikes over simple unit-spam victory.
- Keep factions, lore, and unit rosters small until the core loop is fun.
- Do not add ancient-tech systems, mystery artifacts, or alien-tech progression unless the user reopens that scope.
- Do not add multiplayer before the single-player loop is proven.
- Do not add complex procedural generation before one authored mission works.

## Anti-Drift Rules

- Do not add mechanics, lore systems, unit types, factions, dependencies, or tooling unless they map to a current milestone, source doc, or explicit user request.
- Do not turn an open question into implementation truth silently. Update the smallest relevant doc or ask.
- Do not use scene/UI code as the only source of gameplay truth.
- Do not do unrelated cleanup or broad refactors while implementing a feature.
- Do not claim a feature is done without reporting commands, manual checks, and remaining risks.
- If a behavior cannot be justified from the docs, stop and fix the docs before coding it.

## i18n Guardrails

- Do not add new player-facing English strings directly inside simulation rule code.
- Simulation results should expose stable message keys plus arguments; presentation localizes them.
- Content IDs are never player text, save identity, or translated values.
- `display_name` is an English prototype fallback only. Prefer localization keys such as `unit.unit_grunt.name`.
- New HUD, command, objective, warning, tooltip, validation, or mission-result text must be localizable.
- Debug-only labels and developer logs may stay English if they are not shown as player-facing copy.

## Architecture Guardrails

Keep simulation state separate from presentation.

- Simulation owns resources, grunts, jobs, power, combat rules, events, mission objectives, AI, and saveable state.
- Presentation owns 3D models, animation, particles, camera, sound, and UI rendering.
- Content data owns units, buildings, factions, missions, maps, event definitions, and balance values.

Avoid burying gameplay rules directly inside scene/UI code. The game should be testable and tunable without opening every visual object.

Before adding a new dependency, framework, content pipeline, or tool, check whether it meaningfully improves the first playable mission. If not, document it as a later option instead of adding it now.

## File Size Guardrails

Prevent large catch-all files before they become hard to reason about.

- Prefer small, single-owner files over broad manager files.
- Treat 900 lines in a hand-written code file as a review trigger: either split the file or explain why it should stay together.
- Keep Godot scene scripts especially thin: route input, presentation, and node wiring to simulation systems instead of accumulating rules.
- Split growing systems by stable roles: definitions, state records, commands, system logic, events, debug views, and presentation adapters.
- Do not hide unrelated features in the same file just because they share a scene or milestone.

## Documentation Expectations

When adding or changing game direction, update the smallest relevant doc:

- `README.md` for top-level identity and current direction.
- `docs/project-identity.md` for player promise and design boundaries.
- `docs/technical-architecture.md` for stack or system-boundary changes.
- `docs/scaffold-plan.md` for first Godot scaffold expectations.
- `docs/first-landing-mission-spec.md` for Level 1 mission changes.
- `docs/content-roadmap.md` for mission archetypes, map-content decisions, and first-demo content shape.
- `docs/system-contracts.md` for first-pass system behavior changes.
- `docs/content-data-spec.md` for content schema, stable IDs, or tunable data changes.
- `docs/implementation-checklists.md` for acceptance checks, done rules, or content ID changes.
- `docs/engineering-standards.md` for validation and process changes.
- `docs/product-roadmap.md` for milestone status and open decisions.
- `docs/unit-roster.md` for unit jobs, matchups and open roster decisions.
- `docs/story.md` for story facts Rob has decided, and `docs/idea-pile.md` for ideas he has not.
- `docs/voice-lines.md` for spoken lines: how they are made, whose voice is whose, and every AI-made recording.
- `docs/sound-effects.md` for sound effects: what is heard when, how they are made, and every AI-made file.
- `docs/release-roadmap.md` for public-build or storefront-readiness changes.
- `docs/3d-presentation-plan.md` for 3D presentation, asset pipeline, camera, controls, and footprint/pathing plan changes.
- `docs/3d-art-direction.md` for 3D asset look, per-asset design notes, palette, and armored-character rigging/animation guidance.
- Future design docs only when a topic needs more detail than these files can hold.

Keep docs concrete. Prefer player verbs, systems, constraints, and examples over vague mood language.

## Validation

Before calling implementation work done, run the full local stack from the repo root:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File plugins/stratezone-mission-steward/scripts/validate_stratezone.ps1
```

It runs content validation, the Godot C# build, simulation smoke, the content drift check, tooling regressions, headless Godot smoke, and headless scene/input interaction regressions. Pass `-SkipGodot` only for docs- or data-only work, and say so in the closeout.

Individual checks:

- `python tools/validate_content.py`: content schema, references, and i18n.
- `python plugins/stratezone-mission-steward/scripts/check_content_drift.py`: locked design rules for every mission.
- `python plugins/stratezone-mission-steward/scripts/mission_truth_report.py [--mission <id>]`: what each mission actually offers.
- `dotnet build game/Stratezone.csproj`
- `dotnet run --project tests/SimulationSmoke/SimulationSmoke.csproj`
- `python -m unittest discover -s tests/Tooling`: repository tooling regressions.
- `pwsh -NoProfile -File tools/godot.ps1 -Smoke`: headless engine smoke. `-Which` prints the resolved build, `-Import` runs an editor import pass, and any other arguments launch the game. An import with a newer 4.7 patch raises the SDK version in `game/Stratezone.csproj` and leaves a `.old` copy. Keep the new version, run the checks and delete the copy.
- `pwsh -NoProfile -File tools/godot.ps1 -Check -Headless -Script res://../tools/verify_fixed_step_presentation.gd`: real scene/input assertions without rendering. `-TimeoutSeconds` bounds a checked script run; optional rendered capture uses `-Check -Script res://../tools/verify_fixed_step_presentation.gd -UserArgsJson '["--capture"]'`.
- `pwsh -NoProfile -File tools/crowd_test.ps1`: frame times with up to 330 units fighting, compared with the last run on the same hardware. Run it after big changes. Only a real Steam Deck run counts for the Deck targets. See `docs/engineering-standards.md` "Crowd Test".
- `python tools/map_from_picture.py art/maps/<map>/layout.json`: traces the water in a reference picture and draws the map over it. `--write` updates the shoreline in `maps.json`. See `docs/engineering-standards.md` "Maps From A Picture".
- `pwsh -NoProfile -File tools/godot.ps1 -Check -Script res://../tools/map_photo.gd -UserArgsJson '["<mission id>"]'`: pictures of any mission's map. Look at them after every change to ground or map data.
- `python tools/art/check_art.py --asset rifleman` or `--all`: fresh checks and Godot captures of existing study exports with ignored asset receipts. Asset IDs are `colony_hub`, `rifleman`, `rifleman_industrial`, `rover`, `trees`, `field_buildings`. `--check-receipt <path>` checks saved evidence freshness; no builders, exports or LFS downloads run automatically.

Always launch Godot through `tools/godot.ps1`. Any stable Godot .NET 4.7.x works if it is at least as new as the SDK version in `game/Stratezone.csproj` (4.7.2 today). No 4.7 patch is pinned: raise that version freely when the checks pass. Godot 4.8 and later require a [compatibility review](docs/engineering-standards.md#godot-compatibility) before adoption. Keep the engine and C# log checks because Godot can exit 0 without loading C#.

Use Blender 5.3.1 for Stratezone. Check `& ./tools/blender.ps1 -Which` and run background scripts with `& ./tools/blender.ps1 -Script <path> [-Blend <source>]`. Check `get_addon_status` before live MCP authoring. Preserve edited sources and use disposable copies for rebuild tests.

3D binaries (`.blend`, `.fbx`, `.glb`, `.exr`, and similar) go through Git LFS, with Blender sources under `art/` and only runtime exports under `game/assets/`. Do not download LFS art you do not need: no LFS checkout in CI, and `GIT_LFS_SKIP_SMUDGE=1` for cloud sessions that only touch code or data. See `docs/engineering-standards.md` "Large Files (Git LFS)".

Git hooks live in `.githooks/`; enable them once per clone with `git config core.hooksPath .githooks`. pre-commit runs the content and drift checks when data or docs are staged, including deletions, and blocks adding local agent state; pre-push runs the build and simulation smoke. Do not bypass them with `--no-verify`.

Shared `mission-steward` and `art-check` instructions live under `plugins/stratezone-mission-steward/skills/`. Codex discovers pointers under `.agents/skills/`; Claude Code uses `.claude/skills/`. Grok discovers both and, in the verified client, prefers `.agents/skills/` for duplicate names. Edit the canonical body and keep both sets of entrypoint names/descriptions aligned. See `docs/engineering-standards.md` for the command and evidence contracts.

Every closeout should also report:

- What files changed.
- Whether the change is docs-only or implementation.
- Commands run.
- Manual checks performed.
- What behavior was verified.
- What was not checked and why.
- Known risks or follow-up work.
- Any assumptions made about engine, scope, or platform.
