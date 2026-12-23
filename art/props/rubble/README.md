# Rubble pieces

[rubble.blend](rubble.blend) holds five broken pieces beside each other. The exports are in [game/assets/models/props/rubble](../../../game/assets/models/props/rubble). LFS tracks all six files, about 150 KB together.

| Model | Triangles | What it is |
| --- | --- | --- |
| `rubble_slab` | 96 | Two pieces of floor with bent rods sticking out |
| `rubble_panel` | 116 | A folded piece of armored wall |
| `rubble_girder` | 96 | A bent steel beam |
| `rubble_chunk` | 40 | A few small lumps |
| `rubble_pipes` | 120 | Three bent pipes |

Meters, origin at ground level, colors in the vertices, no textures. Every piece stays below half a meter, and the script stops if one does not. Troops come out of destroyed buildings and walk over the rubble, so nothing in it may hide them.

## In the game

[Rubble](../../../game/scripts/presentation/world3d/Rubble.cs) lays the pieces out inside the outline of the building that stood there and makes one mesh of them. Every kind of building has three different heaps. The heap of an Extractor leaves the well free. The rules are in [Damage and destruction](../../../docs/3d-presentation-plan.md#damage-and-destruction).

## Rebuild

The script overwrites `rubble.blend` and all five exports.

```powershell
& ./tools/blender.ps1 -Script tools/art/build_rubble.py
pwsh -NoProfile -File tools/godot.ps1 -Import
pwsh -NoProfile -File tools/godot.ps1 -Check -Script res://../tools/verify_damage.gd -UserArgsJson '["--capture"]'
```
