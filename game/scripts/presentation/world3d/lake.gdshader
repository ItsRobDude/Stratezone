shader_type spatial;
render_mode depth_draw_opaque;
// A still lake: clear at the edge, blue-green over the shallows and dark in the middle.
#include "res://scripts/presentation/world3d/noise.gdshaderinc"
varying vec2 g;
void vertex(){g=(MODEL_MATRIX*vec4(VERTEX,1.)).xz;}

void fragment(){
    float shore=COLOR.g*12.-4.;
    float patch=n(g*.31);
    float depth=shore+1.6*(patch-.5)+.6*(n(g*1.1)-.5);
    vec3 water=mix(vec3(.045,.17,.15),vec3(.012,.075,.105),smoothstep(.4,3.2,depth));
    water=mix(water,vec3(.006,.034,.062),smoothstep(2.6,6.8,depth));
    // Low ripples, longer across the wind than along it.
    float ripple=n(g*vec2(.9,3.4)+vec2(patch*2.))*.6+n(g*vec2(2.1,7.7))*.4;
    water+=vec3(.02,.045,.055)*smoothstep(.62,.9,ripple);
    float rim=(1.-smoothstep(.0,.34,abs(shore-.62)))*smoothstep(.35,.7,n(g*3.3));
    water=mix(water,vec3(.35,.42,.38),.3*rim);
    ALBEDO=water;
    ROUGHNESS=.35;
    SPECULAR=.3;
    ALPHA=mix(.45,.97,smoothstep(.3,2.4,depth));
}
