shader_type spatial;
// The ground in this viewport is a transparent shadow catcher. Estimate the sky blocked
// by nearby boots, wheels and foundations from the opaque models in the same 45-degree view.
uniform sampler2D models : hint_depth_texture, filter_nearest, repeat_disable;

void fragment(){
    vec2 meter=vec2(PROJECTION_MATRIX[0][0],PROJECTION_MATRIX[1][1])*.5;
    float occlusion=0.;
    vec2 spoke=vec2(1.,0.);
    for(int i=0;i<12;i++){
        vec2 offset=spoke*(.075+.036*float(i));
        float depth=texture(models,SCREEN_UV+offset*meter).r;
        // Orthographic depth is linear. Ignore objects far in front of this patch of ground.
        float distance=(depth-FRAGCOORD.z)*abs(INV_PROJECTION_MATRIX[2][2]);
        occlusion+=smoothstep(-.12,.08,distance)*(1.-smoothstep(.45,1.85,distance));
        spoke=mat2(vec2(-.7374,.6755),vec2(-.6755,-.7374))*spoke;
    }
    ALBEDO=vec3(.018,.026,.035);
    ALPHA=min(.56,occlusion*.076);
}

void light(){
    ALPHA=max(ALPHA,.53*(1.-ATTENUATION));
}
