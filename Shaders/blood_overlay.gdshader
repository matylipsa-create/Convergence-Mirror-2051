shader_type canvas_item;

uniform float blood_amount : hint_range(0.0, 1.0) = 0.0;
uniform vec4 blood_color : source_color = vec4(0.6, 0.05, 0.05, 0.8);
uniform vec2 impact_uv = vec2(0.5, 0.5);

void fragment() {
    float distance_from_impact = length((UV - impact_uv) * vec2(1.0, 1.6));
    float edge_mask = 1.0 - smoothstep(0.18, 1.0, distance_from_impact);
    float alpha = blood_color.a * blood_amount * edge_mask;
    COLOR = vec4(blood_color.rgb, alpha);
}
