// The meadow all missions stand on: grass, wheel tracks, trodden building sites and ore clay. Distances are in meters.
#include "res://scripts/presentation/world3d/noise.gdshaderinc"
uniform int pad_count;
uniform vec4 pads[40];
uniform int well_count;
uniform vec3 wells[8]; // Where it is, then 1 when it has run dry.

struct Turf {
    vec3 grass;
    vec3 road;
    float tot;
    float patch;
    float flake;
    float rough;
    float grain;
};

float box(vec2 g,vec2 q,vec2 b){
    vec2 d=abs(g-q)-b;
    return length(max(d,vec2(0.)))+min(0.,max(d.x,d.y));
}

Turf turf(vec2 g){
    Turf t;
    vec2 p=g+vec2(7.14,3.7);
    float m=n(p*.141);
    float swath=n(p*.057+5.);
    t.patch=n(p*.44+.8*m);
    t.flake=n(p*1.7);
    t.rough=n(p*5.1);
    float grit=n(p*14.);
    float fine=hash(floor(p*46.));
    float speck=.41*t.rough+.34*grit+.25*fine-.50;
    t.tot=.40*m+.23*t.patch+.17*t.flake+.12*t.rough+.08*grit;
    t.grain=speck+.18*(t.flake-.5);
    float verge=.56*m+.44*swath;
    float dry=smoothstep(.39,.79,.72*t.tot+.28*swath);
    vec3 grass=mix(vec3(.048,.093,.034),vec3(.146,.207,.058),smoothstep(.22,.76,t.tot));
    grass=mix(grass,vec3(.26,.223,.103),dry*.46);
    grass=mix(grass,vec3(.028,.07,.028),.39*smoothstep(.5,.72,verge));
    t.grass=grass*(.92+t.grain*.62+.23*(n(p*vec2(31.,14.)+1.3*t.flake)-.5));
    t.road=mix(vec3(.13,.086,.044),vec3(.334,.238,.134),.4*t.tot+.6*t.rough);
    t.road+=.12*t.grain;
    return t;
}

// Roads don't run dead straight.
vec2 wander(Turf t,vec2 g){
    return g+vec2(0.,.38*sin(.53*g.x+.4)+.175*(t.patch-.5)+.11*t.grain);
}

// Two wheel tracks, this far from the middle of the road.
vec3 tracks(Turf t,vec3 ground,float path){
    float lanes=1.-smoothstep(.045,.26+t.tot*.28,abs(path-.83));
    float press=1.-smoothstep(.9,2.3+t.grain,path);
    float wear=clamp(.49*lanes+.57*press+.62*(t.tot-.5),0.,1.);
    return mix(ground,t.road,wear*(.54+.40*t.flake)*smoothstep(.18,.47,t.tot+.13));
}

// Trodden earth around the buildings.
vec3 building_sites(Turf t,vec3 ground,vec2 g){
    float b=30.;
    for(int i=0;i<pad_count;i++){
        b=min(b,box(g,pads[i].xy,pads[i].zw));
    }
    float blanket=1.-smoothstep(.3,2.88,b+2.6*(t.tot-.5));
    ground=mix(ground,t.road,.76*blanket);
    return ground*mix(.54,1.,smoothstep(.0,.58,b));
}

// The nearest well: how far, and whether it has run dry.
vec2 nearest_well(vec2 g){
    vec2 best=vec2(1000.,0.);
    for(int i=0;i<well_count;i++){
        float away=distance(g,wells[i].xy);
        if(away<best.x)best=vec2(away,wells[i].z);
    }
    return best;
}

vec3 ore_clay(Turf t,vec3 ground,vec2 well){
    float radius=well.x;
    if(radius>=6.)return ground;
    float apron=radius+1.38*(t.patch-.5)+.89*(t.flake-.5)+1.0*t.grain;
    float outcrop=1.-smoothstep(1.4,4.07,apron);
    vec3 clay=mix(vec3(.11,.046,.025),vec3(.45,.203,.066),.5*t.tot+.5*t.rough);
    clay+=vec3(.11,.073,.043)*(t.flake-.5)+.15*t.grain;
    clay=mix(clay,t.road*.81,well.y);
    ground=mix(ground,mix(t.road,clay,.86),outcrop);
    return ground*mix(.64,1.,smoothstep(.84,1.35,radius));
}

float cloud_light(vec2 g){
    vec2 p=g+vec2(7.14,3.7);
    return .82+.28*n(p*.076+vec2(2.6,-3.81));
}
