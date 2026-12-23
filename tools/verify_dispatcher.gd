extends SceneTree
## The dispatcher on the radio: what she calls out, in which order, and when she keeps quiet.
## --capture saves her calls as artifacts/radio/dispatcher.wav and needs a window.
const VOICES := "res://assets/audio/voice/en/"
# The least important first, because a big warning silences the smaller ones for a while.
const LINES := ["training_complete", "repair_complete", "construction_complete", "upgrade_complete", "bridge_repaired",
    "bridge_collapsed", "enemy_building_spotted", "enemy_spotted", "unit_under_attack", "building_under_attack",
    "power_offline", "extractor_under_attack", "base_under_attack", "commander_under_attack"]
var main
var dispatcher
var errors := 0
var calls := 0
var said: Array[String] = []

func _initialize():
    call_deferred("run")

func check(condition: bool, message: String):
    if not condition:
        errors += 1
        push_error(message)

func count() -> int:
    return Array(dispatcher.get("_timesSaid")).reduce(func(a, b): return a + b, 0)

func listen():
    await process_frame
    if count() > calls:
        calls = count()
        said.append(dispatcher.get_child(0).stream.resource_path.get_file().trim_prefix("voice.dispatch.").get_slice(".", 0))

func wait(seconds: float):
    var until := Time.get_ticks_msec() + seconds * 1000
    while Time.get_ticks_msec() < until: await listen()

func wait_until(condition: Callable, seconds: float) -> bool:
    var until := Time.get_ticks_msec() + seconds * 1000
    while not condition.call():
        if Time.get_ticks_msec() > until: return false
        await listen()
    return true

func wait_frames(frames: int):
    for i in frames: await process_frame

func press(key: Key):
    var event := InputEventKey.new()
    event.keycode = key
    event.pressed = true
    root.push_input(event)

func unit(id: String) -> Node2D:
    for child in main.get_node("WorldRoot").get_children():
        if str(child.name).begins_with("SimUnit_") and str(child.name).ends_with(id) and not child.is_queued_for_deletion(): return child
    return null

# Plays the mission faster than a player would, while she talks at her own pace.
func play_until(condition: Callable, mission_seconds: float, speed: float) -> bool:
    var played := 0.0
    var begun := Time.get_ticks_msec()
    while played < mission_seconds:
        while played < (Time.get_ticks_msec() - begun) / 1000.0 * speed:
            main.call("ProcessSimulation", 0.1)
            played += 0.1
        await listen()
        if condition.call(): return true
    await wait_until(condition, 5)
    return condition.call()

func report(lines: Array, seconds: float) -> Array[String]:
    said.clear()
    for line in lines: dispatcher.call("Report", line)
    await wait(seconds)
    return said.duplicate()

func check_recordings():
    var words: Dictionary = JSON.parse_string(FileAccess.get_file_as_string("res://data/i18n/en.json")).strings
    for key in words:
        if key.begins_with("voice."): check(ResourceLoader.exists(VOICES + key + ".wav"), "No recording of " + key)
    for file in DirAccess.get_files_at(VOICES):
        if file.ends_with(".wav"): check(words.has(file.trim_suffix(".wav")), "Nobody wrote down what %s says" % file)

func run():
    var capture := "--capture" in OS.get_cmdline_user_args()
    root.size = Vector2i(1280, 800)
    check_recordings()
    main = load("res://scenes/main/Main.tscn").instantiate()
    root.add_child(main)
    dispatcher = main.find_child("Dispatcher", true, false)
    var radio = main.find_child("MissionRadio", true, false)
    var heard := await report(["base_under_attack"], 2.0)
    check(radio.get("IsTalking") and heard.is_empty(), "She talks over the briefing: %s" % [heard])
    check(await wait_until(func(): return not radio.get("IsTalking"), 30), "The briefing never ends")
    await wait(1.0)
    check(said.is_empty(), "She brings up old news after the briefing: %s" % [said])

    heard = await report(["unit_under_attack", "enemy_spotted", "base_under_attack"], 7.0)
    check(heard == ["base_under_attack", "enemy_spotted"], "Not the most important first, or one fight twice: %s" % [heard])
    heard = await report(["base_under_attack", "unit_under_attack"], 2.0)
    check(heard.is_empty(), "She nags: %s" % [heard])
    dispatcher.call("Silence")
    await report(["enemy_spotted"], 0.5)
    var first: String = dispatcher.get_child(0).stream.resource_path
    dispatcher.call("Silence")
    await report(["enemy_spotted"], 0.5)
    check(dispatcher.get_child(0).stream.resource_path != first, "Word for word the same twice: " + first)

    # Every call she knows, as it sounds in the game.
    dispatcher.call("Silence")
    var tape := AudioEffectRecord.new()
    AudioServer.add_bus_effect(AudioServer.get_bus_index("Radio"), tape)
    tape.set_recording_active(true)
    for line in LINES:
        check(await report([line], 3.6) == [line], "She does not say " + line)
    tape.set_recording_active(false)
    if capture:
        DirAccess.make_dir_recursive_absolute(ProjectSettings.globalize_path("res://../artifacts/radio"))
        tape.get_recording().save_to_wav(ProjectSettings.globalize_path("res://../artifacts/radio/dispatcher.wav"))

    # A real mission: a building goes up, and sooner or later the enemy comes.
    press(KEY_F4)
    await wait(0.5)
    said.clear()
    main.call("SelectSingleAt", unit("unit_grunt").position)
    main.call("EnterPlacementMode", "building_power_plant")
    main.call("TryPlaceSelectedBuilding", Vector2(-135, 40))
    check(await play_until(func(): return "construction_complete" in said, 60, 10), "Nobody says that the building is done: %s" % [said])
    check(await play_until(func(): return "enemy_spotted" in said, 480, 10), "Nobody says that the enemy is here: %s" % [said])
    check(await play_until(func(): return said.any(func(line): return line.ends_with("under_attack")), 120, 3), "Nobody says that we are under attack: %s" % [said])
    print("In the mission: ", said)

    # Another building was hit a moment ago. The Hub still gets its own warning.
    press(KEY_F4)
    await wait(0.5)
    main.call("SelectSingleAt", unit("unit_grunt").position)
    main.call("EnterPlacementMode", "building_power_plant")
    main.call("TryPlaceSelectedBuilding", Vector2(-135, 40))
    main.call("ProcessSimulation", 0.1)
    dispatcher.call("Silence")
    check(main.call("DebugDestroyBuildingAt", Vector2(-135, 40)), "No Power Plant to lose")
    main.call("ProcessSimulation", 0.1)
    said.clear()
    check(main.call("DebugDestroyBuildingAt", Vector2(-300, -140)), "No Hub to lose")
    main.call("ProcessSimulation", 0.1)
    check(main.get("_nextBaseAlertSeconds") > 0.0, "The Hub is hit and nobody notices")
    press(KEY_F4)
    await wait(0.5)

    # Once it is over she has nothing more to say.
    dispatcher.call("Silence")
    dispatcher.call("Report", "base_under_attack")
    main.call("HandleDebugHotkey", KEY_F7)
    main.call("ProcessSimulation", 0.05)
    said.clear()
    calls = count()
    await wait(3.0)
    check(said.is_empty(), "She goes on after the mission is over: %s" % [said])
    main.free()

    var study = load("res://scenes/studies/CoverStudy.tscn").instantiate()
    root.add_child(study)
    await wait_frames(3)
    check(study.find_child("Dispatcher", true, false) == null, "She calls out the fights in a study")
    study.free()
    print("DISPATCHER_FAIL" if errors else "DISPATCHER_PASS")
    quit(1 if errors else 0)
