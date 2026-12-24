extends SceneTree
## Photographs a mission's map as the game draws it: the whole map, then every place worth a look. Run it with
##   pwsh -NoProfile -File tools/godot.ps1 -Check -Script res://../tools/map_photo.gd -UserArgsJson '["mission_wells_at_the_ridge"]'
## More arguments: a zoom ("zoom=0.55"), "bridges=broken", "lighting=high" and your own spots ("ford=-560,-120").
## The pictures land in artifacts/map-photos/<mission>/.

const SIZE := Vector2i(1600, 900)

func _initialize():
    call_deferred("run")

func run():
    var mission := "mission_first_landing"
    var zoom := 1.0
    var broken := false
    var lighting := "standard"
    var spots := {}
    for argument in OS.get_cmdline_user_args():
        var parts: PackedStringArray = argument.split("=")
        if parts.size() == 1: mission = argument
        elif parts[0] == "zoom": zoom = parts[1].to_float()
        elif parts[0] == "bridges": broken = parts[1] == "broken"
        elif parts[0] == "lighting": lighting = parts[1].to_lower()
        else: spots[parts[0]] = Vector2(parts[1].split(",")[0].to_float(), parts[1].split(",")[1].to_float())
    if lighting not in ["standard", "high"]:
        push_error("Use lighting=standard or lighting=high")
        quit(1)
        return
    root.size = SIZE
    var stage = load("res://scenes/studies/MapPhoto.tscn").instantiate()
    root.add_child(stage)
    await process_frame
    stage.Open(mission)
    stage.SetHighLighting(lighting == "high")
    # Keep the lake at the same instant for before/after comparisons.
    var terrain := stage.get_node_or_null("WorldRoot/MissionTerrain") as Sprite2D
    if terrain and terrain.material is ShaderMaterial:
        terrain.material.set_shader_parameter("photo_time", 0.)
    if broken: stage.BreakBridges()
    var folder := ProjectSettings.globalize_path("res://../artifacts/map-photos/%s/" % mission)
    if lighting == "high": folder += "high/"
    DirAccess.make_dir_recursive_absolute(folder)
    if spots.is_empty():
        await shoot(stage, Vector2.ZERO, 0.0, folder + "whole.png")
        spots = stage.Places()
    for spot in spots:
        await shoot(stage, spots[spot], zoom, folder + "%s.png" % spot)
    print("Map photos: %s" % folder)
    quit(0)

func shoot(stage: Node, at: Vector2, zoom: float, path: String):
    # The 3D pictures under and over the map are one frame behind the camera.
    for frame in range(4):
        stage.Look(at, zoom)
        await process_frame
    await RenderingServer.frame_post_draw
    root.get_texture().get_image().save_png(path)
