shader_type spatial;
#include "res://scripts/presentation/world3d/noise.gdshaderinc"
varying vec3 w;
varying float y;
void vertex(){w=(MODEL_MATRIX*vec4(VERTEX,1.)).xyz;y=VERTEX.y;}

void fragment(){
    ALBEDO=stone(w)*(.51+.61*smoothstep(.0,.76,y));
    ROUGHNESS=.95;
}
