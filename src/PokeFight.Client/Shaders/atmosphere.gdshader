shader_type canvas_item;
uniform sampler2D scene : hint_screen_texture, repeat_disable, filter_linear;
uniform vec4 strength;
uniform float clock_sec;
void fragment(){
    vec2 uv=SCREEN_UV;
    vec2 q=uv-.5;
    float edge=smoothstep(.14,.68,length(q));
    float phase=clock_sec*2.;
    float heat=sin(uv.y*220.+phase*4.)+sin(uv.x*48.+uv.y*80.+phase*2.);
    uv.x+=heat*.0014*strength.y;
    uv+=strength.x*edge*.015*vec2(sin(q.y*22.+phase),cos(q.x*26.-phase));
    vec3 col=texture(scene,uv).rgb;
    float stripe=pow(max(0.,cos(uv.y*46.+sin(uv.x*7.-phase)+phase)),8.);
    col=mix(col,vec3(.6,.26,.94),edge*strength.x*.36);
    col=mix(col,vec3(1.,.65,.23),strength.z*(.04+edge*.19+stripe*.035));
    col+=strength.w*stripe*edge*vec3(.12,.24,.22);
    COLOR=vec4(col,1.);
}
