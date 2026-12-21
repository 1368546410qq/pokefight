shader_type spatial;
render_mode cull_disabled, diffuse_lambert_wrap, specular_disabled;
uniform sampler2D sprite : source_color, filter_nearest, repeat_disable;
uniform float flash_white = 0.;
uniform float tera_crystal_amount = 0.;
uniform vec4 tera_tint : source_color = vec4(1.);
uniform vec4 status_tint : source_color = vec4(1.);
uniform float facing = 1.;
void fragment(){
    vec2 uv = vec2(facing > 0. ? UV.x : 1.-UV.x, UV.y);
    vec4 tex = texture(sprite, uv);
    ALPHA = tex.a;
    ALPHA_SCISSOR_THRESHOLD = 0.5;
    ALBEDO = tex.rgb * status_tint.rgb;
    NORMAL = normalize(NORMAL + vec3((UV.x-.5)*.45, (.5-UV.y)*.4,0.));
    EMISSION = ALBEDO*.37 + vec3(flash_white*1.35);
    if (tera_crystal_amount > .0) {
        vec2 cell = vec2(uv.x*7.+uv.y*3.,uv.y*8.);
        vec2 edge = fract(cell);
        float tri = step(1.,edge.x+edge.y);
        float seed = fract(dot(floor(cell),vec2(.38,.71))+.53*tri);
        vec2 facet = vec2(seed-.5,tri-.5);
        vec4 refracted = texture(sprite, uv+facet*.04);
        float shine = pow(.5+.5*cos((uv.x+uv.y*.6-TIME*.36+seed*.18)*9.),14.);
        ALBEDO = mix(ALBEDO,refracted.rgb*status_tint.rgb,refracted.a*.32)*mix(vec3(1.),tera_tint.rgb,.42);
        NORMAL = normalize(NORMAL+vec3(facet*.6,0.));
        ROUGHNESS = .14;
        EMISSION += tera_tint.rgb*(.15+.4*seed)+vec3(shine*.76);
    }
}
