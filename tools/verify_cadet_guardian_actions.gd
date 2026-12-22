extends SceneTree
## First Landing, unmodified roster. Train a Cadet and send him and the starting Guardian to the tower.
## --capture saves a gameplay and two inspection takes under artifacts/cadet-guardian-action-review.
const OUT := "res://../artifacts/cadet-guardian-action-review/"
const TOWER := Vector2(558, 137)
const DT := 1.0 / 60.0
const LAUNCH := {
    "cadet": Vector3(-0.09446, 1.770385, 0.96915),
    "guardian": Vector3(-0.482385, 1.251205, 1.035746)
}
const STRIDE := {"cadet": 2.508, "guardian": 2.3232}
const TIP := {
    "cadet": Vector3(0.047732, 0.067909, -0.387998),
    "guardian": Vector3(-0.461944, 0.440768, -0.668589)
}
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
    ticks(3)
    main.CancelPlacementMode()

func move(unit: Node2D, to: Vector2):
    main.SelectSingleAt(unit.position)
    main.CommandSelectedUnits(to)

func prepare(guardian_detail: bool):
    camera.position = Vector2(-300, -25)
    camera.zoom = Vector2.ONE * 1.8
    ticks(6)
    place("power_plant", Vector2(-507, -178))
    place("pylon", Vector2(-430, -6))
    place("barracks", Vector2(-616, 1))
    # Use the north approach for the featured unit so the near leg stays visible.
    var guardian_start := Vector2(29, 52 if guardian_detail else 258)
    move(world.get_node("SimUnit_4_unit_rover"), Vector2(438, 122))  # Scout the tower.
    ticks(80)
    camera.position = Vector2(100, -25)
    ticks(1)
    for order in [["5_unit_commander", Vector2(-402, -36)], ["4_unit_rover", Vector2(398, -140)],
                  ["2_unit_grunt", Vector2(-123, -147)], ["3_unit_guardian", guardian_start]]:
        move(world.get_node("SimUnit_" + order[0]), order[1])
        ticks(2)
    camera.position = Vector2(-300, -25)
    ticks(1)
    main.SelectSingleAt(Vector2(-616, 1))
    main.HandleProductionHotkey(KEY_C)
    ticks(90)
    var cadet: Node2D
    var guardian := world.get_node("SimUnit_3_unit_guardian") as Node2D
    for unit in world.get_children():
        if str(unit.name).match("SimUnit_*_unit_cadet") and unit.position.x < 0:
            cadet = unit
    check(cadet != null, "Expected a trained Cadet")
    if not cadet: return {}
    move(cadet, Vector2(1, 231 if guardian_detail else 61))
    ticks(130)
    camera.position = Vector2(278, 85)
    ticks(1)
    return {"cadet": cadet, "guardian": guardian}

func record(take: String, unit: Node2D, frame: int):
    if unit:
        camera.position = unit.position + Vector2(12, -25)
        camera.zoom = Vector2(10.5, 10.5 * sqrt(0.5))
        var layer = world.get_node("MissionUnits")
        layer.Align(camera)
        world.get_node("FirstLandingTerrain").Align(layer)
    elif frame % 4 == 0: main.UpdateHud()
    camera.force_update_scroll()
    for i in (6 if frame == 0 else 1): await RenderingServer.frame_post_draw
    var path := ProjectSettings.globalize_path(OUT + take + "/%04d.jpg" % frame)
    check(root.get_texture().get_image().save_jpg(path, 0.98) == OK, "Could not save " + path)

func exercise(take: String):
    var units: Dictionary = prepare(take == "guardian")
    if units.is_empty(): return
    var actors := {}
    var players := {}
    var rigs := {}
    var positions := {}
    var last_clip := {}
    var phases := {"cadet":0.0, "guardian":0.0}
    var last_tip := {}
    var was_lit := {"cadet":false, "guardian":false}
    var shots := {"cadet":[], "guardian":[]}
    var steps := {"cadet":0, "guardian":0}
    var raises := {"cadet":0, "guardian":0}
    var holds := {"cadet":0, "guardian":0}
    var travel := {"cadet":0.0, "guardian":0.0}
    var effects := {}
    var launch := {}
    var sinking := {}  # Fired on the way down to his knee, so his gun sinks as it recoils.
    var peaks := {"cadet":0.0, "guardian":0.0}
    main.get_node("UiRoot").visible = take == "gameplay"
    for role in units:
        var unit: Node2D = units[role]
        var actor := viewport.get_node_or_null(str(unit.name).replace("SimUnit_", "Model_")) as Node3D
        check(actor != null, "Missing " + role)
        if not actor: return
        actors[role] = actor
        var player := actor.find_children("*","AnimationPlayer",true,false)[0] as AnimationPlayer
        var rig := actor.find_children("*","Skeleton3D",true,false)[0] as Skeleton3D
        players[role] = player
        rigs[role] = rig
        check(rig.get_bone_count() == 25 and rig.find_bone("weapon") >= 0, "Unexpected skeleton")
        check(act(player) == "Ready_" + role, "Expected ready " + role)
        check(player.get_animation("Run_" + role).loop_mode == Animation.LOOP_LINEAR, "Run must loop")
        positions[role] = unit.position
        last_clip[role] = ""
        print(role," starts ", unit.position)
        move(unit, TOWER)
    if take != "gameplay": main.SelectSingleAt(Vector2(-41, 277))
    for f in 462:
        camera.position = Vector2(278, 85)
        camera.zoom = Vector2.ONE * 1.8
        main.ProcessSimulation(DT)
        for role in units:
            var unit: Node2D = units[role]
            var actor: Node3D = actors[role]
            var player: AnimationPlayer = players[role]
            var rig: Skeleton3D = rigs[role]
            var clip := act(player)
            if clip == "Run_" + role:
                var phase := player.current_animation_position / player.current_animation_length
                if last_clip[role] == clip:
                    var meters := unit.position.distance_to(positions[role]) / 24.0
                    var expected: float = meters / STRIDE[role]
                    check(absf(wrapf(phase - phases[role] - expected, -0.5, 0.5)) < 0.001, "Gait drift " + role)
                    if phase < phases[role]: steps[role] += 1
                phases[role] = phase
            positions[role] = unit.position
            var tip: Vector3 = rig.get_bone_global_pose(rig.find_bone("weapon")) * TIP[role]
            if clip == "Raise_" + role: raises[role] += 1
            if clip == "Aim_" + role:
                holds[role] += 1
                if last_clip[role] == clip: travel[role] += tip.distance_to(last_tip[role])
            var effect := actor.get_node_or_null("InfantryShot") as MeshInstance3D
            var lit := effect != null and effect.visible
            if lit:
                check(clip == "Fire_" + role, "Flash outside shot")
                if not was_lit[role]:
                    shots[role].append(f)
                    if not effects.has(role):
                        effects[role] = effect.get_instance_id()
                        check(tip.distance_to(LAUNCH[role]) < .003, "Wrong launch point " + role)
                    else:
                        check(effects[role] == effect.get_instance_id(), "Shot was reallocated")
                        check(last_clip[role] in ["Aim_" + role, "DownAim_" + role], "Did not settle into aim")
                        check(tip.distance_to(last_tip[role]) < 0.004, "Snap at launch")
                    launch[role] = tip.y
                    sinking[role] = last_clip[role] == "DownAim_" + role
                    var bearing := (TOWER - unit.position).normalized()
                    check(bearing.dot(Vector2(actor.basis.z.x,actor.basis.z.z)) > .999, "Wrong shot direction")
                if not sinking[role]: peaks[role] = maxf(peaks[role], tip.y - launch[role])
            was_lit[role] = lit
            last_tip[role] = tip
            last_clip[role] = clip
        if capture:
            if take != "gameplay":
                for unit in units.values():
                    for label in unit.find_children("*", "Label", false, false):
                        label.visible = false
            await record(take, units.get(take), f)
    print("Cycles ", steps, " raise ", raises, " shots ", shots," recoil ",peaks," aim ",holds," breath ",travel)
    for role in units:
        check(steps[role] >= 4, "Expected sustained run " + role)
        var cadet: bool = role == "cadet"
        check(raises[role] == (7 if cadet else 9), "Expected one raise " + role)
        check(absf(peaks[role] - (.074 if cadet else .057)) < .007, "Wrong muzzle rise " + role)
        check(shots[role].size() == (5 if cadet else 4), "Expected repeat fire " + role)
        # After the initial raise, the simulation's 0.9 second interval is 54 frames at 60 Hz.
        for i in range(2, shots[role].size()):
            check(shots[role][i] - shots[role][i-1] == 54, "Cadence changed " + role)
        check(holds[role] > 10 and travel[role] > .002, "No breathing between shots " + role)
        move(units[role], Vector2(93, units[role].position.y))
    ticks(9)
    for role in units: check(players[role].assigned_animation == "Run_" + role, "Could not break aim " + role)
    ticks(110)  # The Cadet is down on his knee by then.
    for role in units:
        check(act(players[role]) == "Ready_" + role, "No return to idle " + role)
        var effect := actors[role].get_node_or_null("InfantryShot") as MeshInstance3D
        check(effect != null and not effect.visible, "Lingering shot")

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
    for take in (["gameplay","cadet","guardian"] if capture else ["gameplay"]):
        if capture: DirAccess.make_dir_recursive_absolute(ProjectSettings.globalize_path(OUT + take))
        if take != "gameplay":
            main.LoadMission("mission_first_landing")
            await process_frame
        await exercise(take)
    main.queue_free()
    await process_frame
    if not errors: print("CADET_GUARDIAN_ACTION_PASS")
    quit(1 if errors else 0)
