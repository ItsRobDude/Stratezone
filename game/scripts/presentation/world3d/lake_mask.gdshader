shader_type spatial;
render_mode unshaded, blend_mul, depth_draw_never;

// After the lake blends with the bed, mark only the surface that passed the same depth test.
// Multiply both color and alpha to preserve their ratio in the transparent viewport.
void fragment(){
    float shore=COLOR.g*12.-4.;
    // Reserve up to a fifth of the alpha channel for wave strength, gentler on the shelf.
    float mask=1.-.2*mix(.25,1.,smoothstep(.4,4.,shore));
    ALBEDO=vec3(mask);
    ALPHA=mask;
}
