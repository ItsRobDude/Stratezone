extends SceneTree
## Bridges as the player uses them, in Wells at the Ridge: walking onto one, shooting it down and having it repaired.
##   pwsh -NoProfile -File tools/godot.ps1 -Check -Headless -Script res://../tools/verify_bridges.gd
## Without -Headless, "--capture" as a user argument saves pictures under artifacts/bridges.

const OUT := "res://../artifacts/bridges/"
const DT := 1.0 / 60.0
const WEST := "bridge_central_isle_west"
const MIDDLE := Vector2(-466, 0)
var main
var world: Node2D
var ground: SubViewport
var capture := false
var errors := 0

func _initialize():
    call_deferred("run")

func check(condition: bool, message: String):
    if not condition:
        errors += 1
        push_error(message)

func tick(seconds: float):
    for i in int(seconds / DT): main.ProcessSimulation(DT)

func shoot(file: String, at := MIDDLE, zoom := 1.6):
    main.Look(at, zoom)
    if not capture: return
    for i in 4:
        main.Look(at, zoom)
        await process_frame
    await RenderingServer.frame_post_draw
    root.get_texture().get_image().save_png(ProjectSettings.globalize_path(OUT + file + ".png"))

func select(id: int, unit: String):
    main.SelectSingleAt(world.get_node("SimUnit_%d_%s" % [id, unit]).position)

## A real right-click, so this also checks which key does what.
func right_click(at: Vector2, ctrl: bool):
    main.Look(at, 1.0)
    var click := InputEventMouseButton.new()
    click.button_index = MOUSE_BUTTON_RIGHT
    click.pressed = true
    click.ctrl_pressed = ctrl
    main.ClickAt(click, main.Drawn(at))

func bodies() -> int:
    return world.get_node("MissionUnits/UnitViewport").get_children().filter(func(n):
        return str(n.name).begins_with("Fallen_") and Vector2(n.position.x, n.position.z).distance_to(MIDDLE / 24) < 4).size()

func looks(whole: bool, when: String):
    check(ground.get_node("Whole_" + WEST).visible == whole and ground.get_node("Broken_" + WEST).visible != whole,
        "The bridge does not look %s %s" % ["whole" if whole else "broken", when])

func run():
    root.size = Vector2i(1600, 900)
    capture = "--capture" in OS.get_cmdline_user_args()
    DirAccess.make_dir_recursive_absolute(ProjectSettings.globalize_path(OUT))
    main = load("res://scenes/studies/HighGroundStudy.tscn").instantiate()
    root.add_child(main)
    await process_frame
    main.Open("mission_wells_at_the_ridge")
    await process_frame
    world = main.get_node("WorldRoot")
    if not world.has_node("MissionTerrain"):
        print("No 3D models here, so there are no bridge models to check")
        print("BRIDGES_PASS")
        quit(0)
        return
    ground = world.get_node("MissionTerrain/TerrainViewport")
    main.Reveal(MIDDLE, 700)
    tick(0.1)
    looks(true, "at the start")

    var crossing := []
    for man in [["unit_rifleman", Vector2(-640, -50)], ["unit_guardian", Vector2(-660, 40)], ["unit_rover", Vector2(-720, 0)], ["unit_medium_tank", Vector2(-800, 10)]]:
        crossing.append([main.Spawn(man[0], false, man[1]), man[0]])
    tick(0.1)
    main.Look(Vector2(-400, 0), 1.0)
    for man in crossing:
        select(man[0], man[1])
        main.CommandSelectedUnits(Vector2(-180, 60))
    tick(1.9)
    await shoot("crossing")
    tick(18)
    for man in crossing: check(main.Place(man[0]).x > -330, "%s did not cross" % man[1])

    var tank: int = main.Spawn("unit_medium_tank", false, Vector2(-720, -70))
    tick(0.1)
    main.Look(MIDDLE, 1.0)
    select(tank, "unit_medium_tank")
    # A plain click walks there. Ctrl makes it a target.
    right_click(MIDDLE, false)
    tick(8)
    check(main.BridgeHealth(WEST) >= 600, "A plain right-click shot at the bridge")
    check(main.Place(tank).distance_to(MIDDLE) < 30, "The tank did not drive onto the bridge, but to %s" % main.Place(tank))
    select(tank, "unit_medium_tank")
    right_click(Vector2(-740, -60), false)
    tick(8)
    check(main.Place(tank).x < -700, "The tank did not leave the bridge")

    # A body, his blood and three living units are on the bridge when it goes.
    var doomed: Array = [main.Spawn("unit_rifleman", false, Vector2(-430, 50)), main.Spawn("unit_rover", false, Vector2(-420, -20))]
    var victim: int = main.Spawn("unit_rifleman", false, Vector2(-500, 0))
    main.Look(MIDDLE, 1.6)
    tick(0.2)
    main.Kill(victim)
    tick(3)
    check(bodies() == 1, "Nobody lies on the bridge")
    await shoot("before")
    doomed.append(main.Spawn("unit_cadet", true, Vector2(-520, 50)))
    main.HurtBridge(WEST, main.BridgeHealth(WEST) - 1)
    looks(true, "with one point left")
    select(tank, "unit_medium_tank")
    right_click(MIDDLE + Vector2(0, 60), true)
    for i in 60 * 20:
        main.ProcessSimulation(DT)
        if main.BridgeHealth(WEST) <= 0: break
    check(main.BridgeHealth(WEST) <= 0, "Ctrl and right-click did not bring the bridge down")
    # It stands until the shell is there.
    looks(true, "while the last shell flies")
    tick(0.4)
    looks(false, "after it fell")
    for id in doomed: check(not main.IsAlive(id), "Somebody survived the fall of the bridge")
    check(main.IsAlive(tank), "The tank on the bank died with the bridge")
    check(bodies() == 0, "A body hangs over the water")
    tick(0.25)
    await shoot("falling")
    tick(12)
    await shoot("fallen")

    var grunt: int = main.Spawn("unit_grunt", false, Vector2(-640, 30))
    tick(0.1)
    select(grunt, "unit_grunt")
    right_click(MIDDLE, false)
    tick(15)
    check(main.BridgeHealth(WEST) > 100 and main.BridgeHealth(WEST) < 600, "The Grunt is not at work: %s" % main.BridgeHealth(WEST))
    looks(false, "during the repair")
    await shoot("repair")
    tick(25)
    check(main.BridgeHealth(WEST) >= 600, "The Grunt did not finish the repair")
    looks(true, "after the repair")
    print("BRIDGES_", "PASS" if errors == 0 else "FAIL")
    quit(0 if errors == 0 else 1)
