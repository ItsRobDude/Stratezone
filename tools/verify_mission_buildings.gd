extends SceneTree
## Opt-in with local LFS models. Run tools/godot.ps1 -Check -Script res://../tools/verify_mission_buildings.gd.
const Wall := preload("res://../tools/first_landing_wall.gd")
var main
var world: Node2D
var viewport: SubViewport
var failures := 0

func _initialize():
    call_deferred("run")

func check(condition: bool, message: String):
    if not condition:
        failures += 1
        push_error(message)

func tick(count := 1):
    for i in count: main.ProcessSimulation(0.05)

func visible_models(id: String) -> Array:
    return viewport.get_children().filter(func(n):
        return str(n.name).begins_with("Structure_") and str(n.name).ends_with("_building_" + id) and n.visible)

func place(id: String, position: Vector2, click_offset := Vector2.ZERO):
    var camera := main.get_node("GreyboxCamera") as Camera2D
    var previous := camera.position
    main.SelectSingleAt(world.get_node("SimUnit_2_unit_grunt").position)
    main.EnterPlacementMode("building_" + id)
    camera.force_update_scroll()
    camera.position += position + click_offset - main.get_global_mouse_position()
    camera.force_update_scroll()
    main.UpdatePlacementGhost()
    check(viewport.has_node("PlacementModel"), "Missing preview for " + id)
    if viewport.has_node("PlacementModel"):
        check(viewport.get_node("PlacementModel").position.distance_to(Vector3(position.x, 0, position.y)/24) < .01,
            "Preview did not align with the correct build site for " + id)
        check(world.get_node("PlacementGhost").position.distance_to(position) < .1, "Outline drift for " + id)
    camera.position = previous
    camera.force_update_scroll()
    main.TryPlaceSelectedBuilding(position + click_offset)
    tick(2)
    check(not viewport.has_node("PlacementModel"), "Preview survived placement of " + id)
    check(visible_models(id).any(func(n): return n.position.distance_to(Vector3(position.x, 0, position.y) / 24) < .001),
        "No correctly anchored " + id + " at " + str(position))

func verify_projection(camera: Camera2D, hub: Node2D):
    var layer := world.get_node("MissionUnits") as Sprite2D
    var model := viewport.get_node("Structure_1_building_colony_hub") as Node3D
    var terrain := world.get_node("MissionTerrain") as Sprite2D
    var ground := terrain.get_node("TerrainViewport") as SubViewport
    check(terrain.z_index < world.get_node("FogOfWarView").z_index, "Terrain leaked over the fog")
    var seam := ground.get_node("Bore_well_first_landing_start") as Node3D
    var marker := world.get_node("well_first_landing_start") as Node2D
    check(ground.get_node("scots_pine_tall").multimesh.instance_count > 0, "Missing meadow models")
    check(model.scale.is_equal_approx(Vector3.ONE), "Rescaled Hub")
    check(layer.z_index > world.get_node("FogOfWarView").z_index, "Fog can clip explored roofs")
    for zoom in [0.55, 1.0, 1.8]:
        camera.zoom = Vector2.ONE * zoom
        camera.position = Vector2(-214.5, -30.25)
        tick()
        await process_frame
        check(is_equal_approx(camera.zoom.y / camera.zoom.x, sin(PI / 4)), "Incorrect map projection")
        var bore_pixel := ground.get_camera_3d().unproject_position(seam.global_position)
        var bore_map := terrain.to_global(bore_pixel - Vector2(ground.size) * 0.5)
        check(bore_map.distance_to(marker.position) < 0.1, "Well drift at zoom " + str(zoom))
        for point in [Vector3.ZERO, Vector3(-4.195, 0, 3.05), Vector3(3.34, 0, -3.89), Vector3(0, 6.44, 0)]:
            var pixel := viewport.get_camera_3d().unproject_position(model.to_global(point))
            var position := layer.to_global(pixel - Vector2(viewport.size) * .5)
            var expected := hub.position + Vector2(point.x, point.z - point.y) * 24
            check(position.distance_to(expected) < .1, "Ground or roof projection drift at zoom " + str(zoom))

func verify_power_loss():
    main.LoadMission("mission_first_landing")
    main.get_node("GreyboxCamera").position = Vector2(305, 14)
    # The enemy leaves the central well alone for the first 75 seconds.
    tick(1510)
    var scout := world.get_node("SimUnit_4_unit_rover") as Node2D
    var wall := viewport.get_node("WallBeam_0") as Node3D
    check(Wall.drop(main, scout), "The forward Pylon was already gone")
    check(scout.position.x < 540, "The Rover crossed the enemy wall")
    tick(4)
    check(not wall.visible, "Lost power but the tower link remained visible")
    main.get_node("GreyboxCamera").position = Vector2(653, 46)
    tick()
    main.SelectSingleAt(scout.position)
    main.CommandSelectedUnits(Vector2(740, 190))
    tick(50)
    var machines := visible_models("extractor_refinery")
    check(machines.size() == 1, "Scout did not reveal the central Extractor")
    if machines.is_empty(): return
    var mesh: MeshInstance3D = machines[0].find_children("*", "MeshInstance3D", true, false)[0]
    for surface in mesh.mesh.get_surface_count():
        if mesh.mesh.surface_get_material(surface).resource_name != "FieldLight": continue
        check(not mesh.get_active_material(surface).emission_enabled, "Extractor ring stayed lit without power")
        for i in 900:
            tick()
            if wall.visible: break
        check(wall.visible, "The enemy never rebuilt its Pylon")
        check(mesh.get_active_material(surface).emission_enabled, "Extractor stayed dark after the power came back")
        return
    check(false, "Extractor has no illuminated surface")

func run():
    root.size = Vector2i(1280, 800)
    main = load("res://scenes/main/Main.tscn").instantiate()
    root.add_child(main)
    main.set_process(false)
    main.LoadMission("mission_first_landing")
    world = main.get_node("WorldRoot")
    viewport = world.get_node("MissionUnits/UnitViewport")
    var camera := main.get_node("GreyboxCamera") as Camera2D
    var hub := world.get_node("Building_1_building_colony_hub") as Node2D
    var sprite := hub.find_children("*", "Sprite2D", false, false)[0] as Sprite2D
    check(not sprite.visible and visible_models("colony_hub").size() == 1, "Missing Hub, double image or leaked enemy")
    check(not viewport.has_node("Structure_6_building_colony_hub"), "Unexplored Hub instantiated")
    await verify_projection(camera, hub)
    main.SelectSingleAt(hub.position + Vector2(0, -145))
    check(main.IsSelectedBuilding("building_colony_hub"), "Roof cannot select the Hub")
    check(not hub.ContainsInteractionPoint(hub.position + Vector2(0, 130), 0), "Ramp intercepted ground click")
    check(not hub.ContainsInteractionPoint(hub.position + Vector2(98, -174), 0), "Empty sky selects the Hub")
    main.ToggleMapEditor()
    tick()
    check(not world.get_node("MissionTerrain").visible, "Editor kept tilted terrain")
    check(sprite.visible and is_equal_approx(camera.zoom.y, camera.zoom.x), "Editor needs top-down sprites")
    main.ToggleMapEditor()
    tick()
    # Leaving the editor recreates the mission from its working copy.
    hub = world.get_node("Building_1_building_colony_hub")
    sprite = hub.find_children("*", "Sprite2D", false, false)[0]
    check(not sprite.visible and visible_models("colony_hub").size() == 1, "Editor did not restore the Hub")
    camera.position = Vector2(2400, 1800)
    tick()
    check(visible_models("colony_hub").is_empty(), "Offscreen Hub still visible")
    for upgrade in ["gun_tower", "rocket_tower"]:
        main.LoadMission("mission_first_landing")
        tick()
        place("power_plant", Vector2(-113, -172))
        # The old target now clips the northern rock spur.
        var point := Vector2(-8, -108)
        place("defense_tower", point)
        main.SelectSingleAt(point)
        main.HandleUpgradeHotkey(KEY_G if upgrade == "gun_tower" else KEY_T)
        tick(2)
        check(visible_models(upgrade).size() == 1, "Failed in-place upgrade to " + upgrade)
        check(not visible_models("defense_tower").any(func(n): return n.position.is_equal_approx(Vector3(-8, 0, -108) / 24)),
            "Old tower remained after upgrade")
        if upgrade == "gun_tower": place("barracks", Vector2(-114, -20))
    main.LoadMission("mission_first_landing")
    place("power_plant", Vector2(-507, -178))
    place("pylon", Vector2(-430, -6))
    main.SelectSingleAt(Vector2(-430, -142))
    check(main.IsSelectedBuilding("building_pylon"), "Cannot pick the Pylon mast")
    place("extractor_refinery", Vector2(-350, 170), Vector2(58, 20))
    check(not world.get_node("well_first_landing_start").visible, "Claimed well marker shows through Extractor")
    main.SelectSingleAt(Vector2(-350, 150))
    check(main.IsSelectedBuilding("building_extractor_refinery"), "Cannot select Extractor at the bore")
    var machine = visible_models("extractor_refinery")[0]
    var view = world.get_node(str(machine.name).replace("Structure_", "Building_"))
    var readout: Label = view.find_children("*", "Label", false, false)[0]
    var before := readout.text
    tick(12)
    check(readout.visible and before != readout.text, "Selected Extractor did not report the changing well reserve")
    main.LoadMission("mission_wells_at_the_ridge")
    tick()
    check(world.has_node("MissionTerrain/TerrainViewport/Land"), "The Ridge does not show its own land")
    check(visible_models("colony_hub").is_empty() and visible_models("rocket_tower").is_empty(), "Stale base on mission change")
    place("colony_hub", Vector2(-1100, 0))
    place("power_plant", Vector2(-815, 75))
    place("pylon", Vector2(-911, 233))
    place("extractor_refinery", Vector2(-900, 400), Vector2(-47, -25))
    main.LoadMission("mission_first_landing")
    tick(1510)
    camera.position = Vector2.ZERO
    tick()
    var scout := world.get_node("SimUnit_4_unit_rover") as Node2D
    check(Wall.drop(main, scout), "The enemy wall stayed up")
    camera.position = scout.position
    tick()
    main.SelectSingleAt(scout.position)
    main.CommandSelectedUnits(Vector2(1469, 0))
    camera.position = Vector2(1434, 0)
    tick(260)
    var enemy := viewport.get_node("Structure_6_building_colony_hub") as Node3D
    check(enemy.visible, "Scouting did not reveal the enemy Hub")
    # The wall and the Extractor stay dark until the enemy rebuilds the Pylon.
    for i in 900:
        if viewport.get_node("WallBeam_0").visible: break
        tick()
    var found_red := false
    for mesh in enemy.find_children("*", "MeshInstance3D", true, false):
        for index in mesh.mesh.get_surface_count():
            if mesh.mesh.surface_get_material(index).resource_name == "SZ_Hub_Team":
                var team = mesh.get_active_material(index)
                found_red = team.albedo_color.r > team.albedo_color.b
    check(found_red, "Enemy Hub did not receive the red team material")
    for id in ["pylon", "extractor_refinery"]:
        var lit := false
        for model in visible_models(id):
            for mesh in model.find_children("*", "MeshInstance3D", true, false):
                for index in mesh.mesh.get_surface_count():
                    if mesh.mesh.surface_get_material(index).resource_name == "FieldLight":
                        var light = mesh.get_active_material(index)
                        lit = light.emission_enabled and light.emission.r > light.emission.b
        check(lit, "Missing illuminated enemy " + id)
    check(viewport.get_node("WallBeam_0").visible, "Tower link hidden")
    verify_power_loss()
    main.queue_free()
    await process_frame
    if not failures: print("MISSION_BUILDINGS_PASS")
    quit(1 if failures else 0)
