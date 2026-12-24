shader_type spatial;
render_mode depth_draw_opaque;
// Cached color. Sand shows through in the shallows, the open lake reflects the sky.
#include "res://scripts/presentation/world3d/noise.gdshaderinc"
varying vec2 g;
void vertex(){g=(MODEL_MATRIX*vec4(VERTEX,1.)).xz;}

void fragment(){
    float shore=COLOR.g*12.-4.;
    float patch=n(g*.31);
    float depth=shore+1.1*(patch-.5)+.54*(n(g*1.1)-.5);
    vec3 water=mix(vec3(.03,.17,.165),vec3(.009,.072,.113),smoothstep(.75,4.2,depth));
    water=mix(water,vec3(.004,.032,.066),smoothstep(3.1,7.,depth));
    float rim=(1.-smoothstep(.0,.22,abs(shore-.67)))*smoothstep(.35,.7,n(g*3.3));
    water=mix(water,vec3(.35,.42,.38),.32*rim);
    ALBEDO=water;
    ROUGHNESS=.35;
    SPECULAR=.3;
    ALPHA=mix(.45,.97,smoothstep(.3,2.4,depth));
}
