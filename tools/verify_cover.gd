extends SceneTree
## Kneeling and cover as the player sees them, in First Landing with a row of small rocks.
## --capture records the takes under artifacts/cover.

const OUT := "res://../artifacts/cover/"
const DT := 1.0 / 60.0
const OPEN := Vector2(-150, 290)  # Clear of every rock, the real ones too.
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

func start(at: Vector2):
    await process_frame
    main.LoadMission("mission_first_landing")
    await process_frame
    main.get_node("UiRoot").visible = false
    camera.position = at
    camera.zoom = Vector2.ONE * 1.8
    main.ProcessSimulation(DT)

func model(id: int, unit: String) -> Node3D:
    return viewport.get_node_or_null("Model_%d_%s" % [id, unit])

func clip(node: Node3D) -> String:
    return node.find_children("*", "AnimationPlayer", true, false)[0].assigned_animation

func hips(node: Node3D) -> float:
    var rig: Skeleton3D = node.find_children("*", "Skeleton3D", true, false)[0]
    return rig.get_bone_pose_position(rig.find_bone("mixamorig_Hips")).y

func shot(id: int, unit: String) -> MeshInstance3D:
    for name in ["RifleShot", "InfantryShot"]:
        var node := viewport.get_node_or_null("Model_%d_%s/%s" % [id, unit, name])
        if node: return node
    return null

func command(title: String) -> Button:
    for button in main.find_child("CommandPanel", true, false).find_children("*", "Button", true, false):
        if button.tooltip_text.begins_with(title) and not button.is_queued_for_deletion(): return button
    return null

func press_k():
    var event := InputEventKey.new()
    event.keycode = KEY_K
    event.pressed = true
    main.call("_UnhandledInput", event)

func select(id: int, unit: String):
    main.SelectSingleAt(world.get_node("SimUnit_%d_%s" % [id, unit]).position)
    main.UpdateHud()

## The key and the button, as the player uses them.
func orders():
    await start(OPEN)
    var rifleman: int = main.Spawn("unit_rifleman", false, OPEN)
    var guardian: int = main.Spawn("unit_guardian", false, OPEN + Vector2(150, 0))
    var enemy: int = main.Spawn("unit_rifleman", true, OPEN + Vector2(-700, 0))
    for i in 180: main.ProcessSimulation(DT)
    check(not main.Kneels(rifleman), "He kneels without being told")
    check(main.Kneels(enemy), "The enemy should kneel by himself")
    select(rifleman, "unit_rifleman")
    check(command("Kneel") != null and command("Stand up") == null, "No Kneel button for a Rifleman")
    press_k()
    for i in 30: main.ProcessSimulation(DT)
    main.UpdateHud()
    check(main.Kneels(rifleman) and clip(model(rifleman, "unit_rifleman")) == "KneelReady_rifleman", "K does not get him down")
    check(command("Stand up") != null and command("Kneel") == null, "The button does not change")
    if capture:
        main.get_node("UiRoot").visible = true
        main.RefreshWorldPresentation(0)
        for i in 8: await RenderingServer.frame_post_draw
        DirAccess.make_dir_recursive_absolute(ProjectSettings.globalize_path(OUT))
        root.get_texture().get_image().save_png(ProjectSettings.globalize_path(OUT + "kneel-button.png"))
        main.get_node("UiRoot").visible = false
    command("Stand up").pressed.emit()
    for i in 30: main.ProcessSimulation(DT)
    main.UpdateHud()
    check(not main.Kneels(rifleman) and clip(model(rifleman, "unit_rifleman")) == "Ready_rifleman", "The button does not get him up")
    select(guardian, "unit_guardian")
    check(command("Kneel") == null, "A Guardian cannot kneel, so he needs no button")
    press_k()
    for i in 30: main.ProcessSimulation(DT)
    check(not main.Kneels(guardian), "A Guardian kneels")
    print("K and the button work")

## Who goes down, how, and that he gets up again the moment he has to go.
func stances():
    for unit in ["unit_rifleman", "unit_cadet", "unit_commander", "unit_guardian", "unit_grunt"]:
        await start(OPEN)
        var id: int = main.Spawn(unit, false, OPEN)
        main.ProcessSimulation(0.1)
        var node := model(id, unit)
        var role: String = unit.trim_prefix("unit_")
        var tall := hips(node)
        var seen := {}
        main.Kneel(id, true)
        for i in 190:
            main.ProcessSimulation(DT)
            seen[clip(node)] = true
        var kneels: bool = role in ["rifleman", "cadet", "commander"]
        check(main.Kneels(id) == kneels, "%s: wrong stance" % role)
        check(seen.has("KneelDown_" + role) == kneels, "%s went down without the clip: %s" % [role, seen.keys()])
        check(clip(node) == ("KneelReady_" if kneels else "Ready_") + role, "%s settled into %s" % [role, clip(node)])
        var low := hips(node) / tall
        check(low < 0.65 if kneels else low > 0.95, "%s: hips at %.2f of standing" % [role, low])
        main.Move(id, OPEN + Vector2(0, 90))
        for i in 9: main.ProcessSimulation(DT)
        check(clip(node) == "Run_" + role and not main.Kneels(id), "%s does not get up at once: %s" % [role, clip(node)])
        for i in 12: main.ProcessSimulation(DT)
        check(hips(node) / tall > 0.8, "%s runs on his knees: %.2f" % [role, hips(node) / tall])
        print(role, " kneels, hips at " if kneels else " stands, hips at ", snappedf(low, 0.01))

## A shot that misses strikes the rock or flies on. One that hits ends at the chest of a man on his knee.
func shots(behind_rock: bool):
    var at: Vector2 = main.Behind(1) if behind_rock else OPEN
    await start(at)
    var target: int = main.Spawn("unit_rifleman", false, at)
    main.Kneel(target, true)
    for i in 150: main.ProcessSimulation(DT)
    check(main.Kneels(target) and main.InCover(target) == behind_rock, "He should kneel, and be in cover only at the rock")
    var shooter: int = main.Spawn("unit_rifleman", true, at + Vector2(130, 0))
    main.Attack(shooter, target)
    var seen := {true: 0, false: 0}
    var since := 0.0
    var kneeling_shots := 0
    for i in 60 * 24:
        var was: float = main.Health(target)
        main.ProcessSimulation(DT)
        main.Heal(shooter)
        if clip(model(target, "unit_rifleman")) == "KneelFire_rifleman": kneeling_shots += 1
        var flash := shot(shooter, "unit_rifleman")
        if flash == null or not flash.visible:
            since = 0.0
            main.Heal(target)
            continue
        since += DT
        if since < 0.12 or since >= 0.12 + DT: continue
        # Only the sparks and the wisp at the barrel are left. The sparks are the far end.
        var missed: bool = main.Missed(shooter)
        seen[missed] += 1
        var box := flash.mesh.get_aabb()
        var spark := box.position.x
        var body := model(target, "unit_rifleman").position.x
        var rock: float = main.Rock(1).x / 24.0
        if missed and behind_rock: check(absf(spark - rock) < 1.3 and spark > body + 0.5, "The miss did not strike the rock: %.2f, rock %.2f, man %.2f" % [spark, rock, body])
        elif missed: check(spark > body + 1.5, "Sparks on a man who was missed: %.2f, man %.2f" % [spark, body])
        else: check(absf(spark - body) < 0.8, "The hit did not strike the man: %.2f, man %.2f" % [spark, body])
    check(seen[true] > 2 and seen[false] > 2, "Expected hits and misses: %s" % seen)
    check(kneeling_shots > 20, "He should shoot back from his knee: %d" % kneeling_shots)
    print("behind a rock" if behind_rock else "in the open", ": ", seen[false], " hits and ", seen[true], " misses shown")

## He falls from his knee. Nobody stands up to die.
func death():
    for unit in ["unit_rifleman", "unit_cadet", "unit_commander"]:
        await start(OPEN)
        var id: int = main.Spawn(unit, false, OPEN)
        main.Kneel(id, true)
        for i in 170: main.ProcessSimulation(DT)
        var node := model(id, unit)
        var low := hips(node)
        main.Kill(id)
        var highest := 0.0
        for i in 90:
            main.ProcessSimulation(DT)
            highest = maxf(highest, hips(node))
        check(highest < low + 0.06, "%s rises %.2f m to die" % [unit, highest - low])
        check(hips(node) < low * 0.7, "%s does not fall" % unit)
        print(unit, " falls from his knee, hips at most ", snappedf(highest - low, 0.01), " m higher")

## Somebody who comes into view is down already.
func seen_late():
    await start(OPEN + Vector2(2200, 0))
    var id: int = main.Spawn("unit_rifleman", false, OPEN)
    main.Kneel(id, true)
    for i in 170: main.ProcessSimulation(DT)
    camera.position = OPEN
    main.ProcessSimulation(DT)
    var node := model(id, "unit_rifleman")
    check(node != null and clip(node) == "KneelReady_rifleman", "He goes down again when the camera comes back")

func film(take: String, at: Vector2, frames: int, every := 2):
    for frame in frames:
        for view in ["gameplay", "close"]:
            camera.position = at
            camera.zoom = Vector2(1, sqrt(0.5)) * (1.0 if view == "gameplay" else 3.0)
            var layer = world.get_node("MissionUnits")
            layer.Align(camera)
            world.get_node("FirstLandingTerrain").Align(layer)
            main.RefreshWorldPresentation(0)
            camera.force_update_scroll()
            for i in (8 if frame == 0 else 2): await RenderingServer.frame_post_draw
            var path := ProjectSettings.globalize_path(OUT + "%s-%s/" % [take, view])
            DirAccess.make_dir_recursive_absolute(path)
            check(root.get_texture().get_image().save_jpg(path + "%05d.jpg" % frame, 0.93) == OK, "Could not save " + path)
        camera.zoom = Vector2.ONE * 1.8
        for i in every: main.ProcessSimulation(DT)

func firefight():
    await start(main.Rock(1))
    main.Stage()
    for i in 60 * 3: main.ProcessSimulation(DT)
    await film("firefight", main.Rock(1) + Vector2(60, 30), 110, 5)

func run():
    capture = "--capture" in OS.get_cmdline_user_args()
    OS.set_environment("STRATEZONE_UI_SCALE", "0.85")
    root.size = Vector2i(1440, 900)
    main = load("res://scenes/studies/CoverStudy.tscn").instantiate()
    root.add_child(main)
    main.set_process(false)
    camera = main.get_node("GreyboxCamera")
    world = main.get_node("WorldRoot")
    viewport = world.get_node("MissionUnits/UnitViewport")
    await orders()
    await stances()
    await shots(true)
    await shots(false)
    await death()
    await seen_late()
    if capture: await firefight()
    main.queue_free()
    await process_frame
    if not errors: print("COVER_PASS")
    quit(1 if errors else 0)
