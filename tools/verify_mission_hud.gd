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

func press(key: Key):
    var event := InputEventKey.new()
    event.keycode = key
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
    for size in [Vector2i(1280, 800), Vector2i(1280, 720), Vector2i(2560, 1440), Vector2i(1920, 1080)]:
        root.size = size
        await wait(0.3)
        check_top("First Landing at %s" % size)
    check_commander("First Landing")
    press(KEY_F6)
    await wait(1.5)
    check_top("Mission 2")
    check_commander("Mission 2")
    check(main.get("_nextUnderAttackAlertSeconds") == 0.0, "Mission 2 starts with a false attack warning")
    check(hud("MissionRadio").visible, "No briefing to interrupt")
    press(KEY_F7)
    await wait(0.5)
    check(hud("MissionResultPanel").visible, "Losing the Commander does not end the mission")
    check_top("After losing")
    check(not hud("MissionRadio").visible, "The radio goes on after the mission is lost")
    check(main.get("_nextUnderAttackAlertSeconds") > 0.0, "His death raised no warning, so the next check proves nothing")
    press(KEY_F4)
    await wait(0.5)
    check(main.get("_nextUnderAttackAlertSeconds") == 0.0, "A restart keeps the last game's warnings")
    print("MISSION_HUD_FAIL" if errors else "MISSION_HUD_PASS")
    quit(1 if errors else 0)
