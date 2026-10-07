shader_type spatial;
render_mode specular_disabled;

uniform vec4 base_color : source_color = vec4(1.0);
uniform vec3 shadow_tint : source_color = vec3(0.2, 0.17, 0.28);
uniform vec3 mid_tint : source_color = vec3(0.68, 0.65, 0.72);
uniform vec3 light_tint : source_color = vec3(1.0, 0.96, 0.86);
uniform float mid_threshold : hint_range(0.0, 1.0, 0.01) = 0.32;
uniform float lit_threshold : hint_range(0.0, 1.0, 0.01) = 0.72;

void fragment() {
	ALBEDO = base_color.rgb * COLOR.rgb;
	ALPHA = base_color.a * COLOR.a;
}

void light() {
	float ndotl = max(dot(NORMAL, LIGHT), 0.0);
	vec3 band_tint = mix(shadow_tint, mid_tint, step(mid_threshold, ndotl));
	band_tint = mix(band_tint, light_tint, step(lit_threshold, ndotl));
	DIFFUSE_LIGHT += ALBEDO * band_tint * LIGHT_COLOR * ATTENUATION;
}
