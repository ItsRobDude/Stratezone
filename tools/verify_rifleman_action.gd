extends SceneTree
## Live First Landing regression. Requires imported RTS assets. See art/units/infantry_rts/README.md.
## --capture also records the same sequence at mission zoom and at a closer review zoom.

const OUT := "res://../artifacts/rifleman-shoulder-fit/"
const TIP := Vector3(-0.172314, -0.086071, -0.678726)
# Same contact in weapon and Spine2 bone space. Measure the imported pose during play.
const PAD := Vector3(-0.100087, 0.052747, 0.220208)
const STRAP := Vector3(-0.095408, 0.181288, 0.207652)
const TOWER := Vector2(558, 137)
const Wall := preload("res://../tools/first_landing_wall.gd")
const DT := 1.0 / 60.0
var main
var world: Node2D
var camera: Camera2D
var viewport: SubViewport
var soldier: Node2D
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
    ticks(3)
    main.CancelPlacementMode()

func move(unit: Node2D, to: Vector2):
    main.SelectSingleAt(unit.position)
    main.CommandSelectedUnits(to)

func train():
    camera.position = Vector2(-300, -25)
    camera.zoom = Vector2.ONE * 1.8
    ticks(6)
    place("power_plant", Vector2(-507, -178))
    place("pylon", Vector2(-430, -6))
    place("barracks", Vector2(-616, 1))
    # Scout the tower, then clear the sightline. Leave the mission roster and movement rules intact.
    move(world.get_node("SimUnit_4_unit_rover"), Vector2(438, 122))
    ticks(80)
    camera.position = Vector2(100, -25)
    ticks(1)
    var positions := {
        "5_unit_commander": Vector2(-402, -36), "3_unit_guardian": Vector2(-46, -82),
        "4_unit_rover": Vector2(398, -140), "2_unit_grunt": Vector2(-123, -147)
    }
    for id in positions:
        move(world.get_node("SimUnit_" + id), positions[id])
        ticks(2)
    camera.position = Vector2(-300, -25)
    ticks(1)
    main.SelectSingleAt(Vector2(-616, 1))
    main.HandleProductionHotkey(KEY_R)
    ticks(90)
    soldier = null
    for unit in world.get_children():
        if str(unit.name).match("SimUnit_*_unit_rifleman") and unit.position.x < 0:
            soldier = unit
    check(soldier != null, "No trained Rifleman at the Hub")
    if soldier:
        move(soldier, Vector2(1, 71))
        ticks(110)

func record_frame(take: String, frame: int):
    if take != "gameplay":
        var zoom := 12.4 if take == "detail" else 5.0
        camera.position = soldier.position + Vector2(17, -24) if take == "detail" else Vector2(1447, 135)
        camera.zoom = Vector2(zoom, zoom * sqrt(0.5))
        var layer = world.get_node("MissionUnits")
        layer.Align(camera)
        world.get_node("FirstLandingTerrain").Align(layer)
    elif frame % 4 == 0:
        main.UpdateHud()
    camera.force_update_scroll()
    for i in (8 if frame == 0 else 1): await RenderingServer.frame_post_draw
    var image := root.get_texture().get_image()
    var path := OUT + take + "/%04d.jpg" % frame
    check(image.save_jpg(ProjectSettings.globalize_path(path), 0.98) == OK, "Could not save " + path)

func cross_body_angle(rig: Skeleton3D, joint: String) -> float:
    var left := rig.get_bone_global_pose(rig.find_bone("mixamorig_Left" + joint))
    var right := rig.get_bone_global_pose(rig.find_bone("mixamorig_Right" + joint))
    var across := left.origin - right.origin
    return rad_to_deg(atan2(across.z, across.x))

func exercise(detail: bool):
    train()
    if not soldier: return
    var actor := viewport.get_node_or_null(str(soldier.name).replace("SimUnit_", "Model_")) as Node3D
    check(actor != null, "Trained Rifleman has no imported model")
    if not actor: return
    var player := actor.find_children("*", "AnimationPlayer", true, false)[0] as AnimationPlayer
    var rig := actor.find_children("*", "Skeleton3D", true, false)[0] as Skeleton3D
    var weapon := rig.find_bone("weapon")
    check(act(player) == "Ready_rifleman", "Rifleman did not settle after moving")
    check(rig.get_bone_count() == 25 and weapon >= 0, "Unexpected Rifleman skeleton")
    if weapon < 0: return
    var stride := player.get_animation("Run_rifleman")
    check(stride.loop_mode == Animation.LOOP_LINEAR, "Run did not import as a loop")
    main.get_node("UiRoot").visible = not detail
    move(soldier, TOWER)
    if detail: main.SelectSingleAt(Vector2(-41, 277))
    var prev := soldier.position
    var phase := 0.0
    var running := false
    var raised := 0
    var launches: Array[int] = []
    var was_lit := false
    var recoil := 0.0
    var rise_per_shot: Array[float] = []
    var launch_height := 0.0
    var sinking: Array[int] = []  # Shots fired on the way down to his knee.
    var shoulder := rig.find_bone("mixamorig_RightArm")
    var hip := rig.find_bone("mixamorig_Hips")
    var plate := rig.find_bone("mixamorig_Spine2")
    var tip_start := Vector3.ZERO
    var shoulder_start := 0.0
    var hip_start := 0.0
    var max_slip := 0.0
    var first_impulse := -1
    var shoulder_delay := -1
    var hip_delay := -1
    var hold_frames := 0
    var last_tip := Vector3.ZERO
    var hold_travel := 0.0
    var previous_clip := ""
    var steps := 0
    var effect_id := 0
    for f in 398:
        camera.position = Vector2(278, 85)
        camera.zoom = Vector2.ONE * 1.8
        main.ProcessSimulation(DT)
        var clip := act(player)
        var distance := prev.distance_to(soldier.position)
        if clip == "Run_rifleman":
            var current := player.current_animation_position / stride.length
            if running:
                var expected := distance / (24.0 * 2.64)
                check(absf(wrapf(current - phase - expected, -0.5, 0.5)) < 0.001, "Gait drift at %d" % f)
                if current < phase: steps += 1
            phase = current
        running = clip == "Run_rifleman"
        prev = soldier.position
        if clip == "Raise_rifleman": raised += 1
        var effect := actor.get_node_or_null("RifleShot") as MeshInstance3D
        var lit := effect != null and effect.visible
        var gun := rig.get_bone_global_pose(weapon)
        var tip := gun * TIP
        var upper_arm := rig.get_bone_global_pose(shoulder).origin
        var pelvis := rig.get_bone_global_pose(hip).origin
        if clip == "Aim_rifleman" or clip == "Fire_rifleman":
            var contact := rig.get_bone_global_pose(plate) * STRAP
            max_slip = maxf(max_slip, (gun * PAD).distance_to(contact))
        if clip == "Aim_rifleman":
            hold_frames += 1
            if previous_clip == clip: hold_travel += last_tip.distance_to(tip)
        if lit:
            check(clip == "Fire_rifleman", "Shot without firing animation")
            if not was_lit:
                launches.append(f)
                rise_per_shot.append(0.0)
                launch_height = tip.y
                if previous_clip == "DownAim_rifleman": sinking.append(rise_per_shot.size() - 1)
                if launches.size() == 1:
                    tip_start = tip
                    shoulder_start = upper_arm.z
                    hip_start = pelvis.z
                    var hips := cross_body_angle(rig, "UpLeg")
                    var shoulders := cross_body_angle(rig, "Shoulder")
                    check(hips > 15 and hips < shoulders and shoulders < 35, "Lost staggered firing stance")
                    check(absf((gun * PAD).x - upper_arm.x) < 0.05, "Butt missed the right shoulder")
                    check(tip.distance_to(Vector3(-0.248, 1.646, 1.1812)) < 0.003, "Incorrect muzzle position")
                else:
                    check(previous_clip in ["Aim_rifleman", "DownAim_rifleman"], "Lost shouldered aim between shots")
                    check(tip.distance_to(last_tip) < 0.003, "Muzzle snapped out of the breathing pose")
                var aim := (TOWER - soldier.position).normalized()
                check(aim.dot(Vector2(actor.basis.z.x, actor.basis.z.z)) > 0.999, "Missed target bearing")
                if effect_id == 0: effect_id = effect.get_instance_id()
                check(effect_id == effect.get_instance_id(), "Recreated effect instead of reusing it")
            recoil = maxf(recoil, tip.y - launch_height)
            rise_per_shot[-1] = maxf(rise_per_shot[-1], tip.y - launch_height)
        if launches.size() == 1:
            var elapsed := f - launches[0]
            if first_impulse < 0 and tip.y > tip_start.y + 0.02: first_impulse = elapsed
            if shoulder_delay < 0 and upper_arm.z < shoulder_start - 0.018: shoulder_delay = elapsed
            if hip_delay < 0 and pelvis.z < hip_start - 0.008: hip_delay = elapsed
        was_lit = lit
        last_tip = tip
        previous_clip = clip
        if capture:
            if not detail: await record_frame("gameplay", f)
            elif f >= 152: await record_frame("detail", f - 152)
    print("Rifleman cycles=", steps, " raise_frames=", raised, " shots=", launches, " rise_m=", recoil)
    check(steps >= 5 and raised in range(6, 9), "Expected a sustained run followed by a single raise")
    print("Max pad drift (m) ", max_slip)
    check(max_slip < 0.003, "Stock moved off the shoulder during breathing or recoil")
    # Pivoting about the shoulder gives about 53 mm of peak rise at the muzzle.
    check(launches.size() == 4, "Expected four separate shots")
    check(sinking.size() <= 1, "He keeps going down: %s" % [sinking])
    for i in rise_per_shot.size():
        var rise := rise_per_shot[i]
        check(i in sinking or (rise > 0.047 and rise < 0.059), "Recoil left the retargeted motion range: %f" % rise)
    print("Impulse frames ", [first_impulse, shoulder_delay, hip_delay], " aim frames ", hold_frames,
        " breathing travel (m) ", hold_travel)
    check(first_impulse > 0 and first_impulse < shoulder_delay and shoulder_delay < hip_delay,
        "Expected delayed shoulder and hip response")
    check(hold_frames > 20 and hold_travel > 0.005, "Aiming froze between shots")
    if launches.size() == 4:
        check(launches[2] - launches[1] == 48 and launches[3] - launches[2] == 48, "Shot cadence drift")
    move(soldier, Vector2(93, 65))
    ticks(8)
    check(player.assigned_animation == "Run_rifleman", "Move failed to break aim")
    ticks(70)
    check(player.assigned_animation == "Ready_rifleman", "Failed to resume idle")
    check(not actor.has_node("RifleShot") or not actor.get_node("RifleShot").visible, "Shot lingered")
    check(absf(rig.get_bone_global_pose(rig.find_bone("mixamorig_Hips")).origin.y - 1.1192) < .005,
        "Idle kept the lowered shooting stance")
    ticks(40)
    check(player.assigned_animation == "KneelReady_rifleman", "Did not go down after two seconds")

func watch_defenders(shooters: Dictionary):
    for id in [14, 15, 16]:
        var model := viewport.get_node_or_null("Model_%d_unit_rifleman" % id) as Node3D
        if model and model.has_node("RifleShot") and model.get_node("RifleShot").visible:
            check(model.visible, "Effect survived hiding the shooter")
            shooters[id] = true

func enemy_fire():
    var rover := world.get_node("SimUnit_4_unit_rover") as Node2D
    camera.zoom = Vector2.ONE * 1.8
    check(Wall.open(main, rover), "The enemy wall stayed up")
    camera.position = rover.position
    ticks(1)
    # One defender has left to scout by the time the wall opens, so watch the whole drive.
    var shooters := {}
    move(rover, Vector2(1403, 180))
    for i in 600:
        if rover.position.x > 1300: break
        camera.position = rover.position
        main.ProcessSimulation(DT)
        watch_defenders(shooters)
    camera.position = Vector2(1447, 135)
    main.SelectSingleAt(Vector2(-256, 272))
    for i in 390:
        camera.zoom = Vector2.ONE * 1.8
        main.ProcessSimulation(DT)
        if capture and i >= 174: await record_frame("defenders", i - 174)
        watch_defenders(shooters)
    print("Enemy Riflemen firing at scout ", shooters.keys())
    check(shooters.size() >= 2, "Expected two defending Riflemen to fire on the Rover")
    if capture: check(FileAccess.file_exists(OUT + "defenders/0215.jpg"), "Recording ended early")
    camera.position = Vector2(-560, -140)
    ticks(1)
    for id in shooters:
        var model := viewport.get_node("Model_%d_unit_rifleman" % id) as Node3D
        check(not model.visible and not model.get_node("RifleShot").visible, "Culled shot lingered")

func run():
    capture = "--capture" in OS.get_cmdline_user_args()
    if capture:
        for take in ["gameplay", "detail", "defenders"]:
            DirAccess.make_dir_recursive_absolute(ProjectSettings.globalize_path(OUT + take))
    OS.set_environment("STRATEZONE_UI_SCALE", "0.85")
    root.size = Vector2i(1440, 900)
    main = load("res://scenes/main/Main.tscn").instantiate()
    root.add_child(main)
    main.set_process(false)
    camera = main.get_node("GreyboxCamera")
    world = main.get_node("WorldRoot")
    viewport = world.get_node("MissionUnits/UnitViewport")
    await exercise(false)
    if capture:
        main.LoadMission("mission_first_landing")
        await process_frame
        await exercise(true)
    main.LoadMission("mission_first_landing")
    await process_frame
    await enemy_fire()
    main.queue_free()
    await process_frame
    if not errors: print("RIFLEMAN_ACTION_PASS")
    quit(1 if errors else 0)
