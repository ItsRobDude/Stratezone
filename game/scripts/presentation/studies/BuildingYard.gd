extends Node3D
## Orbitable review of actual exports. No mission state or collision proxies.

const MODELS := "res://assets/models/studies/"
const BUILDINGS := ["colony_hub", "barracks", "power_plant", "defense_tower", "gun_tower", "rocket_tower", "pylon", "extractor_refinery"]
const VIEWS := [1, 2, 3, 4, 5, 6, 8, 9] # 7 frames the three tower variants.
const BASES := [Vector2(-6, -3), Vector2(2.1, -3.45), Vector2(8.5, -2.7),
                Vector2(0.65, 5.12), Vector2(5.36, 5.12), Vector2(10.05, 5.12),
                Vector2(12.03, -3.75), Vector2(16.55, -2.54)]
const HEIGHTS := [3.2, 1.5, 2.15, 2.36, 2.65, 2.65, 3.0, 1.12]
const SIZES := [15.2, 9.6, 7.4, 6.7, 7.55, 7.55, 6.55, 7.6]

var yaw := 0.0
var focus := Vector3.ZERO
var sweep := false
var elapsed := 0.0
var buildings: Array[Node3D] = []
var squad := Node3D.new()
@onready var camera: Camera3D = $Camera


func _ready():
    get_viewport().msaa_3d = Viewport.MSAA_4X
    var sky := Environment.new()
    sky.ambient_light_source = Environment.AMBIENT_SOURCE_COLOR
    sky.ambient_light_color = Color("dfedff")
    sky.ambient_light_energy = 0.64
    camera.environment = sky
    for i in BUILDINGS.size():
        var path := "colony_hub/colony_hub_study.glb" if i == 0 else "field_buildings/%s.glb" % BUILDINGS[i]
        var model := load(MODELS + path).instantiate() as Node3D
        model.name = BUILDINGS[i]
        add_child(model)
        model.position = Vector3(BASES[i].x, 0, BASES[i].y)
        buildings.append(model)
    squad.name = "ScaleReferences"
    add_child(squad)
    var rover := load("res://scenes/studies/RoverRts.tscn").instantiate() as Node3D
    squad.add_child(rover)
    rover.position = Vector3(-8.27, 0, 6.43)
    rover.rotation.y = 0.85
    var roles := ["grunt", "cadet", "commander", "rifleman", "guardian"]
    for i in roles.size():
        var soldier := load(MODELS + "infantry_rts/%s_rts.glb" % roles[i]).instantiate() as Node3D
        squad.add_child(soldier)
        soldier.position = Vector3(-4.67 + 1.86 * (i % 2), 0, 3.68 + 2.05 * floor(i/2.0))
        soldier.rotation.y = 0.46
        var animation: AnimationPlayer = soldier.find_children("*", "AnimationPlayer", true, false)[0]
        animation.play("Ready_" + roles[i])
        animation.seek(i * 0.46, true)
    frame(10 if "--utilities" in OS.get_cmdline_user_args() else 0)


func frame(index: int):
    $Ground.mesh.material.set_shader_parameter("view_index", index)
    squad.visible = index == 0
    for i in buildings.size():
        buildings[i].visible = (index == 0 or index == VIEWS[i] or
            (index == 7 and i in [3,4,5]) or (index == 10 and i in [6,7]))
    if index == 0:
        focus = Vector3(3.9, 1.50, -0.35)
        yaw = 0.24
        camera.size = maxf(20.8, 35.0 * get_viewport().size.y / get_viewport().size.x)
    elif index == 7:
        focus = Vector3(5.36, 2.4, 5.12)
        yaw = 0.34
        camera.size = 9.6
    elif index == 10:
        focus = Vector3(14.86, 2.04, -2.85)
        yaw = -0.42
        camera.size = 8.5
    else:
        var i := VIEWS.find(index)
        focus = buildings[i].position + Vector3.UP * HEIGHTS[i]
        yaw = 0.57
        camera.size = SIZES[i]
    position_camera()


func position_camera():
    camera.position = focus + Vector3(sin(yaw), 1, cos(yaw)) * 46.0
    camera.look_at(focus)


func _process(delta):
    if sweep:
        elapsed += delta
        for i in [4,5]:
            buildings[i].get_node("Turret").rotation.y = 1.4 * sin(elapsed)


func _unhandled_input(event):
    if event is InputEventKey and event.pressed and not event.echo:
        if event.keycode >= KEY_0 and event.keycode <= KEY_9:
            frame(event.keycode - KEY_0)
        elif event.keycode == KEY_HOME:
            frame(0)
        elif event.keycode == KEY_U:
            frame(10)
        elif event.keycode == KEY_T:
            sweep = not sweep
    if event is InputEventMouseMotion and event.button_mask & MOUSE_BUTTON_MASK_MIDDLE:
        yaw -= event.relative.x * 0.008
        position_camera()
    if event is InputEventMouseButton and event.pressed:
        if event.button_index == MOUSE_BUTTON_WHEEL_UP:
            camera.size = maxf(camera.size * 0.88, 2.5)
        if event.button_index == MOUSE_BUTTON_WHEEL_DOWN:
            camera.size = minf(camera.size / 0.88, 63.0)
