extends SceneTree

const IDS = ["barracks", "power_plant", "defense_tower", "gun_tower", "rocket_tower", "pylon", "extractor_refinery"]
const CaptureCheck = preload("res://../tools/art/capture_check.gd")
var output = CaptureCheck.new()

func _initialize():
    call_deferred("verify")

func verify():
    if not output.begin(self): return
    root.size = Vector2i(1280, 800)
    root.msaa_3d = Viewport.MSAA_4X
    var metrics = JSON.parse_string(FileAccess.get_file_as_string("res://../art/buildings/field_buildings/study_metrics.json"))
    metrics.append_array(JSON.parse_string(FileAccess.get_file_as_string("res://../art/buildings/utility_buildings/study_metrics.json")))
    var definitions = JSON.parse_string(FileAccess.get_file_as_string("res://data/buildings/buildings.json"))
    var paint = load("res://assets/models/studies/field_buildings/field_paint.tres")
    var light = load("res://assets/models/studies/field_buildings/field_light.tres")
    var study = load("res://scenes/studies/FieldBuildingsStudy.tscn").instantiate()
    root.add_child(study); current_scene = study
    for i in range(8): await process_frame
    for i in range(IDS.size()):
        var model = study.get_node(IDS[i])
        assert(metrics[i].id == IDS[i])
        assert(model.scale.is_equal_approx(Vector3.ONE))
        assert(model.find_children("*", "Skeleton3D", true, false).is_empty())
        var meshes = model.find_children("*", "MeshInstance3D", true, false)
        if model is MeshInstance3D: meshes.append(model)
        assert(meshes.size() == int(metrics[i].mesh_parts))
        var tris = 0
        var surfaces = 0
        var bounds = AABB()
        var foundation := PackedVector2Array()
        var first = true
        for mesh in meshes:
            assert(mesh.scale.is_equal_approx(Vector3.ONE))
            var local = model.global_transform.affine_inverse() * mesh.global_transform * mesh.get_aabb()
            bounds = local if first else bounds.merge(local); first = false
            var transform: Transform3D = model.global_transform.affine_inverse() * mesh.global_transform
            var faces: PackedVector3Array = transform * mesh.mesh.get_faces()
            if IDS[i] == "extractor_refinery":
                for j in range(0, faces.size(), 3):
                    var a := Vector2(faces[j].x, faces[j].z)
                    var b := Vector2(faces[j + 1].x, faces[j + 1].z)
                    var c := Vector2(faces[j + 2].x, faces[j + 2].z)
                    assert(not Geometry2D.point_is_inside_triangle(Vector2.ZERO, a, b, c), "Extractor covers terrain center")
                    for edge in [[a,b], [b,c], [c,a]]:
                        assert(Geometry2D.get_closest_point_to_segment(Vector2.ZERO, edge[0], edge[1]).length() > .94,
                            "Extractor must leave the well open")
            for p in faces:
                if absf(p.y) < .003: foundation.append(Vector2(p.x, p.z))
            surfaces += mesh.mesh.get_surface_count()
            for s in range(mesh.mesh.get_surface_count()):
                var material = mesh.get_active_material(s)
                assert(material == paint or material == light, "Persistent shared materials")
                assert(material.vertex_color_use_as_albedo and not material.vertex_color_is_srgb)
                var arrays = mesh.mesh.surface_get_arrays(s)
                if material == paint:
                    assert(arrays[Mesh.ARRAY_TEX_UV] != null and not arrays[Mesh.ARRAY_TEX_UV].is_empty())
                    assert(material.albedo_texture == load("res://assets/models/studies/building_trim/building_trim.png"))
                    assert(material.normal_enabled and material.normal_texture == load("res://assets/models/studies/building_trim/building_relief.png"))
                assert(not arrays[Mesh.ARRAY_COLOR].is_empty())
                tris += arrays[Mesh.ARRAY_INDEX].size() / 3
        assert(tris == int(metrics[i].triangles) and tris <= 6000)
        assert(surfaces == int(metrics[i].surfaces) and surfaces <= 3)
        assert(abs(bounds.position.y) < .003)
        assert(abs(bounds.size.x - metrics[i].dimensions[0]) < .003)
        assert(abs(bounds.size.y - metrics[i].dimensions[2]) < .003)
        assert(abs(bounds.size.z - metrics[i].dimensions[1]) < .003)
        var id = "building_" + IDS[i]
        var record = definitions.records.filter(func(b): return b.id == id)[0]
        var shape = record.footprint[0]
        var targets := PackedVector2Array()
        if shape.shape == "polygon":
            for v in shape.points: targets.append(Vector2(v.x, v.y))
            for p in foundation:
                assert(Geometry2D.is_point_in_polygon(p * .999, targets), "Foundation extends past " + id)
        else:
            assert(shape.size.x == metrics[i].footprint_m[0] and shape.size.y == metrics[i].footprint_m[1])
            for corner in [Vector2.ONE, -Vector2.ONE, Vector2(1,-1), Vector2(-1,1)]:
                targets.append(Vector2(shape.center.x, shape.center.y) + corner * Vector2(shape.size.x, shape.size.y) * .5)
        for target in targets:
            assert(Array(foundation).any(func(p): return p.distance_to(target) < .005), "Missing ground corner on " + id)
        if IDS[i] in ["gun_tower", "rocket_tower"]:
            assert(abs(model.get_node("Turret").position.y - metrics[i].turret_pivot_z_m) < .003)
        print("FIELD_BUILDING: ", IDS[i], " triangles=", tris, " surfaces=", surfaces, " meters=", bounds.size)
    if not await output.capture("lineup"): return
    for i in IDS.size():
        study.call("SetView", i + 2 if i < 5 else i + 3); study.call("SetYaw", 35.0)
        if not await output.capture(IDS[i] + "_front"): return
        study.call("SetYaw", 215.0)
        if not await output.capture(IDS[i] + "_rear"): return
    study.call("SetView", 7); study.call("SetYaw", 20.0)
    if not await output.capture("defenses"): return
    var base_before = study.get_node("gun_tower/Body").global_transform
    study.call("SetTurretAngle", 65.0)
    assert(study.get_node("gun_tower/Body").global_transform.is_equal_approx(base_before))
    assert(abs(study.get_node("gun_tower/Turret").rotation_degrees.y - 65) < .01)
    if not await output.capture("turrets_rotated"): return
    study.call("SetTurretAngle", 0.0)
    study.call("SetView", 1); study.call("SetYaw", 0.0); study.call("SetSize", 59.375)
    if not await output.capture("far_lineup"): return
    print("FIELD_BUILDINGS_PASS: counts, budgets, linear shared colors, dimensions, footprints, origins and turret pivots")
    output.finish("field_buildings")
