extends SceneTree
## Films a battle with its sound, to judge how the game sounds without playing it. Nothing comes out of the speakers.
##   pwsh -NoProfile -File tools/godot.ps1 --path game --fixed-fps 30 --write-movie ../artifacts/sound/fight.avi --script res://../tools/fight_film.gd
##   pwsh -NoProfile -File tools/blender.ps1 -Script tools/audio/film_to_mp4.py    makes a small MP4 of it

const DT := 1.0 / 30
const BASE := Vector2(230, 100)
var main

func _initialize():
    call_deferred("run")

func roll(seconds: float):
    for i in int(round(seconds / DT)):
        main.ProcessSimulation(DT)
        await process_frame

func squad(id: String, enemy: bool, count: int, from: Vector2, step: Vector2) -> Array:
    return range(count).map(func(i): return main.Spawn(id, enemy, from + step * i))

func send(men: Array, by: Vector2):
    for man in men: if main.IsAlive(man): main.Move(man, main.Place(man) + by)

func run():
    main = load("res://scenes/studies/HighGroundStudy.tscn").instantiate()
    root.add_child(main)
    await process_frame
    main.Open("mission_first_landing")
    await process_frame
    main.Reveal(BASE, 1100)
    main.Build("building_power_plant", true, BASE + Vector2(200, -65))
    var barracks: int = main.Build("building_barracks", true, BASE + Vector2(190, 60))
    var gun: int = main.Build("building_gun_tower", true, BASE + Vector2(70, -90))
    var rocket: int = main.Build("building_rocket_tower", true, BASE + Vector2(70, 100))
    var enemies := squad("unit_rifleman", true, 5, BASE + Vector2(20, -40), Vector2(8, 34)) + squad("unit_cadet", true, 4, BASE + Vector2(110, -30), Vector2(0, 34))
    # First each kind alone, past the camera one after another, to compare their sounds.
    var home := BASE + Vector2(-590, 0)
    var rover := squad("unit_rover", false, 1, home + Vector2(-330, -60), Vector2.ZERO)
    var tanks := squad("unit_medium_tank", false, 1, home + Vector2(-330, 30), Vector2.ZERO) + squad("unit_tank", false, 1, home + Vector2(-330, 130), Vector2.ZERO)
    var rifles := squad("unit_rifleman", false, 6, home + Vector2(-330, -150), Vector2(26, 16))
    var guardians := squad("unit_guardian", false, 4, home + Vector2(-380, -60), Vector2(-20, 34))
    var second := squad("unit_medium_tank", false, 1, home + Vector2(-470, 130), Vector2.ZERO)
    var misplaced: Array = main.Misplaced()
    if misplaced: push_error("In the trees or on a rock: %s" % [misplaced])
    main.Look(home + Vector2(40, 0), 1.25)
    await roll(1)
    send(rover, Vector2(800, -130))
    await roll(4)
    send(tanks.slice(0, 1), Vector2(420, 0))
    await roll(5)
    send(tanks.slice(1), Vector2(380, 0))
    await roll(5)
    send(rifles, Vector2(480, 60))
    await roll(4.5)
    send(guardians, Vector2(560, 0))
    await roll(5)
    # Then all of them against the base.
    tanks += second
    var men := rifles + guardians
    send(second, Vector2(540, 0))
    for man in rifles: main.Attack(man, enemies[0])
    main.AttackBuilding(tanks[0], gun)
    main.AttackBuilding(tanks[1], rocket)
    for man in guardians: main.AttackBuilding(man, gun)
    for i in 150:
        main.Look((home + Vector2(40, 0)).lerp(BASE + Vector2(-60, 0), smoothstep(0, 1, i / 150.0)), 1.25)
        await roll(DT)
    main.AttackBuilding(second[0], gun)
    await roll(12)
    main.SetHealth(gun, 0.04)
    await roll(5)
    main.SetHealth(rocket, 0.05)
    main.SetHealth(barracks, 0.16)
    for tank in tanks: if main.IsAlive(tank): main.AttackBuilding(tank, barracks)
    await roll(4)
    main.SetHealth(rocket, 0)
    await roll(6)
    main.SetHealth(barracks, 0)
    await roll(4)
    # The recording has no sound card that could let the last sounds fade out.
    main.get_node("WorldRoot/Sounds").Clear()
    for i in 5: await process_frame
    quit()
