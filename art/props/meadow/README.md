# Meadow and forest plants

Open [meadow.blend](meadow.blend) in Blender 5.3.1. The sixteen exports are in [game/assets/models/props/meadow](../../../game/assets/models/props/meadow). The source models are arranged in rows for editing. Export one object at a time at world origin in metres with applied transforms, no materials or textures, and the active vertex color layer included. Keep the object's name as the filename. LFS tracks the Blender file and GLBs.

Adapted from Rob's Crimson Moon flora and landscape studies (`arran_flora_v001`, `woodland_v002`, checkout `fa840df2`). The tree variants keep the trunk silhouettes with reduced geometry and rebuilt canopy clusters. Birch, oak, Scots pine and broad conifer use 690, 749, 689 and 567 triangles respectively. The shrub uses 153 and grass 25. Rocks use 34–212 triangles. The slender conifer uses 648, the fern 90 and the rushes 144. The lily pads use 102, the fallen log 146 and the tree stump 63. Ground, stone and foliage shading live under [world3d](../../../game/scripts/presentation/world3d).

## Adding a plant from Crimson Moon

[slim_flora.py](../../../tools/art/slim_flora.py) slims the originals down and adds them to `meadow.blend` without touching the other models. It made the slender conifer, the fern and the rushes. For another plant, write a function that rebuilds it from its parts and list it in `PLANTS`.

```powershell
& ./tools/blender.ps1 -Blend art/props/meadow/meadow.blend -Script tools/art/slim_flora.py -ScriptArgs <folder with the original GLBs>
pwsh -NoProfile -File tools/godot.ps1 -Import
```

The originals are in Crimson Moon under `art-source/props`. Not brought over yet: twisted Scots pine, dwarf pine, whitebeam, bracken, heather, gorse, brambles, juniper and a tall boulder.

## Lily pads, logs and stumps

[build_forest_floor.py](../../../tools/art/build_forest_floor.py) builds these three and replaces only them in `meadow.blend`.

```powershell
& ./tools/blender.ps1 -Blend art/props/meadow/meadow.blend -Script tools/art/build_forest_floor.py
pwsh -NoProfile -File tools/godot.ps1 -Import
```

## What grows where

The map's `biome` picks the plants, see [Flora.cs](../../../game/scripts/presentation/world3d/Flora.cs). `lake_pine_forest` (Level 2) has the two [Stratezone pines](../trees/README.md) with slender conifers between them, ferns under the trees, a few small trees on the cliffs and rushes along the water. It also has lily pads in the shallows, logs and stumps in the woods, loose stones around the wells and grey rock. Every other biome gets the First Landing meadow mix.

## Editing the battlefield

- In any map with 3D ground, give a circular blocked region the tag `forest` or `rocks`. Set both movement and construction blocking. The grove and outcrop layouts follow the circle on reload. Where the rock is grey, a `rocks` circle becomes a crag of the same blocks as the cliffs, taller the wider it is, and circles that overlap grow into one. It also works in water, as a small island. The layout uses metres converted from the simulated position at 24 px/m.
- Keep tall trees and boulders inside the core. The shoulder uses low shrubs and loose rubble. Grass, wheel tracks and the open mineral apron allow passage. The pit mesh stays in the terrain when an Extractor is installed or lost.
- Use F5 then P for the clearance overlay. Shift-click two points to compare infantry, Rover, Medium Tank and Heavy Tank routes. Shift-P swaps factions.
- In the current layout, test the northern cut from (-75, -260) to (224, -260) and the southern spur from (-90, 192) to (321, 192). Allow a wider lane for the tanks around the southern spur. Keep room south of both Hub ramps.

[MeadowScatter](../../../game/scripts/presentation/world3d/MeadowScatter.cs) batches instances by mesh and by 24 m tile, so only the tiles on screen are drawn. [MissionTerrain](../../../game/scripts/presentation/world3d/MissionTerrain.cs) caches the rendered ground below the fog and models. The terrain viewport updates on camera movement, resizing, changes to visible foundations and depletion. This is a desktop implementation. Check frame time while panning on Steam Deck before tuning density.
