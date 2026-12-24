extends SceneTree
## Damage as the player sees it in First Landing: scorch marks, smoke, fire, explosions, rubble, wrecks and dust.
##   pwsh -NoProfile -File tools/godot.ps1 -Check -Headless -Script res://../tools/verify_damage.gd
## Without -Headless, "--capture" as a user argument saves pictures under artifacts/damage.

const OUT := "res://../artifacts/damage/"
const DT := 1.0 / 60.0
const SMOKE := 0
const FIRE := 1
const DUST := 2
const YARD := Vector2(-60, 330)
const BUILDINGS := ["colony_hub", "barracks", "power_plant", "extractor_refinery", "pylon", "defense_tower", "gun_tower", "rocket_tower"]
const VEHICLES := ["rover", "medium_tank", "tank"]
var main
var world: Node2D
var viewport: SubViewport
var puffs
var capture := false
var errors := 0

func _initialize():
    call_deferred("run")

func check(condition: bool, message: String):
    if not condition:
        errors += 1
        push_error(message)

func tick(seconds: float):
    for i in int(round(seconds / DT)): main.ProcessSimulation(DT)

func shoot(file: String, at: Vector2, zoom := 1.0):
    if not capture: return
    main.Look(at, zoom)
    for i in 3: await process_frame
    await RenderingServer.frame_post_draw
    root.get_texture().get_image().save_png(ProjectSettings.globalize_path(OUT + file + ".png"))

func models(prefix: String) -> Array:
    return viewport.get_children().filter(func(n): return str(n.name).begins_with(prefix) and n.visible)

func start(mission := "mission_first_landing"):
    await process_frame
    main.Open(mission)
    await process_frame
    check(models("Rubble_").is_empty() and models("Wreck_").is_empty(), "Rubble or a wreck survived a restart")
    for kind in 4: check(puffs.Count(kind) == 0, "Smoke, fire or dust survived a restart")

func gallery():
    await start()
    var ids := {}
    for i in BUILDINGS.size():
        ids[main.Build("building_" + BUILDINGS[i], false, Vector2(-420 + (i % 4) * 270, 200 + (i / 4) * 250))] = BUILDINGS[i]
    for i in VEHICLES.size():
        ids[main.Spawn("unit_" + VEHICLES[i], false, Vector2(-330 + i * 260, 330))] = VEHICLES[i]
    main.Look(YARD, 0.8)
    for health in [1.0, 0.7, 0.45, 0.2]:
        for id in ids: main.SetHealth(id, health)
        main.Look(YARD, 0.8)
        tick(3.5)
        print("health %d%%: smoke %d, fire %d" % [health * 100, puffs.Count(SMOKE), puffs.Count(FIRE)])
        await shoot("health_%d" % (health * 100), YARD, 0.8)
        await shoot("health_%d_close" % (health * 100), YARD + Vector2(-140, -60), 1.8)
    for id in ids: main.SetHealth(id, 0)
    for wait in [0.05, 0.1, 0.15, 0.3, 0.6, 1.5, 6, 12]:
        tick(wait)
        await shoot("gone_%05.2f" % wait, YARD, 0.8)
        if wait in [0.1, 0.3, 6, 12]: await shoot("gone_%05.2f_close" % wait, YARD + Vector2(-140, -60), 1.8)

## Both ways past the camera, so the dust shows on the grass and on the road.
func drive():
    await start()
    var spots := [Vector2(-500, 300), Vector2(-500, 390), Vector2(-500, 470)]
    var ids := []
    for i in 3: ids.append(main.Spawn("unit_" + VEHICLES[i], false, spots[i]))
    main.SetHealth(ids[1], 0.2)
    main.Look(YARD, 1.0)
    for i in 3: main.Move(ids[i], spots[i] + Vector2(900, 0))
    tick(4.5)
    print("driving: dust ", puffs.Count(DUST))
    check(puffs.Count(DUST) > 5, "Moving vehicles raise no dust")
    var at: Vector2 = main.Place(ids[1])
    await shoot("dust", at, 1.0)
    await shoot("dust_close", at, 1.8)

## A base under fire at normal zoom, to judge whether troops stay readable in the smoke.
func siege():
    await start()
    var base := Vector2(-330, 330)
    var share := {"barracks": 0.2, "power_plant": 0.4, "gun_tower": 0.2, "rocket_tower": 0.6, "defense_tower": 0.2}
    var spots := [Vector2(0, 0), Vector2(190, -40), Vector2(330, 90), Vector2(330, -80), Vector2(190, 120)]
    var ids := []
    for i in 5:
        var id: int = main.Build("building_" + share.keys()[i], false, base + spots[i])
        ids.append(id)
        main.SetHealth(id, share.values()[i])
    var men := []
    for i in 9: men.append(main.Spawn(["unit_rifleman", "unit_cadet", "unit_guardian"][i % 3], false, base + Vector2(60 + (i % 5) * 44, 60 - (i / 5) * 110)))
    main.SetHealth(main.Spawn("unit_medium_tank", false, base + Vector2(100, 190)), 0.2)
    main.Look(base + Vector2(150, 20), 1.0)
    tick(4)
    main.SelectUnitsInBox(Rect2(base.x + 40, base.y - 160, 130, 240))
    tick(0.1)
    await shoot("siege", base + Vector2(150, 20), 1.0)
    main.SetHealth(ids[4], 0)
    main.SetHealth(ids[0], 0)
    tick(0.45)
    await shoot("siege_falls", base + Vector2(150, 20), 1.0)
    tick(4)
    await shoot("siege_after", base + Vector2(150, 20), 1.0)

## What a fight leaves for the rest of the mission, with troops standing in it.
func battlefield():
    await start()
    main.Reveal(YARD, 900)
    var ids := []
    for spot in [["barracks", -250, 250], ["gun_tower", -90, 190], ["pylon", 30, 290], ["defense_tower", -90, 400]]:
        ids.append(main.Build("building_" + spot[0], true, Vector2(spot[1], spot[2])))
    main.Look(Vector2(-20, 330), 1.0)
    # Where each one drives before it is hit.
    for path in [["medium_tank", 330, 260, -90, 60], ["rover", 300, 420, -120, -30], ["medium_tank", 90, 420, -60, -90],
            ["tank", 480, 330, -100, -40], ["rover", -330, 420, 60, -70], ["medium_tank", 180, 180, -110, 30]]:
        var id: int = main.Spawn("unit_" + path[0], false, Vector2(path[1], path[2]))
        main.Move(id, Vector2(path[1] + path[3], path[2] + path[4]))
        ids.append(id)
    tick(1.4)
    for id in ids: main.SetHealth(id, 0)
    tick(20)
    for i in 7: main.Spawn(["unit_rifleman", "unit_cadet", "unit_guardian"][i % 3], false, Vector2(-190 + i * 62, 300 + (i % 3) * 46))
    main.Spawn("unit_medium_tank", false, Vector2(-20, 480))
    tick(2)
    await shoot("battlefield", Vector2(-20, 330), 1.0)

func bursts() -> int:
    return viewport.get_node("ShellBursts/Fire").multimesh.visible_instance_count

func quiet() -> bool:
    return bursts() == 0 and models("Rubble_").is_empty() and models("Wreck_").is_empty() and \
        range(4).all(func(kind): return puffs.Count(kind) == 0)

## What the enemy loses in the dark stays in the dark.
func fog():
    await start()
    var far := Vector2(900, 330)
    var hidden: int = main.Build("building_barracks", true, far)
    var rover: int = main.Spawn("unit_rover", true, far + Vector2(200, 0))
    for health in [0.2, 0.0]:
        for id in [hidden, rover]: main.SetHealth(id, health)
        main.Look(far, 0.8)
        tick(1)
        check(quiet(), "Damage in the black fog gave something away")
    # The same on ground the player knows, with the camera elsewhere. He finds it later.
    main.LoadMission("mission_first_landing")
    main.Reveal(far, 500)
    hidden = main.Build("building_barracks", true, far)
    rover = main.Spawn("unit_rover", true, far + Vector2(200, 0))
    main.Look(Vector2(-900, 0), 1.8)
    tick(0.1)
    main.SetHealth(hidden, 0)
    main.SetHealth(rover, 0)
    tick(1)
    main.Look(far, 0.8)
    tick(0.1)
    check(models("Rubble_").size() == 1 and models("Wreck_").size() == 1, "Nothing left of what went off camera")
    await shoot("found_later", far, 1.0)

## Repair takes the stages back.
func repair():
    await start()
    var tower: int = main.Build("building_defense_tower", false, YARD)
    main.Look(YARD, 1.0)
    tick(0.1)
    var walls: MeshInstance3D = viewport.get_node("Structure_%d_building_defense_tower" % tower).find_children("*", "MeshInstance3D", true, false)[0]
    for step in [[0.2, true, true, true], [0.4, true, true, false], [0.6, true, false, false], [1.0, false, false, false]]:
        main.SetHealth(tower, step[0])
        tick(5)
        var seen := [walls.material_overlay != null, puffs.Count(SMOKE) > 0, puffs.Count(FIRE) > 0]
        check(seen == step.slice(1), "At %d%% it shows scorch marks, smoke, fire: %s" % [step[0] * 100, seen])

## Rubble and wrecks are in nobody's way.
func in_the_way():
    await start()
    var tower: int = main.Build("building_defense_tower", false, YARD)
    var rover: int = main.Spawn("unit_rover", false, YARD + Vector2(200, 0))
    main.Look(YARD, 1.0)
    tick(0.1)
    main.SetHealth(tower, 0)
    # It goes down with the next frame.
    tick(DT)
    check(models("Rubble_").size() == 1, "A tower left no rubble")
    tick(2)
    check(models("Structure_%d" % tower).is_empty(), "The destroyed tower still stands")
    main.Build("building_defense_tower", false, YARD + Vector2(10, 0))
    tick(0.1)
    check(models("Rubble_").is_empty(), "The rubble sticks out of the new tower")
    main.SetHealth(rover, 0)
    tick(4)
    check(models("Wreck_").size() == 1, "A Rover left no wreck")
    main.Spawn("unit_cadet", false, beside_wreck(Vector3(3, 0, 0)))
    tick(3)
    check(models("Wreck_").size() == 1, "A Cadet beside the wreck made it go")
    main.Spawn("unit_cadet", false, beside_wreck(Vector3(0, 0, 2.2)))
    tick(2)
    check(models("Wreck_").is_empty(), "A Cadet disappears inside the wreck")

## Meters from the middle of the only wreck. It lies along Z.
func beside_wreck(offset: Vector3) -> Vector2:
    var wreck: Node3D = models("Wreck_")[0]
    var at := wreck.position + offset.rotated(Vector3.UP, wreck.rotation.y)
    return Vector2(at.x, at.z) * 24

## They stay for the whole mission, but only the newest 20.
func stays():
    await start()
    var tower: int = main.Build("building_defense_tower", false, YARD)
    var rover: int = main.Spawn("unit_rover", false, YARD + Vector2(200, 0))
    main.Look(YARD, 1.0)
    tick(0.1)
    main.SetHealth(tower, 0)
    tick(0.1)
    main.SetHealth(rover, 0)
    tick(20)
    check(puffs.Count(SMOKE) == 0 and puffs.Count(FIRE) == 0, "It still burns after 20 seconds")
    tick(100)
    check(models("Rubble_").size() == 1 and models("Wreck_").size() == 1, "The rubble or the wreck went by itself")
    main.Reveal(YARD, 900)
    main.Look(YARD, 0.55)
    var ids := []
    for i in 19:
        ids.append(main.Spawn("unit_" + VEHICLES[i % 3], false, YARD + Vector2(-640 + (i % 10) * 130, -110 + (i / 10) * 260)))
        tick(0.1)
        main.SetHealth(ids[-1], 0)
        tick(0.1)
    tick(4)
    var left := models("Rubble_").size() + models("Wreck_").size()
    check(left == 20, "%d wrecks and heaps of rubble lie around, not 20" % left)
    check(models("Rubble_").is_empty() and models("Wreck_%d" % rover).size() == 1, "The oldest is not the one that went")
    check(models("Wreck_%d" % ids[-1]).size() == 1, "The newest wreck is missing")
    # One tank dies on top of another, both off camera.
    main.LoadMission("mission_first_landing")
    main.Look(Vector2(-900, 0), 1.8)
    main.Reveal(Vector2(900, 330), 500)
    for i in 2:
        var tank: int = main.Spawn("unit_tank", true, Vector2(900 + i * 30, 330))
        tick(0.1)
        main.SetHealth(tank, 0)
        tick(4)
    check(models("Wreck_").size() == 1, "Two wrecks stick through each other")

## A wreck on a bridge goes down with it, and nothing burns over the hole.
func bridge():
    await start("mission_wells_at_the_ridge")
    var middle := Vector2(-466, 0)
    main.Reveal(middle, 500)
    main.Look(middle, 1.0)
    var rovers := [main.Spawn("unit_rover", false, middle), main.Spawn("unit_rover", false, middle + Vector2(0, 40))]
    tick(0.1)
    main.SetHealth(rovers[0], 0)
    tick(1)
    check(models("Wreck_").size() == 1, "No wreck on the bridge")
    await shoot("bridge", middle, 1.6)
    main.HurtBridge("bridge_central_isle_west", 9999)
    tick(0.1)
    check(not main.IsAlive(rovers[1]) and models("Wreck_").is_empty(), "A wreck hangs over the hole in the bridge")

func run():
    root.size = Vector2i(1600, 900)
    capture = "--capture" in OS.get_cmdline_user_args()
    DirAccess.make_dir_recursive_absolute(ProjectSettings.globalize_path(OUT))
    main = load("res://scenes/studies/HighGroundStudy.tscn").instantiate()
    root.add_child(main)
    world = main.get_node("WorldRoot")
    viewport = world.get_node("MissionUnits/UnitViewport")
    puffs = viewport.get_node("Puffs")
    await gallery()
    await drive()
    if capture:
        await siege()
        await battlefield()
    await fog()
    await repair()
    await in_the_way()
    await stays()
    await bridge()
    main.queue_free()
    await process_frame
    if not errors: print("DAMAGE_PASS")
    quit(1 if errors else 0)
