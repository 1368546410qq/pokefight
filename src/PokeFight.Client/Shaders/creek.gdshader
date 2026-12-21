shader_type spatial;
uniform float rain;
uniform float clock_sec;
varying vec2 world;
void vertex(){world=(MODEL_MATRIX*vec4(VERTEX,1.)).xz;}
void fragment(){
    vec2 p=floor(world*24.)/24.;
    float edge=abs(p.y+5.35+1.2*sin(p.x*.42)+.38*sin(p.x*.95));
    float ripple=sin(p.x*4.+p.y*24.-clock_sec*2.)+sin(p.x*7.-p.y*13.-clock_sec*2.6);
    if(edge>1.08+ripple*.036) discard;
    ALBEDO=mix(vec3(.024,.265,.32),vec3(.084,.65,.59),pow(edge*.93,3.));
    if(ripple>1.85 || edge>1.01+ripple*.04) ALBEDO = vec3(.55,.95,.88);
    vec2 cell=floor(world*2.);
    float age=fract(clock_sec*2.+sin(dot(cell,vec2(37.,61.)))*133.);
    float ring=abs(length(fract(world*2.)-.5)-age*.47);
    ALBEDO+=rain*(1.-smoothstep(.015,.046,ring))*(1.-age)*.65;
    ROUGHNESS=.115;
    METALLIC=.36;
    NORMAL=normalize(NORMAL+vec3(ripple*.032,ripple*.035,.0));
}
