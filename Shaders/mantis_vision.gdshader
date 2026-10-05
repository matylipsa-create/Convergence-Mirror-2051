shader_type canvas_item;

uniform sampler2D SCREEN_TEXTURE : hint_screen_texture, filter_linear;
uniform float intensity : hint_range(0.0, 2.0) = 1.2;
uniform vec3 tint_color = vec3(0.1, 1.2, 0.4);
uniform float contrast : hint_range(1.0, 20.0) = 18.0;

void fragment() {
    vec4 col = texture(SCREEN_TEXTURE, SCREEN_UV);
    vec3 lum = vec3(dot(col.rgb, vec3(0.299, 0.587, 0.114)));
    vec3 enhanced = mix(lum, col.rgb, contrast);
    vec3 final_color = enhanced * tint_color * intensity;
    COLOR = vec4(final_color, col.a);
}
