# Road bridge

[bridge.blend](bridge.blend) holds the whole and the collapsed bridge as editable parts, beside each other. The exports are in [game/assets/models/props/bridge](../../../game/assets/models/props/bridge). LFS tracks all three files.

| Model | Triangles | What it shows |
| --- | --- | --- |
| `bridge_whole` | 2,832 | Asphalt between pale curbs and steel rails, on two concrete piers. |
| `bridge_broken` | 3,200 | The same banks and piers with the middle in the water. |

It is 10.92 m long and 7.33 m wide, the size of the two crossings in Wells at the Ridge (262 × 176 map units), after the [reference picture](../../maps/wells_at_the_ridge/reference.jpg). Troops can walk on all of it, so only the pillars, rails and rocks stand at its edge or outside. The road runs along X and ground level is Z = 0. The rails are low because troops are always drawn over the ground, also behind a rail.

The bridge uses the shared [building textures](../../../game/assets/models/studies/building_trim) and the same paint material as the field buildings.

## In the game

[BridgeModels](../../../game/scripts/presentation/world3d/BridgeModels.cs) puts one of the two models on every bridge in the map data, along its longer side, and stretches it to the bridge's size. Stay close to the original shape, or the pillars look squashed. The ground at both ends is worn, and rocks hold the bank at the corners. A bridge that falls in view goes down in a row of explosions.

## Rebuild

The script overwrites `bridge.blend`, `metrics.json` and both exports.

```powershell
& ./tools/blender.ps1 -Script tools/art/build_bridge.py
pwsh -NoProfile -File tools/godot.ps1 -Import
pwsh -NoProfile -File tools/godot.ps1 -Check -Script res://../tools/verify_bridges.gd -UserArgsJson '["--capture"]'
pwsh -NoProfile -File tools/godot.ps1 -Check -Script res://../tools/map_photo.gd -UserArgsJson '["mission_wells_at_the_ridge","zoom=1.8","bridges=broken","west=-466,0"]'
```
