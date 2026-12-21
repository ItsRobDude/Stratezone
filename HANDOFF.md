# Stratezone handoff · 2026-12-21

## Stopping point

Branch `codex/track-a3-hub-exit` builds on the Hub exit work in `6fa3618`. Start with [AGENTS.md](AGENTS.md) and the [mission model review](docs/3d-presentation-plan.md#reviewing-mission-models). The active infantry are in [infantry_rts](art/units/infantry_rts/README.md). The separate industrial Rifleman is a comparison study used by the art checker.

- First Landing has a meadow, forest and rock obstacles, and terrain-owned ore pits. The simulation defines passability. In the map editor use **F5**, **P**, then Shift-click two points to inspect clearance and routes. Building outlines, movement radii, Hub departures and occupied spawn locations have regression coverage.
- Both factions use the 3D infantry, vehicles and buildings. The Cadet wears blue-gray digital camouflage. Enemy uniforms lean red throughout. Vehicles animate their wheels or tracks, with turret motion on the tanks and a scanning Rover radar.
- All five infantry runs follow distance traveled. Riflemen shoulder the rifle, Cadets use a two-handed grip, Guardians brace the cannon and Commanders fire a pistol one-handed. Animation follows confirmed shots. The Grunt remains unarmed. He welds during actual repair progress and acknowledges a successful instant placement with one pass when stationary.
- The Commander’s free elbow flipped twice per step cycle. The corrected elbow direction and 3 cm of extra belt clearance brought the largest forearm turn from 119.8° to 13.0° per frame at 60 Hz. His pistol clips are unchanged. There is still slight forearm contact with the armor at idle and for the first two transition frames. Check motion through the transitions, even when individual poses pass.

## Next session

Start with a **Rifleman death animation** at gameplay zoom, the next suggested step in [the animation plan](docs/3d-presentation-plan.md). Keep the simulation authoritative for death, targeting, visibility and path clearance. Review the result before extending it to the remaining infantry. Steam Deck performance, freely rotating the camera and terrain height presentation remain open. No balance or roster change is implied.

## Verification and assets

Windows validation used Blender 5.3.1, Godot .NET 4.7.2 and the pinned 4.7.0 C# SDK. Run from the repository root with the runtime GLBs present and imported.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File plugins/stratezone-mission-steward/scripts/validate_stratezone.ps1
foreach ($check in 'rifleman_action','cadet_guardian_actions','commander_grunt_actions') {
    pwsh -NoProfile -File tools/godot.ps1 -Check -Headless -Script "res://../tools/verify_$check.gd"
}
```

The [infantry README](art/units/infantry_rts/README.md) covers baking and rerunning the captures. On the original workstation the latest comparison is in `artifacts/commander-elbow/` and the pathing review is in `artifacts/first-landing-integration/`. These are local evidence. Keep raw animation packs, screenshots and capture frames local. Follow the [LFS fetch policy](docs/engineering-standards.md#large-files-git-lfs) and fetch only the Blender sources needed for edits. Two groups of pre-existing October body and kit experiments remain local on that workstation. Preserve that work separately.

## Rob’s feedback

- 2026-12-21, on the corrected Commander run — “That looks a lot better, buddy.”
- 2026-12-21, on this push — “But let's also keep in mind the bandwidth usage limits and stuff like that and how restrictive GitHub can be on large files, etc. And try to make it as painless on our account as we can.”
