extends SceneTree
## Real First Landing deaths for every infantry role. See art/units/infantry_rts/README.md.
## --capture records each one at mission zoom and close up under artifacts/infantry-deaths/game.
## --roles=commander,grunt picks roles. Stain positions need a rendered run, because the headless
## driver keeps no instance data.

const OUT := "res://../artifacts/infantry-deaths/game/"
const Wall := preload("res://../tools/first_landing_wall.gd")
const DT := 1.0 / 60.0
const DEFENDERS := Vector2(1447, 135)
const STAND := Vector2(1300, 134)
const REST := 5.8  # Seconds on the ground, including the fade.
var main
var world: Node2D
var camera: Camera2D
var viewport: SubViewport
var stains: MultiMesh
var capture := false
var rendered := DisplayServer.get_name() != "headless"
var errors := 0
var clips := {}

func _initialize():
    call_deferred("run")

func check(condition: bool, message: String):
    if not condition:
        errors += 1
        push_error(message)

func ticks(count: int):
    for i in count: main.ProcessSimulation(0.05)

func move(unit: Node2D, to: Vector2):
    main.SelectSingleAt(unit.position)
    main.CommandSelectedUnits(to)

func place(building: String, at: Vector2):
    main.SelectSingleAt(world.get_node("SimUnit_2_unit_grunt").position)
    main.EnterPlacementMode("building_" + building)
    main.TryPlaceSelectedBuilding(at)
    ticks(3)
    main.CancelPlacementMode()

func train(role: String, key: Key) -> Node2D:
    place("power_plant", Vector2(-507, -178))
    place("pylon", Vector2(-430, -6))
    place("barracks", Vector2(-616, 1))
    main.SelectSingleAt(Vector2(-616, 1))
    main.HandleProductionHotkey(key)
    ticks(90)
    for unit in world.get_children():
        if str(unit.name).match("SimUnit_*_unit_" + role) and unit.position.x < 0: return unit
    return null

func alive(unit) -> bool:
    return is_instance_valid(unit) and unit.is_inside_tree() and not unit.is_queued_for_deletion()

## Distance in metres from a ground point to the closest stain.
func nearest_stain(at: Vector3) -> float:
    var best := INF
    for i in stains.visible_instance_count:
        var spot := stains.get_instance_transform(i).origin
        best = minf(best, Vector2(spot.x - at.x, spot.z - at.z).length())
    return best

func start(role: String) -> Node2D:
    # Let the last mission's dead leave the tree, or their names are still taken.
    await process_frame
    main.LoadMission("mission_first_landing")
    await process_frame
    main.get_node("UiRoot").visible = false
    check(stains.visible_instance_count == 0, "Stains survived a mission restart")
    check(viewport.get_children().all(func(n): return not str(n.name).begins_with("Fallen_")), "Bodies survived a restart")
    camera.position = Vector2(-300, -25)
    camera.zoom = Vector2.ONE * 1.8
    ticks(6)
    match role:
        "cadet": return train(role, KEY_C)
        "rifleman": return train(role, KEY_R)
        "guardian": return world.get_node("SimUnit_3_unit_guardian")
        "commander": return world.get_node("SimUnit_5_unit_commander")
    return world.get_node("SimUnit_2_unit_grunt")

## Is an enemy within rifle range ahead of him, or behind him? Everyone past the wall but him is an enemy.
func shooter_on_side(at: Vector2, facing: Vector2, ahead: bool) -> bool:
    for unit in world.get_children():
        if not str(unit.name).begins_with("SimUnit_") or unit.position.x < 540 or not alive(unit): continue
        var side: float = (unit.position - at).dot(facing)
        if unit.position.distance_to(at) < 24 * 7 and (side > 0) == ahead: return true
    return false

## March into the defenders. Optionally stop and fight before reaching them, or look away before the end.
func die(role: String, goal := DEFENDERS, watched := true):
    var unit: Node2D = await start(role)
    check(unit != null, "No " + role)
    if not unit: return
    var label := str(unit.name).replace("SimUnit_", "Model_")
    check(Wall.drop(main, unit), "The enemy wall stayed up")
    camera.position = unit.position
    ticks(1)
    # Keep clear of the enemy scout by the well, to reach the defenders unhurt.
    move(unit, Vector2(760, 290))
    ticks(1)
    for i in 400:
        if unit.position.distance_to(Vector2(760, 290)) < 20: break
        camera.position = unit.position
        ticks(1)
    move(unit, goal)
    main.SelectSingleAt(Vector2(-256, 272))
    var last := Vector2.ZERO
    var frame := 0
    while alive(unit) and frame < 6000:
        last = unit.position
        camera.position = last if watched else Vector2(-560, -140)
        camera.zoom = Vector2.ONE * 1.8
        # A badly hurt Grunt runs out of range on his own. Send him back in.
        if goal == DEFENDERS and frame % 300 == 299:
            camera.position = last
            move(unit, DEFENDERS)
        main.ProcessSimulation(DT)
        frame += 1
    check(not alive(unit), role + " survived the defenders")
    if alive(unit): return
    var ground := Vector3(last.x / 24.0, 0, last.y / 24.0)
    var body := viewport.get_node_or_null("Fallen_" + label) as Node3D
    if not watched:
        check(body == null, "Left a body nobody saw")
        check(stains.visible_instance_count == 1, "No stain for a death off camera")
        if rendered: check(nearest_stain(ground) < 0.3, "The off-camera stain is in the wrong place")
        print(role, " off camera: no body, one stain")
        return
    check(body != null, "No body for " + role)
    if not body: return
    check(not viewport.has_node(label), "The dead soldier still has a live model")
    var player := body.find_children("*", "AnimationPlayer", true, false)[0] as AnimationPlayer
    var rig := body.find_children("*", "Skeleton3D", true, false)[0] as Skeleton3D
    var clip := str(player.assigned_animation)
    check(clip.begins_with("Death_" + role), "Wrong clip " + clip)
    # The enemy decides who shoots from where, so compare with where they stand.
    var facing := Vector2(body.transform.basis.z.x, body.transform.basis.z.z)
    if role != "guardian": check(shooter_on_side(last, facing, clip.ends_with("front")), "Fell toward the shot")
    clips[clip] = true
    for effect in ["RifleShot", "InfantryShot", "Welder"]:
        var node := body.get_node_or_null(effect)
        check(node == null or not node.visible, effect + " kept playing on a body")
    var length := player.get_animation(clip).length
    var hips := rig.find_bone("mixamorig_Hips")
    var chest := rig.find_bone("mixamorig_Spine2")
    var spot := body.transform
    var height := rig.get_bone_global_pose(hips).origin.y
    var fallen_chest := ground
    var before := stains.visible_instance_count
    var seconds := 0.0
    var shot := 0
    while seconds < length + REST + (22.0 if capture else 1.0):
        if capture and (seconds < 1.6 or shot % 30 == 0): await record(role + "-" + clip.get_slice("_", 2), shot, last)
        shot += 1
        main.ProcessSimulation(DT)
        seconds += DT
        if not is_instance_valid(body) or not body.is_inside_tree():
            body = null
            check(absf(seconds - length - REST) < 0.1, "Unexpected body lifetime %.2f" % seconds)
            break
        check(body.transform.is_equal_approx(spot), "The body slid")
        var pelvis := rig.get_bone_global_pose(hips).origin.y
        check(absf(pelvis - height) < 0.17, "%s jumped at %.2f s" % [role, seconds])
        height = pelvis
        if seconds > length + 0.1: check(height < 0.65, "%s is still upright" % role)
        fallen_chest = rig.global_transform * rig.get_bone_global_pose(chest).origin
    check(body == null, "The body never left")
    check(stains.visible_instance_count > before, "%s left no stain" % role)
    var gap := nearest_stain(fallen_chest) if rendered else 0.0
    check(gap < 0.45, "%s bled %.2f m away from his chest" % [role, gap])
    print(clip, ": died at ", last.round(), ", body gone after ", snappedf(seconds, 0.01), " s",
        ", stain %.2f m from the chest" % gap if rendered else "")
    # The stain has to outlast the body by a long way.
    var count := stains.visible_instance_count
    for i in (22 * 60 if capture else 40 * 60):
        if capture and i % 60 == 0: await record(role + "-" + clip.get_slice("_", 2), shot, last)
        shot += 1
        main.ProcessSimulation(DT)
    check(stains.visible_instance_count >= count, "The stain left with the body")
    if rendered: check(nearest_stain(fallen_chest) <= gap + 0.001, "The stain moved")

## The raider shoots a Grunt who keeps going back to repair the Hub, so he falls with the welder lit.
func die_welding():
    var grunt: Node2D = await start("grunt")
    # Everyone else stands clear, so the first raider gets to the Hub and damages it.
    for order in [["SimUnit_3_unit_guardian", Vector2(-650, 220)], ["SimUnit_4_unit_rover", Vector2(-732, 155)],
        ["SimUnit_2_unit_grunt", Vector2(-218, 242)], ["SimUnit_5_unit_commander", Vector2(-474, 123)]]:
        move(world.get_node(order[0]), order[1])
        ticks(2)
    ticks(3100)
    var welding := false
    var frame := 0
    while alive(grunt) and frame < 3600:
        camera.position = grunt.position
        if frame % 12 == 0: move(grunt, Vector2(-300, -140))
        var model := viewport.get_node_or_null("Model_2_unit_grunt")
        var welder := model.get_node_or_null("Welder") as MeshInstance3D if model else null
        welding = welder != null and welder.visible
        main.ProcessSimulation(DT)
        frame += 1
    check(not alive(grunt), "The raider never killed the Grunt")
    check(welding, "Setup: he was not welding when he fell")
    var body := viewport.get_node_or_null("Fallen_Model_2_unit_grunt") as Node3D
    check(body != null, "No body for the welding Grunt")
    if not body: return
    var beam := body.get_node_or_null("Welder") as MeshInstance3D
    check(beam != null and not beam.visible, "The weld beam hangs over a dead Grunt")
    print("grunt fell while welding after ", frame, " frames")

func record(take: String, frame: int, at: Vector2):
    for view in ["gameplay", "close"]:
        camera.position = at
        camera.zoom = Vector2(1, sqrt(0.5)) * (1.8 if view == "gameplay" else 7.0)
        var layer = world.get_node("MissionUnits")
        layer.Align(camera)
        world.get_node("FirstLandingTerrain").Align(layer)
        camera.force_update_scroll()
        for i in (8 if frame == 0 else 2): await RenderingServer.frame_post_draw
        var path := ProjectSettings.globalize_path(OUT + "%s-%s/" % [take, view])
        DirAccess.make_dir_recursive_absolute(path)
        check(root.get_texture().get_image().save_jpg(path + "%05d.jpg" % frame, 0.93) == OK, "Could not save " + path)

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
    stains = viewport.get_node("BloodStains").multimesh
    var roles := PackedStringArray(["cadet", "rifleman", "guardian", "commander", "grunt"])
    for arg in OS.get_cmdline_user_args():
        if arg.begins_with("--roles="): roles = arg.trim_prefix("--roles=").split(",")
    for role in roles: await die(role)
    # On the march he is shot from behind. Standing his ground, he faces whoever shoots.
    if "rifleman" in roles:
        await die("rifleman", STAND)
        check(clips.has("Death_rifleman_front") and clips.has("Death_rifleman_back"), "Saw only one way to fall")
    if "cadet" in roles and not capture: await die("cadet", DEFENDERS, false)
    if "grunt" in roles and not capture: await die_welding()
    main.queue_free()
    await process_frame
    if not errors: print("INFANTRY_DEATHS_PASS")
    quit(1 if errors else 0)
