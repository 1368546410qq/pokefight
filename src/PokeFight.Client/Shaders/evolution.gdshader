shader_type spatial;
render_mode unshaded, blend_add, cull_disabled, depth_draw_never;
uniform float phase = 0.;
uniform bool mega = true;
uniform vec4 tint : source_color = vec4(1.);
void fragment(){
    vec2 p = vec2((UV.x-.5)*4.8, (1.-UV.y)*6.-.44);
    float spin = phase*8. + p.y*2.6;
    vec3 color = mega ? .63+.37*cos(spin*.7+p.x*3. + vec3(0.,2.1,4.2)) : tint.rgb;
    float height = smoothstep(-.14,.07,p.y)*(1.-smoothstep(2.2,5.44,p.y));
    float rays = pow(.5+.5*cos(p.x*24.+sin(phase*7.+p.x*9.)),6.);
    float beam = (1.-smoothstep(.25,1.4,abs(p.x)))*(.07+.32*rays);
    float helix = abs(abs(p.x)-abs(sin(spin)*1.07));
    float strand = (1.-smoothstep(.015,.07,helix))*(1.-smoothstep(1.6,3.5,p.y));
    float shell = length(vec2(p.x,(p.y-1.15)*.87));
    float halo = 1.-smoothstep(.01,.14,abs(shell-1.1-.32*phase));
    vec2 cells = vec2(p.x*3.,(p.y-4.*phase)*2.);
    float star = max(0.,1.-dot(abs(fract(cells)-.5),vec2(7.,4.)));
    star *= step(.58,fract(sin(dot(floor(cells),vec2(41.,17.)))*819.));
    ALBEDO = color*1.32+vec3(.45*star);
    ALPHA = clamp((beam+strand+halo+star)*height*sin(phase*3.14159),0.,1.);
}
