shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_back, specular_schlick_ggx;

uniform vec4 albedo_color : source_color = vec4(0.82, 0.84, 0.92, 1.0);
uniform vec4 shadow_tint : source_color = vec4(0.035, 0.018, 0.06, 1.0);
uniform vec4 mid_tint : source_color = vec4(0.68, 0.65, 0.76, 1.0);
uniform vec4 highlight_tint : source_color = vec4(1.0, 0.96, 0.88, 1.0);
uniform float shadow_threshold : hint_range(0.0, 1.0, 0.01) = 0.28;
uniform float highlight_threshold : hint_range(0.0, 1.0, 0.01) = 0.72;
uniform float band_softness : hint_range(0.0, 0.15, 0.005) = 0.015;
uniform float metallic : hint_range(0.0, 1.0, 0.01) = 0.15;
uniform float roughness : hint_range(0.0, 1.0, 0.01) = 0.7;
uniform vec4 emission_color : source_color = vec4(0.0, 0.0, 0.0, 1.0);
uniform float emission_energy : hint_range(0.0, 4.0, 0.05) = 0.0;

uniform bool hatching_enabled = true;
uniform bool cross_hatching = false;
uniform float hatch_frequency : hint_range(4.0, 96.0, 1.0) = 36.0;
uniform float hatch_line_width : hint_range(0.01, 0.2, 0.005) = 0.055;
uniform float hatch_strength : hint_range(0.0, 1.0, 0.01) = 0.36;
uniform vec4 hatch_color : source_color = vec4(0.012, 0.006, 0.022, 1.0);

varying vec2 hatch_uv;

void vertex() {
	hatch_uv = UV;
}

void fragment() {
	ALBEDO = albedo_color.rgb;
	METALLIC = metallic;
	ROUGHNESS = roughness;
	EMISSION = emission_color.rgb * emission_energy;
}

void light() {
	float ndotl = max(dot(normalize(NORMAL), normalize(LIGHT)), 0.0);
	float illumination = ndotl * ATTENUATION;
	float softness = max(band_softness, 0.0001);
	float mid_band = smoothstep(
		shadow_threshold - softness,
		shadow_threshold + softness,
		illumination);
	float highlight_band = smoothstep(
		highlight_threshold - softness,
		highlight_threshold + softness,
		illumination);

	vec3 shade = mix(shadow_tint.rgb, mid_tint.rgb * LIGHT_COLOR, mid_band);
	shade = mix(shade, highlight_tint.rgb * LIGHT_COLOR, highlight_band);

	if (hatching_enabled) {
		float shadow_amount = 1.0 - mid_band;
		float diagonal_phase = fract((hatch_uv.x + hatch_uv.y) * hatch_frequency);
		float diagonal_distance = min(diagonal_phase, 1.0 - diagonal_phase);
		float hatch = 1.0 - smoothstep(
			hatch_line_width,
			hatch_line_width + 0.015,
			diagonal_distance);

		if (cross_hatching) {
			float cross_phase = fract((hatch_uv.x - hatch_uv.y) * hatch_frequency * 0.72);
			float cross_distance = min(cross_phase, 1.0 - cross_phase);
			float cross_hatch = 1.0 - smoothstep(
				hatch_line_width,
				hatch_line_width + 0.015,
				cross_distance);
			hatch = max(hatch, cross_hatch);
		}

		shade = mix(shade, hatch_color.rgb, hatch * shadow_amount * hatch_strength);
	}

	DIFFUSE_LIGHT += ALBEDO * shade;
}
