extends SceneTree
## Hills as the player uses them, in Wells at the Ridge: clicking on them, walking up them and seeing them through the fog.
##   pwsh -NoProfile -File tools/godot.ps1 -Check -Headless -Script res://../tools/verify_high_ground.gd
## Without -Headless, "--capture" as a user argument saves pictures under artifacts/high-ground.

const OUT := "res://../artifacts/high-ground/"
const DT := 1.0 / 60.0
const CLIFFTOP := Vector2(-300, -1130)
const CLIFF := Vector2(100, -930)
const HIGH_SITE := Vector2(-560, -1240)
const ROAD_START := Vector2(-930, -650)
var main
var world: Node2D
var capture := false
var errors := 0

func _initialize():
    call_deferred("run")

func check(condition: bool, message: String):
    if not condition:
        errors += 1
        push_error(message)

func shoot(at: Vector2, zoom: float, file: String):
    main.Look(at, zoom) # Nobody can click on a man who is off the screen.
    if not capture: return
    for i in 4:
        main.Look(at, zoom)
        await process_frame
    await RenderingServer.frame_post_draw
    root.get_texture().get_image().save_png(ProjectSettings.globalize_path(OUT + file + ".png"))

func view(id: int, unit: String) -> Node2D:
    return world.get_node("SimUnit_%d_%s" % [id, unit])

## The spot under the pointer is the spot that is drawn there, unless a cliff stands in front of it.
func pointer():
    var hidden := 0
    var seen := 0
    for x in range(-1580, 1790, 37):
        for y in range(-1390, 1090, 41):
            var at := Vector2(x, y)
            var under: Vector2 = main.UnderPointer(main.Drawn(at))
            if under.distance_to(at) < 1.5:
                seen += 1
                continue
            hidden += 1
            check(main.Drawn(under).distance_to(main.Drawn(at)) < 1.5, "The pointer over %s hits %s, which is drawn elsewhere" % [at, under])
    print("Pointer: %d spots found, %d behind something" % [seen, hidden])
    check(hidden < seen * 0.01, "Too many spots cannot be clicked")

## Select him where he is drawn, click a spot on the clifftop, and he walks the road up to exactly that spot.
func walk_up():
    var id: int = main.Spawn("unit_rifleman", false, ROAD_START)
    main.Look(ROAD_START, 1.0)
    main.ProcessSimulation(0.1)
    var man := view(id, "unit_rifleman")
    main.SelectSingleAt(man.position)
    check(main.Height(CLIFFTOP) > 4.9, "The clifftop is not high")
    main.CommandSelectedUnits(main.Drawn(CLIFFTOP))
    var highest_step := 0.0
    var previous: float = main.Height(main.Place(id))
    for i in 60 * 120:
        main.ProcessSimulation(DT)
        var at: Vector2 = main.Place(id)
        var height: float = main.Height(at)
        highest_step = maxf(highest_step, absf(height - previous))
        previous = height
        if i == 60 * 6: await shoot(at, 1.4, "on-the-road")
        if at.distance_to(CLIFFTOP) < 12: break
    var arrived: Vector2 = main.Place(id)
    check(arrived.distance_to(CLIFFTOP) < 12, "He stopped at %s instead of the clifftop" % arrived)
    check(man.position.distance_to(main.Drawn(arrived)) < 8, "He is drawn at %s, not on the ground at %s" % [man.position, main.Drawn(arrived)])
    check(highest_step < 0.1, "He jumped %.2f m up in one frame" % highest_step)
    await shoot(arrived, 1.4, "clifftop")
    # He can be picked up there again, by a click and by a box, and sent back down.
    main.SelectSingleAt(man.position)
    main.CommandSelectedUnits(main.Drawn(ROAD_START))
    for i in 60: main.ProcessSimulation(DT)
    check(main.Place(id).distance_to(arrived) > 20, "A click on him on the clifftop does not select him")
    main.SelectSingleAt(Vector2(0, 1000))
    var before: Vector2 = main.Place(id)
    main.SelectUnitsInBox(Rect2(man.position - Vector2(30, 40), Vector2(60, 60)))
    main.CommandSelectedUnits(main.Drawn(CLIFFTOP))
    for i in 60: main.ProcessSimulation(DT)
    check(main.Place(id).distance_to(CLIFFTOP) < before.distance_to(CLIFFTOP) - 20, "A box around him on the clifftop does not select him")

## A Colony Hub goes where the pointer is on high ground, and not onto a slope.
func buildings():
    check(main.PlacementAnswer("building_colony_hub", CLIFF) == "sim.placement.too_steep", "A cliff answers: " + main.PlacementAnswer("building_colony_hub", CLIFF))
    main.Reveal(HIGH_SITE, 400)
    var grunt: int = main.Spawn("unit_grunt", false, HIGH_SITE + Vector2(260, 0))
    main.ProcessSimulation(0.1)
    main.Look(HIGH_SITE, 1.0)
    main.SelectSingleAt(view(grunt, "unit_grunt").position)
    main.EnterPlacementMode("building_colony_hub")
    main.TryPlaceSelectedBuilding(main.UnderPointer(main.Drawn(HIGH_SITE)))
    for i in 30: main.ProcessSimulation(DT)
    var at: Vector2 = main.BuildingPlace("building_colony_hub")
    check(at.distance_to(HIGH_SITE) < 14, "The Hub went to %s instead of %s: %s" % [at, HIGH_SITE, main.PlacementAnswer("building_colony_hub", HIGH_SITE)])
    for child in world.get_children():
        if str(child.name).begins_with("Building_") and str(child.name).ends_with("colony_hub") and child.position.distance_to(main.Drawn(at)) < 1: return
    check(false, "The Hub is not drawn on the clifftop")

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
    main.ProcessSimulation(DT)
    if main.HasHills():
        pointer()
        await walk_up()
        buildings()
        await shoot(HIGH_SITE, 1.0, "hub-on-the-cliff")
        await shoot(Vector2(-1100, -950), 0.6, "fog-at-the-road")
    else:
        print("No 3D models here, so the map is flat")
    main.Open("mission_first_landing")
    main.ProcessSimulation(DT)
    check(not main.HasHills(), "First Landing is not flat any more")
    print("HIGH_GROUND_", "PASS" if errors == 0 else "FAIL")
    quit(0 if errors == 0 else 1)
