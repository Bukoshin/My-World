shader_type sky;

float hash_cell(vec2 p) {
    vec3 n = fract(vec3(p.xyx) * 0.1031);
    n += dot(n, n.yzx + 33.33);
    return fract((n.x + n.y) * n.z);
}

float cloud_noise(vec2 p) {
    vec2 cell = floor(p);
    vec2 f = smoothstep(vec2(0.0), vec2(1.0), fract(p));
    float low = mix(hash_cell(cell), hash_cell(cell + vec2(1.0, 0.0)), f.x);
    float high = mix(hash_cell(cell + vec2(0.0, 1.0)), hash_cell(cell + vec2(1.0)), f.x);
    return mix(low, high, f.y);
}

void sky() {
    float altitude = clamp(EYEDIR.y, 0.0, 1.0);
    vec3 horizon = vec3(0.60, 0.72, 0.77);
    vec3 zenith = vec3(0.19, 0.40, 0.61);
    vec3 background = mix(horizon, zenith, smoothstep(0.0, 0.75, altitude));
    vec2 p = EYEDIR.xz / (altitude + 0.23) * vec2(2.6, 3.2);
    float density = cloud_noise(p) * 0.68 + cloud_noise(p * 2.45 + vec2(8.1, 5.2)) * 0.32;
    float cloud = smoothstep(0.55, 0.73, density) * smoothstep(0.025, 0.19, altitude);
    vec3 cloud_tint = mix(vec3(0.70, 0.77, 0.80), vec3(0.97, 0.92, 0.83), smoothstep(0.55, 0.84, density));
    COLOR = mix(background, cloud_tint, cloud * 0.72);
}
