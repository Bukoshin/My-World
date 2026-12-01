shader_type spatial;

uniform sampler2D plank_texture : source_color, filter_linear_mipmap_anisotropic, repeat_enable;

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
    if (round(UV2.x) == 6.0 && UV2.y > 0.5) {
        vec3 p = world_position;
        vec3 warp = vec3(sin(dot(p, vec3(2.4, 1.8, 1.3))),
            sin(dot(p, vec3(1.7, 2.8, 1.1))), sin(dot(p, vec3(1.5, 1.2, 2.7))));
        float breeze = sin(TIME * 1.7 + p.x * 0.28 + p.z * 0.16);
        VERTEX += warp * vec3(0.13, 0.11, 0.13) + vec3(0.065, 0.015, 0.04) * breeze;
    }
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
        vec3 boards = texture(plank_texture, p.yx * 0.5).rgb;
        tint = mix(tint, boards * 2.7, 0.84);
        detail *= 0.25;
    } else if (style == 4.0) {
        float shingle = fract(p.y * 6.0 + grain(vec2(floor(p.x * 9.0), 0.0)) * 0.24);
        detail += (shingle - 0.5) * 0.23 + (grain(floor(p * vec2(27.0, 4.0))) - 0.5) * 0.19;
    } else if (style == 6.0) {
        vec2 samples = p * 7.0;
        vec2 stagger = vec2(grain(floor(samples.y) * vec2(0.0, 1.0)) * 0.95, 0.0);
        vec2 leaf_cell = floor(samples + stagger);
        vec2 center = vec2(grain(leaf_cell), grain(leaf_cell + vec2(10.0, 2.0)));
        vec2 within = fract(samples + stagger) - 0.5 + (center - 0.5) * 0.28;
        float leaflet = abs(within.x + within.y * 0.65) * 1.65 + abs(within.y) * 0.7;
        float leaf = 1.0 - smoothstep(0.26, 0.55, leaflet);
        float bunch = meadow(p * 1.4);
        vec3 shadow_leaf = vec3(0.60, 0.78, 0.64);
        vec3 sun_leaf = vec3(1.33, 1.20, 0.74);
        tint *= mix(shadow_leaf, sun_leaf, bunch * 0.65 + leaf * grain(leaf_cell) * 0.35);
        detail = (fine - 0.5) * 0.09 + leaf * 0.13;
    } else if (style == 5.0) {
        vec2 ring = fract(p) - vec2(0.5);
        detail += top ? (fract(length(ring) * 12.0) - 0.5) * 0.19
            : (grain(floor(p * vec2(16.0, 2.0))) - 0.5) * 0.30;
    }

    ALBEDO = tint * (1.0 + detail);
    ROUGHNESS = 0.94;
}
