# Field buildings and defenses: scale study

Created 2026-10-12 through Blender MCP. Use Blender 5.3.1 for edits. Both missions use
all five exports at their authored scale. The [Pylon and Extractor](../utility_buildings/README.md)
use a separate editable source, the same material library and the same art check. The standalone inspection scene
remains available.

## Assets and scale

| Asset | Solid foundation, m | Highest point, m | Triangles | Material surfaces | Rigid mesh parts |
| --- | --- | --- | --- | --- | --- |
| Barracks | 4 x 5.5 | 5.02 antenna | 5,702 | 2 | 1 |
| Power Plant | 3.5 x 3.25 | 4.90 | 5,965 | 2 | 1 |
| Defense Tower | 2.5 x 2.5 | 4.85 | 4,456 | 2 | 1 |
| Gun Tower | 2.5 x 2.5 | 5.69 | 5,104 | 3 | 2 |
| Rocket Tower | 2.5 x 2.5 | 5.77 | 5,504 | 3 | 2 |

One Blender unit is one meter. Ground is Z=0; Blender -Y faces forward and
exports as Godot +Z, with Godot +Y up. The source's editable objects are arranged
in a lineup **after** each GLB is exported at origin. Do not export that offset
lineup as runtime art. Rifleman is an unscaled existing reference: rest pose in
Blender, shared ready-idle animation in Godot. Building heights are proposals.

The foundations match current `game/data/buildings/buildings.json`. Barracks
doors measure 2.50 m above a 0.28 m threshold. Its ramp and side apron expand
the visual bounds to about 5.28 x 6.876 m. They are intended as walkable dressing,
including the low decorative apron stops. Small fittings and turret barrels may
overhang upper walls. These GLBs contain no physics/collision shapes. The Hub
uses a separate measured polygon around its lower armor.

## Design and cost

References: all eight directional images per asset in
`game/assets/buildings/<asset>/directional/`, packed into the Blender source.
Original geometry, authored here without stock models, external textures or
paid generation services. Retained features include the Barracks clipped arch,
ribbed armor, apron, cyan windows and antenna; twin Plant reactors, return pipes,
hazard panel and manifold; pale tower core, dark corners, cyan wall sockets,
and common lower tower body. Rocket Tower uses the sprite's twin launch tubes.

All static pieces merge by motion role at export. The armed towers have a `Body`
and `Turret`, with a traverse pivot 4.58 m above ground. The T-key movement is
preview-only. No skeletons, animations, light nodes or stage meshes are exported.

Two persistent materials are shared across all five GLBs: matte vertex-colored
paint and opaque emissive cyan. Each armed turret uses paint only, for three
surfaces total. Shadow/depth passes are additional. The paint uses the shared
building trim and relief sheets. There is no transparency, smoke, runtime
bevel modifier or per-building light.
The reactor glass appearance is deliberately approximated with opaque cyan/dark
surfaces. Godot import requests automatic LODs. Mesh counts alone are not a
Steam Deck performance measurement.

The industrial revision rebuilds the Plant with continuous swept return pipes,
visible reactor flanges and deck couplings, clamps, bolted pressure collars,
structural rails, hollow steam cowls, a service panel and hazard-marked access
hatch. The return pipes use smooth shading preserved in the merged export.
The 3.5 x 3.25 m foundation and 4.9 m height are unchanged. Upper plumbing
extends total bounds to 3.706 x 3.366 m. No particle steam is added.

## Files and review

- `field_buildings.blend`: editable named collections, lighting, camera, packed
  sprite references and Rifleman comparison. The original startup scene remains.
- `study_metrics.json`: measured evaluated mesh counts and dimensions.
- `game/assets/models/studies/field_buildings/`: five isolated GLBs, persistent
  paint/light materials, and Godot import sidecars. Binaries use Git LFS.
- `game/scenes/studies/FieldBuildingsStudy.tscn` and
  `game/scripts/presentation/studies/FieldBuildingsStudy.cs`: opt-in viewer.
- `tools/art/build_field_buildings.py`, `building_study_common.py` and
  `power_plant_study.py`: recipe.
- `tools/art/verify_field_buildings.gd`: export and capture assertions.

From the repository root:

```powershell
pwsh -NoProfile -File tools/godot.ps1 -Import
python tools/art/check_art.py --asset field_buildings
& ./tools/godot.ps1 -GodotArgs @('res://scenes/studies/FieldBuildingsStudy.tscn', '--resolution', '1280x800')
```

**1** shows the lineup. **2–6** show individual models with sprites. **7** groups the defenses.
**8** and **9** isolate the Pylon and Extractor. Middle drag rotates, wheel zooms, Home resets north and T previews turret traverse.
The English labels are developer-only. Fresh front/rear, lineup, defense-family,
rotated-turret and far views plus a provenance receipt go under ignored
`artifacts/art-check/`; the far view spans 95 m horizontally at 1280 x 800.

For the current finish, follow the [shared Blender export and yard review](../../../docs/3d-art-direction.md#building-finish-and-scale-review).
The finish tool temporarily moves each editable collection to its own origin,
exports it, then restores the lineup. Keep the external materials in each
`.glb.import`. Running the original builder alone would replace the finish.

## Validation and remaining work

The art verifier checks actual Godot imports against source metrics: unscaled
roots, exact triangle/surface counts, shared linear vertex-color materials,
all three dimensions, ground origins, current content footprint dimensions,
absence of building skeletons, and turret pivot height/rotation with a stationary
base. Desktop captures are 1280 x 800 using Godot 4.7 .NET / Forward+.

Visual review checks Blender and Godot front/rear views against the sprites,
the Rifleman scale reference, and near/far legibility. Broad silhouettes and
palette are represented; painted texture richness, fine wear, bevel shading and
marking polish are not yet at the sprite quality bar. Far-view labels abbreviate
for legibility; that is study UI, not a strategic-icon implementation.

The export checks verify each named foundation against content and all four
corners of the imported base. Use `tools/verify_mission_buildings.gd` for mission
placement and tower upgrades. Turrets remain static in gameplay. Steam Deck
timing, full playthroughs and production LOD quality remain open.

Full repository validation passed on 2026-10-12 with no `-SkipGodot`:
content validation (37 records), C# build (zero warnings/errors), simulation
smoke, both missions' drift checks, 47 tooling tests, headless engine smoke
and scene/input regressions. Commands also run: `tools/godot.ps1 -Import`,
`python tools/art/check_art.py --asset field_buildings`, `git diff --check`,
and `git check-attr filter` on the Blender source and runtime GLB. The existing
uncommitted simulation work was preserved and included in the full-stack run.
