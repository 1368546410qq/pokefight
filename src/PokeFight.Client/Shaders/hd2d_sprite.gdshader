shader_type spatial;
render_mode cull_disabled, diffuse_lambert_wrap, specular_disabled;
uniform sampler2D sprite : source_color, filter_nearest, repeat_disable;
uniform float flash_white = 0.;
uniform float tera_crystal_amount = 0.;
uniform vec4 status_tint : source_color = vec4(1.);
uniform float facing = 1.;
void fragment(){
    vec2 uv = vec2(facing > 0. ? UV.x : 1.-UV.x, UV.y);
    vec4 tex = texture(sprite, uv);
    ALPHA = tex.a;
    ALPHA_SCISSOR_THRESHOLD = 0.5;
    ALBEDO = tex.rgb * status_tint.rgb;
    NORMAL = normalize(NORMAL + vec3((UV.x-.5)*.45, (.5-UV.y)*.4,0.));
    float facet = step(.71, fract((uv.x+uv.y)*5.+TIME));
    EMISSION = ALBEDO*.37 + vec3(flash_white*1.35) + vec3(.2,.75,1.)*facet*tera_crystal_amount;
}
