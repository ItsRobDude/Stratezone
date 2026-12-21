extends "res://../tools/art/verify_rifleman_study.gd"

func scene_path():
    return "res://scenes/studies/RiflemanIndustrialStudy.tscn"

func asset_id():
    return "rifleman_industrial"

func verify_extra(soldier):
    var mesh = soldier.find_children("*", "MeshInstance3D", true, false)[0]
    var arrays = mesh.mesh.surface_get_arrays(0)
    var metrics = JSON.parse_string(FileAccess.get_file_as_string("res://../art/units/rifleman_industrial/study_metrics.json"))
    var triangles = arrays[Mesh.ARRAY_INDEX].size() / 3
    assert(triangles == int(metrics.triangles) and triangles <= 4500, "Candidate triangle receipt and review budget")
    assert(arrays[Mesh.ARRAY_TEX_UV].size() == arrays[Mesh.ARRAY_VERTEX].size(), "Imported surface atlas UV")
    assert(arrays[Mesh.ARRAY_TEX_UV2].size() == arrays[Mesh.ARRAY_VERTEX].size(), "Imported team mask UV2")
    var mask_min = 1.0
    var mask_max = 0.0
    var mask_count = 0
    for uv in arrays[Mesh.ARRAY_TEX_UV2]:
        mask_min = min(mask_min, uv.x)
        mask_max = max(mask_max, uv.x)
        if uv.x > .01: mask_count += 1
    assert(mask_count > 0 and mask_count < arrays[Mesh.ARRAY_VERTEX].size() * .1, "Team mask must remain sparse, not atlas coordinates")
    assert(mask_min < .01 and mask_max > .99, "Both body and team accents must survive export")
    var atlas = mesh.get_active_material(0).get_shader_parameter("surface_atlas")
    assert(atlas.get_width() == 1024 and atlas.get_height() == 1024)
    var original = load("res://assets/models/studies/rifleman/rifleman_study.glb").instantiate()
    var before = original.find_children("*", "Skeleton3D", true, false)[0]
    var after = soldier.find_children("*", "Skeleton3D", true, false)[0]
    for i in range(before.get_bone_count()):
        assert(before.get_bone_name(i) == after.get_bone_name(i))
        assert(before.get_bone_rest(i).is_equal_approx(after.get_bone_rest(i)), "Shared rest skeleton changed")
    original.free()
    var baseline = load("res://assets/models/studies/rifleman/infantry_anims.glb")
    var library = soldier.get_node("SharedAnimations").get_animation_library("")
    for clip in ["rifle_ready_idle", "rifle_aim_idle", "rifle_run"]:
        var before_clip = baseline.get_animation(clip)
        var after_clip = library.get_animation(clip)
        assert(is_equal_approx(before_clip.length, after_clip.length))
        for track in range(before_clip.get_track_count()):
            var path = before_clip.track_get_path(track)
            var bone = str(path.get_subname(0))
            var preserve = clip == "rifle_run" or bone.contains("Hips") or bone.contains("Leg") or bone.contains("Foot") or bone.contains("Toe")
            if not preserve: continue
            var target_track = after_clip.find_track(path, before_clip.track_get_type(track))
            assert(target_track >= 0, "Preserved animation track missing")
            assert(before_clip.track_get_key_count(track) == after_clip.track_get_key_count(target_track))
            for key in range(before_clip.track_get_key_count(track)):
                assert(is_equal_approx(before_clip.track_get_key_time(track,key), after_clip.track_get_key_time(target_track,key)))
                var a = before_clip.track_get_key_value(track,key)
                var b = after_clip.track_get_key_value(target_track,key)
                if a is Vector3: assert(a.distance_to(b) < .00001, "Lower body/run vector changed")
                elif a is Quaternion: assert(abs(a.dot(b)) > .999999, "Lower body/run rotation changed")
                else: assert(a == b)
    print("RIFLEMAN_POSE_VERIFY: original run and ready/aim lower-body keys preserved")
    print("RIFLEMAN_INDUSTRIAL_VERIFY: ", triangles, " triangles, 1k atlas, team UV, shared rest skeleton unchanged")

func capture_extra(study):
    var soldier = study.get_node("Rifleman")
    soldier.find_children("*", "MeshInstance3D", true, false)[0].set_instance_shader_parameter("team_color", Color("46c2cc"))
    var camera = study.get_node("Camera")
    for view in [["godot_side", 90.0], ["godot_rear", 155.0]]:
        var yaw = deg_to_rad(view[1])
        var target = soldier.position + Vector3(0, 1.08, 0) - Vector3(cos(yaw), 0, -sin(yaw)) * .47
        camera.position = target + Vector3(12*sin(yaw), 12, 12*cos(yaw))
        camera.look_at(target)
        if not await output.capture(view[0]): return false
    study.call("SetSpriteCompare")
    if not await output.capture("godot_sprite_angle"): return false
    study.call("SelectClip", "rifle_aim_idle")
    var player = soldier.get_node("SharedAnimations")
    player.seek(0, true); player.speed_scale = 0
    if not await output.capture("godot_aim_sprite_angle"): return false
    study.call("SetClose", true)
    for clip in ["rifle_ready_idle", "rifle_aim_idle", "rifle_run"]:
        study.call("SelectClip", clip)
        for phase in [.0, .25, .5, .75]:
            player.seek(player.current_animation_length * phase, true)
            player.speed_scale = 0
            if not await output.capture("motion_" + clip + "_" + str(int(phase * 100))): return false
    return true
