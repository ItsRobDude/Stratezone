extends SceneTree
## Real tank shells in First Landing. The explosion has to match who was hurt.
## --capture records each shot under artifacts/tank-shells. Burst positions need a rendered run,
## because the headless driver keeps no instance data.

const OUT := "res://../artifacts/tank-shells/"
const DT := 1.0 / 60.0
const TARGET := Vector2(-120, 440)
const TOWER := Vector2(558, -77)  # The enemy's north Defense Tower.
var main
var world: Node2D
var camera: Camera2D
var bursts: Node3D
var capture := false
var rendered := DisplayServer.get_name() != "headless"
var errors := 0

func _initialize():
    call_deferred("run")

func check(condition: bool, message: String):
    if not condition:
        errors += 1
        push_error(message)

func fire() -> MultiMesh:
    return bursts.get_node("Fire").multimesh

func count() -> int:
    return fire().visible_instance_count

func start(at: Vector2):
    await process_frame
    main.LoadMission("mission_first_landing")
    await process_frame
    main.get_node("UiRoot").visible = false
    check(count() == 0, "Explosions survived a mission restart")
    camera.position = at
    camera.zoom = Vector2.ONE * 1.8
    main.ProcessSimulation(DT)

## Steps until the first shell lands. Returns the health everyone had just before.
func shell(units: Array) -> Array:
    for i in 900:
        var before := units.map(func(id): return main.Health(id))
        main.ProcessSimulation(DT)
        if count() > 0: return before
    check(false, "No shell landed")
    return []

func splash(tank_id: String, watched: bool):
    await start(TARGET if watched else TARGET + Vector2(560, 0))
    var tank: int = main.Spawn(tank_id, false, TARGET + Vector2(-150, 0))
    var radius: float = main.BlastRadius(tank)
    # One target, one soldier just inside the blast and one just outside it.
    var spots := [TARGET, TARGET + Vector2(0, (radius - 0.1) * 24), TARGET - Vector2(0, (radius + 0.1) * 24)]
    var squad := spots.map(func(at): return main.Spawn("unit_guardian", true, at))
    main.Attack(tank, squad[0])
    var before := await shell(squad)
    if before.is_empty(): return
    var hurt := range(3).map(func(i): return main.Health(squad[i]) < before[i])
    check(hurt == [true, true, false], "%s hurt %s" % [tank_id, hurt])
    check(count() == 1, "%d explosions for one shell" % count())
    if rendered:
        var spot := fire().get_instance_transform(0).origin
        var data := fire().get_instance_custom_data(0)
        check(Vector2(spot.x, spot.z).distance_to(TARGET / 24.0) < 0.35, "Exploded away from the target: %s" % spot)
        check(absf(data.b - radius) < 0.01 and data.a == 1.0, "Drawn at %.2f m, hurts at %.2f m" % [data.b, radius])
    print(tank_id, " on camera" if watched else " off camera", ": blast ", radius, " m, hurt ", hurt)
    if capture and watched: await film(tank_id.trim_prefix("unit_"), TARGET)

func wall():
    await start(TOWER)
    var tank: int = main.Spawn("unit_tank", false, TOWER - Vector2(150, 0))
    main.AttackBuilding(tank, main.EnemyBuilding("building_defense_tower"))
    await shell([])
    check(count() == 1, "No explosion on the tower")
    if rendered:
        var spot := fire().get_instance_transform(0).origin
        var data := fire().get_instance_custom_data(0)
        check(data.a == 0.0 and spot.x < TOWER.x / 24.0 and spot.y > 0.2, "The shell did not hit the near wall: %s" % spot)
        print("tower: burst on the near wall at ", spot)
    if capture: await film("tower", TOWER)

## An idle tank that a tower shoots at fires back without an order. Its shell has to hit the wall as well.
func fight_back():
    await start(TARGET)
    main.Build("building_power_plant", TARGET + Vector2(150, 0))
    var tower: int = main.Build("building_rocket_tower", TARGET)
    var tank: int = main.Spawn("unit_medium_tank", false, TARGET - Vector2(170, 0))
    await shell([])
    check(main.Health(tank) < main.MaxHealth(tank), "The tower did not shoot first")
    check(main.ShotAt(tank) == tower, "The tank did not shoot back at the tower")
    if rendered:
        var spot := fire().get_instance_transform(0).origin
        var data := fire().get_instance_custom_data(0)
        check(data.a == 0.0 and spot.x < TARGET.x / 24.0 - 0.3 and spot.y > 0.2, "Return fire did not hit the near wall: %s, %s" % [spot, data])
        print("return fire: burst on the near wall at ", spot)
    if capture: await film("return-fire", TARGET)

## The camera comes back to a tower in the very frame a shell hits it. It was never drawn before.
func seen_late():
    if not rendered: return
    var hit := 0
    for watched in [false, true]:
        await start(TARGET + Vector2(1500, 0))
        var tower: int = main.Build("building_rocket_tower", TARGET)
        main.AttackBuilding(main.Spawn("unit_medium_tank", false, TARGET - Vector2(170, 0)), tower)
        for i in 900:
            if watched and i == hit: camera.position = TARGET
            main.ProcessSimulation(DT)
            if count() > 0:
                hit = i
                break
    check(count() == 1 and camera.position == TARGET, "No shell landed in the frame the tower came into view")
    var spot := fire().get_instance_transform(0).origin
    var data := fire().get_instance_custom_data(0)
    check(data.a == 0.0 and spot.x < TARGET.x / 24.0 - 0.3 and spot.y > 0.2, "A tower coming into view was hit in the ground: %s, %s" % [spot, data])
    print("tower coming into view: burst at ", spot)

## The shell that brings a building down still hits its wall, not the bare ground behind it.
func last_shell():
    await start(TARGET)
    var tower: int = main.Build("building_rocket_tower", TARGET)
    main.ProcessSimulation(0.1)  # Two steps, so it is drawn before it falls.
    main.Damage(tower, main.BuildingHealth(tower) - 1)
    main.AttackBuilding(main.Spawn("unit_medium_tank", false, TARGET - Vector2(170, 0)), tower)
    await shell([])
    check(main.BuildingHealth(tower) == 0, "The tower should fall to the first shell")
    if not rendered: return
    var spot := fire().get_instance_transform(0).origin
    var data := fire().get_instance_custom_data(0)
    check(data.a == 0.0 and spot.x < TARGET.x / 24.0 - 0.3 and spot.y > 0.2, "The last shell hit the ground: %s, %s" % [spot, data])
    print("last shell: burst on the near wall at ", spot)

## A tank that dies in the step it fires still explains the hit, so nobody draws a second one.
func dying_shot():
    await start(TARGET)
    var tank: int = main.Spawn("unit_medium_tank", false, TARGET - Vector2(150, 0))
    var victim: int = main.Spawn("unit_guardian", true, TARGET)
    main.Attack(tank, victim)
    # It has to be on the map for a moment first, or there is nothing to remove when it dies.
    await shell([])
    var before := count()
    main.DiesFiring(tank)
    for i in 300:
        main.ProcessSimulation(DT)
        if main.Health(tank) == 0: break
    check(main.Health(tank) == 0 and main.Health(victim) > 0, "The tank should die and its target live")
    # One for the shell and one for the tank itself.
    check(count() == before + 2, "The last shell of a dying tank did not explode")
    for i in 12:
        check(not main.DrawsFlatHit(victim), "The last shell of a dying tank shows two hits")
        main.ProcessSimulation(DT)
    main.DiesFiring(0)

## Three Heavy Tanks into a squad in formation, the busiest a small fight gets.
func volley():
    await start(TARGET)
    var squad := range(9).map(func(i): return main.Spawn("unit_guardian", true, TARGET + Vector2(i % 3 - 1, i / 3 - 1) * 52))
    for i in 3: main.Attack(main.Spawn("unit_tank", false, TARGET + Vector2(-190, (i - 1) * 110)), squad[i * 4])
    await shell([])
    if capture: await film("volley", TARGET, 200)

func film(take: String, at: Vector2, frames := 84):
    for frame in frames:
        for view in ["gameplay", "close"]:
            camera.position = at
            camera.zoom = Vector2(1, sqrt(0.5)) * (1.0 if view == "gameplay" else 4.0)
            var layer = world.get_node("MissionUnits")
            layer.Align(camera)
            world.get_node("MissionTerrain").Align(layer)
            camera.force_update_scroll()
            for i in (8 if frame == 0 else 2): await RenderingServer.frame_post_draw
            var path := ProjectSettings.globalize_path(OUT + "%s-%s/" % [take, view])
            DirAccess.make_dir_recursive_absolute(path)
            check(root.get_texture().get_image().save_jpg(path + "%05d.jpg" % frame, 0.93) == OK, "Could not save " + path)
        camera.zoom = Vector2.ONE * 1.8
        main.ProcessSimulation(DT)

func run():
    capture = "--capture" in OS.get_cmdline_user_args()
    OS.set_environment("STRATEZONE_UI_SCALE", "0.85")
    root.size = Vector2i(1440, 900)
    main = load("res://scenes/studies/TankShellStudy.tscn").instantiate()
    root.add_child(main)
    main.set_process(false)
    camera = main.get_node("GreyboxCamera")
    world = main.get_node("WorldRoot")
    bursts = world.get_node("MissionUnits/UnitViewport/ShellBursts")
    for tank in ["unit_medium_tank", "unit_tank"]: await splash(tank, true)
    await splash("unit_tank", false)
    await wall()
    await fight_back()
    await seen_late()
    await last_shell()
    await dying_shot()
    await volley()
    main.queue_free()
    await process_frame
    if not errors: print("TANK_SHELLS_PASS")
    quit(1 if errors else 0)
