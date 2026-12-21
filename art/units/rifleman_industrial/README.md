# Rifleman industrial candidate

Revision 3 with upper-body pose pass 1, 2026-10-12. Isolated art implementation from the saved, fitted
Rifleman source. Use Blender 5.3.1 for this review candidate. No mission
asset, original Rifleman, shared master or animation library is replaced.

## Revision 3: human soldier and uniform

The collar now ends below the exposed jaw. A small planar cheek/jaw/chin mesh,
redder skin, modest nose and baked mouth line replace the masked, beak-like read.
The goggles are one gently curved band; ear cups are small rounded pads below
the helmet rim and the front mount is smaller. Facial detail is deliberately
simple for the RTS camera, not a portrait-quality face.

Candidate sleeve and trouser rings now hang as tapered fabric tubes, with volume
around elbows/knees and bloused cuffs instead of bicep/calf bulges. The original
connected body topology and fitted weights remain; only candidate coordinates
change. Sleeve cuffs, jacket hem, trouser cuffs, chevron patches and cargo flaps
supply visible uniform cues. Sparse sleeve/trouser seams and elbow, shoulder,
crotch, knee and boot creases are painted into the atlas. The revision 2 fabric
ramp is unchanged: `383122`, `453B29`, `4E422E`, `534631`.

Carrier, pauldrons and kneepads receive thin baked edge highlights. Shoulder
shells leave a visible cloth/strap interval beside the carrier. Boots now have a
chamfered toe box, upright ankle, heel, thin sole and lighter laced brown front.
Closed gloves are larger, including their knuckles/thumbs, without moving the
fitted palm/grip centers. No new equipment or stock assets were added.

- **4,015 triangles** (+111 over revision 2), one skinned mesh and one surface.
- Same **25 bones**, unchanged rest transforms and at most **four weights**.
- Same meter scale: helmet crown **2.207 m**, boot bottom **0.018 m**.
- One **1024 x 1024** baked color/occlusion/detail atlas; no normal map.
- All surface paint is offline: no extra runtime texture or procedural shading.
- Candidate ready/aim clips straighten the upper body; original run keys are retained.
- Original animation library and both original Blender masters remain untouched.
- Automatic import LODs requested; these budgets do not establish Deck performance.

## Files and reproduction

Geometry/atlas changes are authored in `tools/art/refine_rifleman_candidate.py`;
it calls `tools/art/refine_rifleman_poses.py` to bake the candidate animation library.
It reads the authoritative fitted original in a disposable background Blender
process and writes only candidate outputs. Do not run it in the live MCP editor,
overwrite the original, or substitute an initial geometry builder.

```powershell
& ./tools/blender.ps1 -Script tools/art/refine_rifleman_candidate.py -Blend art/units/rifleman/rifleman_study.blend
pwsh -NoProfile -File tools/godot.ps1 -Import
python tools/art/check_art.py --asset rifleman_industrial
& ./tools/godot.ps1 -GodotArgs @('res://scenes/studies/RiflemanIndustrialStudy.tscn', '--resolution', '1280x800')
```

`rifleman_industrial.blend` contains editable pieces, the merged textured mesh
and packed references/atlas. `study_metrics.json` records the current budget
and original source/animation hashes. Runtime exports and atlas live under
`game/assets/models/studies/rifleman_industrial/`. Godot also extracts the GLB's
embedded atlas to a generated PNG; the external shader samples only
`rifleman_surface.png`.

The Blender/glTF mask is TEXCOORD_0 and atlas TEXCOORD_1. Godot promotes the
base-color atlas to UV and moves the team mask to UV2. The candidate shader and
verifier follow that mapping and check sparse team colors. Atlas detail painting
uses the byte-backed image's sRGB pixels, not linear vertex-color values.

## Evidence and visual judgment

Revision 2 was snapshotted before editing, including its Blender source, metrics,
recipe, GLB and atlas, under ignored `artifacts/rifleman-review/revision3/revision2/`.
The revision3 folder also contains:

- `head_comparison_20.png`: sprite / revision 2 / revision 3; both model heads
  freshly rendered at 20 degrees, -30 yaw and 0.60 m orthographic size.
- `full_body_comparison_20.png`: matched image heights, same camera/light/ready frame.
- `zoom_readability.png`: sprite / revision 2 / revision 3 at 78, 46 and 24 px,
  from the 45-degree reference captures, Lanczos downsampled then 4x nearest.
- `reference_45_native_78px.png`: native-size 78 px reference, without enlargement.
- `motion_samples.png`: four quarter-cycle samples each for aim and run.
- `sheet_method.json`: receipt paths, image hashes, crop and resampling details.
- `protected_sha256.json` and `protected_check.json`: pre/post checks for 254
  original/shared, mission, Track A3 and earlier building-study files.

Manual judgment: this now reads as a **human soldier in uniform**, because the
visible jaw/mouth, continuous goggles, sleeve insignia/cuffs, hanging trousers
and shaped boots provide recognizable human and clothing cues. This is an art
assessment, not a blind audience test. At 78 px/45 degrees the face mostly hides,
but the cuffed legs, boot shape, plate boundaries and rifle remain readable.
At 46 px the armor/fabric/weapon separation is retained with no obvious regression;
at 24 px most small tailoring details disappear. The fabric ramp was not retuned.

The historical revision 3 captures use the original hunched ready/aim poses.
The subsequent upper-body pass below corrects those poses in a candidate-only
library. The original animation assets remain the rollback baseline.
Front/side/rear, team colors and the eight sampled motion poses were inspected.
No major new detached part was observed in those samples. Continuous animation
clearance, all terrain/crowd conditions and Steam Deck GPU/frame-time profiling
remain unverified; this Windows desktop study is not production acceptance.

## Validation

The structural art check verifies the triangle count, one surface, 1k atlas,
maximum influences (also measured in Blender), sparse team UVs, matching rest
bones, three looping clips, track bindings and sampled leg motion. Ordinary
captures retain the 45-degree camera; only the named ready/aim comparisons use 20 degrees.
The paired close-ups use the preserved revision 2 GLB/atlas in the same study
renderer without modifying either snapshot or the shared animation library.

Full validation command (no skipped Godot steps):

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File plugins/stratezone-mission-steward/scripts/validate_stratezone.ps1
```

Also run: receipt freshness verification, pre/post SHA-256 comparison and
`git diff --check`. Logs and the precise final receipt are kept with revision 3's
evidence. The art implementation stays separate from the existing uncommitted
Track A3 gameplay changes; nothing is staged or committed by this pass.

Revision 3 validation passed on 2026-10-12: content validation, C# build with
zero warnings/errors, simulation smoke, both mission drift checks, all 48 tooling
tests, headless Godot smoke and scene/input regressions. All 254 protected files
matched. The final art receipt is
`artifacts/art-check/20261013T044249Z-ec605bcd/rifleman_industrial/receipt.json`;
its freshness check passed after documentation updates.

## Upper-body pose pass 1

The ready pose's left shoulder joint originally sat approximately 14 cm below
its inner clavicle, dragging the upper-arm-weighted shoulder shell down beside
the chest. The candidate now raises/levels both clavicles, straightens the
spine/head, lowers the elbows into a closer hold and seats the rifle stock at
the shoulder for aim. Ready keeps a modest muzzle-down angle; aim raises the
rifle toward the eye line. Breathing/sway is baked, with original clip durations.
The carrier neckline is 4 cm lower, the broad collar/yoke narrower, and the
straps reseated to separate chest, collar and head. Fabric colors remain fixed.

The new library is `game/assets/models/studies/rifleman_industrial/infantry_anims.glb`.
Only the industrial study selects it. The original Rifleman, Rover/building
studies, shared master and mission assets keep their original resources.
The 25 rest bones and mesh/material/texture budgets do not change. There is
no runtime IK, retargeting, extra bone, or added per-frame solver.

Backups made before this pass are in ignored
`artifacts/rifleman-review/pose_revision1/before/`: the complete revision 3
candidate, original animation GLB/import settings, original Rifleman Blender
source, shared Blender master and pre-edit geometry recipe. The original source
FBXs also remain untouched in `art/units/shared_infantry/mixamo/`.

`pose_metrics.json` records every baked ready/aim frame (232 + 94): evaluated
support-palm error stays below 1.44 mm, lower-body matrices are identical and
arm-length error is under 0.004 mm. Godot independently compares every imported
run key and ready/aim lower-body key against the original library. It also
checks loop lengths, bindings and rest bones, and captures four phases each
of ready, aim and run, plus both 20-degree poses.

Manual comparisons: ready shoulders are visibly higher and balanced; aim loses
the pronounced head/back collapse, with elbows tucked and a shouldered rifle.
The neck is intentionally understated at RTS scale. Before/after front, side
and 45-degree sheets are in `artifacts/rifleman-review/pose_revision1/`, with
fixed-frame capture scripts and `comparison_method.json`. This is still stylized
blockout anatomy; firing recoil, reloads, clip crossfades and dense-crowd/Deck
performance are not covered by this pass. The run animation was not polished.

Pose pass 1 validation passed on 2026-10-12: full validator (48 tooling tests,
content/drift, C# build, simulation, headless Godot and scene/input regressions),
fresh candidate and original Rifleman checks, and all 254 protected hashes.
Final candidate receipt:
`artifacts/art-check/20261013T050038Z-b88af8ec/rifleman_industrial/receipt.json`.
Original regression receipt:
`artifacts/art-check/20261013T050042Z-2dc903ca/rifleman/receipt.json`.
`backup_manifest.json` records the pre-edit snapshot hashes. This supersedes the
historical revision 3 receipt for assessing the current candidate.
