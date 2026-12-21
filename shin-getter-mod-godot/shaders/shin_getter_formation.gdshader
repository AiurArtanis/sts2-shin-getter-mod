shader_type canvas_item;
render_mode unshaded;

// The approved illustration uses two inks over saturated primaries. Reject
// colour within each joint's mesh, including cut-outs between limbs.
void fragment() {
    vec3 rgb = texture(TEXTURE, UV).rgb;
    float darkest = min(rgb.r, min(rgb.g, rgb.b));
    float lightest = max(rgb.r, max(rgb.g, rgb.b));
    float a = 1.0 - smoothstep(0.09, 0.51, lightest - darkest);
    float paper = smoothstep(0.17, 0.88, (lightest + darkest) * 0.5);
    COLOR = vec4(mix(vec3(0.031, 0.025, 0.045), vec3(1.0, 0.999, 0.987), paper), a) * COLOR.a;
}
