shader_type spatial;
// Stylized stains on the ground under the units. One quad per stain, facing away from the shot.
render_mode blend_mix, depth_draw_never, cull_disabled, shadows_disabled;
varying flat vec2 stain; // Seed, and seconds since it was spilled.
varying vec2 p;

void vertex() {
    stain = INSTANCE_CUSTOM.xy;
    p = VERTEX.xz;
}

float hash(float n) {
    return fract(sin(n * 91.3458) * 47453.5453);
}

float noise(vec2 q) {
    vec2 i = floor(q);
    vec2 f = smoothstep(vec2(0.0), vec2(1.0), fract(q));
    vec4 c = fract(sin(vec4(dot(i, vec2(127.1, 311.7)), dot(i + vec2(1, 0), vec2(127.1, 311.7)),
        dot(i + vec2(0, 1), vec2(127.1, 311.7)), dot(i + vec2(1, 1), vec2(127.1, 311.7)))) * 43758.5453);
    return mix(mix(c.x, c.y, f.x), mix(c.z, c.w, f.x), f.y);
}

void fragment() {
    float seed = stain.x * 57.0;
    float age = stain.y;
    // The splatter lands at once. The pool spreads for a few seconds, then dries.
    float spread = 1.0 - exp(-age * 0.9);
    float dry = smoothstep(4.0, 25.0, age);
    float ragged = noise(p * 3.1 + seed) * 0.62 + noise(p * 8.7 - seed) * 0.38;

    // Signed distance in metres, negative inside. Two lobes keep the pool from reading as a disc.
    float size = mix(0.16, 0.52, spread) * mix(0.86, 1.14, hash(seed));
    vec2 lobe = vec2(hash(seed + 1.0) - 0.5, hash(seed + 2.0) * 0.7 - 0.2) * 0.66 * spread;
    float d = min(length(p * vec2(1.0, 0.86)) - size, length(p - lobe) - size * 0.66);
    d += (ragged - 0.5) * 0.34;
    for (int i = 0; i < 13; i++) {
        float k = seed + float(i) * 3.17;
        // Drops fan out along +Z, the way the shot was travelling, and shrink with distance.
        float angle = (hash(k) - 0.5) * (i < 9 ? 1.5 : 6.2);
        float reach = mix(0.45, 1.28, hash(k + 0.7));
        vec2 along = vec2(sin(angle), cos(angle));
        vec2 q = p - along * reach;
        q = vec2(dot(q, vec2(along.y, -along.x)), dot(q, along) * 0.55);
        d = min(d, length(q) - mix(0.085, 0.022, reach / 1.28) * mix(0.6, 1.4, hash(k + 1.9)));
    }

    float edge = max(fwidth(d), 0.012);
    float cover = 1.0 - smoothstep(-edge, edge, d);
    vec3 wet = mix(vec3(0.20, 0.006, 0.007), vec3(0.115, 0.003, 0.005), smoothstep(0.0, -0.22, d));
    vec3 stained = mix(vec3(0.092, 0.007, 0.007), vec3(0.046, 0.004, 0.005), smoothstep(0.0, -0.22, d));
    ALBEDO = mix(wet, stained, dry) * (0.86 + 0.28 * ragged);
    ROUGHNESS = mix(0.34, 0.95, dry);
    SPECULAR = mix(0.5, 0.1, dry);
    // Grass shows through a dried stain.
    ALPHA = cover * mix(0.93, 0.76 + 0.14 * ragged, dry);
}
