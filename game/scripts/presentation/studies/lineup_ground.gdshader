shader_type canvas_item;

varying vec2 ground;

void vertex() {
    ground = (MODEL_MATRIX * vec4(VERTEX, 0.0, 1.0)).xy * vec2(1., 1.414);
}

float hash(vec2 p) {
    vec3 p3 = fract(p.xyx * 0.1031);
    p3 += dot(p3, p3.yzx + 33.33);
    return fract((p3.x + p3.y) * p3.z);
}

float noise(vec2 p) {
    vec2 cell = floor(p);
    vec2 u = smoothstep(vec2(0.), vec2(1.), fract(p));
    return mix(mix(hash(cell), hash(cell + vec2(1.,0.)), u.x),
               mix(hash(cell + vec2(0.,1.)), hash(cell + vec2(1.)), u.x), u.y);
}

void fragment() {
    vec2 p = ground + vec2(150.6, 143.3);
    float grains = noise(p / 1.28);
    float turf = noise(p / 7.5) * .28 + noise(p / 26.) * .31 + noise(p / 94.) * .41;
    float cover = turf * .76 + grains * .24;
    vec3 grass = mix(vec3(.19,.245,.149), vec3(.59,.608,.36), cover);
    vec3 clay = mix(vec3(.35,.327,.235), vec3(.565,.521,.38), cover);
    float soil = smoothstep(.49,.73, noise(p / 164.) * .51 + cover * .49);
    vec3 field = mix(grass, clay, soil * .84);
    field += (noise(p * vec2(1.9, .82)) - .5) * .065;
    COLOR = vec4(field * (1. - 0.22 * smoothstep(.16, .85, length(SCREEN_UV - .5))), 1.);
}
