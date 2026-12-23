// Shared by everything painted without textures: the ground, the rocks and the water.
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
// Mossy grey rock at a place in the world.
vec3 stone(vec3 w){
    vec2 p=w.xz+vec2(w.y*.42,w.y*1.27);
    vec2 q=w.zy+vec2(.35*w.x,1.1*w.x);
    vec2 r=w.xy+vec2(.81*w.z,-.77*w.z);
    float f=n(p*1.77)*.68+n(q*4.3)*.32;
    float h=n(r*32.)-.5;
    float t=sin((w.x+.86*w.z+w.y*2.55)*21.+3.2*f+h*1.5);
    float moss=smoothstep(.52,.83,.65*f+.35*n(r*13.78));
    vec3 rock=mix(vec3(.052,.048,.042),vec3(.184,.155,.134),f);
    rock=mix(rock,vec3(.046,.072,.014),moss);
    return rock*(1.+h*.5+t*.07);
}
