shader_type spatial;
// Catch the key light's shadow without covering existing map art or buildings.
void fragment() {
    ALBEDO = vec3(0.018, 0.026, 0.035);
    ALPHA = 0.0;
}

void light() {
    ALPHA = max(ALPHA, 0.66 * (1.0 - ATTENUATION));
}
