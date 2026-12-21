# Pylon and Extractor

`utility_buildings.blend` contains the two editable assemblies in the scene
`SZ_UtilityBuildings`, sixteen original directional references and the shared
color and relief sheets. Dimensions use metres. Blender −Y faces the player,
mapping to Godot +Z. The authoring lineup is offset after export. Both mission
GLBs have their own center at ground level, with one mesh, two surfaces and no
collision nodes, stage geometry, lights or animation.

| Asset | Ground outline | Height | Triangles | Editable parts |
| --- | --- | --- | --- | --- |
| Pylon | 1.25 m square | 6.14 m | 2,080 | 92 |
| Extractor / Refinery | 5 m across with 1 m clipped corners | 3.135 m | 5,685 | 140 |

## Site alignment

The Pylon has a steel foot. The Extractor has a through opening, a segmented
retaining ring, illuminated pickup, pipework, separator, return tank and
radiators. The low shell ends at ground level. Leave the soil, excavation,
floor and depletion dressing to the terrain pass. The imported opening keeps a
clear radius of at least 0.94 m at the model origin. A future pit should meet
the collar there. The existing 28-pixel resource targeting radius describes
placement, independent of the visual bore.

The simulation resolves a compatible overlapping well and checks clearance
and power at its center. The full octagon blocks movement. While occupied,
the Extractor label shows the reserve on selection or hover. When the well
runs dry, the pickup dims and the label stays visible. When a machine is
destroyed, the well and remaining resource stay in the simulation.

## Rebuild and inspect

The first command overwrites only the two utility exports, their metrics and
the utility Blender source. Preserve any manual edits before running it.
The builder uses the shared building kit, swept pipes, trim UVs and baked
contact shading. Keep the material bindings in both `.glb.import` files.
The output folder is `game/assets/models/studies/field_buildings/`.

```powershell
& ./tools/blender.ps1 -Script tools/art/build_utility_buildings.py
dotnet build game/Stratezone.csproj
pwsh -NoProfile -File tools/godot.ps1 -Import
python tools/art/check_art.py --asset field_buildings
pwsh -NoProfile -File tools/godot.ps1 -Check -Script res://../tools/verify_mission_buildings.gd
& ./tools/godot.ps1 -GodotArgs @('res://scenes/studies/BuildingYard.tscn', '--resolution', '1440x864', '--', '--utilities')
```

Press **U** for the pair, **8** for the Pylon, **9** for the Extractor or
**Home** for all eight buildings and the squad. Middle drag orbits and the
wheel changes zoom. The yard uses a temporary review floor. Both missions use
the same exports. The art check covers imported bounds, materials, geometry,
ground alignment and the central opening. It does not measure Steam Deck cost.
