shader_type spatial;
varying vec2 g;
uniform vec2 home;
uniform vec2 contested;
uniform vec2 base;
uniform vec2 foe;
uniform vec2 crossing;
uniform vec2 rally;
uniform vec2 depleted;
uniform int pad_count;
uniform vec4 pads[32];

void vertex(){g=(MODEL_MATRIX*vec4(VERTEX,1.)).xz;}
float hash(vec2 p){
    vec3 p3=fract(p.xyx*.1031);
    p3+=dot(p3,p3.yzx+33.33);
    return fract((p3.x+p3.y)*p3.z);
}
float n(vec2 p){
    vec2 i=floor(p);
    vec2 f=smoothstep(vec2(0.),vec2(1.),fract(p));
    return mix(mix(hash(i),hash(i+vec2(1,0)),f.x),
        mix(hash(i+vec2(0,1)),hash(i+vec2(1,1)),f.x),f.y);
}
float box(vec2 q,vec2 b){
    vec2 d=abs(g-q)-b;
    return length(max(d,vec2(0.)))+min(0.,max(d.x,d.y));
}
float track(vec2 p,vec2 a,vec2 b){
    vec2 v=b-a;
    return length(p-a-v*clamp(dot(p-a,v)/max(dot(v,v),.0001),0.,1.));
}
void fragment(){
    vec2 p=g+vec2(7.14,3.7);
    float m=n(p*.141);
    float swath=n(p*.057+5.);
    float patch=n(p*.44+.8*m);
    float flake=n(p*1.7);
    float rough=n(p*5.1);
    float grit=n(p*14.);
    float fine=hash(floor(p*46.));
    float speck=.41*rough+.34*grit+.25*fine-.50;
    float tot=.40*m+.23*patch+.17*flake+.12*rough+.08*grit;
    float grain=speck+.18*(flake-.5);
    float verge=.56*m+.44*swath;
    float dry=smoothstep(.39,.79,.72*tot+.28*swath);
    vec3 grass=mix(vec3(.048,.093,.034),vec3(.146,.207,.058),smoothstep(.22,.76,tot));
    grass=mix(grass,vec3(.26,.223,.103),dry*.46);
    grass=mix(grass,vec3(.028,.07,.028),.39*smoothstep(.5,.72,verge));
    grass*=.92+grain*.62+.23*(n(p*vec2(31.,14.)+1.3*flake)-.5);
    vec3 road=mix(vec3(.13,.086,.044),vec3(.334,.238,.134),.4*tot+.6*rough);
    road+=.12*grain;
    float b=30.;
    for(int i=0;i<pad_count;i++){
        b=min(b,box(pads[i].xy,pads[i].zw));
    }
    float start_distance=distance(g,home);
    float center_distance=distance(g,contested);
    float radius=min(start_distance,center_distance);
    float spent=start_distance<center_distance ? depleted.x : depleted.y;
    vec2 q=g+vec2(0.,.38*sin(.53*g.x+.4)+.175*(patch-.5)+.11*grain);
    float path=track(q,base+vec2(0.,4.1),crossing);
    path=min(path,track(q,crossing,rally));
    path=min(path,track(q,rally,foe+vec2(0.,3.5)));
    float lanes=1.-smoothstep(.045,.26+tot*.28,abs(path-.83));
    float press=1.-smoothstep(.9,2.3+grain,path);
    float wear=clamp(.49*lanes+.57*press+.62*(tot-.5),0.,1.);
    grass=mix(grass,road,wear*(.54+.40*flake)*smoothstep(.18,.47,tot+.13));
    float blanket=1.-smoothstep(.3,2.88,b+2.6*(tot-.5));
    grass=mix(grass,road,.76*blanket);
    grass*=mix(.54,1.,smoothstep(.0,.58,b));
    if(radius < 6.){
        if(radius<.87)discard;
        float apron=radius+1.38*(patch-.5)+.89*(flake-.5)+1.0*grain;
        float outcrop=1.-smoothstep(1.4,4.07,apron);
        vec3 clay=mix(vec3(.11,.046,.025),vec3(.45,.203,.066),.5*tot+.5*rough);
        clay+=vec3(.11,.073,.043)*(flake-.5)+.15*grain;
        clay=mix(clay,road*.81,spent);
        grass=mix(grass,mix(road,clay,.86),outcrop);
        grass*=mix(.64,1.,smoothstep(.84,1.35,radius));
    }
    float sun=.82+.28*n(p*.076+vec2(2.6,-3.81));
    ALBEDO=grass*sun;
    ROUGHNESS=.93;
}
