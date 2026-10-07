shader_type spatial;
render_mode specular_disabled;

uniform vec4 base_color : source_color = vec4(1.0);
uniform float roughness : hint_range(0.0, 1.0, 0.01) = 1.0;
uniform float facet_bands : hint_range(1.0, 5.0, 1.0) = 3.0;

void fragment() {
	ALBEDO = base_color.rgb * COLOR.rgb;
	ALPHA = base_color.a * COLOR.a;
	ROUGHNESS = roughness;
}

void light() {
	float ndotl = max(dot(NORMAL, LIGHT), 0.0);
	float quantized_light = floor(ndotl * facet_bands + 0.5) / facet_bands;
	DIFFUSE_LIGHT += ALBEDO * LIGHT_COLOR * ATTENUATION * quantized_light;
}
