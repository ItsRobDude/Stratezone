extends SceneTree
## The mission briefing over the radio: when it plays, what it shows, and that it stays out of the way.
## --capture saves the sound as artifacts/radio/briefing.wav and a picture, and needs a window.
const OUT := "res://../artifacts/radio/"
var main
var radio: Control
var errors := 0

func _initialize():
    call_deferred("run")

func check(condition: bool, message: String):
    if not condition:
        errors += 1
        push_error(message)

func words() -> String:
    return radio.get_child(0).text

func wait(seconds: float):
    var until := Time.get_ticks_msec() + seconds * 1000
    while Time.get_ticks_msec() < until: await process_frame

func wait_until(condition: Callable, seconds: float) -> bool:
    var until := Time.get_ticks_msec() + seconds * 1000
    while not condition.call():
        if Time.get_ticks_msec() > until: return false
        await process_frame
    return true

func press(key: Key):
    var event := InputEventKey.new()
    event.keycode = key
    event.pressed = true
    root.push_input(event)

func run():
    var capture := "--capture" in OS.get_cmdline_user_args()
    root.size = Vector2i(1920, 1080)
    main = load("res://scenes/main/Main.tscn").instantiate()
    root.add_child(main)
    radio = main.find_child("MissionRadio", true, false)
    var bus := AudioServer.get_bus_index("Radio")
    check(bus > 0, "No radio sound channel")
    var tape := AudioEffectRecord.new()
    AudioServer.add_bus_effect(bus, tape)
    tape.set_recording_active(true)
    check(await wait_until(func(): return radio.visible, 20), "The briefing never came")
    var begun := Time.get_ticks_msec()
    var text := words()
    var file := FileAccess.get_file_as_string("res://data/i18n/en.json")
    check(text.length() > 20 and file.contains(text), "Not the briefing: " + text)
    check(radio.get_child(1).stream != null, "The first briefing has no recording")
    check(radio.mouse_filter == Control.MOUSE_FILTER_IGNORE and radio.get_child(0).mouse_filter == Control.MOUSE_FILTER_IGNORE,
        "It swallows clicks")
    await wait(1.5)
    check(radio.modulate.a > 0.99, "Not fully visible while it talks")
    var screen := Rect2(Vector2.ZERO, main.get_viewport().get_visible_rect().size)
    var place := radio.get_global_rect()
    check(screen.encloses(place) and place.get_center().y < screen.size.y * 0.4, "Not near the top: %s" % place)
    for other in ["HudResourceBar", "HudCommander", "HudObjective", "CommandPanel"]:
        var there: Rect2 = main.find_child(other, true, false).get_global_rect()
        check(not place.intersects(there), "Covers %s: %s and %s" % [other, place, there])
    if capture:
        DirAccess.make_dir_recursive_absolute(ProjectSettings.globalize_path(OUT))
        await RenderingServer.frame_post_draw
        root.get_texture().get_image().save_jpg(ProjectSettings.globalize_path(OUT + "briefing.jpg"), 0.92)
    # The simulation goes on meanwhile and the player can give orders.
    check(not paused, "The game stopped for it")
    check(await wait_until(func(): return not radio.visible, 40), "The words stay on the screen")
    print("Shown for %.1f s" % ((Time.get_ticks_msec() - begun) / 1000.0))
    await wait(0.3)
    tape.set_recording_active(false)
    if capture: tape.get_recording().save_to_wav(ProjectSettings.globalize_path(OUT + "briefing.wav"))
    press(KEY_F4)
    await wait(2.0)
    check(not radio.visible, "A restart repeats the briefing")
    press(KEY_F6)
    check(await wait_until(func(): return radio.visible, 20), "The next mission has no briefing")
    check(words() != text, "The next mission repeats the first briefing")
    check(radio.get_child(1).stream != null, "The next mission has no recording")
    main.free()
    var study = load("res://scenes/studies/CoverStudy.tscn").instantiate()
    root.add_child(study)
    await wait(2.0)
    check(not study.find_child("MissionRadio", true, false).visible, "A study plays the briefing")
    print("RADIO_FAIL" if errors else "RADIO_PASS")
    quit(1 if errors else 0)
