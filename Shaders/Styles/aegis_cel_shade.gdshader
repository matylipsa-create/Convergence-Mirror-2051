shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_back, diffuse_toon, specular_toon;

uniform vec4 albedo_color : source_color = vec4(0.75, 0.75, 0.8, 1.0);
uniform sampler2D texture_albedo : source_color, filter_linear_mipmap;
uniform bool use_albedo_texture = false;

uniform float toon_threshold : hint_range(0.0, 1.0) = 0.4;
uniform float toon_softness : hint_range(0.0, 0.2) = 0.02;
uniform vec4 shadow_color : source_color = vec4(0.04, 0.01, 0.06, 1.0);

uniform int palette_mode : hint_range(0, 1) = 0;
uniform vec4 rampage_primary : source_color = vec4(0.95, 0.0, 0.2, 1.0);
uniform vec4 rampage_secondary : source_color = vec4(0.08, 0.0, 0.02, 1.0);

void fragment() {
	vec4 base = albedo_color;
	if (use_albedo_texture) {
		base *= texture(texture_albedo, UV);
	}

	if (palette_mode == 1) {
		float luminance = dot(base.rgb, vec3(0.299, 0.587, 0.114));
		base.rgb = mix(rampage_secondary.rgb, rampage_primary.rgb, step(0.35, luminance));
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
	DIFFUSE_LIGHT += ALBEDO * final_shadow;
}
