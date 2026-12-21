shader_type spatial;

// Worn gravel on the study floor. No map regions or gameplay surfaces.
varying vec2 ground;
uniform int view_index;
void vertex() {
    ground = VERTEX.xz;
}
float hash(vec2 p) {
    vec3 p3 = fract(p.xyx * 0.1031);
    p3 += dot(p3, p3.yzx + 33.33);
    return fract((p3.x + p3.y) * p3.z);
}
float noise(vec2 p) {
    vec2 i = floor(p);
    vec2 f = smoothstep(vec2(0.), vec2(1.), fract(p));
    return mix(mix(hash(i), hash(i+vec2(1,0)), f.x),
               mix(hash(i+vec2(0,1)), hash(i+vec2(1,1)), f.x), f.y);
}
float margin(vec2 center, vec2 half_size) {
    vec2 d = abs(ground-center) - half_size;
    return length(max(d, vec2(0.)))+min(0.,max(d.x,d.y));
}
void fragment() {
    float d = 200.;
    if (view_index == 0 || view_index == 1) d = margin(vec2(-6,-3),vec2(4.11,3.77));
    if (view_index == 0 || view_index == 2) d = min(d,margin(vec2(2.10,-3.45),vec2(2.,2.71)));
    if (view_index == 0 || view_index == 3) d = min(d,margin(vec2(8.5,-2.7),vec2(1.73,1.61)));
    if (view_index == 0 || view_index == 8 || view_index == 10) d = min(d,margin(vec2(12.03,-3.75),vec2(.62)));
    if (view_index == 0 || view_index == 9 || view_index == 10) {
        vec2 q = abs(ground-vec2(16.55,-2.54));
        d = min(d,max(max(q.x,q.y)-2.5,(q.x+q.y-4.)*.7071));
    }
    for(int i=0; i<3;i++) {
        if (view_index == 0 || view_index == 7 || view_index == 4+i)
            d=min(d,margin(vec2(0.65+float(i)*4.7,5.12),vec2(1.24)));
    }
    vec2 p = ground + vec2(4.7, -10.93);
    float coverage = .42*noise(p*.38) + .28*noise(p*1.52) + .19*noise(p*4.3) + .11*noise(p*11.);
    float stones = noise(p*25.) - .5;
    float exposed = coverage + .38*(1.-smoothstep(.1,1.86,d)) + .14*(1.-smoothstep(.1,2.,abs(ground.y-1.60)));
    vec3 turf = mix(vec3(.051,.085,.033), vec3(.205,.226,.107), coverage);
    vec3 dirt = mix(vec3(.109,.093,.068), vec3(.267,.224,.162), coverage);
    float fade = smoothstep(.4,.85,exposed);
    ALBEDO = (mix(turf,dirt,fade)+stones*.041) * mix(.44,1.,smoothstep(.0,.42,d));
    ROUGHNESS = .94;
}
