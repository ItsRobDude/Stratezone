shader_type spatial;
// Smoke, fire and dust. Each quad is one puff that was let go once and moves, grows and fades by itself.
render_mode unshaded, blend_mix, depth_draw_never, cull_disabled, shadows_disabled;
uniform sampler2D ragged : filter_linear_mipmap, repeat_enable;
uniform float clock = 0.0; // Seconds, the same clock as in Puffs.cs.
varying flat vec4 puff; // Kind, how far through its life, seed and age.
varying vec2 u;
varying flat float strength;

const int SMOKE = 0; // The kinds match PuffKind in Puffs.cs.
const int FIRE = 1;
const int DUST = 2;
const int CLOUD = 3;
const vec3 WIND = vec3(0.62, 0.0, -0.22);

void vertex() {
    float age = clock - INSTANCE_CUSTOM.x;
    float t = age / INSTANCE_CUSTOM.y;
    int kind = int(INSTANCE_CUSTOM.z);
    float seed = fract(INSTANCE_CUSTOM.z);
    puff = vec4(float(kind), t, seed, age);
    strength = COLOR.a;
    u = VERTEX.xy;
    if (t < 0.0 || t >= 1.0) {
        VERTEX = vec3(0.0);
    } else {
        float slow = kind == SMOKE ? 0.28 : kind == FIRE ? 0.9 : kind == DUST ? 2.6 : 1.7;
        float wind = kind == SMOKE ? 0.75 : kind == FIRE ? 0.25 : kind == DUST ? 0.45 : 0.5;
        float size = INSTANCE_CUSTOM.w * (kind == SMOKE ? mix(0.42, 1.55, sqrt(t)) : kind == FIRE ? mix(1.0, 0.38, t) :
            kind == DUST ? mix(0.45, 1.5, sqrt(t)) : mix(0.55, 1.45, sqrt(t)));
        // Smoke tumbles. Flames stand up.
        float turn = kind == FIRE ? 0.0 : seed * TAU + (seed - 0.5) * age * 0.9;
        vec2 corner = vec2(u.x * cos(turn) - u.y * sin(turn), u.x * sin(turn) + u.y * cos(turn)) * size;
        if (kind == FIRE) corner *= vec2(0.82, 1.5);
        // The speed it was let go with runs out. The wind takes over.
        VERTEX = COLOR.rgb * (1.0 - exp(-slow * age)) / slow + WIND * wind * age * (0.3 + 0.7 * t)
            + INV_VIEW_MATRIX[0].xyz * corner.x + INV_VIEW_MATRIX[1].xyz * corner.y
            // Toward the camera, so that walls and hulls don't cut through it.
            + INV_VIEW_MATRIX[2].xyz * (size + 0.4);
    }
}

void fragment() {
    int kind = int(puff.x + 0.5);
    float t = puff.y;
    float seed = puff.z;
    // A flame is wide at the foot and ends in a point.
    float d = kind == FIRE ? length(vec2(u.x * (1.0 + 0.55 * (u.y + 0.4)), u.y * 0.9 + 0.1)) : length(u);
    vec2 at = u * 0.21 + vec2(seed * 7.13, seed * 3.71);
    float rough = texture(ragged, at + vec2(0.0, -puff.w * 0.035)).r * 0.62 + texture(ragged, at * 2.7 - vec2(puff.w * 0.03, 0.0)).r * 0.38;
    vec3 color;
    float alpha;
    if (kind == FIRE) {
        float body = d + (rough - 0.5) * 1.15 + t * 0.32;
        float heat = clamp(1.25 - body * 0.9 - t * 0.95, 0.0, 1.0);
        color = mix(vec3(0.42, 0.055, 0.012), vec3(1.50, 0.42, 0.045), smoothstep(0.10, 0.45, heat));
        color = mix(color, vec3(2.1, 1.45, 0.52), smoothstep(0.50, 0.92, heat));
        alpha = (1.0 - smoothstep(0.52, 0.80, body)) * smoothstep(0.0, 0.10, t) * (1.0 - smoothstep(0.62, 1.0, t)) * 0.95;
    } else {
        float body = 1.0 - smoothstep(0.30, 0.95, d + (rough - 0.5) * 0.95);
        float lit = clamp(rough * 1.1 - 0.12, 0.0, 1.0);
        if (kind == SMOKE) {
            color = mix(vec3(0.030, 0.027, 0.025), vec3(0.25, 0.235, 0.22), lit) * mix(0.6, 1.7, t);
            alpha = body * smoothstep(0.0, 0.08, t) * pow(1.0 - t, 1.05) * 0.74;
        } else if (kind == DUST) {
            color = mix(vec3(0.58, 0.46, 0.30), vec3(1.05, 0.88, 0.62), lit);
            alpha = body * smoothstep(0.0, 0.12, t) * pow(1.0 - t, 1.2) * 0.62;
        } else {
            color = mix(vec3(0.13, 0.11, 0.09), vec3(0.46, 0.41, 0.34), lit);
            alpha = body * smoothstep(0.0, 0.06, t) * pow(1.0 - t, 1.3) * 0.72;
        }
    }
    ALBEDO = color;
    ALPHA = alpha * strength;
}
