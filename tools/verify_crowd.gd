extends SceneTree
## The savings that keep a crowd fast, and what they must not break. Needs the imported RTS models.
## Step by hand at 60 and 120 Hz so a slow machine gets the same answer.
const DT := 1.0 / 60.0
const FAR := 0.55
const NEAR := 1.0
const NOWHERE := Vector2(1e6, 1e6)
const STRIDE := {"rifleman": 2.64, "cadet": 2.508, "guardian": 2.3232}
var crowd
var world: Node2D
var viewport: SubViewport
var camera: Camera2D
var errors := 0

func _initialize(): call_deferred("run")

func check(condition: bool, message: String):
    if not condition:
        errors += 1
        push_error(message)

func step(count := 1):
    for i in count: crowd.ProcessSimulation(DT)

func model(unit: Node) -> Node3D:
    return viewport.get_node_or_null(str(unit.name).replace("SimUnit_", "Model_"))

func units() -> Array:
    return world.get_children().filter(func(node): return str(node.name).begins_with("SimUnit_") and node.visible and model(node))

func named_views() -> Array:
    var found := []
    for view in world.get_children():
        if not str(view.name).begins_with("SimUnit_") and not str(view.name).begins_with("Building_"): continue
        for label in view.find_children("*", "Label", false, false):
            if label.visible: found.append(str(view.name))
    return found

# Where a soldier stands on the 3D ground.
func ground(unit: Node2D) -> Vector3:
    return Vector3(unit.position.x, 0, unit.position.y) / 24.0

func effect_of(actor: Node3D) -> Node3D:
    var rifle := actor.get_node_or_null("RifleShot")
    return rifle if rifle else actor.get_node_or_null("InfantryShot")

func clip(unit: Node) -> String:
    return str(model(unit).find_children("*", "AnimationPlayer", true, false)[0].assigned_animation)

# The real mouse is somewhere else the whole time. Only the scene's own pointer may count.
func pointer():
    crowd.Stage(0, 0, 0, NEAR)
    var commander := world.get_node("SimUnit_5_unit_commander")
    var hub = world.get_children().filter(func(node): return str(node.name).ends_with("_building_colony_hub") and node.visible)[0]
    for view in world.get_children():
        if str(view.name).begins_with("SimUnit_") or str(view.name).begins_with("Building_"):
            check(not view.is_processing(), "%s runs its own code every frame" % view.name)
    crowd.set_process(true)
    for target in [[commander, commander.PickCenter], [hub, hub.position]]:
        crowd.TestPointer = target[1]
        await process_frame
        var reads: int = crowd.PointerReads
        for i in 5: await process_frame
        check(crowd.PointerReads - reads == 5, "The mouse was read %d times in 5 frames" % (crowd.PointerReads - reads))
        check(named_views() == [str(target[0].name)], "Pointing at %s named %s" % [target[0].name, named_views()])
    crowd.TestPointer = NOWHERE
    for i in 2: await process_frame
    check(named_views().is_empty(), "Still named after the pointer left: %s" % [named_views()])
    crowd.set_process(false)

# Everybody who runs moves every frame, but from far away only takes 20 poses a second.
func poses(zoom: float, every: int):
    crowd.Stage(300, 0, 0, zoom)
    var running := {}
    var runs := []
    var busiest := 0.0
    for frame in 90:
        step()
        var posed := 0
        var steady := 0
        for unit in units():
            var role := str(unit.name).get_slice("_unit_", 1)
            if not STRIDE.has(role): continue
            var actor := model(unit)
            var player: AnimationPlayer = actor.find_children("*", "AnimationPlayer", true, false)[0]
            if player.assigned_animation != "Run_" + role:
                running.erase(unit)
                continue
            var phase := player.current_animation_position
            if not running.has(unit):
                running[unit] = {"role": role, "phase": phase, "at": actor.position, "frames": 0, "poses": 0, "meters": 0.0, "cycles": 0.0}
                runs.append(running[unit])
                continue
            var run: Dictionary = running[unit]
            run.frames += 1
            steady += 1
            if phase != run.phase:
                posed += 1
                run.poses += 1
                run.cycles += fposmod(phase - run.phase, player.current_animation_length) / player.current_animation_length
            check(actor.position.distance_to(ground(unit)) < 0.001, "The model of %s lags behind him" % unit.name)
            run.meters += actor.position.distance_to(run.at)
            run.phase = phase
            run.at = actor.position
        if steady >= 30: busiest = maxf(busiest, float(posed) / steady)
    runs = runs.filter(func(run): return run.frames >= 24)
    check(runs.size() >= 40, "Only %d soldiers ran long enough" % runs.size())
    for run in runs:
        check(absf(run.poses - float(run.frames) / every) <= 2, "A %s took %d poses in %d frames" % [run.role, run.poses, run.frames])
        # At most one pose behind, which is a tenth of a stride.
        check(absf(run.cycles - run.meters / STRIDE[run.role]) < 0.12, "The feet of a %s slide" % run.role)
    if every > 1: check(busiest > 0 and busiest < 0.6, "%d%% of the crowd changed pose in the same frame" % (busiest * 100))
    print("Zoom ", zoom, ": ", runs.size(), " runs, one pose every ", every, " frames, at most ", int(busiest * 100), "% of them in one frame")

# In a crowd at normal zoom only the skeleton may wait a frame. Small squads and close views stay at 120 Hz.
func fast_poses(count: int, zoom: float, stagger: bool):
    crowd.Stage(count, 0, 0, zoom)
    var previous := {}
    var held := {}
    var samples := 0
    var changes := 0
    var busiest := 0.0
    for frame in 66:
        crowd.ProcessSimulation(DT / 2)
        if frame < 30: continue # Let the blend into the run finish.
        var steady := 0
        var changed := 0
        for unit in units():
            var role := str(unit.name).get_slice("_unit_", 1)
            if not STRIDE.has(role): continue
            var actor := model(unit)
            var player: AnimationPlayer = actor.find_children("*", "AnimationPlayer", true, false)[0]
            if player.assigned_animation != "Run_" + role:
                previous.erase(unit)
                held.erase(unit)
                continue
            var phase := player.current_animation_position
            if previous.has(unit):
                steady += 1
                check(actor.position.distance_to(ground(unit)) < 0.001, "Position lag at 120 Hz for %s" % unit.name)
                if phase != previous[unit]:
                    changed += 1
                    held.erase(unit)
                else:
                    check(not held.has(unit), "%s held a running pose for three frames" % unit.name)
                    held[unit] = true
            previous[unit] = phase
        samples += steady
        changes += changed
        if steady > 0: busiest = maxf(busiest, float(changed) / steady)
    var rate := float(changes) / maxi(samples, 1)
    check(samples > 100, "Too few running samples at 120 Hz")
    check((absf(rate - 0.5) < 0.05 and busiest < 0.65) if stagger else rate == 1.0,
        "Unexpected pose rate %.3f, peak %.3f for %d at zoom %.2f" % [rate, busiest, count, zoom])
    print("120 Hz, %d infantry, zoom %.2f, %d samples, %.1f%% changed, peak %.1f%%" % [count, zoom, samples, rate * 100, busiest * 100])

# When each soldier's muzzle flash appears, by frame. A flash itself always plays at the full rate,
# and there is one for every attack in the simulation. The last one may still be on its way.
func shots(zoom: float, count := 60, hz := 60) -> Dictionary:
    crowd.Stage(count, 0, 0, zoom)
    var lit := {}
    var recoil := {}
    var found := {}
    for frame in 5 * hz:
        crowd.ProcessSimulation(1.0 / hz)
        for unit in units():
            var actor := model(unit)
            var effect := effect_of(actor)
            if not effect: continue
            var player: AnimationPlayer = actor.find_children("*", "AnimationPlayer", true, false)[0]
            if effect.visible and not lit.get(actor.name, false): found.get_or_add(str(actor.name), []).append(frame)
            elif effect.visible: check(player.current_animation_position != recoil[actor.name], "The flash of %s stutters" % actor.name)
            recoil[actor.name] = player.current_animation_position
            lit[actor.name] = effect.visible
    for unit in units():
        if not STRIDE.has(str(unit.name).get_slice("_unit_", 1)): continue
        var attacks: int = crowd.AttacksBy(int(str(unit.name).get_slice("_", 1)))
        var seen: int = found.get(str(model(unit).name), []).size()
        if effect_of(model(unit)) or attacks > 1:
            check(attacks - seen in [0, 1], "%s attacked %d times but fired %d times on screen" % [unit.name, attacks, seen])
    return found

func same_shots():
    var near := shots(NEAR)
    var far := shots(FAR)
    var total := 0
    check(near.size() > 30 and near.size() == far.size(), "%d soldiers fired up close, %d from far away" % [near.size(), far.size()])
    for soldier in near:
        var seen: Array = far.get(soldier, [])
        check(seen.size() == near[soldier].size(), "%s fired %d times up close, %d from far away" % [soldier, near[soldier].size(), seen.size()])
        for i in mini(seen.size(), near[soldier].size()):
            total += 1
            check(absi(seen[i] - near[soldier][i]) <= 3, "Shot %d of %s came %d frames off" % [i, soldier, seen[i] - near[soldier][i]])
    print("Shots compared: ", total)
    var fast := shots(NEAR, 300, 120)
    check(fast.size() > 100, "Too few soldiers fired in the 120 Hz fight")
    print("Soldiers firing at 120 Hz: ", fast.size())

# Coming back into view in the very step of a shot shows it. Coming back a little later does not replay it.
func shot_on_return():
    crowd.Stage(60, 0, 0, FAR)
    var home := camera.position
    var attacks := {}
    for frame in 200:
        step()
        for unit in units():
            var id := int(str(unit.name).get_slice("_", 1))
            if crowd.AttacksBy(id) > attacks.get(id, [0, 0])[0]: attacks[id] = [crowd.AttacksBy(id), frame, str(unit.name)]
    var tried := 0
    for id in attacks:
        if not "rifleman" in attacks[id][2] or tried == 3: continue
        tried += 1
        for late in [0, 6]:
            crowd.Stage(60, 0, 0, FAR)
            camera.position = Vector2(9000, 9000)
            step(attacks[id][1] + late)
            camera.position = home
            var seen := false
            var before: int = crowd.AttacksBy(id)
            for frame in 24:
                step()
                var effect := effect_of(model(world.get_node(attacks[id][2])))
                if effect and effect.visible: seen = true
            check(crowd.AttacksBy(id) == before + (1 if late == 0 else 0), "The replay of %s went differently" % attacks[id][2])
            check(seen == (late == 0), "%s came back %d frames after his shot, and it was %s" % [attacks[id][2], late, "shown" if seen else "not shown"])
    check(tried == 3, "Only %d Riflemen to try" % tried)

# At 25 frames a second a Grunt can stop, and have a building placed, between two poses.
func work_after_walking():
    var tried := 0
    for pixels in [7, 9, 11, 13]:
        for wait in [4, 5, 6]:
            crowd.Stage(0, 0, 0, FAR)
            var grunt := world.get_node("SimUnit_2_unit_grunt")
            for i in 5: crowd.ProcessSimulation(0.04)
            crowd.SelectSingleAt(grunt.PickCenter)
            crowd.CommandSelectedUnits(grunt.position + Vector2(pixels, 0))
            for i in wait: crowd.ProcessSimulation(0.04)
            crowd.EnterPlacementMode("building_power_plant")
            crowd.TryPlaceSelectedBuilding(Vector2(-507, -178))
            var at: Vector2 = grunt.position
            var worked := false
            for i in 6:
                crowd.ProcessSimulation(0.04)
                worked = worked or clip(grunt) == "Work_grunt"
            crowd.CancelPlacementMode()
            if grunt.position != at: continue
            tried += 1
            check(worked, "The Grunt did not react to a building placed after a walk of %d pixels" % pixels)
    check(tried >= 4, "Only %d placements came after the walk" % tried)
    print("Placements after a walk: ", tried)

# Somebody who turned around while out of view has to face the right way at once.
func return_to_view():
    for hidden in [10, 11, 12]:
        crowd.Stage(0, 0, 0, FAR)
        var home := camera.position
        var squad := ["SimUnit_5_unit_commander", "SimUnit_3_unit_guardian", "SimUnit_2_unit_grunt"].map(func(unit): return world.get_node(unit))
        for way in [-300, 300]:
            for unit in squad:
                crowd.SelectSingleAt(unit.PickCenter)
                crowd.CommandSelectedUnits(unit.position + Vector2(way, 0))
            if way > 0: camera.position = Vector2(9000, 9000)
            step(20 if way < 0 else hidden)
        for unit in squad: check(not model(unit).visible, "%s should be out of view" % unit.name)
        camera.position = home
        step()
        for unit in squad:
            var heading := deg_to_rad(unit.HeadingDegrees)
            var facing := model(unit).basis.z
            check(Vector2(facing.x, facing.z).normalized().dot(Vector2(sin(heading), -cos(heading))) > 0.99, "%s came back facing the wrong way" % unit.name)

func run():
    root.size = Vector2i(1280, 800)
    crowd = load("res://scenes/studies/CrowdStudy.tscn").instantiate()
    root.add_child(crowd)
    crowd.set_process(false)
    crowd.UseTestPointer = true
    crowd.TestPointer = NOWHERE
    camera = crowd.get_node("GreyboxCamera")
    world = crowd.get_node("WorldRoot")
    viewport = world.get_node("MissionUnits/UnitViewport")
    crowd.Stage(300, 30, 40, FAR)
    check(crowd.UnitCount() >= 330 and crowd.BuildingCount() >= 40, "The stress crowd is not all there")
    await pointer()
    poses(NEAR, 1)
    poses(FAR, 3)
    fast_poses(300, NEAR, true)
    fast_poses(60, NEAR, false)
    fast_poses(300, 1.5, false)
    same_shots()
    return_to_view()
    shot_on_return()
    work_after_walking()
    crowd.queue_free()
    await process_frame
    if not errors: print("CROWD_PASS")
    quit(1 if errors else 0)
