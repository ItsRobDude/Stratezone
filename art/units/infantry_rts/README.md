# Infantry at RTS scale

Open a source in Blender 5.3.1 and press F12 for the studio view. The atlas is packed in each file. The [Godot exports](../../../game/assets/models/studies/infantry_rts/) include the meshes, textures, team shader, material resources and import settings. Both playable missions and the [two-faction lineup](../../../docs/3d-presentation-plan.md#reviewing-the-mission-units) use these exports.

| Unit | LOD0 triangles with gear | glTF vertices after splits | Godot ready clip |
| --- | ---: | ---: | --- |
| Rifleman | 3,980 | 3,456 | `Ready_rifleman` |
| Cadet | 3,548 | 3,192 | `Ready_cadet` |
| Guardian | 3,993 | 4,351 | `Ready_guardian` |
| Commander | 3,986 | 4,481 | `Ready_commander` |
| Grunt | 3,986 | 3,864 | `Ready_grunt` |

The Rifleman and Cadet meshes use the approved physique and uniform cut. Individual shells were fitted to the [equipment study](../rifleman_armor/README.md), with folds, seams, hardware and surface shading projected into a single 1024 × 1024 color atlas per unit. The tan Rifleman carries a bullpup, radio pack, shoulder plates and belt pouches. The blue-gray Cadet wears a lighter rig and holds a compact weapon lower. The Cadet equipment is a first interpretation of the brief.

The Guardian follows the [directional art](../../../game/assets/units/guardian/directional/). His enclosed helmet uses the sprite's paired optics across a narrow visor. Rounded shoulder shells, a raised collar, a power pack and a two-handed energy cannon make him the widest soldier. The lower hose runs from pack to cannon. The upper hoses connect the shoulder shells to the elbows. Edge wear, fasteners, joint seals, heat vents and contact shading are baked into one 1024 × 1024 atlas.

The [Commander](../../../game/assets/units/commander/directional/) stands upright in dark brown segmented armor with bronze edging, a sealed visor, and rank chevrons on his chest and sleeves. He holds the pistol from the current brief low in his right hand. His left hand is free.

The [Grunt](../../../game/assets/units/grunt/directional/) leans forward under the battery pack. The cable runs from the pack through his left hand to the welding tool in his right. Crossed tools mark the pack and both sleeves. The tip stays cyan on both teams. The pack cells use the team color.

## Rig and materials

- All five files share a 25-bone A-pose bind with the same joint order and inverse bind matrices. Each mesh uses at most two influences per vertex. The weapon or tool follows the right hand. The left hand is fitted to each ready pose.
- Play the named clip through the imported AnimationPlayer to see the equipped pose. The three-second idle loops include a subtle breath and head turn. The earlier T-pose animation library needs retargeting. The Guardian has a wider stance and a 38 mm hip drop in the design coordinates. His plates follow individual bones, the hands fit the grip and fore-end, and the feed hose blends between the spine and weapon bones. Each role has a distance-driven run. Combat troops also have raise, aim and fire clips. The Grunt has a work loop.
- Export the selected armature and mesh as GLB with actions, skins, both UV sets and the packed texture. Keep the `_loop` suffix for Godot. Keep the existing material names so the import settings can bind the external ShaderMaterials.
- The first UV set samples the atlas. In Godot, UV2.x controls accent strength and UV2.y controls the amount of enemy dye. Blender stores the second coordinate as one minus the dye amount because the GLB export reverses V. The mask covers the uniform fully and varies across protective plates and equipment. Skin, boot soles and weapon housings have zero dye. The Guardian's armored toe covers, optics and active cells take the faction color. Neither faction uses helmet stripes.
- Set the MeshInstance3D instance shader parameter `team_color` to the player cyan (`#46c2cc`) or enemy red (`#e0473f`). A red-dominant color activates the enemy palette. The shader preserves camouflage and folds using the atlas luminance. The enemy Rifleman uses brick red, the Cadet uses a cooler crimson, and the Guardian has deep red powered armor over dark joint seals. The player's Guardian uses olive and gunmetal. The enemy Commander uses dark red armor. The Grunt changes from olive camouflage to red camouflage. Both factions use the same material and texture for each role. Blender shows the base kit.

## Cadet and Guardian actions

Each faction uses the same clips. Godot samples `Run` from distance traveled, plays `Raise` for the first attack, and blends `Fire` back into a breathing `Aim` between shots. Clip names end in `_cadet` or `_guardian`.

| Unit | Two-step cycle | Raise at 24 fps | Shot at 24 fps | Weapon and motion |
| --- | ---: | ---: | ---: | --- |
| Cadet | 2.508 m | 3 frames | 12 frames | Two-handed compact weapon with quick wrist recoil and an amber flash |
| Guardian | 2.3232 m | 4 frames | 16 frames | Wide planted stance, hip-level energy cannon, shoulder and hip recovery, blue pulse |

The Cadet uses the supplied Mixamo Pistol/Handgun Locomotion Pack. The baker takes sway, vertical motion, shoulder turn and hand movement from `pistol run.fbx` and breathing from `pistol idle.fbx`. The hand targets fit the compact weapon's two grips. The foot contacts, lift and firing impulse are authored for this rig. The Guardian's actions are custom. The fitted source offsets his cannon and gloves to clear both bracers while the existing weighted hose follows the pack and cannon.

Run these from the repo root. The first Cadet command reads the downloaded ZIP. Omit the ZIP to reuse the saved run and aim. The helper always writes a separate copy. Only the baked game assets belong in the runtime folder.

```powershell
& ./tools/blender.ps1 -Blend art/units/infantry_rts/cadet_rts.blend -Script tools/art/bake_cadet_guardian_actions.py -ScriptArgs @('artifacts/infantry-bake', "$HOME/Downloads/Pistol_Handgun Locomotion Pack.zip")
& ./tools/blender.ps1 -Blend art/units/infantry_rts/guardian_rts.blend -Script tools/art/bake_cadet_guardian_actions.py -ScriptArgs artifacts/infantry-bake
& ./tools/blender.ps1 -Blend artifacts/infantry-bake/cadet_rts.blend -Script tools/art/verify_cadet_guardian_actions.py
& ./tools/blender.ps1 -Blend artifacts/infantry-bake/guardian_rts.blend -Script tools/art/verify_cadet_guardian_actions.py
pwsh -NoProfile -File tools/godot.ps1 -Check -Headless -Script res://../tools/verify_cadet_guardian_actions.gd
```

The Blender checks sample all five clips at quarter frames for weapon clearance, hose routing and glove contact. The First Landing check orders the starting Guardian and a trained Cadet to attack the same tower, then move away. For 60 Hz gameplay and close-up sequences, replace `-Headless` with `-TimeoutSeconds 150` and append `-UserArgsJson '["--capture"]'`. The takes go under `artifacts/cadet-guardian-action-review/`. Each close-up uses the north approach to show the featured unit's stance.

## Commander and Grunt actions

Both run cycles use the shared 20-frame foot contacts with custom torso, arm and equipment motion. The Commander covers 2.4816 m per cycle. He raises the pistol in three frames, aims one-handed and recovers from the shot over 12 frames at 24 fps. The flash follows the barrel cap. The left hand stays free.

The Grunt covers 2.4024 m per cycle. His right hand sweeps the welder and his left guides the feed cable. `Work_grunt` lasts one second. A successful placement triggers one pass if he is stationary. Repair loops only for ticks that restore building or bridge health. Walking away or fleeing interrupts work. The effect starts at the animated nozzle, with a short arc and sparks near the surface. Distant builds show a pulse on the tool. The Grunt has no combat actions.

To rebuild and verify copies from the repo root, run

```powershell
foreach ($role in @('commander', 'grunt')) {
    & ./tools/blender.ps1 -Blend "art/units/infantry_rts/${role}_rts.blend" -Script tools/art/bake_commander_grunt_actions.py -ScriptArgs artifacts/infantry-bake
    & ./tools/blender.ps1 -Blend "artifacts/infantry-bake/${role}_rts.blend" -Script tools/art/verify_cadet_guardian_actions.py
}
pwsh -NoProfile -File tools/godot.ps1 -Check -Headless -Script res://../tools/verify_commander_grunt_actions.gd
```

The shared Blender checker samples the equipped poses at quarter frames. The Godot check uses the installed exports in First Landing. It lets the first raid damage the Hub, orders the Commander to attack the Rifleman under the Guardian's cover and the Grunt to repair, then recalls both. A rifle kills the Commander in four hits, so he takes two shots and falls back. A separate run checks accepted and rejected Pylon placement. For gameplay and close-ups at 60 fps, replace `-Headless` with `-TimeoutSeconds 230` and append `-UserArgsJson '["--capture"]'`. The frames go under `artifacts/commander-grunt-actions/`.

## Rifleman actions

Both factions use the same skeleton, bullpup and clips. In Blender, select Infantry and switch actions in the Action Editor. The file opens on the original three-second ready loop.

| Godot clip | Blender frames at 24 fps | Motion |
| --- | --- | --- |
| `Run_rifleman` | 0–20, looping | Two steps per 2.64 m. The boots roll onto the toes, with hip compression, torso counter-rotation and a two-handed carry. |
| `Raise_rifleman` | 0–3 | Step the left foot forward, turn the hips and shoulders, and roll the rifle past the sleeve. |
| `Fire_rifleman` | 0–15 | Mixamo Shooter Pack, `firing rifle.fbx`. Wrist impulse, shoulder movement, weight transfer and recovery in 625 ms. |
| `Aim_rifleman` | 0–74, looping | Shooter Pack, `rifle aiming idle.fbx`. Continuous breathing phase between shots. |

The raised stance turns the pelvis 20° and the upper torso 30° in the same direction. The lower edge of the butt pad seats against the right shoulder strap. The two wrists drive changes in barrel direction around that contact point during recoil and breathing. Refit both clips together if the raised pose changes. The Blender check samples the deformed rifle and body at quarter-frame intervals. The Godot check measures the pad against the strap on the imported skeleton during play.

The game samples travel from interpolated ground positions. The first confirmed attack starts the 125 ms raise. Further shots use the settled stance until movement or a pause ends the engagement. The barrel tip is expressed in the weapon bone's local space. Recheck it after changing the grip or weapon. The original hit and cooldown stay on the simulation tick.

Run these commands from the repo root with imports current. The Blender helper writes a review copy under `artifacts/`. It rebuilds run and raise from the equipped idle and exports the saved fire and aim actions. To retarget them from the original motion, supply the consolidated ZIP as the second script argument. The two 60 Hz clips use a 65-bone source skeleton. The helper samples motion relative to the first pose, fits the result to the end of the raise, and solves both grips and planted boots on the 25-bone rig. The opening impulse and recovery fit the 0.8 s repeat interval. Only the baked actions ship. The scene check uses real First Landing training, orders and enemy defense. Add `-UserArgsJson '["--capture"]'` to the Godot command to save 60 Hz frame sequences under `artifacts/rifleman-shoulder-fit/`. The two detail cameras use review zoom only.

```powershell
& ./tools/blender.ps1 -Blend art/units/infantry_rts/rifleman_rts.blend -Script tools/art/bake_rifleman_actions.py -ScriptArgs artifacts/rifleman-bake
& ./tools/blender.ps1 -Blend art/units/infantry_rts/rifleman_rts.blend -Script tools/art/bake_rifleman_actions.py -ScriptArgs @('artifacts/rifleman-retarget', "$HOME/Downloads/Mixamo Rifle and Shooter.zip")
& ./tools/blender.ps1 -Blend artifacts/rifleman-bake/rifleman_rts.blend -Script tools/art/verify_rifleman_stance.py
pwsh -NoProfile -File tools/godot.ps1 -Check -Script res://../tools/verify_rifleman_action.gd
```

## Kneeling

The Rifleman, Cadet and Commander go down on the right knee, the player's on order and the enemy's by themselves. The Guardian and Grunt have no kneeling clips.

| Godot clip | Frames at 24 fps | Motion |
| --- | ---: | --- |
| `KneelReady_<role>` | as `Ready_<role>`, looping | Resting on one knee |
| `KneelAim_<role>` | as `Aim_<role>`, looping | Aiming from the knee |
| `KneelFire_<role>` | as `Fire_<role>` | Same recoil as standing |
| `KneelDown_<role>` | 8 | Going down from the ready pose |
| `KneelDownAim_<role>` | 8 | Going down while aiming |

[bake_kneeling.py](../../../tools/art/bake_kneeling.py) builds them from each soldier's own standing clips, so no animation pack is needed. The upper body, the weapon and its grip stay exactly as they are. Only the legs, the hip height and the hands that would sink into the raised knee change. Bake kneeling last: after changing a ready, aim or fire clip, run it again. Standing up blends back in the game.

```powershell
foreach ($role in @('rifleman', 'cadet', 'commander')) {
    & ./tools/blender.ps1 -Blend "art/units/infantry_rts/${role}_rts.blend" -Script tools/art/bake_kneeling.py -ScriptArgs artifacts/kneeling
    & ./tools/blender.ps1 -Blend "artifacts/kneeling/${role}_rts.blend" -Script tools/art/verify_kneeling.py
}
pwsh -NoProfile -File tools/godot.ps1 -Check -TimeoutSeconds 280 -Script res://../tools/verify_cover.gd
```

The Godot check runs in the [cover study](../../../game/scenes/studies/CoverStudy.tscn). It watches who goes down, where missed shots end, and deaths from the knee. `-UserArgsJson '["--capture"]'` saves a firefight under `artifacts/cover/`.

## Deaths

Every soldier leaves a body for five seconds, then fades out. The clips are named for the side the killing shot or vehicle came from. The Guardian has one clip for both sides.

| Godot clip | Frames at 24 fps | Shooter Pack source | Motion |
| --- | ---: | --- | --- |
| `Death_rifleman_front` | 28 | `death from front headshot.fbx` | Buckles and lands on his back |
| `Death_rifleman_back` | 30 | `death from the back.fbx` | Pitches forward |
| `Death_cadet_front` | 27 | `death from right.fbx` | Topples onto his left side |
| `Death_cadet_back` | 32 | `death from back headshot.fbx` | Drops to his knees, then forward |
| `Death_guardian` | 32 | `death from back headshot.fbx` | Drops to his knees, then forward |
| `Death_commander_front` | 30 | `death from the front.fbx` | Staggers and folds forward |
| `Death_commander_back` | 30 | `death from the back.fbx` | Pitches forward |
| `Death_grunt_front` | 27 | `death from right.fbx` | Topples onto his left side |
| `Death_grunt_back` | 30 | `death from the front.fbx` | Staggers and folds forward |

[bake_infantry_deaths.py](../../../tools/art/bake_infantry_deaths.py) copies the source limb directions, keeps the lowest point of the body on the ground and trims the sway before each fall. The weapon leaves the hands on the hit and settles flat. It can brush the body on the way down. The resting spots for the cannon and the welder keep the hose and cable close to their normal length. The ground only catches shadows in the game, so buried gear shows through it. The Rifleman's radio pack sinks up to 18 cm. The Guardian and Grunt never fall on their backs because their packs would sink 28 cm.

The bake also gives the Grunt's whole cable plug to the welder. Two of its vertices followed his left hand, which pulled a wedge out of the cable while he worked and a long one when he dropped the tool. The ready pose is unchanged.

A stain spreads under the chest as the body lands, throws drops away from the shot, and dries over 25 seconds. It stays until the mission ends. A soldier who dies off camera on ground the player can see leaves a dry stain and no body. The game keeps the latest 256 stains in one draw call. The simulation has already removed the soldier, so bodies and stains never block movement, take fire or answer clicks.

Rebuild and check copies from the repo root. The pack is only needed for the bake.

```powershell
foreach ($role in @('rifleman', 'cadet', 'guardian', 'commander', 'grunt')) {
    & ./tools/blender.ps1 -Blend "art/units/infantry_rts/${role}_rts.blend" -Script tools/art/bake_infantry_deaths.py -ScriptArgs @('artifacts/infantry-deaths', "$HOME/Downloads/Mixamo Rifle and Shooter.zip")
    & ./tools/blender.ps1 -Blend "artifacts/infantry-deaths/${role}_rts.blend" -Script tools/art/verify_infantry_deaths.py
}
pwsh -NoProfile -File tools/godot.ps1 -Check -TimeoutSeconds 280 -Script res://../tools/verify_infantry_deaths.gd
```

The Godot check marches each role into the First Landing defenders, turns a second Rifleman back under fire, and loses a second Cadet off camera. Add `-Headless` to skip stain positions, or `-UserArgsJson '["--capture"]'` to save frames under `artifacts/infantry-deaths/game/`. `--roles=commander,grunt` picks roles.

## Review scope

Godot 4.7 imported one skinned surface per soldier with mesh LOD generation enabled. Desktop checks covered the front, rear, 45° orthographic camera, player and enemy uniforms at approximately 20, 40 and 60 pixels, and 300 instances playing the ready clips in an isolated 1280 × 800 scene. The local renders, checks and validation log are under `artifacts/infantry-rts-review/`, `artifacts/guardian-rts-review/` and `artifacts/command-support-rts-review/`. These checks do not establish Steam Deck frame time, mission performance or deformation under full animation.
