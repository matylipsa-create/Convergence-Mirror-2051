shader_type spatial;
render_mode specular_disabled;

uniform vec4 base_color : source_color = vec4(1.0);
uniform vec3 shadow_color : source_color = vec3(0.22, 0.19, 0.31);
uniform vec3 mid_color : source_color = vec3(0.62, 0.58, 0.67);
uniform vec3 light_color : source_color = vec3(1.0, 0.91, 0.76);
uniform float shadow_threshold : hint_range(0.0, 1.0, 0.01) = 0.3;
uniform float light_threshold : hint_range(0.0, 1.0, 0.01) = 0.72;

void fragment() {
	ALBEDO = base_color.rgb * COLOR.rgb;
	ALPHA = base_color.a * COLOR.a;
}

void light() {
	float ndotl = max(dot(NORMAL, LIGHT), 0.0);
	vec3 band = mix(shadow_color, mid_color, step(shadow_threshold, ndotl));
	band = mix(band, light_color, step(light_threshold, ndotl));
	DIFFUSE_LIGHT += ALBEDO * band * LIGHT_COLOR * ATTENUATION;
}
