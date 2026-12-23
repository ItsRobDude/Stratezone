shader_type spatial;
// Ground built from map data. LandMesh.cs says what the vertex colors mean.
#include "res://scripts/presentation/world3d/ground.gdshaderinc"
varying vec3 w;
varying vec3 up;

void vertex(){
    w=(MODEL_MATRIX*vec4(VERTEX,1.)).xyz;
    up=NORMAL;
}

float relief(vec3 p){
    // Upright blocks with ledges between them.
    return .55*n(vec2(p.x+p.z*.7,p.y*.35)*1.5)+.3*n(vec2(p.x-p.z*.6,p.y*1.6)*2.6)+.15*n(vec2(p.x+p.z,p.y)*7.);
}

void fragment(){
    vec2 g=w.xz;
    vec2 well=nearest_well(g);
    if(well.x<.87)discard;
    // Where two roads meet their sides disagree, so never come much closer than the plain distance says.
    float path=max(abs(COLOR.a*8.-4.),COLOR.r*8.-.6);
    float shore=COLOR.g*12.-4.; // Meters into the water. Below zero is dry land.
    float shade=COLOR.b;
    Turf t=turf(g);
    vec3 ground=mix(t.grass,t.grass*vec3(.62,.6,.58)+vec3(.012,.007,.0),shade*(.55+.6*t.patch));
    ground=tracks(t,ground,path+.35*(t.patch-.5)+.11*t.grain);
    ground=building_sites(t,ground,g);
    ground=ore_clay(t,ground,well);

    // Sand and pebbles along the water, dark where it is wet.
    float bank=shore+1.1*(t.patch-.5)+.5*(t.flake-.5);
    vec3 sand=mix(vec3(.17,.125,.07),vec3(.36,.285,.17),.5*t.rough+.5*t.tot)+.13*t.grain;
    ground=mix(ground,sand,smoothstep(-1.15,-.25,bank));
    ground*=mix(1.,.55,smoothstep(-.05,.55,shore));

    // Rock wherever it is too steep for anything to grow.
    float steep=1.-normalize(up).y;
    // Low hills hardly change the light. Shade them as if they were steeper, or nobody sees them from up here.
    vec3 normal=normalize(up*vec3(2.1,1.,2.1));
    float bare=smoothstep(.16,.3,steep+.16*(t.patch-.5)+.1*(t.flake-.5));
    bare*=1.-smoothstep(-1.5,-.4,shore);
    if(bare>.01){
        float here=relief(w);
        vec3 bump=vec3(relief(w+vec3(.09,0.,0.))-here,relief(w+vec3(0.,.09,0.))-here,relief(w+vec3(0.,0.,.09))-here)/.09;
        normal=normalize(normal-bare*.85*bump);
        vec3 face=stone(w*vec3(1.,.8,1.))*1.75+vec3(.012,.014,.016);
        face*=mix(.42,1.2,smoothstep(.22,.68,here));
        ground=mix(ground,face,bare);
    }
    ALBEDO=ground*cloud_light(g);
    NORMAL=normalize((VIEW_MATRIX*vec4(normal,0.)).xyz);
    ROUGHNESS=.93;
}
