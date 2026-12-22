extends RefCounted
## Opens First Landing's enemy wall, for checks that need to get past it.
## `open` does it the way a player does, and the enemy sends help. `drop` skips the fight.

const PYLON := Vector2(650, 78)
const WAITING := Vector2(505, 0)

## Brings `unit` up to the wall, then has the starting Guardian shoot the forward Pylon over it.
## The enemy rebuilds the Pylon after about 28 seconds, so move on straight away.
static func open(main, unit: Node2D) -> bool:
    var world = main.get_node("WorldRoot")
    var camera = main.get_node("GreyboxCamera")
    var guardian = world.get_node("SimUnit_3_unit_guardian")
    if unit != guardian: _order(main, camera, unit, WAITING)
    _order(main, camera, guardian, PYLON)
    camera.position = PYLON
    var attacking := false
    for i in 900:
        main.ProcessSimulation(0.05)
        var pylon = _pylon(world)
        if attacking and (pylon == null or pylon.is_queued_for_deletion()): return true
        # The first order was a plain move, given before the Pylon had been seen.
        if pylon and not attacking and guardian.position.x > 480:
            main.SelectSingleAt(guardian.position)
            main.CommandSelectedUnits(PYLON)
            attacking = true
    return false

## Brings `unit` up to the wall, then removes the forward Pylon without anyone attacking it.
static func drop(main, unit: Node2D) -> bool:
    var camera = main.get_node("GreyboxCamera")
    _order(main, camera, unit, WAITING)
    for i in 400:
        if unit.position.distance_to(WAITING) < 20: break
        main.ProcessSimulation(0.05)
    var dropped: bool = main.DebugDestroyBuildingAt(PYLON)
    main.ProcessSimulation(0.05)
    return dropped

static func _order(main, camera, unit: Node2D, to: Vector2):
    camera.position = unit.position
    main.ProcessSimulation(0.01)
    main.SelectSingleAt(unit.position)
    main.CommandSelectedUnits(to)

static func _pylon(world):
    for node in world.get_node("MissionUnits/UnitViewport").get_children():
        if str(node.name).match("Structure_*_building_pylon") and node.position.distance_to(Vector3(PYLON.x, 0, PYLON.y) / 24) < 0.01:
            return node
    return null