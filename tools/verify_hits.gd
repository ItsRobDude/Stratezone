extends SceneTree
## Where a soldier's shot ends, and that nothing keeps going once the mission is over.

const DT := 1.0 / 60.0
const SPOT := Vector2(-120, 440)
var main
var world: Node2D
var viewport: SubViewport
var errors := 0

func _initialize():
    call_deferred("run")

func check(condition: bool, message: String):
    if not condition:
        errors += 1
        push_error(message)

func start():
    await process_frame
    main.LoadMission("mission_first_landing")
    await process_frame
    var camera: Camera2D = main.get_node("GreyboxCamera")
    camera.position = SPOT
    camera.zoom = Vector2.ONE * 1.8
    main.ProcessSimulation(DT)

func effect(id: int, unit: String, name: String) -> MeshInstance3D:
    return viewport.get_node_or_null("Model_%d_%s/%s" % [id, unit, name]) as MeshInstance3D

## The sparks belong on the side the shot came from: on the hull of a vehicle, on the chest of a soldier.
func impact(target_id: String, nearest: float, farthest: float):
    await start()
    var guardian: int = main.Spawn("unit_guardian", false, SPOT - Vector2(120, 0))
    var target: int = main.Spawn(target_id, true, SPOT)
    main.Attack(guardian, target)
    var since := 0.0
    for i in 240:
        main.ProcessSimulation(DT)
        var shot := effect(guardian, "unit_guardian", "InfantryShot")
        since = since + DT if shot and shot.visible else 0.0
        if since < 0.12: continue
        # The streak is gone by now, and only the sparks are left.
        var victim := viewport.get_node("Model_%d_%s" % [target, target_id]) as Node3D
        var gap := victim.position.x - shot.mesh.get_aabb().get_center().x
        check(gap > nearest and gap < farthest, "%s was hit %.2f m in front of its middle" % [target_id, gap])
        print(target_id, " hit ", snappedf(gap, 0.01), " m in front of its middle")
        return
    check(false, "Nobody shot at " + target_id)

## The same for a building, also for the shot that brings it down.
func wall(last: bool):
    await start()
    var guardian: int = main.Spawn("unit_guardian", false, SPOT - Vector2(120, 0))
    var tower: int = main.Build("building_defense_tower", SPOT)
    main.ProcessSimulation(0.1)  # Two steps, so it is drawn before it falls.
    if last: main.Damage(tower, main.BuildingHealth(tower) - 1)
    main.AttackBuilding(guardian, tower)
    var since := 0.0
    for i in 240:
        main.ProcessSimulation(DT)
        var shot := effect(guardian, "unit_guardian", "InfantryShot")
        since = since + DT if shot and shot.visible else 0.0
        if since < 0.12: continue
        check((main.BuildingHealth(tower) == 0) == last, "Wrong health %f" % main.BuildingHealth(tower))
        var gap: float = SPOT.x / 24.0 - shot.mesh.get_aabb().get_center().x
        check(gap > 0.4 and gap < 2.5, "The tower was hit %.2f m in front of its middle, last shot %s" % [gap, last])
        print("tower hit ", snappedf(gap, 0.01), " m in front of its middle, last shot ", last)
        for j in 40: main.ProcessSimulation(DT)
        check(not last or viewport.get_node_or_null("Structure_%d_building_defense_tower" % tower) == null, "The fallen tower's model stayed")
        return
    check(false, "Nobody shot at the tower")

func mission_over():
    await start()
    var hub: int = main.OwnHub()
    var grunt: int = main.Spawn("unit_grunt", false, world.get_node("Building_%d_building_colony_hub" % hub).position + Vector2(0, 110))
    var tower: int = main.Build("building_defense_tower", SPOT)
    var guardian: int = main.Spawn("unit_guardian", false, SPOT - Vector2(120, 0))
    main.AttackBuilding(guardian, tower)
    main.Damage(hub, 300)
    main.Repair(grunt, hub)
    main.get_node("GreyboxCamera").position = world.get_node("Building_%d_building_colony_hub" % hub).position
    for i in 600:
        main.ProcessSimulation(DT)
        var arc := effect(grunt, "unit_grunt", "Welder")
        if arc and arc.visible and main.Flash(guardian) > 0.1: break
    check(main.Working(grunt) and main.Flash(guardian) > 0.1 and main.BuildingFlash(tower) > 0.1, "Expected a Grunt at work and a shot in the air")
    main.KillCommander()
    for i in 40: main.ProcessSimulation(DT)
    check(not main.Working(grunt) and not effect(grunt, "unit_grunt", "Welder").visible, "The Grunt goes on welding after the mission")
    check(main.Flash(guardian) == 0 and main.BuildingFlash(tower) == 0, "A shot hangs in the air after the mission")

func run():
    OS.set_environment("STRATEZONE_UI_SCALE", "0.85")
    root.size = Vector2i(1440, 900)
    main = load("res://scenes/studies/TankShellStudy.tscn").instantiate()
    root.add_child(main)
    main.set_process(false)
    world = main.get_node("WorldRoot")
    viewport = world.get_node("MissionUnits/UnitViewport")
    await impact("unit_medium_tank", 0.8, 3.5)
    await impact("unit_rover", 0.3, 2.5)
    await impact("unit_cadet", 0.1, 0.3)
    await wall(false)
    await wall(true)
    await mission_over()
    main.queue_free()
    await process_frame
    if not errors: print("HITS_PASS")
    quit(1 if errors else 0)
