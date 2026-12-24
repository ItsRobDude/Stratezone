shader_type canvas_item;
render_mode unshaded;
#include "res://scripts/presentation/world3d/noise.gdshaderinc"

uniform float pixels_per_meter;
uniform float water_level;
uniform float photo_time=-1.;
uniform bool reflect_scenery=false;
uniform sampler2D scenery : filter_linear, repeat_disable;
uniform vec2 lake_span=vec2(1.);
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
        if(reflect_scenery){
            // The second camera looks up. Break up the inverted silhouettes with the same wind as the glints.
            vec2 bend=vec2(.11*(chop-.5),.46*(swell-.5)+.23*(chop-.5));
            vec2 uv=vec2(UV.x,1.-UV.y)+bend*vec2(1.,.707107)/lake_span;
            vec4 reflected=texture(scenery,uv);
            vec3 sky=mix(vec3(.43,.71,.86),vec3(.88,.92,.95),smoothstep(.44,.82,breeze));
            vec3 light=mix(sky,reflected.rgb,reflected.a);
            float amount=mix(.12,.43,reflected.a)*(.65+.35*strength);
            map.rgb=mix(map.rgb,light,amount);
            wave+=.15*glint;
        }
        map.rgb+=vec3(.78,.92,1.)*wave*strength;
        map.a=1.;
    }
    COLOR=map;
}
