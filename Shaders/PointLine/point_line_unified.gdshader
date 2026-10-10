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
uniform float vector_field_intensity : hint_range(0.0, 5.0) = 0.0;
uniform float frequency_scale : hint_range(0.1, 10.0) = 2.5;

varying vec4 instance_color;

vec3 parametric_vector_field(vec3 position, float time) {
    float phase_x = position.x * frequency_scale + time * 2.0;
    float phase_z = position.z * frequency_scale + time * 2.0;
    return vec3(
        cos(phase_z + position.y),
        sin(phase_x) * cos(phase_z),
        sin(phase_x + position.y)
    );
}

void vertex() {
    instance_color = COLOR;
    vec3 world_position = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
    if (vector_field_intensity > 0.0) {
        VERTEX += parametric_vector_field(VERTEX, TIME)
            * vector_field_intensity * 0.08;
    }
    vec3 lens_offset = world_position - gravitational_lens_center;
    float lens_distance = length(lens_offset);
    if (gravitational_lens_strength > 0.0 && lens_distance < gravitational_lens_radius) {
        float lens_falloff = 1.0 - lens_distance / gravitational_lens_radius;
        vec3 radial_bend = -normalize(lens_offset + vec3(0.0001))
            * gravitational_lens_strength * lens_falloff * gravitational_lens_radius * 0.08;
        vec3 tangent = normalize(cross(radial_bend, vec3(0.0, 1.0, 0.0)) + vec3(0.0001));
        vec3 parametric_bend = tangent * sin(TIME * 2.0 + lens_distance * frequency_scale)
            * vector_field_intensity * 0.04;
        VERTEX += inverse(mat3(MODEL_MATRIX)) * (radial_bend + parametric_bend);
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
