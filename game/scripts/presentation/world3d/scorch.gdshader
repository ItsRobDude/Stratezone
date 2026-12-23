shader_type spatial;
// A second skin over a damaged building. Its own paint stays as it is underneath.
render_mode blend_mix, depth_draw_never, shadows_disabled;
#include "res://scripts/presentation/world3d/scorch.gdshaderinc"
instance uniform vec2 hurt = vec2(0.0); // How badly, from 0 to 1, and a seed.
varying vec3 place;
varying vec3 facing;

void vertex() {
    place = VERTEX;
    facing = NORMAL;
}

void fragment() {
    vec4 marks = scorch(place, facing, hurt.x, hurt.y, 1.5);
    ALBEDO = mix(mix(SCORCH_SOOT, SCORCH_ASH, marks.y), SCORCH_METAL, marks.z);
    EMISSION = SCORCH_EMBER * marks.w * 0.8;
    ROUGHNESS = 0.95;
    SPECULAR = 0.2;
    ALPHA = max(marks.x, max(marks.y, marks.z));
}
