shader_type canvas_item;

uniform vec4 projection_color : source_color = vec4(0.20, 0.85, 1.0, 1.0);
uniform float breach_instability : hint_range(0.0, 1.0) = 0.0;

void vertex() {
    VERTEX.x += sin(TIME * 37.0 + VERTEX.y * 17.0)
        * breach_instability * 2.0;
}

void fragment() {
    vec4 projected = COLOR * projection_color;
    float pulse = 1.0 + sin(TIME * 8.0) * breach_instability * 0.12;
    COLOR = vec4(projected.rgb * pulse, projected.a);
}
