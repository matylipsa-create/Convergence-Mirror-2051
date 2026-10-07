shader_type canvas_item;

uniform sampler2D screen_texture : hint_screen_texture, filter_linear_mipmap;
uniform float intensity : hint_range(0.0, 2.0) = 1.2;
uniform vec3 tint_color : source_color = vec3(0.1, 1.0, 0.4);
uniform float contrast : hint_range(0.5, 2.0, 0.01) = 1.2;
uniform float saturation : hint_range(0.0, 3.0, 0.01) = 1.35;
uniform float sharpen : hint_range(0.0, 1.0, 0.01) = 0.2;
uniform float scan_speed : hint_range(0.5, 5.0, 0.1) = 2.5;
uniform float scan_intensity : hint_range(0.0, 0.25, 0.01) = 0.04;

void fragment() {
    vec2 pixel = 1.0 / vec2(textureSize(screen_texture, 0));
    vec4 source = texture(screen_texture, SCREEN_UV);
    vec3 north = texture(screen_texture, SCREEN_UV + vec2(0.0, -pixel.y)).rgb;
    vec3 south = texture(screen_texture, SCREEN_UV + vec2(0.0, pixel.y)).rgb;
    vec3 east = texture(screen_texture, SCREEN_UV + vec2(pixel.x, 0.0)).rgb;
    vec3 west = texture(screen_texture, SCREEN_UV + vec2(-pixel.x, 0.0)).rgb;
    vec3 blur = (north + south + east + west) * 0.25;

    vec3 sharpened = source.rgb + (source.rgb - blur) * sharpen;
    vec3 graded = (sharpened - 0.5) * contrast + 0.5;
    float gray = dot(graded, vec3(0.299, 0.587, 0.114));
    vec3 enhanced = mix(vec3(gray), graded, saturation);
    float scan_line = sin(SCREEN_UV.y * 200.0 - TIME * scan_speed) * 0.5 + 0.5;
    enhanced += vec3(0.0, scan_line * scan_intensity, 0.0);

    COLOR = vec4(enhanced * tint_color * intensity, source.a);
}
