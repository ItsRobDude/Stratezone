shader_type spatial;
#include "res://scripts/presentation/world3d/ground.gdshaderinc"
varying vec2 g;
uniform vec2 base;
uniform vec2 foe;
uniform vec2 crossing;
uniform vec2 rally;

void vertex(){g=(MODEL_MATRIX*vec4(VERTEX,1.)).xz;}
float track(vec2 p,vec2 a,vec2 b){
    vec2 v=b-a;
    return length(p-a-v*clamp(dot(p-a,v)/max(dot(v,v),.0001),0.,1.));
}
void fragment(){
    vec2 well=nearest_well(g);
    if(well.x<.87)discard;
    Turf t=turf(g);
    vec2 q=wander(t,g);
    float path=track(q,base+vec2(0.,4.1),crossing);
    path=min(path,track(q,crossing,rally));
    path=min(path,track(q,rally,foe+vec2(0.,3.5)));
    vec3 ground=tracks(t,t.grass,path);
    ground=building_sites(t,ground,g);
    ground=ore_clay(t,ground,well);
    ALBEDO=ground*cloud_light(g);
    ROUGHNESS=.93;
}
