shader_type spatial;
#include "res://scripts/presentation/world3d/scorch.gdshaderinc"

uniform sampler2D surface_atlas : source_color, filter_linear_mipmap_anisotropic;
uniform float track_length = 10.268125;
uniform float wheel_radius = 0.262;
uniform float shoe_count = 54.0;
instance uniform vec4 team_color : source_color = vec4(0.275, 0.761, 0.8, 1.0);
instance uniform float travel_m = 0.0;
instance uniform vec2 hurt = vec2(0.0); // How badly, and a seed. A wreck is above 1.
varying vec3 place;
varying vec3 facing;

void vertex() {
    place = VERTEX;
    facing = NORMAL;
    // Tank road wheels share the track mesh. UV2 stores the offset from each axle.
    if (UV2.x < -1.0) {
        vec2 spoke = vec2(UV2.y, UV2.x + 2.0);
        float radius = abs(VERTEX.z - spoke.y) > 1.9 ? 0.239 : wheel_radius;
        float angle = travel_m / radius;
        float c = cos(angle);
        float s = sin(angle);
        mat2 spin = mat2(vec2(c, s), vec2(-s, c));
        VERTEX.yz += spin * spoke - spoke;
        NORMAL.yz = spin * NORMAL.yz;
    }
}

void fragment() {
    vec3 paint = texture(surface_atlas, UV).rgb;
    float dye = UV2.y;
    float lamp = UV2.x;
    if (UV2.x > 1.5) {
        // A continuous path along each belt. Fade cleats to their mean at distance.
        float index = (UV2.x - 2.0 - travel_m / track_length) * shoe_count;
        float across = abs(UV2.y - 0.5);
        float pad = 1.0 - smoothstep(0.33, 0.39, across);
        float local = abs(fract(index + 0.13 * pad) - 0.5);
        float link = 1.0 - smoothstep(0.39, 0.48, local);
        float lip = 1.0 - smoothstep(0.01, 0.065, abs(local - 0.338));
        float trim = 1.0 - smoothstep(0.015, 0.05, abs(across - 0.426));
        float detail = 0.29 + link * (1.15 - 0.43 * pad) + 0.97 * lip + trim * link;
        paint *= mix(detail, 1.2, smoothstep(0.24, 0.75, fwidth(index)));
        dye = 0.0;
        lamp = 0.0;
    } else if (UV2.x < -1.0) {
        dye = 0.0;
        lamp = 0.0;
    }
    float enemy = step(max(team_color.g, team_color.b) + 0.01, team_color.r);
    float luma = dot(paint, vec3(0.2126, 0.7152, 0.0722));
    vec3 oxide = luma * vec3(1.47, 0.15, 0.094) + max(luma - 0.255, 0.0) * vec3(0.0, 0.55, 0.45);
    float glow = 0.0;
    lamp *= 1.0 - smoothstep(1.0, 1.2, hurt.x);
    ALBEDO = mix(mix(paint, oxide, enemy * dye), team_color.rgb * 0.66, lamp);
    if (hurt.x > 0.0) {
        vec4 marks = scorch(place, facing, hurt.x, hurt.y, 1.05);
        ALBEDO = mix(mix(mix(ALBEDO, SCORCH_SOOT, marks.x), SCORCH_ASH, marks.y), SCORCH_METAL, marks.z);
        lamp *= 1.0 - marks.x;
        glow = marks.w;
    }
    ROUGHNESS = 0.72;
    EMISSION = team_color.rgb * lamp * 0.52 + SCORCH_EMBER * glow * 0.8;
}
