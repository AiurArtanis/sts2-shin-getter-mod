shader_type canvas_item;

// All of the Spine attachments share a world-space wave front. Atlas UVs
// are discontinuous across the arm, torso and wing meshes.
uniform float progress : hint_range(0.0, 1.0) = 1.0;
uniform float center_y;
uniform float height;
varying float elevation;
varying vec4 tint;

void vertex() {
    tint = COLOR;
    elevation = 0.5 + (center_y - (MODEL_MATRIX * vec4(VERTEX, 0.0, 1.0)).y) / max(height, 1.0);
}

void fragment() {
    vec4 pixel = texture(TEXTURE, UV);
    vec3 base = pixel.rgb;
    float red = smoothstep(0.015, 0.145, base.r - max(base.g, base.b));
    // Preserve white speculars, dark mechanical parts and gold highlights.
    float armor = red * (1.0 - smoothstep(0.42, 0.73, base.g / max(base.r, 0.001)));
    vec3 blue = vec3(0.075, 0.245, 0.68) * base.r + vec3(0.85, 0.76, 0.4) * base.b;
    float front = progress * 1.6 - 0.3 - clamp(elevation, 0.0, 1.0);
    float flash = 1.0 - smoothstep(0.0, 0.17, abs(front));
    vec3 hull = mix(base, blue, armor * smoothstep(-0.08, 0.06, front));
    hull += vec3(0.56, 0.95, 1.0) * flash * (0.35 + 0.65 * base.r);
    COLOR = vec4(hull, pixel.a) * tint;
}
