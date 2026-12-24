extends SceneTree
## What the top of the screen says about a mission, and that a new mission starts without the last one's alerts.
const BOXES := ["HudResourceBar", "HudCommander"]
var main
var errors := 0

func _initialize():
    call_deferred("run")

func check(condition: bool, message: String):
    if not condition:
        errors += 1
        push_error(message)

func wait(seconds: float):
    var until := Time.get_ticks_msec() + seconds * 1000
    while Time.get_ticks_msec() < until: await process_frame

func press(key: Key, ctrl := false, shift := false):
    var event := InputEventKey.new()
    event.keycode = key
    event.ctrl_pressed = ctrl
    event.shift_pressed = shift
    event.pressed = true
    root.push_input(event)

func hud(name: String) -> Control:
    return main.find_child(name, true, false)

func check_top(where: String):
    var objective: Label = hud("HudObjective")
    var words := objective.get_theme_font("font").get_string_size(objective.text, HORIZONTAL_ALIGNMENT_LEFT, -1, objective.get_theme_font_size("font_size")).x
    var place := objective.get_global_rect()
    check(objective.text.length() > 0 and words <= place.size.x, "%s: no room for '%s' in %s" % [where, objective.text, place])
    check(place.end.x <= main.get_viewport().get_visible_rect().size.x, "%s: the objective leaves the screen: %s" % [where, place])
    for box in BOXES:
        check(not place.intersects(hud(box).get_global_rect()), "%s: the objective covers %s" % [where, box])

func check_boxes(where: String):
    for box in BOXES:
        var frame := hud(box).get_global_rect()
        for label in hud(box).find_children("*", "Label", true, false):
            check(frame.encloses(label.get_global_rect()), "%s: '%s' sticks out of %s" % [where, label.text, box])

# A bigger screen has to show the same ground with bigger troops and bigger writing.
func check_size(size: Vector2i, interface: float):
    var camera: Camera2D = main.get_node("GreyboxCamera")
    var fits := minf(size.x / 1280.0, size.y / 720.0)
    check(is_equal_approx(camera.zoom.x, fits), "At %s a step is %.2f pixels instead of %.2f" % [size, camera.zoom.x, fits])
    var writing: int = hud("HudObjective").get_theme_font_size("font_size")
    check(absf(writing - 16 * interface) <= 1, "At %s the writing is %d pixels with the interface at %.1f" % [size, writing, interface])

func check_commander(mission: String):
    # Both missions so far end when he dies, and the player has to know that beforehand.
    var box := hud("HudCommander")
    var words := box.get_children().map(func(label): return label.text)
    check("Must survive" in words, "%s does not say that the Commander must survive: %s" % [mission, words])
    check("mission is over" in box.tooltip_text, "%s does not explain it: %s" % [mission, box.tooltip_text])
    for label in box.get_children():
        check(Rect2(Vector2.ZERO, box.size).encloses(Rect2(label.position, label.size)), "%s sticks out of his box" % label.text)

func run():
    root.size = Vector2i(1920, 1080)
    main = load("res://scenes/main/Main.tscn").instantiate()
    root.add_child(main)
    await wait(1.5)
    check(not main.get("_lightingConfigPath"), "The HUD test can access the player's lighting preference")
    check(main.get("HighLighting") == false, "Study scenes must start on Standard lighting")
    for size in [Vector2i(1280, 800), Vector2i(1280, 720), Vector2i(2560, 1440), Vector2i(1920, 1080)]:
        root.size = size
        await wait(0.3)
        check_top("First Landing at %s" % size)
        check_boxes("First Landing at %s" % size)
        check_size(size, main.get("_uiScale"))
    root.size = Vector2i(3840, 2160)
    await wait(0.3)
    press(KEY_F11)
    await wait(0.3)
    check(main.get("_uiScale") == 3.0, "No television size")
    check_top("On a television")
    check_boxes("On a television")
    check_size(root.size, 3.0)
    # Zooming keeps its limits, and a new window size keeps the zoom.
    for i in 12: main.call("AdjustZoom", 0.1)
    check(is_equal_approx(main.get_node("GreyboxCamera").zoom.x, 1.8 * 3), "The closest zoom is wrong on a television")
    root.size = Vector2i(1280, 720)
    await wait(0.3)
    check(is_equal_approx(main.get_node("GreyboxCamera").zoom.x, 1.8), "A new window size changes the zoom")
    # The television size stays chosen, but a small window only shows what fits.
    check_top("Television size in a small window")
    check_boxes("Television size in a small window")
    var panel := hud("CommandPanel").get_global_rect()
    check(Rect2(Vector2.ZERO, root.size).encloses(panel), "The commands leave a small window: %s" % panel)
    root.size = Vector2i(3840, 2160)
    await wait(0.3)
    check(main.get("_uiScale") == 3.0, "The television size is forgotten")
    var indicator := hud("UiScaleIndicator") as Label
    # Round-trip through a temporary file. Never open the player's preferences from a study.
    var temp := FileAccess.create_temp(FileAccess.WRITE, "stratezone-lighting", "cfg", true)
    var path := temp.get_path_absolute()
    temp.close()
    main.call("RestoreLighting", path)
    press(KEY_F8, true)
    await process_frame
    check(main.get("HighLighting") == true and indicator.visible and "High" in indicator.text, "Ctrl+F8 did not show High lighting")
    check(main.get("_uiScale") == 3.0, "Ctrl+F8 reset the television size")
    main.SetHighLighting(false)
    main.call("RestoreLighting", path)
    check(main.get("HighLighting") == true, "High lighting did not reload from disk")
    press(KEY_F8, true, true)
    await process_frame
    var rd := RenderingServer.get_rendering_device()
    var supported := rd != null and RenderingServer.get_current_rendering_method() == "forward_plus" and rd.has_feature(RenderingDevice.SUPPORTS_RAYTRACING_PIPELINE)
    check(main.get("UltraLighting") == supported and main.get("HighLighting"), "Unexpected tier after Ctrl+Shift+F8")
    check(indicator.visible and ("Ultra" if supported else "unavailable") in indicator.text, "Incorrect RT indicator")
    main.SetHighLighting(false)
    main.call("RestoreLighting", path)
    check(main.get("UltraLighting") == supported and main.get("HighLighting"), "RT preference did not reload")
    if supported:
        press(KEY_F8, true, true)
        await process_frame
        check(not main.get("UltraLighting") and main.get("HighLighting") and "High" in indicator.text, "Could not return to High")
    # A key that lays out the interface in the same moment must not hide a new size from the camera.
    press(KEY_F8)
    check(main.get("HighLighting") == true and "%" in indicator.text, "Plain F8 did not return to the scale indicator")
    for i in 12: main.call("AdjustZoom", -0.1)
    for i in 4: main.call("AdjustZoom", 0.1)
    var zoom: float = main.get_node("GreyboxCamera").zoom.x / 3
    root.size = Vector2i(1280, 720)
    press(KEY_F11)
    await wait(0.3)
    check(is_equal_approx(main.get_node("GreyboxCamera").zoom.x, zoom), "The camera missed a new window size")
    press(KEY_F8)
    root.size = Vector2i(1920, 1080)
    await wait(0.3)
    check_commander("First Landing")
    press(KEY_F6)
    await wait(1.5)
    check_top("Mission 2")
    check_commander("Mission 2")
    check(main.get("HighLighting") == true, "Switching missions lost the chosen lighting")
    press(KEY_F8, true)
    await process_frame
    check(main.get("HighLighting") == false and indicator.visible and "Standard" in indicator.text, "Ctrl+F8 did not restore Standard lighting")
    main.SetHighLighting(true)
    main.call("RestoreLighting", path)
    check(main.get("HighLighting") == false, "Standard lighting did not reload from disk")
    DirAccess.remove_absolute(path)
    check(main.get("_nextUnderAttackAlertSeconds") == 0.0 and main.get("_nextCommanderAlertSeconds") == 0.0, "Mission 2 starts with a false attack warning")
    check(hud("MissionRadio").visible, "No briefing to interrupt")
    press(KEY_F7)
    await wait(0.5)
    check(hud("MissionResultPanel").visible, "Losing the Commander does not end the mission")
    check_top("After losing")
    check(not hud("MissionRadio").visible, "The radio goes on after the mission is lost")
    check(main.get("_nextCommanderAlertSeconds") > 0.0, "His death raised no warning, so the next check proves nothing")
    press(KEY_F4)
    await wait(0.5)
    check(main.get("_nextCommanderAlertSeconds") == 0.0, "A restart keeps the last game's warnings")
    print("MISSION_HUD_FAIL" if errors else "MISSION_HUD_PASS")
    quit(1 if errors else 0)
