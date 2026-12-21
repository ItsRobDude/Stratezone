# Rifleman and Cadet uniform fitting

Open `infantry_uniform.blend` for the Rifleman or `cadet_uniform.blend` for
the Cadet in Blender 5.3.1. Keep both files together. The Cadet links
the shared figure, clothing surfaces and boots from `//infantry_uniform.blend`.
Orbit in solid view to check the tailoring. Use Material Preview or F12 to
see the cloth pattern.
F12 renders the three-quarter view with the saved studio lighting.

This is the uniform checkpoint of the second Rifleman study. It preserves
the approved [shared figure](../infantry_anatomy/README.md) in its relaxed
stance. Its original training layers are hidden. The head and hands retain
the neutral study finish. The character faces −Y with Z up.

## Compare the fabric

The Cadet uses blue-gray digital camouflage on the woven panels and a
slate knit torso. The fabric and trim materials are local to the Cadet.
Edit the pixel density and palette in **Cadet  /  Field twill** under
**Cadet  /  Digital field pattern**. The boots keep their brown leather.

In the Rifleman file, the woven shoulders, sleeves, trouser legs and sewn
pockets share one procedural material. Open **01  /  Field twill** in the
Shader Editor, enter
the **Infantry  /  Cloth finish** group and set **Camouflage** to `0` for
plain olive or `1` for the saved tan and olive pattern. The knit torso,
trim and boots stay the same. Plain olive remains an alternate swatch.

## Inspect the fit

- **05  /  Combat shirt** contains the stand collar, quarter zip, side panels,
  patch pockets, adjustable cuffs and sleeves gathered at the elbows.
- **06  /  Field trousers** contains the waistband with empty loops, hip
  openings, thigh pockets, knee darts and fabric gathered above the boots.
- **07  /  Lace-up boots** includes the leather uppers, laces and soles.
  The studio floor sits below the original bare feet to allow sole thickness.

The Rifleman directional sprites under `game/assets/units/rifleman/directional/`
guide the palette, collar, pocket placement and boot shape. The knit chest is
a proposed layer under the future carrier. Armor, field equipment and weapons
are outside this review.

This high-resolution Blender source is for static review only. The overlapping
garment panels are separate editable surfaces. The model still needs runtime
topology, baked materials, rigging, motion checks, and evaluation in Godot on
target hardware. No game asset or animation library changes here.
Local render evidence and the saved-file comparison are under
`artifacts/infantry-uniform-review/` and its `cadet/` subfolder.
