shader_type spatial;
render_mode cull_back, depth_draw_opaque;

uniform float eve_depletion : hint_range(0.0, 1.0) = 0.0;
uniform float strength_level : hint_range(0.0, 1.0) = 0.0;
uniform int style_mode : hint_range(0, 2) = 0;

varying vec2 body_uv;

void vertex() {
	body_uv = UV;
	float body_band = smoothstep(0.0, 0.22, UV.y)
		* (1.0 - smoothstep(0.72, 1.0, UV.y));
	float hypertrophy = max(eve_depletion * 0.12, strength_level * 0.18);
	float radial_scale = 1.0 + hypertrophy * body_band;
	VERTEX.xz *= radial_scale;
	NORMAL.xz /= radial_scale;
	NORMAL = normalize(NORMAL);
}

void fragment() {
	float mutation = clamp(max(eve_depletion, strength_level), 0.0, 1.0);
	float primary_curve = body_uv.x * 5.0 + sin(body_uv.y * 18.0) * 0.11;
	float primary_distance = abs(fract(primary_curve) - 0.5);
	float primary_veins = 1.0 - smoothstep(0.015, 0.055, primary_distance);
	float branch_curve = body_uv.x * 13.0 + sin(body_uv.y * 31.0 + body_uv.x * 9.0) * 0.08;
	float branch_distance = abs(fract(branch_curve) - 0.5);
	float branch_mask = smoothstep(0.15, 0.48, sin(body_uv.y * 12.0 + body_uv.x * 19.0));
	float branch_veins = (1.0 - smoothstep(0.018, 0.065, branch_distance)) * branch_mask;
	float veins = clamp(max(primary_veins, branch_veins * 0.65), 0.0, 1.0) * mutation;

	vec3 flesh = vec3(0.33, 0.24, 0.21);
	if (style_mode == 0) {
		flesh *= 1.12;
	} else if (style_mode == 1) {
		float dither = mod(floor(FRAGCOORD.x) + floor(FRAGCOORD.y), 2.0) * 0.035;
		flesh = floor((flesh + dither) * 16.0) / 16.0;
	} else {
		float facet = mod(floor(FRAGCOORD.x / 4.0) + floor(FRAGCOORD.y / 4.0), 2.0) < 1.0
			? 0.86 : 1.08;
		flesh *= facet;
	}

	vec3 vein_color = vec3(0.62, 0.018, 0.025);
	float pulse = 0.82 + 0.18 * sin(TIME * 3.0 + body_uv.y * 9.0);
	ALBEDO = mix(flesh, vein_color, veins * 0.82);
	ROUGHNESS = 0.78;
	EMISSION = vein_color * veins * pulse * 0.35;
}
