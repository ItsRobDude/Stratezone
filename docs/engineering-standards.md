# Stratezone Engineering Standards

This document defines how Stratezone code, content, tools, and documentation should be written and maintained.

Its purpose is to keep Stratezone understandable as a systems-heavy game built with AI assistance. A prototype that works once but cannot be understood later is not a good Stratezone prototype.

## Documentation Role

- **Doc role:** Active source of truth for contributor process, code quality expectations, validation standards, and review/reporting norms.
- **Owns:** engineering discipline, tool expectations, source-of-truth hierarchy, validation strategy, dependency discipline, and AI-assisted contribution rules.
- **Does not own:** product vision, gameplay balance, architecture boundaries, or final milestone priority.
- **Read when:** adding tooling, writing systems, changing validation, refactoring, or asking Codex/Jules/other agents to implement features.
- **Do not read for:** lore, mission design details, or exact player-facing UI copy.

## Core Engineering Philosophy

Stratezone should be built with boring, explicit engineering choices.

Prefer:

- readable code
- small systems with clear ownership
- explicit data
- simple validation
- practical tests
- stable naming
- clear debug surfaces

Avoid:

- clever architecture that only one run understands
- hidden state coupling
- gameplay rules buried in UI callbacks
- procedural content before authored content works
- dependency sprawl
- AI-generated code that looks plausible but violates docs

## Anti-Drift Rules

These rules exist to prevent common AI-assisted and vibe-coded failure modes.

- No silent scope expansion. New mechanics, factions, lore systems, dependencies, tools, or content types must map to a current milestone, source doc, or explicit user request.
- No undocumented gameplay truth. If a behavior cannot be justified from a doc, update the smallest relevant doc before implementing it.
- No scene-only rules. Godot scenes may present and route commands, but simulation systems must own gameplay outcomes.
- No unrelated cleanup. Do not mix feature work with broad refactors, formatting churn, or speculative architecture cleanup.
- No invented finality. Placeholder balance, placeholder assets, and provisional tools must be labeled as such.
- No hidden failures. If validation cannot run, or only part of a behavior was tested, say that clearly in the closeout.

Practical examples:

- Good: `PowerSystem` decides whether `building_barracks` is powered, and the UI displays that state.
- Bad: a Barracks scene script disables itself because a sprite is outside a visual radius.
- Good: `MissionObjectiveSystem` decides win/loss and emits state for the HUD.
- Bad: a HUD label decides the mission is won.
- Good: content data uses stable IDs such as `unit_grunt` and `building_colony_hub`.
- Bad: save data depends on display names or Godot node paths as canonical identity.

## Source of Truth Hierarchy

Follow this order when making decisions:

1. `docs/project-identity.md`
2. `docs/technical-architecture.md`
3. `docs/system-contracts.md`
4. `docs/content-data-spec.md`
5. `docs/engineering-standards.md`
6. `docs/first-landing-mission-spec.md`
7. `docs/product-roadmap.md`
8. `docs/implementation-checklists.md`
9. `docs/release-roadmap.md`
10. implementation code and assets

If code and docs disagree, do not paper over it. Either update the code or update the docs with a clear reason.

## Current Tool Direction

Locked first prototype stack:

- Godot 4
- C#
- Git and GitHub
- Windows-first development
- packaged desktop builds before web/browser builds

Recommended editor setup:

- Godot Editor for scenes, project settings, maps, UI, and runtime checks
- VS Code or JetBrains Rider for C# editing
- Blender 5.3.1 for modeling, rigging, animation and GLB export. Run background scripts under `tools/art/` through `tools/blender.ps1`.
- Photoshop/Illustrator for textures, UI, and concept cleanup

Run `& ./tools/blender.ps1 -Which` in PowerShell to check the executable and exact version. The launcher uses the standard Windows install or the executable specified by `BLENDER_EXE`. An incorrect version stops the run before loading the source. Use `-Script` for the Python entry point, `-Blend` for a saved input and `-ScriptArgs` for arguments after Blender's `--`. The launcher starts a separate background process with factory settings. Scripts can overwrite their outputs, so use a disposable copy for compatibility tests.

For interactive modeling, check that Blender MCP reports 5.3.1 with `get_addon_status` before editing. Follow each study README for the split between live authoring and background export. Version fields in saved metrics describe the original export.

Do not add a second engine, custom renderer, or large framework without a concrete reason tied to the first playable mission. The 3D presentation uses stock Godot 3D features.

## Code Organization Standards

Keep code organized by ownership, not by whatever scene happened to need it first.

Expected ownership groups:

- simulation
- presentation
- content loading/validation
- input
- UI
- missions
- tooling/tests

Rules:

- gameplay rules belong in simulation systems
- scene scripts may call simulation commands, but should not secretly become rule engines
- entity IDs should be stable and explicit
- content definitions should be data, not scattered constants across scenes
- save data should serialize simulation truth, not node paths

## File Size and Module Structure

Stratezone should avoid files that become thousand-line knowledge traps. Large files are hard for humans to review, hard for AI agents to patch safely, and easy places for gameplay rules to drift into the wrong layer.

Default trigger for hand-written code:

- **900 lines:** review trigger. Split the file, or leave a clear reason in the closeout for why it should stay together.

Godot scene scripts should be smaller than simulation files when possible. A scene script should wire nodes, route input, and present state. If it starts owning rules for power, economy, combat, construction, fog, objectives, or AI, move that behavior into the simulation layer.

Preferred split pattern for growing systems:

- `*Definition` or content records for tunable values.
- `*State` or entity records for saveable runtime state.
- `*Command` records for player, AI, or mission actions.
- `*System` classes for rule application.
- `*Event` records for emitted simulation facts.
- `*Debug` helpers for inspection surfaces.
- presentation adapters under `presentation/` for Godot node wiring.

Splitting rules:

- split by reason to change, not by arbitrary line count alone
- keep public APIs small and explicit
- avoid `Manager`, `Controller`, or `Utils` files that collect unrelated behavior
- keep content IDs and data schemas close to content loading/validation, not duplicated across gameplay files
- do not create one-file-per-method fragmentation; split only when a new file has a clear owner

Exceptions are allowed for generated code, large static tables, serialized data, or temporary migration files. Mark the exception clearly and prefer a follow-up TODO if the file is expected to shrink.

## Naming Standards

Use names that reveal intent.

Prefer:

- `PowerNetwork`
- `BuildRadius`
- `ResourceWell`
- `GruntJob`
- `MissionObjective`
- `RaidEvent`
- `UnitDefinition`
- `BuildingDefinition`

Avoid vague names:

- `Manager`
- `Thing`
- `Controller2`
- `DoStuff`
- `TempFinal`

If a name is temporary, mark it as temporary in a doc or TODO with a clear replacement condition.

## Content ID Standards

Use stable lowercase snake_case IDs for content, save references, and tests.

Initial IDs and first-pass content fields are listed in `docs/content-data-spec.md`. Use those IDs for first-pass units, buildings, factions, resources, and `mission_first_landing`.

Rules:

- display names may change without changing IDs
- save data should store IDs, not node paths or display names
- broad use of a new ID should be documented before implementation spreads it across code, data, and scenes

## Localization Standards

Treat localization as an early architecture boundary, even while English is the only supported language.

Rules:

- player-facing strings belong in localization data, not scattered through simulation and scene code
- simulation should return stable message keys plus arguments, with English fallback text only for debugging and migration safety
- presentation resolves message keys into UI text
- content `display_name` values are fallback/readability aids, not canonical player text
- debug-only logs, node names, and test assertion messages may remain English
- implementation closeouts should mention any new player-facing strings and whether they use localization keys

## Dependency Discipline

Every dependency should earn its place.

Before adding a dependency, ask:

- Does Godot already provide enough?
- Does this help the first playable mission?
- Will future Codex runs understand it?
- Does it make debugging easier or harder?
- Is it maintained and boring?

Do not add dependencies for:

- theoretical future multiplayer
- speculative mod support
- procedural generation before authored missions
- UI flourish that can wait
- replacing simple data structures with complex frameworks

## Testing Strategy

Once code exists, prioritize tests for systems where bugs would undermine player trust:

- power network behavior
- build legality
- resource extraction
- grunt job assignment
- construction and repair
- combat damage rules
- mission objective state
- save/load round trips
- event director triggers

Visual polish and scene wiring can use lighter smoke checks at first, but simulation behavior should become increasingly testable.

## Validation Contract

Full stack, from the repo root:

- `powershell -NoProfile -ExecutionPolicy Bypass -File plugins/stratezone-mission-steward/scripts/validate_stratezone.ps1` (add `-SkipGodot` for docs- or data-only work)

Current validation commands it runs:

- `python tools/validate_content.py`
- `dotnet build game/Stratezone.csproj`
- `dotnet run --project tests/SimulationSmoke/SimulationSmoke.csproj`
- `python plugins/stratezone-mission-steward/scripts/check_content_drift.py`
- `python -m unittest discover -s tests/Tooling`
- `pwsh -NoProfile -File tools/godot.ps1 -Smoke`
- `pwsh -NoProfile -File tools/godot.ps1 -Check -Headless -Script res://../tools/verify_fixed_step_presentation.gd`

`tools/validate_content.py` also validates the first-pass English localization catalog under `game/data/i18n/en.json`.

### Campaign pressure

Run `dotnet run --project tests/SimulationSmoke -- --pressure` to replay the authored seeds. Add a count, as in `--pressure 5`, to replay each mission on its seed and the following four seeds. The report changes only the in-memory copy. Run the ordinary smoke suite as well. It checks that the home opening can train three Riflemen before the attack, both officers respect regroup times, and First Landing gives the player more recovery time.

Each run lasts up to 900 simulation seconds. After deployment the script gives at most one order every five seconds and uses ordinary placement, exploration, training and material costs. The player never moves the Commander or launches an assault.

- `Hub` leaves the starting force alone. `Economy` adds power, Barracks and home extraction.
- `Two` and `Three` add Riflemen to that economy, ordering one every ten seconds from 60 seconds and sending them to cover home. `Reinforce` orders one every 150 seconds from the same start. An unaffordable order waits until the player can pay.
- On the Ridge, `Tower` builds power and upgrades one Defense Tower to a Rocket Tower. `Island` scouts across the bridge and powers the island Extractor. Each uses the starting budget.
- `GuardWell` sends the three recruits to the home well. `Split` sends three home and three more to the well.

Times are rounded to seconds. Hit means first damage to any player unit or building. Each wave shows when it left and who went. Minimum rest runs from the end of one commitment to the start of the next, including the discovery probe. Active means play could continue, even if the player lost the Hub. Read casualties and building losses alongside the end time.

### Godot compatibility

Launch Godot through `tools/godot.ps1`. Any stable Godot .NET 4.7.x release works if it is at least as new as the `Godot.NET.Sdk` version in `game/Stratezone.csproj`, 4.7.2 today. That line has to name a version, but no 4.7 patch is pinned (Rob, 2026-12-23). Newer patches run the project as it is. Godot's import pass raises the line to its own version, which is fine once the full validation stack passes. An older patch may not load the C# build, because `GodotSharp.dll` carries the patch number.

Run `pwsh -NoProfile -File tools/godot.ps1 -Which` to see the engine version, executable and SDK version. Set `GODOT_EXE` to select a specific executable. An incompatible override fails without falling back to another installation. The launcher rejects older series, prereleases and builds without .NET support. It also checks the engine log because Godot can exit 0 even when C# scripts fail to load.

**Godot 4.8 and later require a compatibility review before adoption.** In a disposable checkout, review engine and C# API changes, test the candidate SDK and engine together, run the full validation stack and verify asset imports and art receipts. Record the tested versions, results and any required migrations. Update the reviewed series in `tools/godot.ps1`, the SDK baseline, launcher tests and documentation together once the review passes. Changing the SDK version alone cannot enable a new engine series.

### Scene and input checks

The standard interaction check drives the real scene/input adapter through placement cancellation/replacement, fog redraw on editor reveal/resume and mission reload, selected-path redraw during interpolation, and controlled frame schedules. It runs headless without waiting for a screenshot. Use `-Check -TimeoutSeconds 120 -Script <script path>` for a bounded script run; `-Check` checks completion, exit code and the engine log. An optional rendered capture is a separate command:

```powershell
pwsh -NoProfile -File tools/godot.ps1 -Check -Script res://../tools/verify_fixed_step_presentation.gd -UserArgsJson '["--capture"]'
```

Pass script arguments as a JSON string array with `-UserArgsJson`; the launcher appends Godot's user-argument delimiter itself. Add focused scene/input regressions as footprints, elevation and controls change when they protect behavior the simulation smoke cannot exercise.

Git hooks in `.githooks/` (enable with `git config core.hooksPath .githooks`):

- pre-commit: blocks local agent state (`.claude/worktrees/`, `.claude/settings.local.json`, nested repository gitlinks); runs content validation and the drift check when changes, including deletions, to `game/data/`, `docs/`, `AGENTS.md`, or the validators are staged; blocks staged files over 50 MB outside Git LFS and warns over 5 MB; warns on hand-written `.cs` files over 900 lines and on large `.uid`/`.import` churn mixed into code commits. Removing local agent state is allowed.
- pre-push: runs the Godot C# build and simulation smoke unless every pushed change is Markdown. It then runs `git lfs pre-push` to upload LFS files, because `core.hooksPath` replaces the hook `git lfs install` would add.

The Claude-compatible Stop hook in `.claude/settings.json` runs content/drift checks, the C# build, simulation/tooling tests and the headless interaction check for changed watched paths. Grok also loads it when the repository is trusted. Its 300-second client budget covers the entire sequence; the interaction launcher has its own 120-second default. Treat a client timeout as incomplete validation and run the full validator directly before closeout. Pre-push does not run the interaction check. Graphical art captures are run explicitly through `check_art.py`, not automatically by the full validator or Stop hook.

### Maps From A Picture

Rob brings a picture or a real place. We turn it into map data.

1. Put the picture in `art/maps/<map>/` with a `layout.json` that says which map it belongs to, how pixels become map units, and which water to trace. [Level 2's](../art/maps/wells_at_the_ridge/layout.json) is the example. For a picture seen from straight above, make the vertical number of `units_per_pixel` about 1.4 times the horizontal one. The game's camera looks down at 45° and squashes everything north to south, so without this the map comes out flatter than the picture.
2. `python tools/map_from_picture.py art/maps/<map>/layout.json` finds the shoreline by color and draws the whole map over the picture, with a grid, in `artifacts/maps/`. With `--write` it also puts the shoreline into `maps.json`. It never touches anything else there.
3. Add cliffs, ramps and roads to `maps.json` by reading positions off that grid. See [Land shapes](content-data-spec.md#land-shapes).
4. Take map photos and compare them with the picture.

### Map Photos

```powershell
pwsh -NoProfile -File tools/godot.ps1 -Check -Script res://../tools/map_photo.gd -UserArgsJson '["mission_wells_at_the_ridge"]'
```

It photographs any mission as the game draws it, without fog: the whole map, the start, every well, bridge and hill. Pictures go to `artifacts/map-photos/<mission>/`. Add `"zoom=0.55"` for another zoom, `"bridges=broken"` to see them collapsed or `"ford=-560,-120"` for a spot of your own. Two runs give the same pictures, so take a set before and after a change to the ground and compare them.

`pwsh -NoProfile -File tools/godot.ps1 -Check -Headless -Script res://../tools/verify_high_ground.gd` checks hills the way a player uses them: clicking on them, walking up, selecting on top and building there. `verify_bridges.gd` does the same for the bridges: crossing one, shooting it down and repairing it. `verify_damage.gd` checks the damage stages, repair, rubble, wrecks and dust, and that nothing in the black fog gives itself away. With `--capture` it takes pictures of every stage. They need the runtime GLBs, so the full validator does not run them.

The map photo tool freezes the waves for repeatable comparisons. The default captures Standard. Add `"lighting=high"` or `"lighting=ultra"` to write the matching views under the mission's `high/` or `ultra/` folder. An Ultra capture requires a working hardware ray dispatch. Run the live checks with the 3D models present and a renderer available.

```powershell
pwsh -NoProfile -File tools/godot.ps1 -Check -Script res://../tools/verify_mission_daylight.gd
pwsh -NoProfile -File tools/godot.ps1 -Check -Script res://../tools/verify_mission_hud.gd
```

The daylight check opens the Ridge directly and then switches maps at each supported quality setting. It compares lighting in both viewports and checks the lake at near and far zoom and after a bridge collapse. The pan check compares two instants at the same world positions before and after a 48-pixel camera move.

On a ray tracing device, Ultra must change both terrain and model lighting, preserve the lake mask and model transparency, and restore the High image when turned off. The models render each frame. The terrain and reflection must stay cached while only the waves move. A hidden tank must leave the reflection unchanged. Revealing and moving the tank must change the reflection without tracing the ground again. Other devices check the High fallback. The HUD check exercises Ctrl+F8, Ctrl+Shift+F8, plain F8 and the saved preference using a temporary file.

The daylight check also compares a diagonal Ultra pan with a fresh trace of the same bank. The sampled mean RGB channel error must stay below one level out of 255 and the water mask must match. A jump beyond the previous view and a resize through a non-multiple of eight must restore the fresh image. Use both scrolling rows of the crowd test on hardware for speed. Report the worst frame and the 99th percentile alongside FPS.

The daylight check also verifies that the terrain acceleration structure stays built while model transforms change. [Godot 4.7 rebuilds the entire instance list](https://docs.godotengine.org/en/4.7/classes/class_renderingdevice.html#class-renderingdevice-method-tlas-build) on each `TlasBuild`. Keep separate lists and watch the build counters as well as the dispatch counters. The persistent unit layer should compile the pipelines once across tier switches and map loads.

Godot 4.7.2 can print `OpTypeAccelerationStructureKHR is not supported yet.` when loading the Vulkan ray shader. The bundled [re-spirv optimizer](https://github.com/godotengine/godot/blob/4.7.2-stable/thirdparty/re-spirv/re-spirv.cpp#L1860-L1863) declines the instruction and the [Vulkan driver](https://github.com/godotengine/godot/blob/4.7.2-stable/drivers/vulkan/rendering_device_driver_vulkan.cpp#L4381-L4416) continues with the original shader. Keep the normal log checks and verify the rendered pixels. For diagnosis, repeat the rendered check with `-GodotArgs @("--generate-spirv-debug-info")` using `& ./tools/godot.ps1` in PowerShell. This [bypasses re-spirv globally](https://github.com/godotengine/godot/blob/4.7.2-stable/drivers/vulkan/rendering_device_driver_vulkan.cpp#L4335). Leave that switch off for regular play and performance measurements.

### Sound Checks

`pwsh -NoProfile -File tools/godot.ps1 -Check -Headless -Script res://../tools/verify_sounds.gd` counts the sounds the game asks for: every weapon once per shot, blasts, engines and tracks, steps, fire, welding, walls and buttons, and nothing from the black fog. It cannot judge how they sound. For that, film a battle with its sound:

```powershell
pwsh -NoProfile -File tools/godot.ps1 --path game --fixed-fps 30 --resolution 1280x720 --write-movie ../artifacts/sound/fight.avi --script res://../tools/fight_film.gd
pwsh -NoProfile -File tools/blender.ps1 -Script tools/audio/film_to_mp4.py
```

The second line makes `artifacts/sound/fight.mp4` from it. Runs with `-Check` never play through the speakers.

### Crowd Test

Run this after big changes to units, animation, effects, UI or the simulation loop, and compare with the run before the change:

```powershell
pwsh -NoProfile -File tools/crowd_test.ps1
```

It takes about a minute. It stages First Landing with up to 300 infantry, 30 vehicles and 40 extra buildings in one fight, at 1280×800 without a frame cap, and measures standing still, scrolling, moving the mouse, normal zoom, every building and vehicle on fire, and 20 wrecks on screen. The map's own trees, rocks and grass are about 7,000 instances. Both sides walk into each other, and more than 80% of the units shoot while it measures. They have 1000 times their health, so the crowd keeps its size. Every row restarts the same fight, warms up for 2 seconds and measures for 4.

- The table shows the change against the newest run with the same hardware, driver, engine and settings. Two runs in a row usually agree within 10%, so treat smaller changes as noise. The whole PC can also be slower than it was hours ago. If a row looks worse, run the last commit again right away and compare with that. Look at the 99% and worst columns for stutter.
- `script` is what `Main` does each frame, `sim` is the simulation's part of it, and `gpu` is measured drawing time. What is left of `frame` is mostly the engine posing skeletons and preparing draws, plus smaller scripts such as the HUD's.
- `-Gpu 1` uses a second graphics chip. `-Quick` only proves that the test works. Use `-HighLighting` or `-UltraLighting` to run the same crowd at that quality. Each quality setting compares with earlier runs at that setting. The crowd fights on First Landing, so this check does not measure lake reflections.
- It builds optimized C#, like a shipped game, and restores the normal build afterwards. Playing from the editor is slower than these numbers.
- Results stay local in the ignored `artifacts/crowd-test/`: every frame time, the hardware, the commit and a screenshot.
- Check managed KB per frame and `samples.gc_pause_ms` alongside slow frames. The latter measures the increase in .NET's process-wide pause time between samples. It can overlap script time. A pause near a spike is a clue, and does not account for all time spent waiting on the engine or desktop.
- It stops if the 3D models are missing, because the flat fallback pictures are a different test.
- If you change what `CrowdStudy` stages or an existing row in `game/scripts/presentation/studies/crowd_test.gd`, raise its `Workload` number so old results are no longer compared. A new row at the end does not need that. Keep the workload checks in `tools/deck.py` in sync.
- **A desktop run finds problems. It cannot pass the Steam Deck targets.**

`pwsh -NoProfile -File tools/godot.ps1 -Check -Headless -TimeoutSeconds 300 -Script res://../tools/verify_crowd.gd` checks one mouse lookup per frame, 20 staggered poses a second from far away, smooth movement and shot timing. At 120 Hz it also checks that large groups stagger normal-distance running poses while small squads and close views still pose every frame. It needs the runtime GLBs, so the full validator does not run it.

`pwsh -NoProfile -File tools/godot.ps1 -Check -Script res://../tools/verify_mission_fog.gd` renders First Landing and Wells at the Ridge. It checks that contrasting ground colors stay hidden behind clouds, the edge moves, panning and zooming leave exploration alone and newly explored ground clears in the same texture. Run it with rendering enabled after changes to fog or ground projection.

### Steam Deck builds and automated runs

Use [Valve's SteamOS Devkit Client](https://partner.steamgames.com/doc/steamhardware/loadgames) on the Windows PC. On the same trusted LAN, enable Developer Mode on the Deck, open Developer → Pair new host, register the matching Deck on the PC and approve the prompt on the Deck. This grants the PC's Devkit key persistent access to the deck account. Keep the key and local device configuration out of Git.

Use Python 3.11+, PowerShell 7, Windows OpenSSH, the usual Godot .NET installation and matching Mono export templates. For a new PC, set `STRATEZONE_DECK` to the paired device's IP or hostname and `DEVKIT_UTILS` to the installed `SteamOSDevkitClient/windows-client/devkit-utils` directory. Run from the repository root.

```powershell
python tools/deck.py setup --host $env:STRATEZONE_DECK --utils $env:DEVKIT_UTILS
python tools/deck.py status
python tools/deck.py build --target both
python tools/deck.py check --quick
python tools/deck.py deploy --target both
python tools/deck.py bench --target both
python tools/deck.py bench --target both --renderer mobile
python tools/deck.py bench --target linux --lighting High
python tools/deck.py bench --target linux --lighting Ultra
python tools/deck.py play --target linux
```

- Setup accepts the first SSH host key for the confirmed device and rejects changes. Future commands use strict host checks. The address stays in ignored `artifacts/deck/device.json`. Override it with `--host` or supply a different key location with `--key`. Valve's helpers are copied to the standard `~/devkit-utils` directory if absent.
- Build creates versioned Linux x86-64 and Windows x86-64 release packages with the .NET runtime, mission data, build ID, Git revision, dirty flag and checksums under `artifacts/deck/builds/`. Check runs the actual Windows release locally. The normal editor entry point stays unchanged. The export startup scene recognizes `-- --crowd-test` and otherwise loads the main mission.
- Deploy transfers the latest package for each requested target to its own directory inside `~/devkit-game/StratezoneLinux` or `~/devkit-game/StratezoneProton`, verifies it and registers a Steam shortcut. Prior versions remain on disk. Reusing a verified build avoids a second upload. Linux uses Steam Linux Runtime 3, Windows uses Steam's stable Proton. The two entries are also playable from the library.
- Leave the Deck awake, charging and in Gaming Mode for comparable runs. Bench verifies the installed build, temporarily supplies benchmark arguments, requests launch through Valve's Steam client RPC, retrieves the engine log, two PNGs and raw JSON, and restores the play shortcut. After a lost connection, repeat deploy to restore the normal launch arguments. The commands use the latest build on the PC. Build and deploy again after source changes.
- Each run saves a new folder under `artifacts/deck/results/`. The summary checks build ID, target, lighting, renderer, viewport, optimized C#, the 12 scenarios in order, camera zoom, 3D crowd coverage, 20 remaining wrecks, duration and all frame arrays. Full fights require attacks from both sides. Ultra requires working terrain and model ray passes in every scene. A successful command verifies collection. Judge performance separately. Use full runs for comparisons and keep every sample. With `--quick`, the timings have no performance significance.
- These internal presets export all Godot resources. Local imports under `game/artifacts/` can enter the pack, including infantry review images on the development PC. Review the package contents before any public distribution.
- Look at `summary.json` for the V-Sync fallback flag. Gamescope can force V-Sync while the engine's window API still reports the requested uncapped mode. Compare frame tails and spikes alongside averages. The targets are 60 FPS in ordinary battles, at least 40 FPS under stress, and no frame longer than 33.33 ms at the 30 FPS floor. Repeat measurements before choosing a shipping platform or renderer. The test covers First Landing. Check lake reflections, controls, text size and battery life separately.

### Study Art Evidence

Use `python tools/art/check_art.py --asset rifleman` (asset IDs: `colony_hub`, `rifleman`, `rifleman_industrial`, `rover`, `trees`, `field_buildings`) or `python tools/art/check_art.py --all` for fresh checks and real Godot captures of existing study exports. The runner compiles the current C# adapters before capturing. It writes one ignored `artifacts/art-check/` folder per run with logs, captures and a receipt of asset hashes, engine/camera settings, check results and unchecked items. It does not rebuild or export art, finalize Blender sources, download LFS assets or overwrite tracked previews. Missing required runtime/check inputs, including LFS pointers, block a pass. Unavailable authoring sources are recorded separately and leave source provenance unverified even when runtime checks pass.

Use `python tools/art/check_art.py --check-receipt <receipt.json>` to check whether a saved receipt still matches current inputs. The runner also checks Godot's raw-export, cached-resource and import-settings stamps. Stale or missing import evidence blocks capture with an explicit `tools/godot.ps1 -Import` instruction. It reads the Godot 4.7 cache format and fails closed if that format cannot establish freshness. Receipts record the exact engine build and C# SDK pin separately. Keep structural assertions separate from human sprite/shape/color, animation and readability review. Desktop captures do not prove Steam Deck performance, gameplay footprint integration or production approval. Source/export recovery details live in the shared `art-check` skill and the selected asset README.

## Large Files (Git LFS)

3D source and export binaries go through Git LFS (rules in `.gitattributes`): `*.blend`, `*.fbx`, `*.glb`, `*.exr`, `*.hdr`, `*.psd`, `*.kra`, and PNGs under `game/assets/terrain/`. Existing 2D sprite PNGs stay in plain git; they retire with the 2D presentation.

Layout:

- Blender, Mixamo FBX, and texture source files live under `art/` at the repo root, outside the Godot project, so Godot never tries to import `.blend` files.
- Only runtime exports (GLBs, terrain outputs) go under `game/assets/`.
- Blender backup files (`*.blend1`, `*.blend@`) are ignored.

GitHub Free includes 10 GiB of LFS storage and 10 GiB of LFS download per month; going over blocks LFS until the next month. Bandwidth rules:

- `.lfsconfig` (committed) sets `fetchexclude` for authoring sources (`*.blend`, `*.fbx`, `*.psd`, `*.kra`). Fresh clones, worktrees, CI, and cloud agent sessions get pointer files for those and download only runtime exports. Pull a source on demand with `git lfs pull --include="*.blend" --exclude=""`.
- The art machine overrides that once in `.git/config` with `git config lfs.fetchexclude ""`, so its worktrees get real `.blend` files from the shared local LFS store without downloading.
- CI jobs that only validate data or simulation must not enable LFS checkout (`actions/checkout` defaults to `lfs: false`). Cloud agent sessions that do not need art should clone with `GIT_LFS_SKIP_SMUDGE=1`.
- Keep GitHub's "Include Git LFS objects in archives" repository setting off, so source zip downloads do not spend LFS bandwidth.
- Storage counts every committed version and is not reclaimed by later deletes. Commit `.blend` files at meaningful milestones, not on every save.

Later validation should add:

- format check
- simulation unit tests
- Godot export sanity check
- packaged Windows build check when release work begins
- itch.io or Steam upload dry-run/checklist steps once public release work begins

The exact commands should be documented here and exposed from the repo root when possible.

Until then, every implementation closeout should report:

- changed files
- whether the work is docs-only or code/assets
- commands run
- manual tests performed
- commands not run and why
- behavior verified from the player or simulation perspective
- known risks or follow-up work
- assumptions made
- player-facing strings added and whether they are localizable
- any hand-written code files left over 900 lines, with the reason they were not split

## AI-Assisted Development Rules

Repository skills share one canonical body under `plugins/stratezone-mission-steward/skills/`. Codex uses the `.agents/skills/` entrypoints; Claude Code uses `.claude/skills/`. Grok discovers both directories and, in the verified client, gives `.agents/skills/` priority when names match. All pointers lead to the same canonical files. Keep both sets of `name` and `description` in sync; change the workflow in its canonical file. The existing Codex plugin exposes the same skills. No agent-specific copy of a script or workflow is needed.

- `mission-steward` covers validation, Godot compatibility checks, mission truth, content drift and implementation closeouts.
- `art-check`: fresh study export checks/captures, receipt freshness and source/export provenance.

All three agents run the same repository commands. Skill discovery updates take effect according to the client's reload/session behavior; adding a repository entrypoint does not require changing user-level configuration.

AI agents should:

- read `AGENTS.md` first
- read focused docs before broad changes
- keep edits scoped
- prefer implementation that matches the existing architecture docs
- update docs when changing source-of-truth behavior
- avoid inventing lore or mechanics outside the current scope
- use `docs/implementation-checklists.md` to decide whether milestone work is actually done
- report verification honestly

AI agents should not:

- add systems just because they sound genre-appropriate
- turn open questions into silent decisions
- hide uncertain implementation under confident prose
- rewrite large docs or code areas unrelated to the request
- introduce multiplayer, procedural campaign, or deep colonist simulation early
- claim milestone completion without checklist evidence

## Git and Change Hygiene

- Keep commits or change batches focused.
- Do not mix engine scaffolding, game design changes, and unrelated formatting unless intentionally requested.
- Do not overwrite user-created assets or experiments without explicit approval.
- Prefer adding small docs or code paths over broad rewrites.
- Keep generated files out of Git unless they are required project artifacts.

## Debuggability Standards

Systems-heavy RTS work needs good debug visibility.

As systems are added, prefer debug surfaces for:

- power network state
- resource income
- grunt job queues
- AI event timers
- selected entity IDs
- mission objective state
- pathing/passability
- combat target decisions

If a future bug would require guessing at hidden state, add a debug view before the system becomes complicated.

## Done Means

For docs:

- the doc is accurate for the current direction
- links point to real files
- open questions are marked honestly
- no doc claims implemented behavior that does not exist
- source-of-truth and checklist docs agree with each other

For code:

- behavior matches the relevant docs or the docs are updated
- validation commands pass or failures are reported honestly
- core rules live in the right ownership layer
- the work can be explained from repo evidence
- stable IDs are used for content and saveable references

For gameplay:

- the player-facing result is observable
- failure states are defined
- controls and feedback are understandable
- debug or test coverage exists for risky systems
- the relevant milestone checklist has evidence, not just intent
