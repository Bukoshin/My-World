shader_type spatial;
render_mode cull_disabled, depth_draw_never;

varying vec3 world_position;

void vertex() {
    world_position = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
    vec2 p = world_position.xz;
    float broad = sin(dot(p, vec2(2.6, 1.2)) - TIME * 1.65);
    float cross_wave = sin(dot(p, vec2(-3.7, 2.8)) - TIME * 2.05);
    float crest = smoothstep(0.82, 0.99, broad * 0.62 + cross_wave * 0.38);
    vec3 surface = COLOR.rgb * (0.92 + broad * 0.06 + cross_wave * 0.04);
    ALBEDO = mix(surface, vec3(0.35, 0.62, 0.63), crest * 0.45);
    ROUGHNESS = 0.28;
    ALPHA = COLOR.a + crest * 0.08;
}
