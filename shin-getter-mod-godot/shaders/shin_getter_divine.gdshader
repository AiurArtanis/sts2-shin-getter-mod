shader_type canvas_item;

// One material per transformed actor, shared only by its sprite and Spine rig.
// World-space wave across all slots, including fans with discontinuous UVs.
uniform float progress : hint_range(0.0,1.0) = 1.0;
uniform float center_y;
uniform float height = 610.0;
varying float elevation;
varying vec4 tint;

void vertex() {
    tint = COLOR;
    float wy = (MODEL_MATRIX * vec4(VERTEX, 0.0, 1.0)).y;
    elevation = clamp(0.5 + (center_y - wy) / max(height, 1.0), 0.0, 1.0);
}

void fragment() {
    vec4 pixel = texture(TEXTURE, UV);
    vec3 c = pixel.rgb;
    // Keep achromatic speculars, gold/red-yellow trim and violet membranes.
    float red = max(0.0, c.r - max(c.g, c.b));
    float mask = smoothstep(0.008, 0.085, red)
        * (1.0 - smoothstep(0.43, 0.75, c.g / max(0.001, c.r)))
        * (1.0 - smoothstep(0.62, 0.96, c.b / max(0.001, c.r)));
    vec3 cobalt = vec3(0.043, 0.285, 0.735);
    vec3 metal = vec3(min(c.g,c.b)) + cobalt * (c.r - min(c.g,c.b));
    metal += vec3(0.07, 0.095, 0.10) * red * smoothstep(0.76, 1.0, c.r);
    // Align the wave with the midpoint between the two rings, including lead-out.
    float front = (progress * 1.05 - 0.19) / 0.66 + 0.008197 - elevation;
    float light = 1.0 - smoothstep(0.0, 0.125, abs(front));
    float rim = 1.0 - smoothstep(0.0, 0.032, abs(front));
    vec3 hull = mix(c, metal, mask * smoothstep(-0.044, 0.035, front));
    hull += (vec3(0.06, 0.85, 0.68) * light + vec3(0.60, 0.80, 0.78) * rim)
        * (0.30 + 0.70 * max(c.r, c.g));
    COLOR = vec4(hull, pixel.a) * tint;
}
