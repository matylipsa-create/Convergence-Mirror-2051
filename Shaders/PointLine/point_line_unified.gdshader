shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_opaque;

uniform vec4 base_color : source_color = vec4(1.0);
uniform float emission_strength : hint_range(0.0, 5.0) = 0.0;
uniform int style_mode : hint_range(0, 2) = 0;
uniform bool billboard_enabled = true;
uniform bool line_mode = false;
uniform float breach_instability : hint_range(0.0, 1.0) = 0.0;
uniform float wireframe_jitter_intensity : hint_range(0.0, 1.0) = 0.0;
uniform float swarm_density : hint_range(0.0, 1.0) = 1.0;
uniform vec3 gravitational_lens_center = vec3(0.0);
uniform float gravitational_lens_radius : hint_range(0.1, 100.0) = 24.0;
uniform float gravitational_lens_strength : hint_range(0.0, 1.0) = 0.0;

varying vec4 instance_color;

void vertex() {
    instance_color = COLOR;
    vec3 world_position = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
    vec3 lens_offset = world_position - gravitational_lens_center;
    float lens_distance = length(lens_offset);
    if (gravitational_lens_strength > 0.0 && lens_distance < gravitational_lens_radius) {
        float lens_falloff = 1.0 - lens_distance / gravitational_lens_radius;
        vec3 radial_bend = -normalize(lens_offset + vec3(0.0001))
            * gravitational_lens_strength * lens_falloff * gravitational_lens_radius * 0.08;
        VERTEX += mat3(INV_MODEL_MATRIX) * radial_bend;
    }
    float jitter = max(breach_instability, wireframe_jitter_intensity);
    VERTEX.x += sin(TIME * 19.0 + VERTEX.y * 23.0 + VERTEX.z * 11.0)
        * jitter * 0.025;
    if (billboard_enabled) {
        float scale_x = length(MODEL_MATRIX[0].xyz);
        float scale_y = length(MODEL_MATRIX[1].xyz);
        float scale_z = length(MODEL_MATRIX[2].xyz);
        mat4 billboard_model = mat4(
            INV_VIEW_MATRIX[0] * scale_x,
            INV_VIEW_MATRIX[1] * scale_y,
            INV_VIEW_MATRIX[2] * scale_z,
            MODEL_MATRIX[3]
        );
        MODELVIEW_MATRIX = VIEW_MATRIX * billboard_model;
    }
}

void fragment() {
    vec4 shaded = instance_color * base_color;
    shaded.rgb *= mix(0.65, 1.0, swarm_density);
    if (style_mode == 0) {
        shaded.rgb *= 1.12;
    } else if (style_mode == 1) {
        float levels = 16.0;
        float threshold = mod(floor(FRAGCOORD.x) + floor(FRAGCOORD.y), 2.0) * 0.5;
        shaded.rgb = floor(shaded.rgb * levels + threshold) / levels;
    } else if (style_mode == 2 && !line_mode) {
        float facet = mod(floor(FRAGCOORD.x / 4.0) + floor(FRAGCOORD.y / 4.0), 2.0) < 1.0
            ? 0.82
            : 1.12;
        shaded.rgb *= facet;
    }

    ALBEDO = shaded.rgb;
    EMISSION = shaded.rgb * emission_strength;
    ALPHA = shaded.a;
}
