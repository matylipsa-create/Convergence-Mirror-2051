shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_back, diffuse_toon, specular_toon;

uniform vec4 albedo_color : source_color = vec4(0.82, 0.84, 0.92, 1.0);
uniform sampler2D texture_albedo : source_color, filter_linear_mipmap;
uniform bool use_albedo_texture = false;

uniform float toon_threshold : hint_range(0.0, 1.0) = 0.42;
uniform float toon_softness : hint_range(0.0, 0.2) = 0.008;
uniform vec4 shadow_color : source_color = vec4(0.025, 0.008, 0.045, 1.0);
uniform bool hatching_enabled = true;
uniform float hatch_scale : hint_range(4.0, 80.0, 1.0) = 34.0;
uniform float hatch_strength : hint_range(0.0, 1.0, 0.01) = 0.32;
uniform float hatch_start : hint_range(0.0, 1.0, 0.01) = 0.12;
uniform float hatch_end : hint_range(0.01, 1.0, 0.01) = 0.48;
uniform vec4 hatch_color : source_color = vec4(0.012, 0.004, 0.022, 1.0);

uniform int palette_mode : hint_range(0, 1) = 0;
uniform vec4 rampage_primary : source_color = vec4(1.0, 0.015, 0.38, 1.0);
uniform vec4 rampage_secondary : source_color = vec4(0.12, 0.002, 0.035, 1.0);
uniform float palette_split : hint_range(0.0, 1.0) = 0.35;

void fragment() {
	vec4 base = albedo_color;
	if (use_albedo_texture) {
		base *= texture(texture_albedo, UV);
	}

	if (palette_mode == 1) {
		float luminance = dot(base.rgb, vec3(0.299, 0.587, 0.114));
		base.rgb = mix(rampage_secondary.rgb, rampage_primary.rgb, step(palette_split, luminance));
	}

	ALBEDO = base.rgb;
	ALPHA = base.a;
}

void light() {
	float ndotl = max(dot(normalize(NORMAL), normalize(LIGHT)), 0.0);
	float softness = max(toon_softness, 0.0001);
	float light_step = smoothstep(
		toon_threshold - softness,
		toon_threshold + softness,
		ndotl);
	vec3 final_shadow = mix(shadow_color.rgb, LIGHT_COLOR * ATTENUATION, light_step);

	if (hatching_enabled) {
		float light_amount = ndotl * ATTENUATION;
		float shadow_band = 1.0 - smoothstep(hatch_start, max(hatch_start + 0.001, hatch_end), light_amount);
		float diagonal = step(0.92, fract((UV.x + UV.y) * hatch_scale));
		float cross_diagonal = step(0.92, fract((UV.x - UV.y) * hatch_scale * 0.72));
		float hatch_mask = max(diagonal, cross_diagonal) * shadow_band * hatch_strength;
		final_shadow = mix(final_shadow, hatch_color.rgb, hatch_mask);
	}

	DIFFUSE_LIGHT += ALBEDO * final_shadow;
}
