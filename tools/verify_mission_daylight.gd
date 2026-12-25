extends SceneTree
## Rendered regression. Run with tools/godot.ps1 -Check -Script res://../tools/verify_mission_daylight.gd

var failures := 0
var stage: Node

func _initialize():
    call_deferred("run")

func check(ok: bool, message: String):
    if not ok:
        failures += 1
        push_error(message)

func look(at: Vector2, zoom: float):
    for frame in range(4):
        stage.Look(at, zoom)
        await process_frame
    await RenderingServer.frame_post_draw

func lighting() -> Vector3:
    var terrain := stage.get_node("WorldRoot/MissionTerrain/TerrainViewport") as SubViewport
    var units := stage.get_node("WorldRoot/MissionUnits/UnitViewport") as SubViewport
    var high: bool = stage.get("HighLighting")
    var ultra: bool = stage.get("UltraLighting")
    check((terrain.get_camera_3d().compositor != null) == ultra, "Incorrect terrain compositor")
    check((units.get_camera_3d().compositor != null) == ultra, "Incorrect model compositor")
    if ultra:
        check(not terrain.get_parent().get("RayTracingFailed") and terrain.get_parent().get("RayDispatches") > 0, "Terrain rays did not run")
        check(terrain.get_parent().get("ModelRayDispatches") > 0, "Model rays did not run")
        check(units.get_parent().get("RayPipelineBuilds") == 1, "Changing maps or lighting rebuilt the shader pipelines")
    check(units.get_camera_3d().environment.ssao_enabled == high, "Unexpected unit occlusion setting")
    check(terrain.msaa_3d == (Viewport.MSAA_4X if high else Viewport.MSAA_2X), "Unexpected terrain sampling")
    check(terrain.get_camera_3d().near == units.get_camera_3d().near, "Shadow ranges disagree")
    var lake := terrain.get_parent().material != null
    check(terrain.has_node("LakeReflection") == (lake and high), "Unexpected reflection viewport")
    if lake and high:
        var reflection := terrain.get_node("LakeReflection") as SubViewport
        check((reflection.get_camera_3d().compositor != null) == ultra, "Incorrect reflection compositor")
        check((reflection.get_camera_3d().cull_mask == 0) == ultra, "Ultra drew both lake passes")
    if ultra:
        check((terrain.get_parent().get("LakeRayDispatches") > 0) == lake, "Unexpected lake tracing state")
    for light in ["Sun", "SkyFill"]:
        var a := terrain.get_node(light) as DirectionalLight3D
        var b := units.get_node(light) as DirectionalLight3D
        check(a.basis.is_equal_approx(b.basis) and a.light_color == b.light_color and a.light_energy == b.light_energy,
            "Ground and troops disagree on " + light)
    return terrain.get_node("Sun").basis.z

func motion(label: String, at: Vector2, zoom: float, intact: bool):
    await look(at, zoom)
    var terrain := stage.get_node("WorldRoot/MissionTerrain/TerrainViewport") as SubViewport
    var mask := terrain.get_texture().get_image()
    var passes: int = terrain.get_parent().get("RayDispatches")
    var reflections: int = terrain.get_parent().get("LakeRayDispatches")
    var model_builds: int = terrain.get_parent().get("ModelRayBuilds")
    var first := root.get_texture().get_image()
    # If Align redraws the ground, this empty camera will replace it while the water runs.
    var camera := terrain.get_camera_3d()
    var layers := camera.cull_mask
    camera.cull_mask = 0
    var mirror := terrain.get_node_or_null("LakeReflection") as SubViewport
    var reflection: Image
    if mirror:
        check(mirror.find_world_3d() == terrain.find_world_3d(), "Lake sees the wrong world")
        reflection = mirror.get_texture().get_image()
        check(reflection.get_used_rect().has_area(), "Reflection is empty")
        mirror.get_camera_3d().cull_mask = 0
    await look(at, zoom)
    await create_timer(.65).timeout
    await RenderingServer.frame_post_draw
    var second := root.get_texture().get_image()
    check(mask.get_data() == terrain.get_texture().get_image().get_data(), "Water changed the cached 3D terrain")
    check(terrain.get_parent().get("RayDispatches") == passes, "Idle water traced another frame")
    check(terrain.get_parent().get("LakeRayDispatches") == reflections, "Idle water traced another reflection")
    check(terrain.get_parent().get("ModelRayBuilds") == model_builds, "Idle water rebuilt the model ray scene")
    camera.cull_mask = layers
    if mirror:
        check(reflection.get_data() == mirror.get_texture().get_image().get_data(), "An idle lake redrew its reflection")
        mirror.get_camera_3d().cull_mask = 0 if stage.get("UltraLighting") else 1
    var moving := 0
    var dry := 0
    var deck := 0
    for y in range(0, first.get_height(), 4):
        for x in range(0, first.get_width(), 4):
            var visible_water := mask.get_pixel(x, y).a < .99
            if abs(x - first.get_width()/2) < 32 and abs(y - first.get_height()/2) < 16 and visible_water:
                deck += 1
            if first.get_pixel(x, y) == second.get_pixel(x, y): continue
            if visible_water: moving += 1
            else: dry += 1
    print("%s: %d moving lake samples, %d moving opaque samples, %d exposed under the crossing" % [label, moving, dry, deck])
    check(moving > 100, "No visible ripples at " + label)
    check(dry == 0, "Movement outside the lake at " + label)
    check(deck == 0 if intact else deck > 50, "Water mask disagrees with bridge state at " + label)

# At normal zoom a 48-pixel pan moves the same water 48 pixels left. Compare the change between two
# instants so differences in the cached shadow map as the camera moves cannot pass for a wave.
func wave_change(at: Vector2) -> Array[Image]:
    var material := stage.get_node("WorldRoot/MissionTerrain").material as ShaderMaterial
    var frames: Array[Image] = []
    for t in [0., 1.]:
        material.set_shader_parameter("photo_time", t)
        await look(at, 1.)
        frames.append(root.get_texture().get_image())
    return frames

func pan(at: Vector2):
    var a := await wave_change(at)
    var b := await wave_change(at + Vector2(48, 0))
    var moving := 0
    var aligned := 0
    for y in range(0, a[0].get_height(), 4):
        for x in range(48, a[0].get_width(), 4):
            var before := a[0].get_pixel(x, y).b - a[1].get_pixel(x, y).b
            if abs(before) < .025: continue
            var after := b[0].get_pixel(x - 48, y).b - b[1].get_pixel(x - 48, y).b
            moving += 1
            if abs(before - after) < .01: aligned += 1
    print("Pan: %d of %d moving samples stayed on the lake" % [aligned, moving])
    check(moving > 100 and aligned > .95 * moving, "Ripples moved with the camera")

func missions(high: bool, ultra := false):
    print("High lighting: ", high, " with RT: ", ultra)
    if ultra: stage.SetUltraLighting(true)
    else: stage.SetHighLighting(high)
    stage.Open("mission_first_landing")
    await look(stage.Places()["landing"], 1.)
    var meadow := lighting()
    check(stage.get_node("WorldRoot/MissionTerrain").material == null, "Dry meadow has a ripple pass")
    stage.Open("mission_wells_at_the_ridge")
    check(stage.get("UltraLighting") == ultra, "Mission switch changed ray tracing")
    var places: Dictionary = stage.Places()
    await motion("west, far", places["bridge_central_isle_west"], .55, true)
    check(not meadow.is_equal_approx(lighting()), "The two levels have the same sun")
    var ground := stage.get_node("WorldRoot/MissionTerrain")
    var terrain_builds: int = ground.get("TerrainRayBuilds")
    # Moving between bridges changes the visible models at the edges of the camera.
    await motion("east, near", places["bridge_central_isle_east"], 1.8, true)
    check(ground.get("TerrainRayBuilds") == terrain_builds, "Camera motion rebuilt the terrain ray scene")
    stage.BreakBridges()
    await motion("east, broken", places["bridge_central_isle_east"], 1., false)
    if ultra: check(ground.get("TerrainRayBuilds") > terrain_builds, "Collapsed bridge left the terrain ray scene stale")
    await pan(places["bridge_central_isle_east"])
    stage.Open("mission_first_landing")
    await look(stage.Places()["landing"], 1.)
    check(meadow.is_equal_approx(lighting()), "Loading the meadow again kept the Ridge sun")

# A successful pipeline bind alone does not prove that the rays affected the picture.
func compare_ultra():
    stage.Open("mission_wells_at_the_ridge")
    var at := Vector2(180, -347)
    var terrain := stage.get_node("WorldRoot/MissionTerrain/TerrainViewport") as SubViewport
    var units := stage.get_node("WorldRoot/MissionUnits/UnitViewport") as SubViewport
    await look(at, 1.47)
    var high := terrain.get_texture().get_image()
    var actors := units.get_texture().get_image()
    stage.SetUltraLighting(true)
    await look(at, 1.47)
    lighting()
    var ultra := terrain.get_texture().get_image()
    var changed := 0
    var mask_errors := 0
    for y in range(0, high.get_height(), 4):
        for x in range(0, high.get_width(), 4):
            var a := high.get_pixel(x,y)
            var b := ultra.get_pixel(x,y)
            if abs(a.g - b.g) > .02: changed += 1
            if a.a != b.a: mask_errors += 1
    print("RT changed ", changed, " terrain samples, ", mask_errors, " changed lake alpha values")
    check(changed > 1000 and mask_errors == 0, "Ray lighting failed to shade the bank or changed the wave mask")
    var lit := units.get_texture().get_image()
    check(lit.get_data() != actors.get_data(), "Model lighting produced no change")
    for y in range(0, lit.get_height(), 4):
        for x in range(0, lit.get_width(), 4):
            if lit.get_pixel(x,y).a != actors.get_pixel(x,y).a:
                check(false, "Model rays changed transparency")
                return
    stage.SetUltraLighting(false)
    await look(at, 1.47)
    check(terrain.get_texture().get_image().get_data() == high.get_data(), "Leaving Ultra changed High")
    check(units.get_texture().get_image().get_data() == actors.get_data(), "Leaving Ultra changed High models")

# Travel in both directions, including subpixel scrolls and negative grid offsets.
# A different zoom forces a fresh trace for a reference at exactly the same endpoint.
func terrain_pan():
    var terrain := stage.get_node("WorldRoot/MissionTerrain/TerrainViewport") as SubViewport
    var at := Vector2(180, -347)
    var zoom := 1.47
    await look(at, zoom)
    for step in [Vector2(-.22, .41), Vector2(-56, 80), Vector2(-26.7, 52.4)]:
        await look(at + step, zoom)
    var moved := terrain.get_texture().get_image()
    var stop := at + Vector2(-26.7, 52.4)
    await look(stop, .55)
    await look(stop, zoom)
    var fresh := terrain.get_texture().get_image()
    var samples := 0
    var difference := 0.
    var mask_errors := 0
    for y in range(0, moved.get_height(), 4):
        for x in range(0, moved.get_width(), 4):
            var a := moved.get_pixel(x, y)
            var b := fresh.get_pixel(x, y)
            if a.a != b.a: mask_errors += 1
            difference += absf(a.r-b.r) + absf(a.g-b.g) + absf(a.b-b.b)
            samples += 1
    var mean := difference * 255. / (3 * samples)
    print("Ultra pan vs fresh trace: ", mean, " mean channel error of 255, ", mask_errors, " alpha changes")
    check(mean < 1. and mask_errors == 0, "Reused terrain light disagrees with the current view")
    # No overlap. Neither the intervening camera nor the previous view may leak into this one.
    await look(stop + Vector2(1450, 120), zoom)
    await look(stop, zoom)
    check(terrain.get_texture().get_image().get_data() == fresh.get_data(), "Stale light after a camera cut")
    # The last workgroup extends beyond the image on both axes. Exercise that
    # partial tile, then verify that resizing back discarded the old grid.
    var original := root.size
    root.size = Vector2i(1253, 781)
    await look(stop, zoom)
    var odd := terrain.get_texture().get_image()
    check(odd.get_size() == root.size and odd.get_used_rect().has_area(), "Missing resized terrain")
    await look(stop + Vector2(4, -2), zoom)
    root.size = original
    await look(stop, zoom)
    check(terrain.get_texture().get_image().get_data() == fresh.get_data(), "Stale light after a resize")
    lighting()

func moving_reflections():
    stage.queue_free()
    await process_frame
    stage = load("res://scenes/studies/HighGroundStudy.tscn").instantiate()
    root.add_child(stage)
    await process_frame
    stage.Open("mission_wells_at_the_ridge")
    stage.SetUltraLighting(true)
    var at := Vector2(-466, 50)
    var ground := stage.get_node("WorldRoot/MissionTerrain")
    var mirror := ground.get_node("TerrainViewport/LakeReflection") as SubViewport
    await look(at, 1.75)
    var empty := mirror.get_texture().get_image()
    # A hidden model never enters the ray scene. Revealing it must update the reflection while the
    # terrain camera stays put, even when neither the bridge geometry nor the water mask changed.
    var tank: int = stage.Spawn("unit_medium_tank", true, Vector2(-470, 40))
    stage.call("SyncWorldViews")
    await look(at, 1.75)
    check(mirror.get_texture().get_image().get_data() == empty.get_data(), "Unexplored enemy leaked into reflection")
    stage.Reveal(at, 900)
    stage.call("SyncWorldViews")
    await look(at, 1.75)
    var present := mirror.get_texture().get_image()
    check(present.get_data() != empty.get_data(), "Revealed tank missing from reflection")
    # A small pan keeps the same models in view. Both indexes should survive it.
    var steady_land: int = ground.get("TerrainRayBuilds")
    var steady_models: int = ground.get("ModelRayBuilds")
    await look(at + Vector2(4, 0), 1.75)
    await look(at, 1.75)
    check(ground.get("TerrainRayBuilds") == steady_land and ground.get("ModelRayBuilds") == steady_models,
        "Small camera pan rebuilt unchanged ray geometry")
    check(present.get_data() == mirror.get_texture().get_image().get_data(), "Returning the camera changed the reflection")
    var terrain_passes: int = ground.get("RayDispatches")
    var lake_passes: int = ground.get("LakeRayDispatches")
    var terrain_builds: int = ground.get("TerrainRayBuilds")
    var model_builds: int = ground.get("ModelRayBuilds")
    stage.Move(tank, Vector2(-240, 40))
    for i in 45: stage.ProcessSimulation(1. / 60.)
    await look(at, 1.75)
    check(stage.Place(tank).x > -455, "The tank did not move")
    check(ground.get("LakeRayDispatches") > lake_passes and present.get_data() != mirror.get_texture().get_image().get_data(),
        "Tank moved without updating its reflection")
    check(ground.get("RayDispatches") == terrain_passes, "Moving actors forced a terrain redraw")
    check(terrain_builds > 0 and ground.get("TerrainRayBuilds") == terrain_builds, "Moving actors rebuilt the terrain ray scene")
    check(model_builds > 0 and ground.get("ModelRayBuilds") > model_builds, "Moving actors left stale ray geometry")
    check(not ground.get("RayTracingFailed"), "Moving ray scene failed")

func run():
    root.size = Vector2i(1280, 800)
    OS.set_environment("STRATEZONE_MISSION_ID", "mission_wells_at_the_ridge")
    stage = load("res://scenes/studies/MapPhoto.tscn").instantiate()
    root.add_child(stage)
    await process_frame
    lighting() # Both viewports should start with the Ridge sun even before the first reload.
    await missions(false)
    await missions(true)
    var rd := RenderingServer.get_rendering_device()
    var supported := rd != null and RenderingServer.get_current_rendering_method() == "forward_plus" and rd.has_feature(RenderingDevice.SUPPORTS_RAYTRACING_PIPELINE)
    if supported:
        await compare_ultra()
        stage.SetUltraLighting(true)
        await terrain_pan()
        await missions(true, true)
    else:
        stage.SetUltraLighting(true)
        check(stage.get("HighLighting") and not stage.get("UltraLighting"), "Unsupported Ultra must use High")
        print("Hardware ray tracing unavailable, verified High fallback")
    stage.Open("mission_wells_at_the_ridge")
    var at: Vector2 = stage.Places()["bridge_central_isle_west"]
    for high in [true, false, true, false]:
        stage.SetHighLighting(high)
        await look(at, 1.)
        lighting()
    if supported: await moving_reflections()
    quit(1 if failures else 0)
