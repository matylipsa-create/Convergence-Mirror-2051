shader_type spatial;
render_mode unshaded, specular_disabled;

uniform vec3 bloom_color : source_color = vec3(1.0, 0.72, 0.38);
uniform float bloom_strength : hint_range(0.0, 2.0, 0.01) = 0.12;
uniform float threshold : hint_range(0.0, 1.0, 0.01) = 0.75;

void fragment() {
	ALBEDO = COLOR.rgb;
	float brightness = max(max(COLOR.r, COLOR.g), COLOR.b);
	EMISSION = bloom_color * max(brightness - threshold, 0.0) * bloom_strength;
}
