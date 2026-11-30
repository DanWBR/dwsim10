// A soft gradient that runs along a pipe at a pace that follows the velocity of its stream: each
// wave brightens slowly toward its front and fades quickly after it, so the eye reads the
// direction of flow without hard rings round the pipe. The mesh is a thin sleeve over the pipe,
// a cylinder from the start of a straight piece of the line to its end, along its local Y (from
// -seg_len/2 to +seg_len/2); "start" is the length of line before the piece, so the waves carry
// on across the elbows.
shader_type spatial;
render_mode unshaded, cull_back, depth_draw_never, blend_mix;

uniform vec4 color : source_color = vec4(0.6, 0.85, 1.0, 1.0);
uniform float spacing = 3.0;
uniform float strength = 0.45;
instance uniform float seg_len = 1.0;
instance uniform float speed = 1.0;
instance uniform float start = 0.0;

varying float along;

void vertex() {
	along = VERTEX.y + seg_len * 0.5;
}

void fragment() {
	float s = start + along;
	// 0 at the tail of a wave, 1 at its front (the front is downstream)
	float phase = fract((s - TIME * speed) / spacing);
	float rise = smoothstep(0.0, 0.8, phase);
	float fall = 1.0 - smoothstep(0.8, 1.0, phase);
	float a = rise * fall;
	// the sides of the pipe, seen edge on, fade out, so the sleeve leaves no outline
	float facing = clamp(abs(dot(NORMAL, VIEW)), 0.0, 1.0);
	a *= smoothstep(0.0, 0.45, facing);
	ALBEDO = mix(color.rgb, vec3(1.0), 0.25 * a);
	ALPHA = a * strength;
}
