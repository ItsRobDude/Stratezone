shader_type spatial;
// The black patch under rubble and wrecks. It lies flat and has a ragged edge.
render_mode unshaded, blend_mix, depth_draw_never, cull_disabled, shadows_disabled;
#include "res://scripts/presentation/world3d/noise.gdshaderinc"
instance uniform float seed = 0.0;
varying vec2 u;
varying vec2 place;

void vertex() {
    u = VERTEX.xz;
    place = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xz;
}

void fragment() {
    float ragged = n(place * 1.1 + seed) * 0.55 + n(place * 3.7 - seed) * 0.45;
    // Between a circle and a rectangle, like the building that stood here.
    float d = pow(pow(abs(u.x), 3.0) + pow(abs(u.y), 3.0), 1.0 / 3.0) + (ragged - 0.5) * 0.5;
    ALBEDO = mix(vec3(0.024, 0.020, 0.017), vec3(0.085, 0.068, 0.052), smoothstep(0.35, 0.95, d));
    ALPHA = (1.0 - smoothstep(0.52, 0.94, d)) * 0.8;
}
