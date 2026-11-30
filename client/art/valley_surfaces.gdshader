shader_type spatial;

varying vec3 world_position;
varying vec3 world_normal;
varying vec2 block_data;

float grain(vec2 cell) {
    vec3 hash = fract(vec3(cell.xyx) * 0.1031);
    hash += dot(hash, hash.yzx + 33.33);
    return fract((hash.x + hash.y) * hash.z);
}

float meadow(vec2 p) {
    vec2 cell = floor(p);
    vec2 blend = smoothstep(vec2(0.0), vec2(1.0), fract(p));
    float low = mix(grain(cell), grain(cell + vec2(1.0, 0.0)), blend.x);
    float high = mix(grain(cell + vec2(0.0, 1.0)), grain(cell + vec2(1.0)), blend.x);
    return mix(low, high, blend.y);
}

void vertex() {
    world_position = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
    world_normal = normalize(MODEL_NORMAL_MATRIX * NORMAL);
    block_data = UV2;
}

void fragment() {
    vec3 n = abs(world_normal);
    bool top = n.y >= max(n.x, n.z);
    vec2 p = top ? world_position.xz :
        vec2(n.x > n.z ? world_position.z : world_position.x, world_position.y);
    float style = round(block_data.x);
    float fine = grain(floor(p * 18.0));
    float speckle = grain(floor(p * 4.0));
    float detail = (fine - 0.5) * 0.13 + (speckle - 0.5) * 0.13;
    vec3 tint = COLOR.rgb;

    if (style == 1.0) {
        float moss = meadow(p * 0.55);
        vec2 tuft = fract(p * 5.0) - 0.5;
        float blade = 1.0 - smoothstep(0.03, 0.12, abs(tuft.x + tuft.y * 0.42));
        detail += (moss - 0.5) * 0.36
            - blade * step(0.73, speckle) * (1.0 - smoothstep(0.03, 0.33, abs(tuft.y))) * 0.12;
        tint *= mix(vec3(0.78, 0.93, 0.82), vec3(1.18, 1.05, 0.79), moss);
    } else if (style == 2.0) {
        detail += step(0.86, fine) * 0.13;
    } else if (style == 3.0) {
        float plank = floor(p.y * 4.0);
        float seam = min(fract(p.y * 4.0), fract((p.x + plank * 1.64) * 0.5));
        float fibers = grain(floor(p * vec2(3.0, 29.0)));
        detail = (grain(vec2(plank, floor((p.x + plank * 1.64) * 0.5))) - 0.5) * 0.17
            + (fibers - 0.5) * 0.13 - (1.0 - smoothstep(0.018, 0.075, seam)) * 0.33;
    } else if (style == 4.0) {
        float shingle = fract(p.y * 6.0 + grain(vec2(floor(p.x * 9.0), 0.0)) * 0.24);
        detail += (shingle - 0.5) * 0.23 + (grain(floor(p * vec2(27.0, 4.0))) - 0.5) * 0.19;
    } else if (style == 5.0) {
        vec2 ring = fract(p) - vec2(0.5);
        detail += top ? (fract(length(ring) * 12.0) - 0.5) * 0.19
            : (grain(floor(p * vec2(16.0, 2.0))) - 0.5) * 0.30;
    }

    ALBEDO = tint * (1.0 + detail);
    ROUGHNESS = 0.94;
}
