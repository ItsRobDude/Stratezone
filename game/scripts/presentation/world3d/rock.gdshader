shader_type spatial;
#include "res://scripts/presentation/world3d/noise.gdshaderinc"
uniform float grey=0.; // 1 matches the cliffs.
varying vec3 w;
varying float y;
void vertex(){w=(MODEL_MATRIX*vec4(VERTEX,1.)).xyz;y=VERTEX.y;}

void fragment(){
    vec3 rock=mix(stone(w),stone(w*vec3(1.,.7,1.))*1.5+vec3(.014,.016,.018),grey);
    ALBEDO=rock*(.51+.61*smoothstep(.0,.76,y));
    ROUGHNESS=.95;
}
