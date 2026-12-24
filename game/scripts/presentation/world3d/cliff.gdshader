shader_type spatial;
render_mode cull_disabled;
// Blocks of grey rock. CliffRocks.cs says what the vertex colors mean.
#include "res://scripts/presentation/world3d/noise.gdshaderinc"
varying vec3 w;
varying vec3 up;
uniform float water_level;
void vertex(){w=(MODEL_MATRIX*vec4(VERTEX,1.)).xyz;up=NORMAL;}

void fragment(){
    // The reflection camera looks up from below the lake. Hide buried rock faces from it.
    if(CAMERA_POSITION_WORLD.y<water_level && w.y<water_level)discard;
    vec3 rock=stone(w*vec3(1.,.7,1.))*1.7+vec3(.016,.018,.02);
    rock*=.74+.5*COLOR.g;
    // Long upright cracks, and dark where a block sinks between its neighbors.
    float crack=n(vec2((w.x+w.z*.8)*4.6,w.y*.55));
    rock*=mix(.66,1.12,smoothstep(.2,.62,crack));
    rock*=mix(.3,1.,smoothstep(.0,.75,COLOR.r));
    // A little turf holds on to the ledges.
    float ledge=smoothstep(.8,.95,up.y)*smoothstep(.5,.72,n(w.xz*.9)*.6+n(w.xz*3.7)*.4);
    ALBEDO=mix(rock,vec3(.085,.12,.04)*(.75+.5*n(w.xz*9.)),.85*ledge);
    ROUGHNESS=.95;
}
