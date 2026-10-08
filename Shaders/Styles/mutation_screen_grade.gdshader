shader_type canvas_item;

uniform sampler2D screen_texture : hint_screen_texture, filter_linear, repeat_disable;
uniform float tension : hint_range(0.0, 1.0) = 0.0;
uniform float corruption : hint_range(0.0, 1.0) = 0.0;
uniform float ultimate_strength : hint_range(0.0, 1.0) = 0.0;

void fragment() {
	vec4 source = texture(screen_texture, SCREEN_UV);
	float danger = smoothstep(0.4, 1.0, tension);
	float mutation = corruption * 0.16;
	float pulse = ultimate_strength * (0.65 + 0.35 * sin(TIME * 24.0));
	float luminance = dot(source.rgb, vec3(0.2126, 0.7152, 0.0722));
	vec3 danger_palette = vec3(luminance * 1.16, luminance * 0.58, luminance * 0.52);
	vec3 mutation_palette = vec3(source.r * 1.12, source.g * 0.91, source.b * 0.91);
	vec3 graded = mix(source.rgb, danger_palette, danger * 0.28);
	graded = mix(graded, mutation_palette, mutation);

	float vignette = 1.0 - smoothstep(0.2, 0.95,
		length((SCREEN_UV - 0.5) * vec2(1.0, 1.3)));
	vec3 ultimate_color = vec3(1.0, 0.16, 0.08);
	graded = mix(graded, graded * vec3(1.22, 0.78, 0.7) + ultimate_color * 0.12,
		pulse * vignette * 0.7);

	COLOR = vec4(max(graded, vec3(0.0)), source.a);
}
