shader_type canvas_item;
render_mode unshaded;

uniform sampler2D coverage : filter_linear_mipmap, repeat_disable;
uniform sampler2D vapor : filter_linear_mipmap, repeat_enable;
uniform vec4 mapping;
uniform float photo_time = -1.0;
varying vec2 canvas;

void vertex() {
    canvas = VERTEX;
}

void fragment() {
    vec2 uv = ((canvas - mapping.xy) * mapping.zw).yx;
    float bank = textureLod(coverage, uv, 3.9).r;
    float solid = textureLod(coverage, uv, 0.).r;
    if (bank < .001 && solid == 0.) {
        COLOR = vec4(0.);
    } else if (bank > .999 && solid == 1.) {
        COLOR = vec4(0., 0., 0., 1.);
    } else {
        // Distort the vapor, never the opaque limit of unexplored ground.
        float t = photo_time < 0. ? TIME : photo_time;
        vec2 p = canvas * vec2(1., .82);
        float roll = textureLod(vapor, (p - t * vec2(3., 1.4)) / 730., 0.).r;
        float swirl = textureLod(vapor, (p.yx + t * vec2(.65, -1.6)) / 380. + roll * .12, 0.).r;
        float detail = textureLod(vapor, (p - t * vec2(2., .2)) / 184. + swirl * .09, 0.).r;
        float clouds = .55 * roll + .31 * swirl + .14 * detail;
        float edge = textureLod(coverage, uv, 2.).r;
        float shoulder = textureLod(coverage, uv, 3.).r;
        float density = mix(shoulder, bank, .37) + (clouds - .5) * .57 * smoothstep(0., .10, bank);
        float alpha = max(smoothstep(.04, .48, density), smoothstep(.0, .30, edge));
        // Even at a texel corner its contribution to the bilinear sample is at least .25.
        alpha = max(alpha, smoothstep(.0, .20, solid));
        float rim = (1. - smoothstep(.31, 1., bank + (.46 - clouds) * .39)) * (1. - smoothstep(.86, 1., bank));
        float light = (.095 + .44 * clouds) * rim;
        COLOR = vec4(vec3(.76, .86, .98) * light, alpha);
    }
}
