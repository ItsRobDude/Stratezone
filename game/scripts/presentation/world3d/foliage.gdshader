shader_type spatial;
render_mode cull_disabled;
varying vec3 w;
varying float y;
void vertex(){w=(MODEL_MATRIX*vec4(VERTEX,1.)).xyz;y=VERTEX.y;}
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

void fragment(){
    vec2 p=w.xz+vec2(w.y*.61,w.y*1.25);
    vec2 q=w.zy+vec2(.35*w.x,1.1*w.x);
    vec2 r=w.xy+vec2(.81*w.z,-.77*w.z);
    float f=n(p*2.1)*.37+n(r*5.8)*.4+n(q*13.)*.23;
    float h=n(q*29.);
    float spots=smoothstep(.64,.85,f+.24*(h-.5));
    vec3 base=COLOR.rgb;
    bool green=base.g>base.r;
    if(green){
        base+=spots*vec3(.048,.041,.009);
        base*=vec3(.92,.90,1.)*(1.+.66*(f-.5)+.23*(h-.5));
    }
    ALBEDO=base*mix(.62,1.,smoothstep(.0,.9,y));
    ROUGHNESS=.96;
}
