# RTS vehicles

The mission renderer and [two-faction lineup](../../../docs/3d-presentation-plan.md#reviewing-the-mission-units) share these vehicles. Use Blender 5.3.1 and Godot 4.7 for editing and review. The [original Rover scale study](../rover/README.md) remains separate. The new vehicles use the existing roster IDs and [directional art](../../../game/assets/units/). The Heavy Tank keeps the content ID `unit_tank`.

| Unit | Blender source | Hull length | Overall length | Width | LOD0 triangles | Visible surfaces |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| Rover | [rover_rts.blend](rover_rts.blend) | 4.827 m | 4.827 m | 2.600 m | 5,948 | 3 |
| Medium Tank | [medium_tank_rts.blend](medium_tank_rts.blend) | 4.937 m | 6.668 m | 3.020 m | 5,879 | 4 |
| Heavy Tank | [tank_rts.blend](tank_rts.blend) | 5.107 m | 7.148 m | 3.598 m | 5,884 | 4 |

Lengths include the bumpers and fittings. Overall tank lengths include the forward gun. The tank dimensions are proposals for comparison at the same scale as the Rover and Rifleman. The figures count all wheels and crew at full detail, before shadows. Each vehicle uses one 1024 × 1024 atlas and one material.

## Preview

Run the [viewer](../../../game/scenes/studies/VehicleRtsStudy.tscn) from the repo root after building the C# project.

```powershell
dotnet build game/Stratezone.csproj
pwsh -NoProfile -File tools/godot.ps1 -Import
& .\tools\godot.ps1 -GodotArgs @('res://scenes/studies/VehicleRtsStudy.tscn','--resolution','1280x800')
```

Use **0** for the lineup, **1** for Rover, **2** for Medium and **3** for Heavy. **T** switches faction. **Space** pauses the in-place motion preview. Middle drag orbits, the wheel zooms and **Home** resets the current camera to 45°.

- The Rover has an open cage, a seated driver based on the shared infantry proportions, two strapped cases, and a sealed scanning radar with cooling fins and a cable. The roof gun in the sprite was previously replaced by radar to match the unarmed scout role. The four wheel nodes share one mesh. The scene batches them into a MultiMesh and steers the front pair.
- The Medium Tank has seven road wheels per side, sloped cheeks, an open rear rack and a remote weapon station. The Heavy has six larger road wheels per side, double skirts, a deeper turret, twin forward optical blocks and a wider gun.
- The proposed team treatment keeps the player paint olive and applies iron red to enemy hulls and armor panels. Tires, track links, bore interiors and most hardware stay dark. The driver changes uniform with the team. Both teams use the same mesh, texture and shader.

## Reusing the parts

Open the Blender source and press **F12** for the studio camera. Each file packs its texture. Export only the mesh objects as GLB with +Y up, the hierarchy, material names and both UV sets intact. Keep the barrel parented to the turret. Each [Godot import](../../../game/assets/models/studies/vehicles_rts/) binds an external ShaderMaterial with the matching atlas.

Use the [Rover](../../../game/scenes/studies/RoverRts.tscn), [Medium](../../../game/scenes/studies/MediumTankRts.tscn) or [Heavy](../../../game/scenes/studies/HeavyTankRts.tscn) study scene to retain the rigid-part controls. The [model script](../../../game/scripts/presentation/studies/VehicleRtsModel.cs) accepts `SetEnemy(bool)` and `SetPose(meters, yawRadians, steerRadians, recoil)`. Travel is absolute distance, yaw moves the radar or turret, and recoil runs from 0 to 1. Local +Z faces forward in Godot. There are no armatures.

To see tanks fire in a mission, open [TankShellStudy](../../../game/scenes/studies/TankShellStudy.tscn). It is First Landing with a Heavy Tank, a Medium Tank and targets. F2 resets it. [verify_tank_shells.gd](../../../tools/verify_tank_shells.gd) checks that each explosion matches who was hurt. Run it rendered, because the headless driver keeps no burst positions:

```powershell
pwsh -NoProfile -File tools/godot.ps1 -Check -Script res://../tools/verify_tank_shells.gd
```

UV carries atlas coordinates. In Godot, UV2 normally stores lamp intensity and faction paint coverage. On the tank belts, UV2.x is 2 plus normalized distance along the belt. UV2.y identifies the tread face and sides. On road wheels, UV2.x is the local Z offset from the axle minus 2, and UV2.y is the local Y offset. The shader uses those offsets for wheel rotation. Keep the belt length, road wheel radius and shoe count matched to the model. The GLB exporter flips the second UV coordinate.

## Scope of review

Local captures and checks are under `artifacts/vehicle-rts-review/`. Checks covered packed Blender files, sampled wheel and turret clearances, both factions, Rifleman scale, 45° views and a desktop scene with 30 moving sets of parts. This work leaves missions, collision radii, production rules and combat untouched. The viewer does not benchmark Steam Deck frame time or model suspension and terrain contact.
