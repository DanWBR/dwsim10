// The points of a cloud (point_cloud.gd): squares of a few pixels, in the colour of the scan, in
// grey by the intensity of the return, or in a ramp by the height. A node of the octree is drawn
// with the spacing of its level, so the squares grow until they close the gaps between the points
// when the view comes near, up to four times the size the user set.
shader_type spatial;
render_mode unshaded, cull_disabled, shadows_disabled;

uniform float point_size = 2.0;
// The distance between the points of the node, metres.
uniform float spacing = 0.05;
// 0: the colour of the scan; 1: the intensity; 2: the height.
uniform int mode = 0;
// The heights (Y of the window) the ramp goes over.
uniform float height_low = 0.0;
uniform float height_high = 10.0;
// The points outside this box are left out.
uniform vec3 clip_low = vec3(-1.0e9);
uniform vec3 clip_high = vec3(1.0e9);

varying vec3 tone;
varying float cut;

vec3 ramp(float t) {
	t = clamp(t, 0.0, 1.0) * 4.0;
	if (t < 1.0) return mix(vec3(0.10, 0.25, 0.85), vec3(0.10, 0.75, 0.85), t);
	if (t < 2.0) return mix(vec3(0.10, 0.75, 0.85), vec3(0.20, 0.75, 0.25), t - 1.0);
	if (t < 3.0) return mix(vec3(0.20, 0.75, 0.25), vec3(0.95, 0.85, 0.15), t - 2.0);
	return mix(vec3(0.95, 0.85, 0.15), vec3(0.90, 0.20, 0.15), t - 3.0);
}

void vertex() {
	vec3 world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	vec4 view = VIEW_MATRIX * vec4(world, 1.0);
	// the pixels of one metre: the same everywhere in a parallel view, and by the depth otherwise
	float pixels = abs(PROJECTION_MATRIX[1][1]) * VIEWPORT_SIZE.y * 0.5;
	if (PROJECTION_MATRIX[3][3] == 0.0) {
		pixels /= max(-view.z, 0.05);
	}
	POINT_SIZE = clamp(spacing * pixels * 1.2, point_size, point_size * 4.0);
	if (mode == 1) {
		tone = vec3(COLOR.a);
	} else if (mode == 2) {
		tone = ramp((world.y - height_low) / max(height_high - height_low, 0.001));
	} else {
		tone = COLOR.rgb;
	}
	cut = (any(lessThan(world, clip_low)) || any(greaterThan(world, clip_high))) ? 1.0 : 0.0;
}

void fragment() {
	if (cut > 0.5) {
		discard;
	}
	vec3 c = tone;
	if (!OUTPUT_IS_SRGB) {
		// the colours of a scan are sRGB, and this renderer works in linear light
		c = mix(pow((c + vec3(0.055)) / 1.055, vec3(2.4)), c / 12.92, lessThan(c, vec3(0.04045)));
	}
	ALBEDO = c;
}
