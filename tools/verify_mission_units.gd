extends SceneTree
## Requires the imported RTS GLBs. Run through tools/godot.ps1 -Check -Script res://../tools/verify_mission_units.gd.
## This opt-in art check is separate from the LFS-free simulation and input regressions.

const Wall := preload("res://../tools/first_landing_wall.gd")
var failures := 0

func _initialize():
    call_deferred("run")

func check(condition: bool, message: String):
    if not condition:
        failures += 1
        push_error(message)

func presented_units(world: Node, expected: int):
    var layer: Sprite2D = world.get_node("MissionUnits")
    var viewport: SubViewport = layer.get_node("UnitViewport")
    var camera := viewport.get_camera_3d()
    var count := 0
    for unit in world.get_children():
        if not str(unit.name).begins_with("SimUnit_"): continue
        var model := viewport.get_node_or_null(str(unit.name).replace("SimUnit_", "Model_")) as Node3D
        if not unit.visible:
            check(not model or not model.visible, "Hidden unit rendered: %s" % unit.name)
            continue
        check(model != null and model.visible, "Missing model: %s" % unit.name)
        if not model: continue
        count += 1
        for child in unit.get_children():
            check(not (child is Sprite2D and child.visible), "Duplicate unit sprite: %s" % unit.name)
        var anchor := model.position
        anchor.y = 0
        var pixel := camera.unproject_position(anchor)
        var canvas := layer.to_global(pixel - Vector2(viewport.size) * 0.5)
        check(canvas.distance_to(unit.position) < 0.1, "Projection drift: %s" % unit.name)
    check(count == expected, "Expected %d visible units, saw %d" % [expected, count])
    for model in viewport.get_children():
        if str(model.name).begins_with("Model_"):
            check(world.has_node(str(model.name).replace("Model_", "SimUnit_")), "Stale model: %s" % model.name)

func run():
    root.size = Vector2i(1280, 800)
    var main = load("res://scenes/main/Main.tscn").instantiate()
    root.add_child(main)
    main.set_process(false)
    main.LoadMission("mission_first_landing")
    var world := main.get_node("WorldRoot") as Node2D
    var camera := main.get_node("GreyboxCamera") as Camera2D
    var layer := world.get_node("MissionUnits") as Sprite2D
    var viewport := layer.get_node("UnitViewport") as SubViewport
    var guardian := world.get_node("SimUnit_3_unit_guardian") as Node2D
    for zoom in [0.55, 1.0, 1.8]:
        camera.zoom = Vector2.ONE * zoom
        camera.position = Vector2(-147.5, 9.25)
        main.ProcessSimulation(0.016)
        await process_frame
        presented_units(world, 4)
    check(not viewport.has_node("Model_14_unit_rifleman"), "Unexplored enemy was instantiated")
    var start := guardian.position
    main.SelectSingleAt(start + Vector2.UP * 26)
    main.CommandSelectedUnits(start + Vector2(-140, 110))
    for i in 20: main.ProcessSimulation(0.016)
    check(guardian.position.distance_to(start) > 5, "Clicking the Guardian torso did not issue a move")
    var ring := guardian.get_node_or_null("GroundOrders") as Node2D
    check(ring != null and ring.visible and ring.z_index + guardian.z_index < layer.z_index, "Orders obscure the model")
    presented_units(world, 4)
    camera.position = Vector2(2500, 2500)
    main.ProcessSimulation(0.01)
    presented_units(world, 0)
    camera.position = Vector2(-150, 0)
    main.ToggleMapEditor()
    main.ProcessSimulation(0.01)
    check(not layer.visible, "F5 editor still has 3D units")
    check(guardian.get_children().any(func(n): return n is Sprite2D and n.visible), "Editor lost the unit sprite")
    main.ToggleMapEditor()
    main.ProcessSimulation(0.01)
    check(layer.visible, "3D pass did not resume")
    presented_units(world, 4)
    main.LoadMission("mission_wells_at_the_ridge")
    main.ProcessSimulation(0.05)
    presented_units(world, 5)
    main.LoadMission("mission_first_landing")
    main.ProcessSimulation(0.05)
    presented_units(world, 4)
    # Scout the enemy Hub. The Rover is exposed to the defenders here.
    var rover := world.get_node("SimUnit_4_unit_rover") as Node2D
    check(Wall.drop(main, rover), "The enemy wall stayed up")
    camera.zoom = Vector2.ONE * 1.8
    camera.position = rover.position
    main.ProcessSimulation(0.05)
    main.SelectSingleAt(rover.position)
    main.CommandSelectedUnits(Vector2(1519, 100))
    camera.position = Vector2(1484, 172)
    for i in 260: main.ProcessSimulation(0.05)
    var defender := viewport.get_node_or_null("Model_15_unit_rifleman") as Node3D
    check(defender != null and defender.visible, "Scouting did not reveal a defender")
    # Guard positions affect time to kill. Check cleanup on the first frame after death.
    for i in 240:
        main.ProcessSimulation(0.05)
        if rover.is_queued_for_deletion(): break
    await process_frame
    check(not world.has_node("SimUnit_4_unit_rover"), "Scout did not encounter the defenders")
    check(not viewport.has_node("Model_4_unit_rover"), "Destroyed Rover model lingered")
    main.queue_free()
    await process_frame
    var lineup = load("res://scenes/studies/MissionUnitLineup.tscn").instantiate()
    root.add_child(lineup)
    await process_frame
    await process_frame
    presented_units(lineup, 16)
    if DisplayServer.get_name() != "headless":
        await RenderingServer.frame_post_draw
        for model in lineup.get_node("MissionUnits/UnitViewport").get_children():
            if not str(model.name).begins_with("Model_"): continue
            var mesh = model.find_children("*", "MeshInstance3D", true, false).filter(func(n): return n.visible)[0]
            var tint = mesh.get_instance_shader_parameter("team_color")
            var enemy := int(str(model.name).split("_")[1]) > 8
            check(tint is Color and (tint.r > tint.b) == enemy, "Wrong team: %s" % model.name)
    for side in [-1, 1, 0]:
        lineup.Frame(side)
        # process_frame fires before nodes update. Wait for the new pose to reach the viewport.
        await process_frame
        if DisplayServer.get_name() != "headless": await RenderingServer.frame_post_draw
        presented_units(lineup, 16 if side == 0 else 8)
    lineup.queue_free()
    await process_frame
    if not failures: print("MISSION_UNIT_MODELS_PASS")
    quit(1 if failures else 0)
