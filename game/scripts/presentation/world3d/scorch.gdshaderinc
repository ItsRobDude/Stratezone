// Scorch marks on whatever is damaged. Buildings (scorch.gdshader) and vehicles (vehicle_rts.gdshader) share it.
#include "res://scripts/presentation/world3d/noise.gdshaderinc"

const vec3 SCORCH_SOOT = vec3(0.010, 0.009, 0.008);
const vec3 SCORCH_ASH = vec3(0.150, 0.118, 0.088); // Blistered paint. It shows on dark walls, where soot does not.
const vec3 SCORCH_METAL = vec3(0.40, 0.37, 0.33);
const vec3 SCORCH_EMBER = vec3(1.0, 0.23, 0.03);

float scorch_hash(vec2 p, float k) {
    return fract(sin(dot(p, vec2(127.1, 311.7)) + k * 74.7) * 43758.5453);
}

// How far it is to the nearest hit, where 1 is the end of its soot. One per cell, or none.
float scorch_hit(vec2 at, float share) {
    vec2 cell = floor(at);
    if (scorch_hash(cell, 1.0) > share) return 9.0;
    vec2 middle = 0.5 + (vec2(scorch_hash(cell, 2.0), scorch_hash(cell, 3.0)) - 0.5) * 0.2;
    return length(fract(at) - middle) / mix(0.24, 0.40, scorch_hash(cell, 4.0));
}

// Soot, ash, bare metal and embers, each from 0 to 1.
// place and normal are the model's own, in meters. hurt is 0 to 1, or more for a wreck. Hits are about scale meters apart.
vec4 scorch(vec3 place, vec3 normal, float hurt, float seed, float scale) {
    vec3 side = abs(normal);
    vec2 at = side.y > 0.62 ? place.xz : side.x > side.z ? place.zy : place.xy;
    at = mat2(vec2(0.80, 0.60), vec2(-0.60, 0.80)) * at / scale + seed * 13.7;
    float ragged = n(at * 4.3) * 0.6 + n(at * 10.1 + 5.0) * 0.4;
    float fine = n(at * 23.0 + 9.0);
    float d = min(scorch_hit(at, 0.26 + 0.40 * hurt), scorch_hit(at * 1.7 + 7.3, 0.14 + 0.34 * hurt)) + (ragged - 0.5) * 0.8;
    // Wide stains spread until they cover most of it.
    float wide = n(at * 0.8 + 3.1) * 0.7 + ragged * 0.3;
    float stain = smoothstep(0.90 - hurt * 0.50, 1.10 - hurt * 0.42, wide);
    float soot = max((1.0 - smoothstep(0.42, 0.98, d)) * 0.97, stain * 0.82);
    float ash = smoothstep(0.50, 0.78, d) * (1.0 - smoothstep(0.86, 1.22, d)) * smoothstep(0.30, 0.62, fine * 0.5 + ragged * 0.5) * 0.85;
    float metal = (1.0 - smoothstep(0.34, 0.62, d)) * smoothstep(0.66, 0.80, fine) * 0.8;
    float ember = smoothstep(0.75, 1.0, hurt) * (1.0 - smoothstep(0.40, 0.72, d)) * (1.0 - smoothstep(0.012, 0.05, abs(ragged - 0.44))) * smoothstep(0.52, 0.72, wide);
    float wreck = smoothstep(1.0, 1.5, hurt);
    soot = mix(soot, 0.90 + 0.09 * ragged, wreck);
    ash = mix(ash, smoothstep(0.52, 0.80, wide + (fine - 0.5) * 0.3) * 0.5, wreck);
    return vec4(soot, ash, metal * (1.0 - wreck), ember * (1.0 - wreck));
}
