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
    check(units.get_camera_3d().environment.ssao_enabled == high, "Unexpected unit occlusion setting")
    check(terrain.msaa_3d == (Viewport.MSAA_4X if high else Viewport.MSAA_2X), "Unexpected terrain sampling")
    check(terrain.get_camera_3d().near == units.get_camera_3d().near, "Shadow ranges disagree")
    var lake := terrain.get_parent().material != null
    check(terrain.has_node("LakeReflection") == (lake and high), "Unexpected reflection viewport")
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
    camera.cull_mask = layers
    if mirror:
        check(reflection.get_data() == mirror.get_texture().get_image().get_data(), "An idle lake redrew its reflection")
        mirror.get_camera_3d().cull_mask = 1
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

func missions(high: bool):
    print("High lighting: ", high)
    stage.SetHighLighting(high)
    stage.Open("mission_first_landing")
    await look(stage.Places()["landing"], 1.)
    var meadow := lighting()
    check(stage.get_node("WorldRoot/MissionTerrain").material == null, "Dry meadow has a ripple pass")
    stage.Open("mission_wells_at_the_ridge")
    var places: Dictionary = stage.Places()
    await motion("west, far", places["bridge_central_isle_west"], .55, true)
    check(not meadow.is_equal_approx(lighting()), "The two levels have the same sun")
    await motion("east, near", places["bridge_central_isle_east"], 1.8, true)
    stage.BreakBridges()
    await motion("east, broken", places["bridge_central_isle_east"], 1., false)
    await pan(places["bridge_central_isle_east"])
    stage.Open("mission_first_landing")
    await look(stage.Places()["landing"], 1.)
    check(meadow.is_equal_approx(lighting()), "Loading the meadow again kept the Ridge sun")

func run():
    root.size = Vector2i(1280, 800)
    OS.set_environment("STRATEZONE_MISSION_ID", "mission_wells_at_the_ridge")
    stage = load("res://scenes/studies/MapPhoto.tscn").instantiate()
    root.add_child(stage)
    await process_frame
    lighting() # Both viewports should start with the Ridge sun even before the first reload.
    await missions(false)
    await missions(true)
    stage.Open("mission_wells_at_the_ridge")
    var at: Vector2 = stage.Places()["bridge_central_isle_west"]
    for high in [true, false, true, false]:
        stage.SetHighLighting(high)
        await look(at, 1.)
        lighting()
    quit(1 if failures else 0)
