# Rifleman armor and equipment

Open `rifleman_armor.blend` in Blender 5.3.1. F12 renders the saved
three-quarter view. Solid view shows the forms, while Material Preview or
the studio render shows the camouflage and coated goggles.

This is the equipment checkpoint of the second Rifleman study. The source
is a self-contained copy of the [approved uniform](../infantry_uniform/README.md).
It retains the shared anatomy, shape keys and original clothing. A local
material change gives the exposed face a warm skin tone. The body mask
and hidden finger objects keep the relaxed arms inside the source while
the fitted sleeves and gloves define the visible pose.

## Inspect the equipment

The file opens with the rifle held across the chest. Toggle the following
collections in both the viewport and render columns of the Outliner.

| Collection | Ready | Arms down |
| --- | --- | --- |
| 13 · Inspection | Off | On |
| 14 · Ready arms and gloves | On | Off |
| 15 · Ready bullpup | On | Off |

Collections 08 through 12 stay visible for both views. They hold the helmet,
goggles, headset, plate carrier, belt pouches, radio pack, knee plates and
thigh straps. Each pose has its own fitted shoulder guards and elbow cups.
Keep the hidden training layers and review lights in their saved state.

The [directional sprites](../../../game/assets/units/rifleman/directional/)
guide the low brow, blue visor, charcoal plates, olive pack and short rifle.
Use the arms-down view to check the carrier against the tan and olive fatigues.
The static carry has shaped sleeves and separate posed gloves. The model has
no production rig or animation. The sleeves overlap the inner shoulder pads
and right elbow lining in the ready pose. Check those joints again during
deformation work.

## Scope and evidence

This high-resolution model is for visual review. The original character,
Cadet, uniform, game assets and animation library remain separate. Runtime
topology, baked materials, animation, in-engine readability and Steam Deck
cost still need their own checks.

Local Blender renders and the saved-source report live under
`artifacts/rifleman-armor-review/`. The `open-` renders show arms down.
The `before-` renders show the original uniform through the same cameras.
The `rts` view uses a 45° orthographic studio camera.
