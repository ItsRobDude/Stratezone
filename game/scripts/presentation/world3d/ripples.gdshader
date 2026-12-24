shader_type canvas_item;
render_mode unshaded;
#include "res://scripts/presentation/world3d/noise.gdshaderinc"

uniform float pixels_per_meter;
uniform float water_level;
uniform float photo_time=-1.;
varying vec2 lake;

void vertex(){
    // Undo the 45 degree projection at the water surface. The pattern stays on the lake during pan and zoom.
    lake=(MODEL_MATRIX*vec4(VERTEX,0.,1.)).xy/pixels_per_meter+vec2(0.,water_level);
}

void fragment(){
    vec4 map=texture(TEXTURE,UV);
    if(map.a>.78 && map.a<.99){
        float strength=clamp((1.-map.a)*5.,0.,1.); // Encoded by lake_mask.gdshader.
        float t=photo_time<0. ? TIME : photo_time;
        // Long, broken crests with smaller waves crossing them and patches of calmer water.
        vec2 p=vec2(lake.x+.16*lake.y,lake.y-.16*lake.x);
        float breeze=n(p*.35-vec2(.09,.16)*t);
        float swell=n(p*vec2(.82,3.5)+vec2(.14,-.91)*t+2.*breeze);
        float chop=n(p*vec2(2.,7.4)-vec2(.38,1.22)*t+swell);
        float crest=.61*swell+.39*chop;
        float glint=smoothstep(.68,.92,crest)*smoothstep(.34,.84,breeze);
        float wave=(crest-.49)*.18+glint*.42;
        map.rgb+=vec3(.78,.92,1.)*wave*strength;
        map.a=1.;
    }
    COLOR=map;
}
