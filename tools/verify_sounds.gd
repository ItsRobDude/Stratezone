extends SceneTree
## What the player hears, and what he must not hear. Counts the sounds the game asks for, so it works without speakers.
##   pwsh -NoProfile -File tools/godot.ps1 -Check -Headless -Script res://../tools/verify_sounds.gd
## To judge the sounds themselves, tools/fight_film.gd films a battle with its sound.

const DT := 1.0 / 60.0
const YARD := Vector2(-60, 330)
const FAR := Vector2(-900, 330)
const WEAPONS := {"unit_rifleman": "Rifle", "unit_cadet": "Rifle", "unit_commander": "Pistol", "unit_guardian": "EnergyCannon",
    "unit_medium_tank": "TankGun", "unit_tank": "TankGun", "building_gun_tower": "GunTower", "building_rocket_tower": "RocketLaunch"}
const ALL := ["Rifle", "Pistol", "EnergyCannon", "GunTower", "RocketLaunch", "TankGun", "ShellExplosion", "VehicleExplosion",
    "TowerFalls", "BuildingFalls", "BridgeFalls", "BuildingPlaced", "FootstepLight", "FootstepHeavy", "Click", "Beep"]
var main
var sounds
var loops
var errors := 0

func _initialize():
    call_deferred("run")

func check(condition: bool, message: String):
    if not condition:
        errors += 1
        push_error(message)

func tick(seconds: float):
    for i in int(round(seconds / DT)): main.ProcessSimulation(DT)

func heard() -> Dictionary:
    var all := {}
    for sfx in ALL:
        if sounds.Count(sfx) > 0: all[sfx] = sounds.Count(sfx)
    return all

func start(mission := "mission_first_landing"):
    await process_frame
    main.Open(mission)
    await process_frame
    check(heard().is_empty(), "A sound was left over from the last mission: %s" % heard())

func press(key: Key):
    var event := InputEventKey.new()
    event.keycode = key
    event.pressed = true
    root.push_input(event)

func files():
    for sfx in ALL + ["TankEngine", "TankTracks", "RoverEngine", "Fire", "Welding", "EnergyWall", "Meadow", "Forest", "Lake"]:
        check(ResourceLoader.exists("res://assets/audio/sfx/%s.1.wav" % sfx.to_snake_case()), "No file for %s" % sfx)

func quiet_start():
    await start()
    main.Look(YARD, 1.0)
    tick(4)
    check(heard().is_empty(), "Something is heard before anything happens: %s" % heard())
    check(loops.Strength("Meadow") > 0.3, "No meadow in the background")

func weapons():
    for id in WEAPONS:
        for watched in [true, false]:
            await start()
            main.Reveal(YARD, 900)
            main.Look(YARD, 1.0)
            # Ten meters past the edge of the screen he is not drawn any more, but still heard.
            var half: float = 800 / main.get_node("GreyboxCamera").zoom.x
            if not watched: main.Look(YARD + Vector2(half - 60 + 10 * 24, 0), 1.0)
            var building: bool = id.begins_with("building")
            var gun: int = main.Build(id, false, YARD + Vector2(-60, 0)) if building else main.Spawn(id, false, YARD + Vector2(-60, 0))
            var target: int = main.Spawn("unit_rover", true, YARD + Vector2(25, 0))
            if building: main.Build("building_power_plant", false, YARD + Vector2(-190, 0))
            else: main.Attack(gun, target)
            var shots := 0
            var before := 0.0
            for i in 240:
                main.ProcessSimulation(DT)
                var cooldown: float = main.Cooldown(gun)
                if cooldown > before + 0.01: shots += 1
                before = cooldown
            if not building: check(drawn(gun) == watched, "%s is %s" % [id, "not drawn" if watched else "still drawn"])
            var count: int = sounds.Count(WEAPONS[id])
            check(shots > 0 and shots == count, "%s: %d shots, %d heard" % [id, shots, count])
            print("%s %s: %d shots, %d heard" % [id, "on camera" if watched else "off camera", shots, count])

func drawn(id: int) -> bool:
    for model in main.get_node("WorldRoot/MissionUnits/UnitViewport").get_children():
        if str(model.name).begins_with("Model_%d_" % id): return model.visible
    return false

## He dies in the step he fires, or while he still raises his gun. The shot hurt somebody, so it is heard.
func last_shots():
    for steps in [0, 2]:
        for id in ["unit_cadet", "unit_rifleman", "unit_guardian", "unit_medium_tank"]:
            await start()
            main.Reveal(YARD, 900)
            main.Look(YARD, 1.0)
            var man: int = main.Spawn(id, false, YARD + Vector2(-60, 0))
            tick(0.3)
            main.DiesFiring(man, steps)
            main.Attack(man, main.Spawn("unit_rover", true, YARD + Vector2(25, 0)))
            tick(2)
            check(not main.IsAlive(man), "%s should be dead" % id)
            check(sounds.Count(WEAPONS[id]) == 1, "The last shot of %s is heard %d times when he dies %d steps later" % [id, sounds.Count(WEAPONS[id]), steps])

## The rocket is heard where it lands, also when a Gun Tower hits the same target in the same moment.
func rocket():
    await start()
    main.Reveal(YARD, 900)
    main.Look(YARD, 1.0)
    main.Spawn("unit_rover", true, YARD + Vector2(25, 0))
    main.Build("building_rocket_tower", false, YARD + Vector2(-70, -50))
    main.Build("building_gun_tower", false, YARD + Vector2(-70, 50))
    main.Build("building_power_plant", false, YARD + Vector2(-190, 0))
    tick(0.5)
    check(sounds.Count("RocketLaunch") == 1 and sounds.Count("GunTower") >= 1, "The towers did not fire together: %s" % heard())
    check(sounds.Count("ShellExplosion") == 1, "The rocket lands %d times" % sounds.Count("ShellExplosion"))

## Closing the map editor starts the mission again, and the sounds with it.
func editor():
    await start()
    main.Look(YARD, 1.0)
    for round in 2:
        main.Build("building_power_plant", false, YARD)
        tick(0.3)
        check(sounds.Count("BuildingPlaced") == 1, "Round %d: %d buildings were heard" % [round, sounds.Count("BuildingPlaced")])
        main.call("ToggleMapEditor")
        await process_frame
        main.call("ToggleMapEditor")
        await process_frame
        main.set_process(false)
        check(heard().is_empty(), "A sound was left over after the map editor: %s" % heard())

func blasts():
    await start()
    main.Reveal(YARD, 900)
    main.Look(YARD, 1.0)
    for blast in [["building_barracks", "BuildingFalls"], ["building_pylon", "TowerFalls"], ["unit_rover", "VehicleExplosion"], ["unit_tank", "VehicleExplosion"]]:
        var before: int = sounds.Count(blast[1])
        var id: int = main.Build(blast[0], false, YARD) if blast[0].begins_with("building") else main.Spawn(blast[0], false, YARD)
        tick(0.2)
        main.SetHealth(id, 0)
        tick(0.6)
        check(sounds.Count(blast[1]) == before + 1, "%s blew up %d times" % [blast[0], sounds.Count(blast[1]) - before])
    check(sounds.Count("BuildingPlaced") == 2, "Two buildings were placed, %d heard" % sounds.Count("BuildingPlaced"))

## The same things in the black fog, and far away from the camera.
func silence():
    for hidden in [true, false]:
        await start()
        var at := Vector2(700, -500)
        if not hidden: main.Reveal(at, 500)
        main.Look(at if hidden else FAR, 1.0)
        var hub: int = main.Build("building_barracks", true, at)
        var tank: int = main.Spawn("unit_tank", true, at + Vector2(-140, 0))
        var rover: int = main.Spawn("unit_rover", true, at + Vector2(-140, 100))
        main.SetHealth(hub, 0.2)
        main.Move(rover, at + Vector2(200, 100))
        tick(0.7)
        var where := "in the fog" if hidden else "far away"
        for hum in ["Fire", "RoverEngine", "TankEngine", "EnergyWall"]: check(loops.Strength(hum) == 0, "%s is heard %s" % [hum, where])
        main.SetHealth(tank, 0)
        main.SetHealth(hub, 0)
        tick(1)
        check(heard().is_empty(), "Heard %s: %s" % [where, heard()])

func going_on():
    await start()
    main.Reveal(YARD, 900)
    main.Look(YARD, 1.0)
    var rover: int = main.Spawn("unit_rover", false, YARD + Vector2(-200, 0))
    var tank: int = main.Spawn("unit_tank", false, YARD + Vector2(-200, 80))
    var tower: int = main.Build("building_defense_tower", false, YARD + Vector2(120, -120))
    var grunt: int = main.Spawn("unit_grunt", false, YARD + Vector2(70, -80))
    tick(1)
    for hum in ["RoverEngine", "TankEngine", "Fire", "Welding"]: check(loops.Strength(hum) == 0, "%s without a reason" % hum)
    main.Move(rover, YARD + Vector2(300, 0))
    main.Move(tank, YARD + Vector2(300, 80))
    main.SetHealth(tower, 0.1)
    tick(1.2)
    for hum in ["RoverEngine", "TankEngine", "Fire"]: check(loops.Strength(hum) > 0.9, "%s is at %.2f" % [hum, loops.Strength(hum)])
    main.Repair(grunt, tower)
    var welding := 0.0
    for i in 400:
        main.ProcessSimulation(DT)
        welding = maxf(welding, loops.Strength("Welding"))
    check(welding > 0.9, "Welding is at %.2f" % welding)
    tick(12)
    for hum in ["RoverEngine", "TankEngine", "Fire"]: check(loops.Strength(hum) == 0, "%s goes on after it ended: %.2f" % [hum, loops.Strength(hum)])

# Four equally loud fires compete for three speakers. The first three keep their
# places until one fades, and the other two must not move when the fourth joins.
func overlapping_fires():
    await start()
    main.Reveal(YARD, 900)
    main.Look(YARD, 1.0)
    var fires: Array = loops.get_children().filter(func(node): return node.stream.resource_path.ends_with("/fire.1.wav"))
    check(fires.size() == 3, "Expected three fire speakers, got %d" % fires.size())
    var towers := []
    var places := []
    for i in 4:
        var at := YARD + Vector2(120 * i - 180, 0)
        towers.append(main.Build("building_defense_tower", false, at))
        places.append(main.Drawn(at))
        main.SetHealth(towers[i], 0.1)
    tick(0.6)
    var first := places.slice(0, 3)
    check(fires.map(func(node): return node.position) == first, "Equal fires changed order")
    main.SetHealth(towers[0], 1.0)
    tick(0.1)
    check(fires.map(func(node): return node.position) == first, "A fading fire lost its speaker too soon")
    tick(0.6)
    check(fires.map(func(node): return node.position) == [places[3], places[1], places[2]],
        "A continuing fire moved to another speaker")

## Boots by weight, tracks only under a tank, and nobody taps his feet.
func steps():
    for walker in [["unit_rifleman", "FootstepLight"], ["unit_grunt", "FootstepLight"], ["unit_guardian", "FootstepHeavy"]]:
        await start()
        main.Reveal(YARD, 900)
        main.Look(YARD, 1.0)
        var man: int = main.Spawn(walker[0], false, YARD + Vector2(-150, 0))
        tick(1)
        check(sounds.Count(walker[1]) == 0, "%s walks on the spot" % walker[0])
        var from: Vector2 = main.Place(man)
        main.Move(man, YARD + Vector2(150, 0))
        tick(7)
        # Two steps to a stride of about 2.4 m.
        var due: float = main.Place(man).distance_to(from) / 24 / 1.22
        check(due > 8 and absf(sounds.Count(walker[1]) - due) <= 2, "%s: %d steps heard, about %.1f taken" % [walker[0], sounds.Count(walker[1]), due])
        var other: String = "FootstepHeavy" if walker[1] == "FootstepLight" else "FootstepLight"
        check(sounds.Count(other) == 0, "%s has the wrong boots" % walker[0])
    for driver in [["unit_rover", 0.0], ["unit_medium_tank", 0.9]]:
        await start()
        main.Reveal(YARD, 900)
        main.Look(YARD, 1.0)
        var vehicle: int = main.Spawn(driver[0], false, YARD + Vector2(-200, 0))
        main.Move(vehicle, YARD + Vector2(300, 0))
        tick(1.2)
        check((loops.Strength("TankTracks") > 0) == (driver[1] > 0) and loops.Strength("TankTracks") >= driver[1], "%s: tracks at %.2f" % [driver[0], loops.Strength("TankTracks")])

func wall():
    await start()
    main.Reveal(YARD, 900)
    main.Look(YARD, 1.0)
    main.Build("building_power_plant", false, YARD + Vector2(0, -160))
    for side in [-1, 1]: main.Build("building_defense_tower", false, YARD + Vector2(side * 70, 0))
    tick(1.2)
    check(loops.Strength("EnergyWall") > 0.9, "The energy wall hums at %.2f" % loops.Strength("EnergyWall"))

func crowd():
    await start()
    main.Reveal(YARD, 900)
    main.Look(YARD, 0.8)
    for i in 40: main.Spawn("unit_rifleman", i % 2 == 1, YARD + Vector2(-110 if i % 2 == 0 else 110, (i / 2 - 10) * 22))
    for i in 6: main.Spawn("unit_tank", i % 2 == 1, YARD + Vector2(-190 if i % 2 == 0 else 190, (i / 2 - 1) * 90))
    var most := 0
    for i in 600:
        main.ProcessSimulation(DT)
        most = maxi(most, sounds.Playing())
    print("a big fight: at most %d sounds at once, %s" % [most, heard()])
    check(most > 8 and most <= 26, "%d sounds at once" % most)

func buttons():
    await start()
    for i in 3: await process_frame
    press(KEY_F1)
    await process_frame
    check(sounds.Count("Beep") == 1, "The briefing beeped %d times" % sounds.Count("Beep"))
    press(KEY_F1)
    press(KEY_1)
    await process_frame
    check(sounds.Count("Click") == 1, "The first build key clicked %d times" % sounds.Count("Click"))
    press(KEY_ESCAPE)
    # Building needs a Grunt, so the buttons work once everybody is selected.
    main.SelectUnitsInBox(Rect2(-3000, -3000, 6000, 6000))
    main.UpdateCommandPanel()
    var clicks: int = sounds.Count("Click")
    var panel = main.get_node("UiRoot").find_child("CommandPanel", true, false)
    var ready: Array = panel.find_children("*", "Button", true, false).filter(func(b): return not b.disabled)
    check(not ready.is_empty(), "The panel has no buttons")
    if ready: ready[0].pressed.emit()
    check(sounds.Count("Click") == clicks + 1, "A button on the panel clicked %d times" % (sounds.Count("Click") - clicks))

func ridge():
    await start("mission_wells_at_the_ridge")
    main.Reveal(Vector2.ZERO, 3000)
    main.Look(Vector2(-430, 0), 1.0)
    tick(4)
    check(loops.Strength("Lake") > 0.5, "The lake is at %.2f" % loops.Strength("Lake"))
    main.HurtBridge("bridge_central_isle_west", 9999)
    tick(0.5)
    check(sounds.Count("BridgeFalls") == 1, "The bridge fell %d times" % sounds.Count("BridgeFalls"))

func run():
    root.size = Vector2i(1600, 900)
    main = load("res://scenes/studies/HighGroundStudy.tscn").instantiate()
    root.add_child(main)
    await process_frame
    sounds = main.get_node("WorldRoot/Sounds")
    loops = sounds.get_node("Loops")
    files()
    await quiet_start()
    await weapons()
    await last_shots()
    await rocket()
    await editor()
    await blasts()
    await silence()
    await going_on()
    await overlapping_fires()
    await steps()
    await wall()
    await crowd()
    await buttons()
    await ridge()
    main.queue_free()
    await process_frame
    if not errors: print("SOUNDS_PASS")
    quit(1 if errors else 0)
