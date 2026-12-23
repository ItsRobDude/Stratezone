# First Landing meadow

Open [meadow.blend](meadow.blend) in Blender 5.3.1. The ten exports are in [game/assets/models/props/meadow](../../../game/assets/models/props/meadow). The source models are arranged in two rows for editing. Export one object at a time at world origin in metres with applied transforms, no materials or textures, and the active vertex color layer included. Keep the object's name as the filename. LFS tracks the Blender file and GLBs.

Adapted from Rob's Crimson Moon flora and landscape studies (`arran_flora_v001`, `woodland_v002`, checkout `fa840df2`). The tree variants keep the trunk silhouettes with reduced geometry and rebuilt canopy clusters. Birch, oak, Scots pine and broad conifer use 690, 749, 689 and 567 triangles respectively. The shrub uses 153 and grass 25. Rocks use 34–212 triangles. Ground, stone and foliage shading live under [world3d](../../../game/scripts/presentation/world3d).

## Editing the battlefield

- In any map with 3D ground, give a circular blocked region the tag `forest` or `rocks`. Set both movement and construction blocking. The grove and outcrop layouts follow the circle on reload. The layout uses metres converted from the simulated position at 24 px/m.
- Keep tall trees and boulders inside the core. The shoulder uses low shrubs and loose rubble. Grass, wheel tracks and the open mineral apron allow passage. The pit mesh stays in the terrain when an Extractor is installed or lost.
- Use F5 then P for the clearance overlay. Shift-click two points to compare infantry, Rover, Medium Tank and Heavy Tank routes. Shift-P swaps factions.
- In the current layout, test the northern cut from (-75, -260) to (224, -260) and the southern spur from (-90, 192) to (321, 192). Allow a wider lane for the tanks around the southern spur. Keep room south of both Hub ramps.

[MeadowScatter](../../../game/scripts/presentation/world3d/MeadowScatter.cs) batches instances by mesh. [MissionTerrain](../../../game/scripts/presentation/world3d/MissionTerrain.cs) caches the rendered ground below the fog and models. The terrain viewport updates on camera movement, resizing, changes to visible foundations and depletion. This is a desktop implementation. Check frame time while panning on Steam Deck before tuning density.
