shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_never;
uniform vec4 tint : source_color;
uniform float radius = 1.;
uniform float length_m = 1.;
uniform float extent = 1.;
uniform int mode = 0; // circle, strip, cone, aura, wave, contact shadow, tailwind
uniform float progress = 1.;
void fragment(){
    vec2 p = (UV - .5)*extent;
    float r = length(p);
    float edge = radius-r;
    if (mode==1) edge = min(min(p.x, length_m-p.x),radius-abs(p.y));
    if (mode==2) edge = min(length_m-r,p.x*radius/length_m-abs(p.y));
    if (edge<0.) discard;
    float border = 1.-smoothstep(.034,.06,edge);
    float tick = step(.5,fract(atan(p.y,p.x)*3.8197-TIME*.25));
    float ring = step(abs(edge-.14),.018)*tick;
    float alpha = .115 + border*.72 + ring*.38;
    if(mode==3) alpha = border*.9 + ring*.65 + pow(r/radius,5.)*.4;
    if(mode==4) alpha = border + pow(r/radius,8.)*.6;
    if(mode==5) alpha = .45*(1.-smoothstep(.25,1.,r/radius));
    if(mode==0) alpha += step(r,progress*radius)*.12;
    if(mode==6){
        float streak=fract(atan(p.y,p.x)*.47746-progress*.85);
        float band=1.-smoothstep(.018,.072,abs(edge-.55*streak));
        alpha=band*streak*.95;
    }
    ALBEDO = tint.rgb*(1.+border*.6);
    ALPHA = clamp(alpha,0.,1.)*tint.a;
}
