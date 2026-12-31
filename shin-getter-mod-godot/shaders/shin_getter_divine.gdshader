shader_type canvas_item;

uniform float progress : hint_range(0.0, 1.0) = 1.0;
uniform float center_y; // Reserved for the v3 host.
uniform float height = 610.0;
// Enabled only on the wing slots listed in timing.json, never on the entire skeleton.
uniform bool wing = false;
uniform vec2 eye_world;
uniform vec3 phase = vec3(0.76, 0.002, 0.26);
varying vec2 world_pos;
varying vec4 tint;

void vertex() {
    tint = COLOR;
    world_pos = (MODEL_MATRIX * vec4(VERTEX, 0.0, 1.0)).xy;
}

void fragment() {
    vec4 pixel = texture(TEXTURE, UV);
    vec3 c = pixel.rgb;
    float red = max(0.0, c.r - max(c.g, c.b));
    float peak = max(c.r, max(c.g, c.b));
    vec3 paint;
    float mask;
    if (wing) {
        // Raise the dark membrane to vermilion; leave silver marks and ink intact.
        float tone = smoothstep(0.04, 0.32, peak);
        mask = (1.0 - smoothstep(0.35, 0.68, min(c.r, min(c.g,c.b)))) * smoothstep(0.024, 0.095, peak);
        paint = vec3(0.44 + 0.55*tone, 0.010 + 0.105*tone*tone, 0.028 + 0.018*tone);
        if (red > 0.22) paint = c;
        paint *= 0.89;
    } else {
        float denom = max(c.r, 0.001);
        mask = smoothstep(0.008, 0.085, red)
            * (1.0 - smoothstep(0.43, 0.75, c.g / denom))
            * (1.0 - smoothstep(0.62, 0.96, c.b / denom));
        float shade = min(c.g, c.b);
        paint = vec3(shade) + vec3(0.043, 0.285, 0.735)*(c.r-shade)
            + vec3(0.07, 0.095, 0.10)*red*smoothstep(0.76,1.0,c.r);
    }
    float t = 3.2 * progress;
    float radius = length(world_pos - eye_world) * (610.0 / max(height, 1.0));
    float front = t - phase.x - min(phase.z, phase.y * radius);
    float power = smoothstep(-0.21,-0.06,front) * (1.0-smoothstep(-0.06,0.08,front))
        * (0.18 + 0.82*peak) * (0.22 + 0.78*mask);
    vec3 hull = mix(c, paint, mask * smoothstep(-0.038,0.072,front))
        * (1.0 - vec3(0.96,0.40,0.36)*power)
        + vec3(0.025,1.18,0.75)*power;
    COLOR = vec4(min(hull, vec3(1.0)), pixel.a) * tint;
}
