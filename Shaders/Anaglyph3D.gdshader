shader_type canvas_item;

uniform sampler2D left_eye_texture : source_color, filter_linear, repeat_disable;
uniform sampler2D right_eye_texture : source_color, filter_linear, repeat_disable;

void fragment() {
	vec3 left_color = texture(left_eye_texture, UV).rgb;
	vec3 right_color = texture(right_eye_texture, UV).rgb;
	COLOR = vec4(left_color.r, right_color.g, right_color.b, 1.0);
}
