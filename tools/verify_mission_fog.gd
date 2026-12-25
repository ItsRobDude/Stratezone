extends SceneTree
## Render two contrasting surfaces beneath frozen clouds. Hidden ground must look identical.
var stage
var errors := 0

func _initialize(): call_deferred("run")

func check(ok: bool, message: String):
    if not ok:
        errors += 1
        push_error(message)

func capture(surface: Polygon2D, color: Color, fog: Node2D, time: float) -> Image:
    surface.color = color
    fog.material.set_shader_parameter("photo_time", time)
    await process_frame
    await RenderingServer.frame_post_draw
    return root.get_texture().get_image()

func inspect_map(mission: String, center: Vector2, discover: Vector2):
    stage.Open(mission)
    if stage.HasHills(): stage.Reveal(center, 255)
    for i in 5:
        stage.Look(center, 0.8)
        await process_frame
    var world := stage.get_node("WorldRoot") as Node2D
    var fog := world.get_node("FogOfWarView") as Node2D
    var surface := Polygon2D.new()
    surface.polygon = PackedVector2Array([Vector2(-6000, -6000), Vector2(6000, -6000), Vector2(6000, 6000), Vector2(-6000, 6000)])
    world.add_child(surface)
    world.move_child(surface, fog.get_index())
    var coverage: Texture2D = fog.material.get_shader_parameter("coverage")
    var mask := coverage.get_image()
    var mapping: Vector4 = fog.material.get_shader_parameter("mapping")
    var inverse := fog.get_global_transform_with_canvas().affine_inverse()
    var red := await capture(surface, Color.RED, fog, 0.0)
    var green := await capture(surface, Color.GREEN, fog, 0.0)
    var later := await capture(surface, Color.GREEN, fog, 5.0)
    var hidden := 0
    var clear := 0
    var leaked := 0
    var moving := 0
    var missed := 0
    var hidden_ground := 0
    for y in range(0, red.get_height(), 3):
        for x in range(0, red.get_width(), 3):
            var at := inverse * Vector2(x + 0.5, y + 0.5)
            # The coverage texture stores each projected map column in one row.
            var column := clampi(floori((at.x - mapping.x) * mapping.z * mask.get_height()), 0, mask.get_height() - 1)
            var row := clampi(floori((at.y - mapping.y) * mapping.w * mask.get_width()), 0, mask.get_width() - 1)
            var opaque := mask.get_pixel(row, column).r > 0.99
            var difference := absf(red.get_pixel(x, y).r - green.get_pixel(x, y).r)
            if opaque:
                hidden += 1
                if difference > 0.005: leaked += 1
            elif difference > 0.99: clear += 1
            if absf(green.get_pixel(x, y).b - later.get_pixel(x, y).b) > 0.02: moving += 1
            if x % 24 == 0 and y % 24 == 0 and not stage.Explored(stage.UnderPointer(at)):
                hidden_ground += 1
                if not opaque: missed += 1
    check(hidden > 10000 and clear > 1000 and hidden_ground > 100, "Need both hidden and clear ground")
    check(leaked == 0 and missed == 0, "%d leaks, %d missed hidden locations" % [leaked, missed])
    check(moving > 100, "The cloud edge did not move")
    var original := mask.get_data()
    stage.Look(center + Vector2(210, 0), 1.2)
    await process_frame
    check(original == coverage.get_image().get_data(), "Moving the camera changed exploration")
    stage.Reveal(discover, 250)
    stage.Look(center, 0.8)
    await RenderingServer.frame_post_draw
    var updated: Texture2D = fog.material.get_shader_parameter("coverage")
    check(updated.get_rid() == coverage.get_rid(), "Exploring replaced the texture")
    var new_mask := updated.get_image().get_data()
    var uncovered := 0
    var covered := 0
    for i in mask.get_width() * mask.get_height():
        if original[i] > new_mask[i]: uncovered += 1
        if original[i] < new_mask[i]: covered += 1
    check(uncovered > 100 and covered == 0, "New exploration must only uncover ground")
    print("%s, %d hidden, %d clear, %d moving, %d leaks, %d missed of %d concealed map samples, %d new texels" %
        [mission, hidden, clear, moving, leaked, missed, hidden_ground, uncovered])
    surface.queue_free()
    await process_frame

func run():
    root.size = Vector2i(1280, 800)
    stage = load("res://scenes/studies/HighGroundStudy.tscn").instantiate()
    root.add_child(stage)
    await process_frame
    await inspect_map("mission_first_landing", Vector2(-200, 0), Vector2(390, 150))
    await inspect_map("mission_wells_at_the_ridge", Vector2(-1100, -950), Vector2(-720, -650))
    stage.queue_free()
    await process_frame
    if not errors: print("MISSION_FOG_PASS")
    quit(1 if errors else 0)
