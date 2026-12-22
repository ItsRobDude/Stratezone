# Stratezone

**Stratezone** is an early-stage mission RTS concept: a hostile-world strategy game where the player builds a fragile expedition outpost, protects important grunts, manages power networks, and commands military units through authored battlefield scenarios.

The target feel is **RimWorld-style colony stakes** meeting **late-90s military-industrial RTS mission design**. The base should feel alive, vulnerable, and useful, while combat stays readable and command-driven.

## Documentation Map

- [Project Identity](docs/project-identity.md): vision, design pillars, player promise, and scope boundaries.
- [Story](docs/story.md): what is true in the game's world. Undecided ideas wait on the [Idea Pile](docs/idea-pile.md).
- [Technical Architecture](docs/technical-architecture.md): intended stack, system ownership, simulation boundaries, and repo shape.
- [Engineering Standards](docs/engineering-standards.md): contributor process, code quality rules, validation expectations, and AI-assisted development guardrails.
- [Product Roadmap](docs/product-roadmap.md): milestone direction and open decisions.
- [Content Roadmap](docs/content-roadmap.md): mission archetypes, map-content direction, and first-demo content-shape decisions.
- [Scaffold Plan](docs/scaffold-plan.md): locked Godot 4 C# scaffold target and repo shape.
- [First Landing Mission Spec](docs/first-landing-mission-spec.md): Level 1 target, pacing, map beats, objectives, and fail state.
- [System Contracts](docs/system-contracts.md): first-pass behavior contracts for prototype systems.
- [Content Data Spec](docs/content-data-spec.md): first-pass data shapes for units, buildings, resources, factions, missions, and events.
- [Implementation Checklists](docs/implementation-checklists.md): milestone acceptance checks, done rules, and baseline content IDs.
- [Release Roadmap](docs/release-roadmap.md): path from prototype to itch.io/Steam-ready public builds.
- [3D Presentation Plan](docs/3d-presentation-plan.md): the 3D overhaul, footprint and pathfinding fixes, and the controls and hotkey overhaul.
- [3D Art Direction](docs/3d-art-direction.md): how the 3D assets should look (the existing sprites are the design bible) and how armored characters are rigged and animated.

## Current Intent

- Build a playable prototype before chasing full-game scope.
- Focus on one strong mission-style RTS loop: land, stabilize, expand, survive, strike.
- Keep colony stakes light enough to support RTS pacing; this is not a survival game.
- Shape the first demo like an authored campaign arc of simulation-driven missions, not a story-heavy cutscene campaign.
- Build the first prototype in Godot 4 with C#.
- Keep visuals readable and production-friendly:
  - 3D models with real animation, seen through a fixed 45° orthographic RTS camera that rotates freely
  - chunky silhouettes, strong team color, strong UI, particles, and terrain generated from map data
  - 3D assets that stay faithful to the established 2D concept and sprite designs
  - the simulation stays 2D and engine-independent underneath
  - see [docs/3d-presentation-plan.md](docs/3d-presentation-plan.md)
- Treat the Steam Deck as the performance floor.
- Prefer systems that can become a real packaged indie game for itch.io or Steam.

## Core Fantasy

You command an expedition on a dangerous frontier world. Each level is a fresh scenario. Your outpost depends on a Colony Hub, recruitable grunts, barracks-controlled training rules, Barracks upgrades, powered production add-ons, power plants, pylons, extractors/refineries, defensive wall towers, and military production. Same-tech human enemy forces, resource pressure, terrain chokepoints, and mission threats push back while you scout, defend, escort, intercept, and dismantle hostile infrastructure.

## Primary Player Verbs

- Build colony structures.
- Extend power and build radius.
- Build refineries/extractors on limited resource wells that can run out.
- Expand production with Barracks upgrades and powered production add-ons.
- Protect expensive grunts who run when badly hurt, the on-map commander, and critical infrastructure.
- Command individual units, vehicles, artillery, commanders, and units that perform better in groups.
- Upgrade Defense Towers in place into armed towers when the wall line needs teeth.
- Repair after raids, storms, and sabotage.
- Scout enemy positions and strike weak infrastructure.

## Prototype Direction

The first playable target is a small 5-10 minute fresh-scenario mission, internally called **First Landing**:

1. Start after landing with a deployed base and fragile on-map commander.
2. Build a power plant, pylons, barracks, an extractor/refinery, and basic defenses.
3. Compete for a central resource well and central choke.
4. Scout through black unexplored fog toward a visible private-military enemy.
5. Cut weak infrastructure or upgrade a defensive wall line before pushing the enemy base.
6. Destroy all enemies on the map before the commander is killed.

First prototype roster:

- **Buildings:** Colony Hub, Barracks, Power Plant, Pylon, Extractor/Refinery, Defense Tower.
- **Barracks upgrades/add-ons:** Guardian production is unlocked by upgrading the Barracks itself; Vehicle Bay is the powered physical add-on for Rover/heavy-armor capacity.
- **Defensive variants:** Gun Tower and Rocket Tower are preferred in-place upgrades from Defense Towers and keep wall-anchor behavior while adding weaponry.
- **Support and siege:** Med Hall, Logistics / Repair Pad, and Artillery Battery have prototype content records but are later-mission systems unless First Landing playtests prove a hard need.
- **Units:** Grunt, Cadet, Rifleman, Guardian anti-armor infantry, Rover, Commander.
- **Current Level 1 training:** Grunt, Cadet, and Rifleman are trainable by the player and available to the first enemy AI. Guardian, Rover, and Commander can be authored into the scenario, but the player cannot train more of them in Level 1.
- **Roadmap shape:** Level 2 should prove a player-built resource race with terrain chokepoints, Defense Tower walls, and likely first Barracks Guardian upgrade; Vehicle Bay/Rover production should enter the five-level demo, likely Mission 3 or Mission 4.
- **Mission starts:** first-demo starts are authored, with no player-selected loadouts for now. Later missions may begin with a partial base, allotted or irreplaceable troops, or no base at all.
- **Public build target:** the first public build should be a five-level demo. The project is still pre-demo and should not be marketed from the current greybox mission.

For this pass, placeholder shapes are acceptable, art direction can wait until gameplay works, and no story cutscenes are required.

See [docs/product-roadmap.md](docs/product-roadmap.md) for the working roadmap.

## Repository Workflows

Use any stable **Godot .NET 4.7.x** release. Run `pwsh -NoProfile -File tools/godot.ps1 -Which` to see the selected engine and C# SDK. Godot 4.8 and later require a [compatibility review](docs/engineering-standards.md#godot-compatibility).

Codex, Claude Code and Grok share the repository's `mission-steward` and `art-check` skills. Canonical instructions live in [the local plugin](plugins/stratezone-mission-steward/skills/); `.agents/skills/` and `.claude/skills/` provide discovery entrypoints.

Run `powershell -NoProfile -ExecutionPolicy Bypass -File plugins/stratezone-mission-steward/scripts/validate_stratezone.ps1` for the full validation stack, including headless Godot scene/input regressions. For fresh checks and engine captures of existing art studies, run `python tools/art/check_art.py --all` or choose an asset with `--asset colony_hub`, `rifleman`, `rover` or `trees`. Reports and asset receipts go under ignored `artifacts/art-check/`. See [Engineering Standards](docs/engineering-standards.md) for exact commands and verification limits.
