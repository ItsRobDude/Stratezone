# Colony Hub: first 3D look study

Created 2026-10-03 through Blender MCP. Use Blender 5.3.1 for edits.
Both missions now render the Hub at entrance revision 2, height revision 1
and finish revision 1. The comparison scene keeps an F2 toggle for the sprite.

The user-approved entrance enlargement gives **2.70 m clear height and 2.62 m
clear width**, above the 0.52 m threshold. Doors, jambs, header, lights, badge,
ramp and curbs were adjusted together. The later height pass raises the lower
wall from **2.95 m to 3.85 m**, raises the upper deck with it, and adds 0.30 m
to the glazed story: the main roof is now **6.44 m**. The door header ends at
3.76 m, below the shoulder deck's 3.81 m underside. Footprint, door clearance,
and triangle count stay unchanged. This is a personnel entrance. Vehicles do not need to
fit through it. The new `RoverScaleStudy.tscn` has a dedicated entrance view
with the actual Rifleman standing on the ramp at the same meter scale.
The original v01 previews below predate the enlargement; current captures are
`art/units/rover/previews/hub_entrance.png` and `all_three.png`.

## Review files

- `colony_hub_study.blend`: editable named parts, four materials, daylight stage,
  45-degree orthographic camera, and all eight packed source reference images.
  The original default Blender scene is preserved separately.
- `previews/blender_front.png`: Blender EEVEE render.
- `previews/godot_front.png`: actual Godot Forward+ capture at 1280 x 800.
- `previews/godot_rear.png`: reverse-angle engine capture.
- `previews/godot_far.png`: engine capture at a candidate far zoom.
- `previews/godot_enemy.png`: the same mesh with red material overrides.
- `study_metrics.json`: evaluated Blender mesh counts and bounds.
- `game/assets/models/studies/colony_hub/colony_hub_study.glb` (repository-relative).
  The GLB contains only the merged Hub, not the studio or the original scene.
- `game/scenes/studies/ColonyHubStudy.tscn` (repository-relative): isolated static
  engine preview, with no simulation or mission wiring.
- `game/scenes/studies/ColonyHubMissionStudy.tscn`: actual mission comparison.
  F2 toggles the player Hub between its original sprite and the 3D model.
  The Grunt, Guardian, Commander, Rover and trained troops use the normal
  mission unit renderer. No dummy figures are added.
- `previews/mission_3d_hub.png` and `previews/mission_2d_hub.png`: matched camera
  captures from that comparison scene.

## Design and scope

Reference: `game/assets/buildings/colony_hub/directional/`, especially the 180,
045, and 270 frames. All model geometry was authored for this study; no stock
models, external textures, or generative 3D services were used.

The design carries over the stepped bunker, smaller upper command deck, cyan
window band, corner armor, front entrance and ramp, winged badge, dish, mast,
and service panels. The finish adds shared painted trim, relief, contact shading and glass gradients.
The fasteners now sit on the entry jambs and cheek plates. A neck connects
the reflector to its trunnion. The ramp rises from the ground to the threshold.

The gameplay footprint in `game/data/buildings/buildings.json` follows the
8.39 × 7.81 m solid base including the clipped corners. The south ramp is
walkable and the exit sits at its toe, 5.6 m from the origin. The Godot art
check compares the imported lower hull with the polygon in both directions
within 0.10 m and checks the ramp toe within 0.03 m.

## Measured asset properties

- 11,945 triangles, within the proposed Hub LOD0 budget of 6,000-12,000.
- One exported mesh, four material surfaces; shadows/depth passes are additional.
- 296 editable mesh objects in the source.
- Bounds including ramp and antenna: approximately 8.39 x 9.48 x 8.80 m in
  Blender XYZ dimensions. The building body is approximately 7.78 m deep;
  the entrance ramp increases the overall depth.
- Foundation and ramp both reach Z=0.
- Main roof top: Z=6.44 m; highest antenna: Z=8.80 m.
- Front is Blender -Y, converted to Godot +Z; Godot +Y is up.
- GLB stores vertex colors, normals and UVs. The Godot materials reference the shared color and normal sheets.
- Source `.blend` and runtime `.glb` match the existing Git LFS patterns.

The red preview uses Godot material overrides on the same mesh. Live faction
color is still a separate mission integration task.

## Export and engine materials

`tools/art/build_colony_hub_study.py` owns construction and export. The export
bakes evaluated geometry into a temporary mesh, writes only the active scene's
selected Hub, then removes that temporary mesh while retaining editable parts.
`raise_stories()` applies the height revision to an existing enlarged-entrance
source, with an idempotent scene revision tag. It preserves the entrance and
ground footprint, stretches wall masses, and lifts equipment with its deck.

During validation, Godot imported the paint surface with vertex-color albedo
disabled. Four explicit `.tres` materials next to the GLB, referenced through
its `.import` file, now preserve that flag across reimports. Their vertex colors
are linear (`vertex_color_is_srgb=false`). Recheck these resources when changing
the Blender shader values. [Godot's import documentation explains the material
flag](https://docs.godotengine.org/en/stable/tutorials/assets_pipeline/importing_3d_scenes/available_formats.html).

## Actual mission scale comparison

The F2 comparison uses the same viewport, projection, shadows and model as
`Main`. One metre maps to 24 world pixels before the 45° tilt. F2 swaps the
player Hub only. The simulation footprint stays fixed across views.

Launch from the repo root:

```powershell
$env:STRATEZONE_UI_SCALE = '1.0'
& .\tools\godot.ps1 -GodotArgs @('res://scenes/studies/ColonyHubMissionStudy.tscn', '--resolution', '1280x800')
```

The UI scale setting is for a 1280 x 800 comparison window on a high-resolution
desktop; it changes HUD size only. Use the usual pan/zoom and unit controls.
F2 is exclusive to this study; the normal game's F8 UI-reset hotkey is retained.

## Reproduce

Use the [shared building finish workflow](../../../docs/3d-art-direction.md#building-finish-and-scale-review)
to re-export from the saved Blender files. Preserve manual edits first.
The initial Hub builder alone predates the finish and can overwrite it.

Import or open the engine preview from PowerShell:

```powershell
pwsh -NoProfile -File tools/godot.ps1 -Import
& .\tools\godot.ps1 -GodotArgs @('res://scenes/studies/ColonyHubStudy.tscn', '--resolution', '1280x800')
```

## Validation and limits

The Blender source and exported GLB were inspected for matching triangle count,
one export mesh, four surfaces, vertex colors, bounds, and exclusion of the
default cube, stage, camera, and lights. Godot imported the GLB and rendered
front/rear, medium/far framing, and cyan/red variants at 1280 x 800 using the
desktop RTX 5090 and Forward+ renderer. All final captures were visually checked.

Use `tools/verify_mission_buildings.gd` for in-mission projection, picking,
placement, faction and reload checks. Steam Deck profiling and full mission
playthroughs remain separate. The dish and doors are static.

Full local validation **passed**: content validation (37 records), C# build
(zero warnings/errors), simulation smoke, both missions' content drift checks,
and 120-frame headless Godot smoke. No `-SkipGodot` was used.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File plugins/stratezone-mission-steward/scripts/validate_stratezone.ps1
```

Additional checks: `tools/godot.ps1 -Import`, an isolated Godot capture run via
`tools/godot.ps1 -GodotArgs`, a structural read of the GLB, and `git check-attr
filter` on the two 3D binaries. Temporary capture scripts and intermediate
images are under ignored `artifacts/colony-hub-study/`.
