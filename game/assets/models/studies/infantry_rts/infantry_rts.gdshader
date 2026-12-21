shader_type spatial;

instance uniform vec4 team_color : source_color = vec4(0.22, 0.79, 0.88, 1.0);
uniform sampler2D surface_atlas : source_color, filter_linear_mipmap_anisotropic;
uniform vec3 enemy_fabric_gain = vec3(1.27, 0.145, 0.097);

void fragment() {
    vec3 surface = texture(surface_atlas, UV).rgb;
    // Stratezone supplies cyan for the player and red for the opposing force.
    float enemy = step(max(team_color.g, team_color.b) + 0.01, team_color.r);
    // Preserve the atlas pattern, folds and shadows in the dyed fabric.
    float value = dot(surface, vec3(0.2126, 0.7152, 0.0722));
    vec3 dyed = value * enemy_fabric_gain + vec3(0.0, 0.37, 0.29) * max(value - 0.26, 0.0);
    vec3 kit = mix(surface, dyed, enemy * UV2.y);
    float marking = UV2.x;
    ALBEDO = mix(kit, team_color.rgb * 0.68, marking);
    ROUGHNESS = 0.77;
    EMISSION = team_color.rgb * marking * 0.27;
}
