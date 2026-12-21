shader_type spatial;
// Order matches ArenaId. All fields use the same weather, terrain and mirror compositing.
uniform int venue;
uniform sampler2D mirror_tex : source_color, filter_nearest, repeat_disable;
uniform vec4 climate;
uniform vec4 field;
uniform float clock_sec;
uniform float night;
uniform float wetness;
varying vec2 world;
void vertex(){world = (MODEL_MATRIX*vec4(VERTEX,1.)).xz;}
float hash(vec2 p){
    vec3 a=fract(p.xyx*vec3(.1031,.1030,.0973));
    a+=dot(a,a.yzx+33.33);
    return fract((a.x+a.y)*a.z);
}
float stripe(float v,float w){return 1.-smoothstep(w,w+.025,abs(v));}
float box_edge(vec2 v){return max(abs(v.x),abs(v.y));}
float seam(vec2 uv){return step(.484,box_edge(fract(uv)-.5));}
void fragment(){
    vec2 p=floor(world*16.)/16.;
    float grain=hash(p);
    float chip=hash(floor(p*3.));
    float wave=sin(p.x*.84+p.y*.98)+sin(p.y*1.72-p.x*.75)+.36*sin(p.x*3.+p.y*4.);
    float patch=floor((wave*.12+grain*.12+.45)*6.)/6.;
    float d=length(world), border=box_edge(world);
    float angle=atan(world.y,world.x+.00001);
    float ring=stripe(d-4.65,.072)+stripe(d-4.36,.022)+stripe(d-1.31,.056);
    float diamond=abs(world.x)+abs(world.y);
    float crest=stripe(diamond-.94,.06)+step(diamond,.32);
    vec3 base,glow=vec3(0.);
    float mirror=0., water=0.;
    float ripple=sin(p.x*4.+p.y*24.-clock_sec*2.)+sin(p.x*7.-p.y*13.-clock_sec*2.6);
    if(venue==0){
        vec3 side=world.x<0.?vec3(.02,.93,.97):vec3(1.,.19,.076);
        vec2 grid=world*.8;
        base=mix(vec3(.032,.059,.145),vec3(.08,.18,.27),hash(floor(grid))*.44+step(d,4.6)*.38);
        base*=1.-seam(grid)*.38;
        float lane=max(abs(world.y)-2.1,abs(world.x)-7.2);
        base+=side*(.048*step(lane,0.)+.064*step(abs(world.x),7.2)*step(6.,abs(world.x)));
        float ticks=step(.52,fract(angle*15.279))*stripe(d-4.93,.103);
        float bracket=stripe(lane,.052)*step(4.7,d)+stripe(abs(world.x)-5.6,.044)*step(abs(world.y),1.6);
        glow=side*(ticks*.58+bracket+stripe(border-8.7,.045)+stripe(d-1.54,.038))*(.8+night*.45);
        glow+=vec3(.61,.96,1.)*(ring+crest+stripe(world.x,.024)*step(1.4,d)*step(d,4.6))*.8;
        mirror=.36;
    }else if(venue==1){
        float creek=abs(p.y+5.35+1.2*sin(p.x*.42)+.38*sin(p.x*.95));
        base=mix(vec3(.045,.245,.139),vec3(.46,.678,.124),patch)*(.89+grain*.14+hash(floor(p*4.))*.1);
        if(abs(d-4.65)<.49+chip*.2) base=mix(base,vec3(.63,.49,.23),.25);
        base=mix(base,vec3(.91,.82,.52),min(1.,ring+crest)*(.53+chip*.38));
        if(creek<1.34+.26*chip) base=mix(vec3(.29,.26,.16),vec3(.84,.66,.34),chip);
        if(creek<1.08+ripple*.036){
            base=mix(vec3(.024,.265,.32),vec3(.084,.65,.59),pow(creek*.93,3.));
            if(creek>1.01+ripple*.04) base=vec3(.65,.96,.92);
            water=1.; mirror=.41;
        }
    }else if(venue==2){
        vec2 rock=p*.61+vec2(sin(p.y*1.5),sin(p.x*1.4))*.14;
        base=mix(vec3(.058,.036,.084),vec3(.21,.14,.19),hash(floor(rock))*.54+patch*.38);
        float flow=.68+.29*sin(p.x*2.+p.y*3.-clock_sec*2.);
        float cut=abs(sin(p.y*.74+sin(p.x*.65))+.18*sin(3.*p.x)+.16*patch);
        float lava=step(cut,.055+.085*step(5.,d))*smoothstep(2.,5.,d);
        if(border>9.85+wave*.25) lava=1.;
        base*=1.-seam(rock)*.28;
        glow=mix(vec3(.9,.034,.008),vec3(1.85,.56,.013),flow*flow)*lava;
        glow+=vec3(1.,.32,.045)*(crest+ring*.57+stripe(d-4.95,.098)*step(.5,fract(angle*5.1)))*.88;
        glow+=vec3(.33,.024,.004)*smoothstep(.6,1.,1.-cut);
    }else if(venue==3){
        base=mix(vec3(.06,.24,.49),vec3(.32,.71,.85),.22+.58*patch)*(.94+.064*grain);
        float frost=smoothstep(6.9,10.3,border+wave*.66+chip*.48);
        base=mix(base,vec3(.78,.91,1.),frost);
        float crack=abs(sin(p.y*.85+p.x*.44)+.48*sin(p.x*.73-p.y*1.02)+.076*wave);
        base+=vec3(.19,.39,.43)*step(crack,.025)*smoothstep(2.8,5.,d);
        float spoke=abs(sin(angle*3.))*d;
        base+=vec3(.023,.116,.18)*stripe(abs(world.y+world.x*.46+sin(world.x)*.12)-3.1,.026);
        base+=vec3(.04,.12,.2)*stripe(abs(world.x-world.y*.75)-5.1,.023);
        glow=vec3(.29,.83,1.)*(stripe(spoke,.039)*step(d,1.7)+ring*.63+stripe(d-.8,.05)+step(.99,chip)*.41);
        mirror=.43*(1.-frost);
    }else if(venue==4){
        float dune=sin(p.y*2.3+sin(p.x*.7))+.32*sin(p.y*7.+p.x*1.4);
        base=mix(vec3(.65,.295,.106),vec3(.98,.69,.28),.43+.17*dune+.21*patch+.15*grain);
        vec2 tile=world*.93;
        if(d<4.6+patch*.62) base=mix(base,vec3(.46,.22,.102),.13+.3*seam(tile)+.15*hash(floor(tile)));
        float ray=step(.36,fract(angle*5.093))*stripe(d-4.98,.19);
        float seal=stripe(diamond-1.54,.061)+stripe(border-1.09,.059);
        base=mix(base,vec3(.045,.26,.24),min(1.,seal+crest+ring+ray)*.81);
        float band=step(.39,fract((angle+.2)*10.186))*stripe(d-6.49,.085);
        base=mix(base,vec3(.34,.083,.047),.41*(band+stripe(d-6.25,.035)+stripe(d-6.72,.028)));
        glow=vec3(.08,.82,.76)*(seal+crest+ring+ray)*night*.65;
    }else{
        // Wide pontoons connected by a planked central causeway, with shallow tidal channels.
        float edge=max(abs(p.x)-8.4,abs(p.y)-6.25);
        if(edge>0. || (abs(p.x)<2.65 && abs(p.y)>3.7)){
            water=1.; mirror=.42;
            base=mix(vec3(.019,.19,.36),vec3(.027,.78,.69),.34+patch*.58);
            if(abs(edge-.24+ripple*.083)<.093 || ripple>1.74) base=vec3(.61,.97,.94);
        }else{
            vec2 plank=world*vec2(.38,2.16);
            plank.x+=floor(plank.y)*.5;
            base=mix(vec3(.39,.154,.073),vec3(.92,.55,.21),hash(floor(plank))*.61+.2*grain);
            base*=1.-.43*seam(plank);
            if(abs(edge+.19)<.15) base=vec3(.13,.24,.32);
            base=mix(base,vec3(.99,.88,.54),min(1.,ring+crest+stripe(edge+.52,.043))*.78);
        }
    }
    if(water>.5 && ripple>1.84) base=vec3(.59,.96,.91);
    if(abs(border-9.65)<.043) glow+=vec3(.93,.67,.28);
    if(border>9.7) base*=.69;
    float wet=climate.x, frost=climate.y;
    float puddle=smoothstep(-.8,.85,wave+.5*grain);
    base=mix(base,vec3(.70,.85,.99),frost*(.42+.36*puddle));
    base=mix(base,vec3(.68,.4,.15),climate.z*(.22+grain*.22));
    base*=1.-wetness*(.22+puddle*.18);
    vec2 cell=floor(world*1.4);
    float age=fract(clock_sec*1.9+hash(cell));
    float drop=abs(length(fract(world*1.4)-.5)-age*.42);
    float splash=wet*(1.-smoothstep(.008,.032,drop))*(1.-age);
    base+=splash*.32;
    mirror=max(mirror,wetness*(.09+.38*puddle));
    if(mirror>.001){
        vec2 uv=vec2(SCREEN_UV.x,1.-SCREEN_UV.y)+vec2(.0016,.003)*(water*ripple+splash*2.);
        vec3 reflected=texture(mirror_tex,uv).rgb;
        if(venue==3) reflected*=vec3(.78,.95,1.);
        glow+=reflected*mirror;
        base*=1.-mirror*.79;
    }
    vec3 tint=field.x*vec3(1.,.72,.05)+field.y*vec3(.04,1.,.27)+field.z*vec3(1.,.38,.69)+field.w*vec3(.73,.17,1.);
    float pulse=.5+.5*sin(clock_sec*2.4);
    float bolt=step(.94,cos(p.x*2.7+floor(p.y*6.)*.77+clock_sec*3.));
    float leaves=step(.94,hash(floor(p*2.+vec2(0.,clock_sec*.2))));
    float mist=.5+.5*sin(p.x+p.y*2.+clock_sec);
    float glyph=step(.92,cos((abs(p.x)+abs(p.y))*4.-clock_sec*2.));
    float pattern=dot(field,vec4(bolt,leaves,mist,glyph));
    float rim=1.-smoothstep(.02,.14,min(abs(border-9.58),abs(d-4.92)));
    float inside=1.-step(9.7,border);
    base=mix(base,tint,.28*dot(field,vec4(1.))*inside);
    EMISSION=glow+tint*(rim*(.65+pulse*.6)+pattern*.22)*inside;
    ALBEDO=base;
    ROUGHNESS=mix(.95,.21,clamp(mirror*2.4,0.,1.));
}
