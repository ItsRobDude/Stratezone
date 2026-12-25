extends Node
## Measures the crowd scene. Start it with tools/crowd_test.ps1, which builds optimized C# first.
## Every row restarts the same fight. --quick only proves that the test itself still works.
const WARMUP := 2.0
const SECONDS := 4.0
const SIZE := Vector2i(1280, 800)  # Steam Deck
# name, infantry, vehicles, buildings, zoom, what moves, "fire" for the worst damage everywhere or "wrecks" for as many as can lie around. After a change to one of these, raise Workload in CrowdStudy.cs.
# The names count the added units. Seven more belong to the mission.
const ROWS := [
    ["mission start", 0, 0, 0, 1.0, ""],
    ["mission start, scrolling", 0, 0, 0, 1.0, "camera"],
    ["40 fighting", 36, 4, 0, 0.55, ""],
    ["112 fighting", 102, 10, 0, 0.55, ""],
    ["112 fighting, normal zoom", 102, 10, 0, 1.0, ""],
    ["330 fighting", 300, 30, 40, 0.55, ""],
    ["330 fighting, scrolling", 300, 30, 40, 0.55, "camera"],
    ["330 fighting, mouse moving", 300, 30, 40, 0.55, "mouse"],
    ["330 fighting, normal zoom", 300, 30, 40, 1.0, ""],
    ["330 fighting, all on fire", 300, 30, 40, 0.55, "fire"],
    ["  the same, normal zoom", 300, 30, 40, 1.0, "fire"],
    ["330 fighting, 20 wrecks", 300, 30, 40, 0.55, "wrecks"],
]
var out := ProjectSettings.globalize_path("res://../artifacts/crowd-test/")
var package := {}
var run_id := ""
var crowd
var camera: Camera2D
var views := {}
var quick := false
var warmup := WARMUP
var seconds := SECONDS

@onready var root := get_tree().root

func _ready():
    # Release templates start the configured scene even when passed --script.
    if OS.has_feature("template") and "--crowd-test" not in OS.get_cmdline_user_args():
        get_tree().change_scene_to_file.call_deferred("res://scenes/main/Main.tscn")
        return
    call_deferred("run")

func git(arguments: Array) -> String:
    var output := []
    var root_dir := ProjectSettings.globalize_path("res://..")
    return output[0].strip_edges() if OS.execute("git", ["-C", root_dir] + arguments, output) == 0 else "unknown"

func receipt() -> Dictionary:
    var engine := Engine.get_version_info()
    return {
        "taken_utc": Time.get_datetime_string_from_system(true),
        "workload": crowd.WorkloadVersion(), "quick": quick,
        "lighting": "Ultra" if crowd.get("UltraLighting") else ("High" if crowd.get("HighLighting") else "Standard"),
        "commit": package.commit if package else git(["rev-parse", "HEAD"]),
        "dirty": package.dirty if package else git(["status", "--porcelain"]) != "",
        "build_id": package.get("id", ""), "target": package.get("target", "editor"),
        "run_id": run_id,
        "os": "%s %s" % [OS.get_distribution_name(), OS.get_version()],
        "processor": OS.get_processor_name(), "graphics": RenderingServer.get_video_adapter_name(),
        "driver": " ".join(OS.get_video_adapter_driver_info()),
        "engine": engine["string"], "build": "exported" if OS.has_feature("template") else "editor",
        "optimized_csharp": crowd.OptimizedCode(),
        "renderer": RenderingServer.get_current_rendering_method(), "api": RenderingServer.get_video_adapter_api_version(),
        "size": "%dx%d" % [root.size.x, root.size.y], "vsync": DisplayServer.window_get_vsync_mode() != DisplayServer.VSYNC_DISABLED,
        "far_zoom_icons": "not built", "warmup_seconds": warmup, "seconds": seconds,
    }

# p99: 99% of the frames took this long or less.
func summary(samples: Array) -> Dictionary:
    var sorted := samples.duplicate()
    sorted.sort()
    var total := 0.0
    for sample in sorted: total += sample
    return {"mean": total / sorted.size(), "p99": sorted[ceili(sorted.size() * 0.99) - 1], "worst": sorted[-1]}

# Restarting the mission rebuilds the terrain and its view.
func watch():
    views = {"map and hud": root.get_viewport_rid()}
    for node in crowd.find_children("*", "SubViewport", true, false):
        if not node.is_queued_for_deletion(): views[str(node.name).replace("Viewport", "").to_lower()] = node.get_viewport_rid()
    for view in views.values(): RenderingServer.viewport_set_measure_render_time(view, true)

func move(what: String, home: Vector2, seconds: float):
    if what == "camera": camera.position = home + Vector2(sin(seconds * 1.67) * 200, 0)
    elif what == "mouse":
        # Across the whole fight and back about once a second, like looking for one soldier.
        var offset := Vector2(sin(seconds * 6.0) * 560, sin(seconds * 8.3) * 330)
        crowd.TestPointer = home + offset / camera.zoom
        var motion := InputEventMouseMotion.new()
        motion.position = Vector2(root.size) / 2 + offset
        root.push_input(motion)

# How many units are on screen, and how many of them as 3D models. Without the models the game shows flat pictures.
func in_view(parent: String, prefix: String) -> int:
    return crowd.get_node(parent).get_children().filter(
        func(node): return str(node.name).begins_with(prefix) and node.visible).size()

func measure(row: Array) -> Dictionary:
    crowd.TestPointer = Vector2(1e6, 1e6)
    crowd.Stage(row[1], row[2], row[3], row[4])
    if row[5] == "fire": crowd.SetFire()
    if row[5] == "wrecks": crowd.LeaveWrecks()
    var home := camera.position
    var begin := Time.get_ticks_usec()
    while Time.get_ticks_usec() - begin < warmup * 1e6:
        move(row[5], home, (Time.get_ticks_usec() - begin) / 1e6)
        await get_tree().process_frame
    watch()
    await get_tree().process_frame
    crowd.ResetAttacks()
    var units: int = crowd.UnitCount()
    var allocated: int = crowd.AllocatedBytes()
    var raw := {"frame_ms": [], "script_ms": [], "simulation_ms": [], "gpu_ms": [], "gc_pause_ms": []}
    var gpu := {}
    var draws := 0.0
    var triangles := 0.0
    var last_pause: float = crowd.TotalGcPauseMs()
    var start := Time.get_ticks_usec()
    var last := start
    while last - start < seconds * 1e6:
        move(row[5], home, (Time.get_ticks_usec() - begin) / 1e6)
        await get_tree().process_frame
        var now := Time.get_ticks_usec()
        raw.frame_ms.append((now - last) / 1000.0)
        last = now
        raw.script_ms.append(crowd.ScriptMs)
        raw.simulation_ms.append(crowd.SimulationMs)
        # The managed runtime reports a cumulative process-wide pause time. Some
        # pauses overlap script_ms, so don't add the two to estimate CPU time.
        var paused: float = crowd.TotalGcPauseMs()
        raw.gc_pause_ms.append(paused - last_pause)
        last_pause = paused
        var total := 0.0
        for view in views:
            var spent := RenderingServer.viewport_get_measured_render_time_gpu(views[view])
            gpu[view] = gpu.get(view, 0.0) + spent
            total += spent
        raw.gpu_ms.append(total)
        draws += Performance.get_monitor(Performance.RENDER_TOTAL_DRAW_CALLS_IN_FRAME)
        triangles += Performance.get_monitor(Performance.RENDER_TOTAL_PRIMITIVES_IN_FRAME)
    var frames: int = raw.frame_ms.size()
    for view in gpu: gpu[view] /= frames
    var result := {
        "name": row[0], "units": units, "units_after": crowd.UnitCount(), "buildings": crowd.BuildingCount(), "zoom": row[4],
        "frames": frames, "gpu_by_view_ms": gpu, "draw_calls": draws / frames, "triangles": triangles / frames,
        "attackers": [crowd.Attackers(false), crowd.Attackers(true)], "attacks": crowd.Attacks(),
        "in_view": in_view("WorldRoot", "SimUnit_"), "models": in_view("WorldRoot/MissionUnits/UnitViewport", "Model_"),
        "garbage_kb_per_frame": (crowd.AllocatedBytes() - allocated) / 1024.0 / frames,
    }
    for key in raw: result[key] = summary(raw[key])
    result["samples"] = raw
    return result

## The newest earlier run that measured the same thing on the same hardware.
func previous(now: Dictionary) -> Dictionary:
    var files := Array(DirAccess.get_files_at(out)).filter(func(file): return file.ends_with(".json"))
    files.sort()
    files.reverse()
    for file in files:
        var old = JSON.parse_string(FileAccess.get_file_as_string(out + file))
        if not old is Dictionary or not old.has("receipt"): continue
        if old.receipt.get("target", "editor") != now.target: continue
        if old.receipt.get("lighting", "Standard") != now.lighting: continue
        var same := true
        for key in ["workload", "quick", "processor", "graphics", "driver", "api", "engine", "build", "optimized_csharp", "renderer", "size", "vsync"]:
            if str(old.receipt.get(key)) != str(JSON.parse_string(JSON.stringify(now[key]))): same = false
        if same: return old
    return {}

func run():
    if OS.has_feature("template"):
        var base := OS.get_executable_path().get_base_dir()
        var stamp = JSON.parse_string(FileAccess.get_file_as_string(base.path_join("build.json")))
        if not stamp is Dictionary or not stamp.has_all(["commit", "dirty", "target", "id"]):
            push_error("Benchmark build.json is missing or incomplete")
            get_tree().quit(1)
            return
        package = stamp
        out = base.path_join("results") + "/"
        for arg in OS.get_cmdline_user_args():
            if arg.begins_with("--run-id="):
                run_id = arg.trim_prefix("--run-id=")
                if not run_id.is_valid_identifier():
                    push_error("Invalid benchmark run ID")
                    get_tree().quit(1)
                    return
    quick = "--quick" in OS.get_cmdline_user_args()
    if quick:
        warmup = 0.2
        seconds = 0.4
    root.size = SIZE
    DisplayServer.window_set_vsync_mode(DisplayServer.VSYNC_DISABLED)
    Engine.max_fps = 0
    crowd = load("res://scenes/studies/CrowdStudy.tscn").instantiate()
    root.add_child(crowd)
    var ultra := "--ultra-lighting" in OS.get_cmdline_user_args()
    if ultra: crowd.SetUltraLighting(true)
    else: crowd.SetHighLighting("--high-lighting" in OS.get_cmdline_user_args())
    crowd.UseTestPointer = true
    camera = crowd.get_node("GreyboxCamera")
    await get_tree().process_frame
    if not crowd.has_node("WorldRoot/MissionTerrain/TerrainViewport"):
        push_error("The 3D terrain is missing. Fetch and import the models first.")
        get_tree().quit(1)
        return
    if DirAccess.make_dir_recursive_absolute(out) != OK:
        push_error("Cannot create benchmark directory " + out)
        get_tree().quit(1)
        return
    var head := receipt()
    print("CROWD Lighting: ", head.lighting)
    var before := previous(head)
    print("CROWD %s, %s, %s, %s C#, commit %s%s" % [head.graphics, head.processor, head.renderer,
        "optimized" if head.optimized_csharp else "UNOPTIMIZED", head.commit.left(7), " plus uncommitted work" if head.dirty else ""])
    if before: print("CROWD compared with the run of %s" % before.receipt.taken_utc)
    print("CROWD %-27s %6s %17s %7s %7s %7s %7s %7s %6s" % ["all times in ms", "frame", "(before, change)", "99%", "worst", "script", "sim", "gpu", "draws"])
    var rows := []
    var timestamp := run_id if run_id else Time.get_datetime_string_from_system(true).replace(":", "").replace("-", "")
    for row in ROWS:
        var result: Dictionary = await measure(row)
        if ultra:
            var ground: Node = crowd.get_node("WorldRoot/MissionTerrain")
            if not crowd.get("UltraLighting") or ground.get("RayTracingFailed") or ground.get("RayDispatches") < 1 or ground.get("ModelRayDispatches") < 1:
                push_error("The requested Ultra pass did not run on " + row[0])
                get_tree().quit(1)
                return
        rows.append(result)
        var change := ""
        for old in (before.rows if before else []):
            if old.name == result.name and old.units == result.units and old.zoom == result.zoom:
                change = "(%.2f, %+d%%)" % [old.frame_ms.mean, roundi((result.frame_ms.mean / old.frame_ms.mean - 1) * 100)]
        print("CROWD %-27s %6.2f %17s %7.2f %7.2f %7.2f %7.2f %7.2f %6d" % [result.name, result.frame_ms.mean, change,
            result.frame_ms.p99, result.frame_ms.worst, result.script_ms.mean, result.simulation_ms.mean, result.gpu_ms.mean, result.draw_calls])
        var slowest: int = result.samples.frame_ms.find(result.frame_ms.worst)
        print("CROWD   managed %.1f KB/frame, longest GC pause total in a frame %.2f ms, %.2f ms in the slowest frame" %
            [result.garbage_kb_per_frame, result.gc_pause_ms.worst, result.samples.gc_pause_ms[slowest]])
        if row[1]: print("CROWD   %d of ours and %d of theirs attacked %d times, %d on screen" % (result.attackers + [result.attacks, result.in_view]))
        if result.models < result.in_view:
            push_error("Only %d of %d units are drawn as 3D models. Fetch and import the models first." % [result.models, result.in_view])
            get_tree().quit(1)
            return
        if row[5] == "wrecks": print("CROWD   %d wrecks still lay there at the end" % crowd.WreckCount())
        if result.units != result.units_after: print("CROWD   the crowd changed from %d to %d units" % [result.units, result.units_after])
        if row[0] in ["330 fighting", "330 fighting, 20 wrecks"] and DisplayServer.get_name() != "headless":
            await RenderingServer.frame_post_draw
            if root.get_texture().get_image().save_png(out + timestamp + (".png" if row[5] == "" else "_wrecks.png")) != OK:
                push_error("Could not write crowd screenshot")
                get_tree().quit(1)
                return
    head["video_memory_mb"] = Performance.get_monitor(Performance.RENDER_VIDEO_MEM_USED) / 1048576
    head["texture_memory_mb"] = Performance.get_monitor(Performance.RENDER_TEXTURE_MEM_USED) / 1048576
    # A remote collector must never pick up a partially written result.
    var final_path := out + timestamp + ".json"
    var file := FileAccess.open(final_path + ".tmp", FileAccess.WRITE)
    if file == null:
        push_error("Could not write crowd receipt")
        get_tree().quit(1)
        return
    file.store_string(JSON.stringify({"receipt": head, "rows": rows}))
    file.close()
    if DirAccess.rename_absolute(final_path + ".tmp", final_path) != OK:
        push_error("Cannot finish benchmark receipt")
        get_tree().quit(1)
        return
    print("CROWD video memory %d MB, textures %d MB" % [head.video_memory_mb, head.texture_memory_mb])
    print("CROWD saved ", out + timestamp + ".json")
    if not "Steam Deck" in head.processor and not "0405" in head.processor and not "0932" in head.processor:
        print("CROWD This finds problems. Only a run on a real Steam Deck counts for the Deck targets.")
    crowd.queue_free()
    # Godot calls it an error to quit in the middle of a sound.
    await get_tree().create_timer(0.3).timeout
    get_tree().quit(0)
