shader_type spatial;
// Tank shell bursts. Distances are fractions of the blast radius, so 1.0 is the edge of the damage.
render_mode unshaded, blend_mix, depth_draw_never, cull_disabled, shadows_disabled;
uniform bool ground = false; // The shock ring and scorch lie flat. The fireball faces the camera.
varying flat vec2 burst; // Seed, and seconds since it landed.
varying vec2 u;

const float FIRE_SECONDS = 1.15; // Both match ShellBursts.cs.
const float SCORCH_SECONDS = 9.0;

void vertex() {
    burst = INSTANCE_CUSTOM.xy;
    float radius = INSTANCE_CUSTOM.z;
    // Instances are only ever moved, never turned, so offsets here are already in world space.
    if (ground) {
        u = VERTEX.xy * 1.25;
        VERTEX = vec3(u.x, 0.0, u.y) * radius * INSTANCE_CUSTOM.w;
        if (burst.y >= SCORCH_SECONDS) VERTEX = vec3(0.0);
    } else {
        u = VERTEX.xy * vec2(1.7, 1.9) + vec2(0.0, 0.6);
        // Pulled toward the camera so the target's own body doesn't hide it.
        VERTEX = (INV_VIEW_MATRIX[0].xyz * u.x + INV_VIEW_MATRIX[1].xyz * u.y) * radius + INV_VIEW_MATRIX[2].xyz * 1.6;
        if (burst.y >= FIRE_SECONDS) VERTEX = vec3(0.0);
    }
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

// Each octave is turned, so the noise cells never line up into visible squares.
float billow(vec2 q) {
    const mat2 turn = mat2(vec2(0.80, 0.60), vec2(-0.60, 0.80));
    q = turn * q;
    float sum = noise(q) * 0.50;
    q = turn * q * 2.03 + 17.1;
    sum += noise(q) * 0.29;
    q = turn * q * 2.01 + 9.7;
    return sum + noise(q) * 0.21;
}

vec4 over(vec4 below, vec3 color, float alpha) {
    alpha = clamp(alpha, 0.0, 1.0);
    float total = alpha + below.a * (1.0 - alpha);
    return vec4(mix(below.rgb * below.a, color, alpha) / max(total, 0.0001), total);
}

vec4 on_ground(float seed, float age) {
    float d = length(u);
    float ragged = billow(u * 3.2 + seed);
    float scorch = (1.0 - smoothstep(0.30, 0.92, d + (ragged - 0.5) * 0.6)) * smoothstep(0.0, 0.06, age) *
        (1.0 - smoothstep(4.0, SCORCH_SECONDS, age));
    vec4 result = vec4(mix(vec3(0.085, 0.062, 0.043), vec3(0.03, 0.025, 0.022), scorch), scorch * 0.68);
    // The ring stops exactly where the damage does.
    float front = 1.0 - pow(1.0 - clamp(age / 0.14, 0.0, 1.0), 3.0);
    float ring = smoothstep(front - 0.24, front - 0.02, d) * (1.0 - smoothstep(front - 0.02, front + 0.02, d));
    result = over(result, vec3(1.0, 0.80, 0.47), ring * (0.72 + 0.4 * ragged) * (1.0 - smoothstep(0.12, 0.46, age)));
    return over(result, vec3(1.9, 0.86, 0.22), exp(-d * d * 3.2) * 0.8 * (1.0 - smoothstep(0.02, 0.24, age)));
}

vec4 in_air(float seed, float age) {
    float t = age / FIRE_SECONDS;
    float grow = 1.0 - exp(-age * 19.0);
    float d = 10.0;
    for (int i = 0; i < 9; i++) {
        float k = seed + float(i) * 3.17;
        float angle = hash(k) * TAU;
        vec2 puff = vec2(cos(angle), sin(angle) * 0.62 + 0.16) * sqrt(hash(k + 0.7)) * 0.52 * grow;
        puff.y += age * mix(0.28, 0.80, hash(k + 1.3));
        d = min(d, length(u - puff) - mix(0.22, 0.40, hash(k + 1.9)) * grow * (1.0 + 0.3 * t));
    }
    float rough = billow(u * 3.6 + vec2(seed, seed - age * 1.7));
    d += (rough - 0.5) * 0.30 + t * t * 0.44;
    float edge = max(fwidth(d), 0.02);
    float cover = 1.0 - smoothstep(-edge, edge, d);

    float heat = clamp(-d / 0.30, 0.0, 1.0) * 0.85 + (rough - 0.5) * 0.75 + 0.42 - age * 2.7;
    vec3 color = mix(vec3(0.075, 0.062, 0.054), vec3(0.27, 0.235, 0.20), rough);
    color = mix(color, vec3(0.62, 0.105, 0.016), smoothstep(0.0, 0.22, heat));
    color = mix(color, vec3(1.55, 0.50, 0.065), smoothstep(0.18, 0.50, heat));
    color = mix(color, vec3(2.3, 1.85, 0.85), smoothstep(0.55, 0.95, heat));
    vec4 result = vec4(color, cover * (1.0 - smoothstep(0.5, 1.0, t)) * mix(0.82, 1.0, smoothstep(0.0, 0.3, heat)));

    // Dirt and sparks fly out and fall back.
    for (int i = 0; i < 11; i++) {
        float k = seed + float(i) * 5.31 + 40.0;
        float angle = mix(0.2, 2.94, hash(k));
        vec2 speed = vec2(cos(angle), sin(angle)) * mix(1.5, 2.7, hash(k + 0.7));
        vec2 head = speed * age - vec2(0.0, 2.9) * age * age;
        float s = max(age - 0.045, 0.0);
        vec2 tail = speed * s - vec2(0.0, 2.9) * s * s;
        vec2 along = head - tail;
        float near = length(u - tail - along * clamp(dot(u - tail, along) / max(dot(along, along), 0.00001), 0.0, 1.0));
        float size = mix(0.016, 0.034, hash(k + 1.9)) * (1.0 - smoothstep(0.2, 0.6, age));
        result = over(result, mix(vec3(2.2, 1.25, 0.32), vec3(0.16, 0.10, 0.06), smoothstep(0.08, 0.42, age)),
            1.0 - smoothstep(size * 0.55, size + 0.006, near));
    }
    return over(result, vec3(2.8, 2.6, 1.9), exp(-dot(u, u) * 3.4) * 1.2 * (1.0 - smoothstep(0.0, 0.09, age)));
}

void fragment() {
    vec4 color = ground ? on_ground(burst.x * 57.0, burst.y) : in_air(burst.x * 57.0, burst.y);
    ALBEDO = color.rgb;
    ALPHA = color.a;
}
