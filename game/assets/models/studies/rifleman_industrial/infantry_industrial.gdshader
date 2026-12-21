shader_type spatial;
render_mode cull_back;

instance uniform vec4 team_color : source_color = vec4(0.275, 0.761, 0.8, 1.0);
uniform sampler2D surface_atlas : source_color, filter_linear_mipmap_anisotropic;

void fragment() {
    // Godot promotes glTF's base-color texture coordinate to UV, moving the mask to UV2.
    float team_mask = UV2.x;
    ALBEDO = mix(texture(surface_atlas, UV).rgb, team_color.rgb, team_mask);
    ROUGHNESS = 0.78;
    METALLIC = 0.1;
    EMISSION = team_color.rgb * team_mask * 0.65;
}
