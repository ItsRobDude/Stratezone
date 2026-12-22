extends SceneTree
## Chains power across First Landing and raises a wall, using the real placement path.
## --capture saves what the player sees at each step under artifacts/power-links.

const Wall := preload("res://../tools/first_landing_wall.gd")
const OUT := "res://../artifacts/power-links/"
const PLANT := Vector2(-135, 25)
const CHAIN := [Vector2(48, -10), Vector2(400, 30)]
const TOWERS := [Vector2(20, -110), Vector2(95, 110)]
const BEHIND_WALL := Vector2(640, -10)
var main
var world: Node2D
var viewport: SubViewport
var camera: Camera2D
var capture := false
var errors := 0

func _initialize():
    call_deferred("run")

func check(condition: bool, message: String):
    if not condition:
        errors += 1
        push_error(message)

func shown(prefix: String) -> Array:
    return viewport.get_children().filter(func(n): return str(n.name).begins_with(prefix) and n.visible)

func look(at: Vector2, zoom := 1.0):
    camera.position = at
    camera.zoom = Vector2(1, sqrt(0.5)) * zoom
    camera.force_update_scroll()
    main.ProcessSimulation(0.01)

# Select the Grunt and hold the building under the cursor.
func aim(id: String, at: Vector2):
    look(Vector2(-100, 0))
    main.SelectSingleAt(world.get_node("SimUnit_2_unit_grunt").position)
    main.EnterPlacementMode("building_" + id)
    camera.position += at - main.get_global_mouse_position()
    camera.force_update_scroll()
    main.UpdatePlacementGhost()
    check(world.get_node("PlacementGhost").position.distance_to(at) < 0.1, "The %s preview is not at %s" % [id, at])

func build(id: String, at: Vector2):
    aim(id, at)
    look(at)
    main.TryPlaceSelectedBuilding(at)
    for i in 3: main.ProcessSimulation(0.05)
    check(shown("Structure_").any(func(n): return str(n.name).ends_with(id) and n.position.distance_to(Vector3(at.x, 0, at.y) / 24) < 0.01),
        "Could not build %s at %s" % [id, at])

# What the player reads beside a red preview. Empty when the building can go there.
func reason() -> String:
    return str(world.get_node("PlacementGhost")._refusal)

func shot(take: String, at: Vector2, zoom := 1.0):
    if not capture: return
    look(at, zoom)
    var layer = world.get_node("MissionUnits")
    layer.Align(camera)
    world.get_node("FirstLandingTerrain").Align(layer)
    world.get_node("PlacementGhost").queue_redraw()
    for i in 6: await RenderingServer.frame_post_draw
    var path := ProjectSettings.globalize_path(OUT)
    DirAccess.make_dir_recursive_absolute(path)
    check(root.get_texture().get_image().save_png(path + take + ".png") == OK, "Could not save " + take)
func run():
    capture = "--capture" in OS.get_cmdline_user_args()
    root.size = Vector2i(1280, 800)
    main = load("res://scenes/main/Main.tscn").instantiate()
    root.add_child(main)
    main.set_process(false)
    main.LoadMission("mission_first_landing")
    camera = main.get_node("GreyboxCamera")
    world = main.get_node("WorldRoot")
    viewport = world.get_node("MissionUnits/UnitViewport")
    camera.zoom = Vector2(1, sqrt(0.5))
    main.ProcessSimulation(0.05)
    await process_frame
    check(shown("PowerCable_").is_empty(), "Drew the hidden enemy power chain")
    await shot("start", Vector2(-300, -60))

    # A Power Plant has to stay near the Hub. The shot shows the refusal and the ground that is allowed.
    var far := Vector2(200, 60)
    aim("power_plant", far)
    check("Colony Hub" in reason(), "No reason beside a Power Plant far from the Hub: " + reason())
    main.TryPlaceSelectedBuilding(far)
    for i in 3: main.ProcessSimulation(0.05)
    await shot("plant-too-far", Vector2(-120, -60), 0.75)
    look(far)
    check(shown("Structure_").all(func(n): return not str(n.name).ends_with("power_plant")), "Built a Power Plant far from the Hub")
    # The enemy Hub is out there, but the preview says the same as anywhere else that far out.
    aim("power_plant", far)
    var elsewhere := reason()
    aim("power_plant", Vector2(1644, 140))
    check(reason() == elsewhere, "The preview gave away an unscouted building: " + reason())
    aim("power_plant", PLANT)
    check(reason().is_empty(), "A legal site gave a reason: " + reason())
    await shot("plant-allowed", Vector2(-120, -60), 0.75)
    build("power_plant", PLANT)
    aim("pylon", CHAIN[0])
    await shot("first-pylon", Vector2(60, 0))
    build("pylon", CHAIN[0])
    check(shown("PowerCable_").size() == 1, "The Power Plant and first Pylon are not linked")
    aim("pylon", CHAIN[1])
    await shot("next-pylon", Vector2(230, 20))
    aim("pylon", Vector2(400, 330))
    check("No power" in reason(), "Wrong reason for a Pylon out of reach: " + reason())
    await shot("out-of-reach", Vector2(300, 20))
    await shot("out-of-reach-edge", Vector2(60, 20))
    build("pylon", CHAIN[1])
    check(shown("PowerCable_").size() == 2, "The second Pylon did not join the chain")
    # The central well is within reach now, but nobody has seen it. Only what is there stops him, and that stays unnamed.
    aim("pylon", Vector2(838, 30))
    check("Scout" in reason(), "The preview named something unscouted: " + reason())
    look(CHAIN[1] + Vector2(900, 0))
    check(shown("PowerCable_").size() == 2, "A link vanished with its Pylon off screen")

    # The second Pylon can see the choke, so the enemy's own wall may already be drawn.
    var walls := shown("WallBeam_").size()
    build("defense_tower", TOWERS[0])
    check(shown("WallBeam_").size() == walls, "One tower raised a wall")
    aim("defense_tower", TOWERS[1])
    await shot("second-tower", Vector2(60, 0))
    build("defense_tower", TOWERS[1])
    check(shown("WallBeam_").size() == walls + 1, "Two towers in reach did not raise a wall")
    look(CHAIN[0])
    main.SelectSingleAt(CHAIN[0])
    await shot("built", Vector2(180, 0))
    await shot("built-far", Vector2(400, 0), 0.55)

    # Power reaches past the enemy wall and the Rover can see over it, but nobody can walk there to build.
    var rover := world.get_node("SimUnit_4_unit_rover") as Node2D
    Wall._order(main, camera, rover, Wall.WAITING)
    for i in 400:
        if rover.position.distance_to(Wall.WAITING) < 20: break
        main.ProcessSimulation(0.05)
    aim("pylon", BEHIND_WALL)
    check("can't get there" in reason(), "Wrong reason for a Pylon behind the enemy wall: " + reason())
    await shot("behind-the-wall", Vector2(560, 0))
    main.TryPlaceSelectedBuilding(BEHIND_WALL)
    for i in 3: main.ProcessSimulation(0.05)
    look(BEHIND_WALL)
    check(shown("Structure_").all(func(n): return n.position.distance_to(Vector3(BEHIND_WALL.x, 0, BEHIND_WALL.y) / 24) > 0.01), "Built a Pylon behind the enemy wall")
    check(Wall.drop(main, rover), "Could not drop the enemy wall")
    aim("pylon", BEHIND_WALL)
    check(reason().is_empty(), "The wall is down, but the Pylon is still refused: " + reason())
    main.queue_free()
    await process_frame
    if not errors: print("POWER_LINKS_PASS")
    quit(1 if errors else 0)
