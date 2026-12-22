extends SceneTree
## First Landing orders only. Pass --capture to record the raid and placement at 60 fps.
const STRIDE := {"commander": 2.4816, "grunt": 2.4024}
const PISTOL := Vector3(0.150345, 0.158318, -0.252189)
const OUT := "res://../artifacts/commander-grunt-actions/"
const DT := 1.0 / 60.0
var main
var world: Node2D
var camera: Camera2D
var viewport: SubViewport
var capture := false
var errors := 0

func _initialize():
    call_deferred("run")

func check(condition: bool, message: String):
    if not condition:
        errors += 1
        push_error(message)

## Standing and kneeling clips do the same job, so "KneelAim_x" counts as "Aim_x".
func act(player: AnimationPlayer) -> String:
    return str(player.assigned_animation).trim_prefix("Kneel")

func ticks(count: int):
    for i in count: main.ProcessSimulation(0.05)

func place(building: String, at: Vector2):
    main.SelectSingleAt(world.get_node("SimUnit_2_unit_grunt").position)
    main.EnterPlacementMode("building_" + building)
    main.TryPlaceSelectedBuilding(at)

func move(unit: Node2D, to: Vector2):
    main.SelectSingleAt(unit.position)
    main.CommandSelectedUnits(to)

func actor(unit: Node2D) -> Node3D:
    return viewport.get_node_or_null(str(unit.name).replace("SimUnit_", "Model_")) as Node3D

func player(unit: Node2D) -> AnimationPlayer:
    return actor(unit).find_children("*", "AnimationPlayer", true, false)[0] as AnimationPlayer

func lit(unit: Node2D, effect: String) -> bool:
    var mesh := actor(unit).get_node_or_null(effect) as MeshInstance3D
    return mesh != null and mesh.visible

func record(take: String, unit: Node2D, frame: int):
    if unit:
        camera.position = unit.position + Vector2(12, -25)
        var zoom := 12.0 if take != "build" else 10.5
        camera.zoom = Vector2(zoom, zoom * sqrt(0.5))
        var layer = world.get_node("MissionUnits")
        var terrain = world.get_node("FirstLandingTerrain")
        layer.Align(camera)
        terrain.Align(layer)
        # Profile each unit with matched terrain and unit cameras.
        if take != "build":
            var focus := actor(unit).position + (Vector3(0, 1, -0.38) if take == "grunt" else Vector3(0.25, 1.04, -.11))
            var eyes := [viewport.get_camera_3d(), terrain.get_node("TerrainViewport").get_camera_3d()]
            for eye in eyes:
                eye.position = focus + (Vector3(100, 100, 20) if take == "grunt" else Vector3(96, 84, 31))
                eye.look_at(focus)
        for label in world.find_children("*", "Label", true, false): label.visible = false
    elif frame % 4 == 0: main.UpdateHud()
    camera.force_update_scroll()
    for i in (6 if frame == 0 else 1): await RenderingServer.frame_post_draw
    var path := ProjectSettings.globalize_path(OUT + take + "/%04d.jpg" % frame)
    check(root.get_texture().get_image().save_jpg(path, 0.98) == OK, "Could not save " + path)

func run():
    capture = "--capture" in OS.get_cmdline_user_args()
    OS.set_environment("STRATEZONE_UI_SCALE", "0.85")
    root.size = Vector2i(1440, 900)
    main = load("res://scenes/main/Main.tscn").instantiate()
    root.add_child(main)
    main.set_process(false)
    camera = main.get_node("GreyboxCamera")
    world = main.get_node("WorldRoot")
    viewport = world.get_node("MissionUnits/UnitViewport")
    for take in (["gameplay", "commander", "grunt", "build"] if capture else ["gameplay", "build"]):
        if capture: DirAccess.make_dir_recursive_absolute(ProjectSettings.globalize_path(OUT + take))
        if take != "gameplay":
            main.LoadMission("mission_first_landing")
            await process_frame
        camera.position = Vector2(-375, -28)
        camera.zoom = Vector2.ONE * 1.8
        main.get_node("UiRoot").visible = take == "gameplay"
        ticks(6)
        if take == "build": await construction()
        else: await raid(take)
    main.queue_free()
    await process_frame
    if not errors: print("COMMANDER_GRUNT_PASS")
    quit(1 if errors else 0)

func construction():
    var grunt := world.get_node("SimUnit_2_unit_grunt") as Node2D
    place("power_plant", Vector2(-507, -178))
    ticks(3)
    main.CancelPlacementMode()
    move(grunt, Vector2(-590, -6))
    ticks(110)
    move(grunt, Vector2(-476, -6))
    main.SelectSingleAt(Vector2(-41, 277))
    var work := 0
    var sparks := 0
    for f in 184:
        if f == 88: place("pylon", Vector2(-430, -6))
        if f == 91:
            main.CancelPlacementMode()
            main.SelectSingleAt(Vector2(-41, 277))
        main.ProcessSimulation(DT)
        var clip := player(grunt).assigned_animation
        if clip == "Work_grunt":
            check(f >= 88, "Worked without a placement")
            work += 1
        if lit(grunt, "Welder"): sparks += 1
        if capture: await record("build", grunt, f)
    print("Build work frames ", work, " sparks ", sparks)
    check(work in [60, 61] and sparks > 35, "Expected one placement gesture")
    check(player(grunt).assigned_animation == "Ready_grunt" and not lit(grunt, "Welder"), "Stale build")
    place("pylon", Vector2(-430, -6))
    ticks(7)
    check(player(grunt).assigned_animation == "Ready_grunt", "Rejected placement triggered work")

func raid(take: String):
    # Let the first raid damage the Hub while the other defenders are out of range.
    var grunt := world.get_node("SimUnit_2_unit_grunt") as Node2D
    var officer := world.get_node("SimUnit_5_unit_commander") as Node2D
    var guardian := world.get_node("SimUnit_3_unit_guardian") as Node2D
    move(guardian, Vector2(-650, 220))
    ticks(2)
    move(world.get_node("SimUnit_4_unit_rover"), Vector2(-732, 155))
    ticks(2)
    move(grunt, Vector2(-218, 242))
    ticks(2)
    move(officer, Vector2(-474, 123))
    ticks(2)
    ticks(3100)
    # The starting Riflemen guard the wall, so the first attacker is a trained unit. Find him at the landing.
    var enemy: Node2D
    for node in world.get_children():
        if (str(node.name).match("SimUnit_*_unit_cadet") or str(node.name).match("SimUnit_*_unit_rifleman")) and node.position.x < 0:
            enemy = node
    check(enemy != null, "No raider reached the landing")
    var units := {"commander": officer, "grunt": grunt}
    var phases := {"commander": 0.0, "grunt": 0.0}
    var cycles := {"commander": 0, "grunt": 0}
    var clips := {}
    var positions := {}
    var players := {}
    for role in units:
        var unit: Node2D = units[role]
        var rig := actor(unit).find_children("*", "Skeleton3D", true, false)[0] as Skeleton3D
        check(rig.get_bone_count() == 25 and rig.find_bone("weapon") >= 0, "Unexpected skeleton")
        players[role] = player(unit)
        clips[role] = act(players[role])
        positions[role] = unit.position
        check(clips[role] == "Ready_" + role, "Expected ready " + role)
        check(players[role].get_animation("Run_" + role).loop_mode == Animation.LOOP_LINEAR, "Run must loop")
    var tool := actor(grunt).find_children("*", "Skeleton3D", true, false)[0] as Skeleton3D
    var skeleton := actor(officer).find_children("*", "Skeleton3D", true, false)[0] as Skeleton3D
    var forearm := skeleton.find_bone("mixamorig_LeftForeArm")
    var last_arm := Quaternion.IDENTITY
    var max_turn := 0.0
    var shots := []
    var flashes := false
    var height := 0.0
    var kick := 0.0
    var aim := 0
    var raises := 0
    var raised := 0
    var work := 0
    var sparks := 0
    var welder := 0
    # A rifle kills the Commander in four hits. The Guardian covers him while he takes two shots and falls back.
    move(guardian, enemy.position)
    ticks(24)
    move(grunt, Vector2(-300, -140))
    ticks(2)
    move(officer, enemy.position)
    main.SelectSingleAt(Vector2(-41, 277))
    for f in 363:
        camera.position = Vector2(-270, -46)
        camera.zoom = Vector2.ONE * 1.8
        main.ProcessSimulation(DT)
        var previous: String = clips.commander
        for role in units:
            var unit: Node2D = units[role]
            var motion: AnimationPlayer = players[role]
            var clip := act(motion)
            var meters := unit.position.distance_to(positions[role]) / 24.0
            if clip == "Run_" + role:
                var phase := motion.current_animation_position / motion.current_animation_length
                if clips[role] == clip:
                    var expected: float = meters / STRIDE[role]
                    check(absf(wrapf(phase - phases[role] - expected, -0.5, 0.5)) < 0.001, "Gait drift " + role)
                    if phase < phases[role]: cycles[role] += 1
                phases[role] = phase
            if clip == "Work_grunt":
                work += 1
                check(meters < .001, "Welder active on approach")
            positions[role] = unit.position
            if clips[role] != clip: print(f, " ", clip, " at ", unit.position)
            clips[role] = clip
        if clips.commander == "Run_commander":
            # A reversed elbow can snap the forearm even with a smooth wrist path.
            var arm := skeleton.get_bone_global_pose(forearm).basis.get_rotation_quaternion()
            if previous == "Run_commander":
                max_turn = maxf(max_turn, rad_to_deg(last_arm.angle_to(arm)))
            last_arm = arm
        if clips.commander == "Raise_commander":
            if not raises: raised = f
            raises += 1
        if clips.commander == "Aim_commander": aim += 1
        if lit(officer, "InfantryShot"):
            # He may set off after a moving target while the shot is still fading.
            check(clips.commander == "Fire_commander" or (not shots.is_empty() and f - shots[-1] < 14), "Flash outside shot")
            var tip := skeleton.get_bone_global_pose(skeleton.find_bone("weapon")) * PISTOL
            if not flashes:
                print("Pistol ", f, " launch ", tip)
                check(tip.distance_to(Vector3(-.113, 1.8044, 1.0965)) < .004, "Pistol launch pose")
                if not shots.is_empty(): check(previous in ["Aim_commander", "DownAim_commander"], "Did not recover between shots")
                height = tip.y
                shots.append(f)
                var z := actor(officer).basis.z
                var bearing := (enemy.position - officer.position).normalized()
                check(bearing.dot(Vector2(z.x, z.z)) > .999, "Wrong pistol bearing")
            kick = maxf(kick, tip.y - height)
        flashes = lit(officer, "InfantryShot")
        check(not actor(grunt).has_node("InfantryShot"), "Grunt must stay noncombatant")
        if lit(grunt, "Welder"):
            var mesh := actor(grunt).get_node("Welder") as MeshInstance3D
            if not welder: welder = mesh.get_instance_id()
            check(mesh.get_instance_id() == welder and clips.grunt == "Work_grunt", "Stale or reallocated effect")
            var tip := tool.global_transform * (tool.get_bone_global_pose(tool.find_bone("weapon")) *
                Vector3(.100549, .149543, -.449471))
            check(mesh.get_aabb().grow(.005).has_point(tip), "Welder left nozzle")
            sparks += 1
        if capture: await record(take, units.get(take), f)
        if f == 288:
            move(officer, Vector2(-460, 108))
            main.SelectSingleAt(Vector2(-41, 277))
    print("Cycles ", cycles, " raise ", raises, " shots ", shots, " recoil ", kick, " aim ", aim,
        " repair ", work, " sparks ", sparks)
    print("Commander peak forearm turn per running frame at 60 Hz ", max_turn)
    check(max_turn > 1.0 and max_turn < 30.0, "Commander free arm frozen or flipping during run")
    check(cycles.commander >= 4 and cycles.grunt >= 4, "Expected sustained runs")
    check(raises > 0 and aim > 15 and shots.size() == 2, "Expected raise, fire and aim")
    check(absf(kick - .088) < .007, "Missing wrist recoil")
    # The first shot waits for the raise. The second lands one cooldown after the raise began.
    if shots.size() == 2: check(shots[1] - raised == 60, "Changed pistol cadence")
    check(work > 150 and sparks > 130, "Expected sustained repair")
    if take != "gameplay":
        viewport.get_camera_3d().rotation = Vector3(-PI / 4, 0, 0)
        world.get_node("FirstLandingTerrain/TerrainViewport").get_camera_3d().rotation = Vector3(-PI / 4, 0, 0)
    move(grunt, Vector2(-210, 215))
    ticks(9)
    for role in units: check(players[role].assigned_animation == "Run_" + role, "Could not break " + role)
    check(not lit(grunt, "Welder") and not lit(officer, "InfantryShot"), "Lingering effects after move")
    ticks(85)
    for role in units: check(act(players[role]) == "Ready_" + role, "No return to idle " + role)
