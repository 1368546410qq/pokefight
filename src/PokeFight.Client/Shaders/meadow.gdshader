shader_type spatial;
uniform vec4 climate;
uniform vec4 field;
uniform float clock_sec;
varying vec2 world;
void vertex(){world = (MODEL_MATRIX*vec4(VERTEX,1.)).xz;}
float hash(vec2 p){
    vec3 a=fract(p.xyx*vec3(.1031,.1030,.0973));
    a+=dot(a,a.yzx+33.33);
    return fract((a.x+a.y)*a.z);
}
void fragment(){
    vec2 p=floor(world*14.)/14.;
    float creek=abs(p.y+5.35+1.2*sin(p.x*.42)+.38*sin(p.x*.95));
    float noise=hash(p);
    float wave=sin(p.x*.84+p.y*.98)+sin(p.y*1.72-p.x*.75)+.36*sin(p.x*3.+p.y*4.);
    float patch=floor((wave*.12+noise*.12+.45)*6.)/6.;
    vec3 grass=mix(vec3(.045,.245,.139),vec3(.46,.678,.124),patch);
    grass*=.89+noise*.14+hash(floor(p*4.))*.1;
    float d=length(p);
    float track=abs(d-4.65);
    float chip=hash(floor(p*3.));
    if(track<.49+chip*.2) grass=mix(grass,vec3(.63,.49,.23),.25);
    if((track<.135 && fract(atan(p.y,p.x)*12.73+.03)>.09) || abs(d-4.19)<.044 || abs(d-1.36)<.065)
        grass=mix(vec3(.48,.44,.25),vec3(.91,.82,.52),chip*.5+.32);
    float diamond=abs(p.x)+abs(p.y);
    if(abs(diamond-1.)<.08 || diamond<.35 || (min(abs(p.x),abs(p.y))<.052 && d<1.65))
        grass=mix(grass,vec3(.88,.83,.45),.7);
    if(creek<1.34+.26*chip) grass=mix(vec3(.29,.26,.16),vec3(.84,.66,.34),chip);
    if(creek<1.07+noise*.1) grass=vec3(.12,.3,.23);
    float boundary=max(abs(world.x),abs(world.y));
    if(abs(boundary-9.65)<.044) grass=vec3(.96,.77,.37);
    if(boundary>9.7) grass*=.65;
    float wet=climate.x, frost=climate.y;
    float puddle=smoothstep(-.8,.85,wave+.5*noise);
    grass=mix(grass,vec3(.70,.85,.99),frost*(.42+.36*puddle));
    grass=mix(grass,vec3(.68,.4,.15),climate.z*(.22+noise*.22));
    grass*=1.-wet*(.22+puddle*.18);
    vec2 cell=floor(world*1.4);
    float age=fract(clock_sec*1.9+hash(cell));
    float ring=abs(length(fract(world*1.4)-.5)-age*.42);
    grass+=wet*(1.-smoothstep(.008,.032,ring))*(1.-age)*.32;
    vec3 tint=field.x*vec3(1.,.72,.05)+field.y*vec3(.04,1.,.27)+field.z*vec3(1.,.38,.69)+field.w*vec3(.73,.17,1.);
    float pulse=.5+.5*sin(clock_sec*2.4);
    float bolt=step(.94,cos(p.x*2.7+floor(p.y*6.)*.77+clock_sec*3.));
    float leaves=step(.94,hash(floor(p*2.+vec2(0.,clock_sec*.2))));
    float mist=.5+.5*sin(p.x+p.y*2.+clock_sec);
    float glyph=step(.92,cos((abs(p.x)+abs(p.y))*4.-clock_sec*2.));
    float pattern=dot(field,vec4(bolt,leaves,mist,glyph));
    float rim=1.-smoothstep(.02,.14,min(abs(boundary-9.58),abs(d-4.92)));
    float inside=1.-step(9.7,boundary);
    grass=mix(grass,tint,.28*dot(field,vec4(1.))*inside);
    EMISSION=tint*(rim*(.65+pulse*.6)+pattern*.22)*inside;
    ALBEDO=grass;
    ROUGHNESS=mix(1.,.095,wet*(.35+puddle*.65));
    METALLIC=.48*wet*puddle;
}
