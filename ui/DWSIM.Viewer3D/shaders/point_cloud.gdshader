// The points of a cloud (point_cloud.gd): squares of a few pixels, in the colour of the scan, in
// grey by the intensity of the return, in a ramp by the height, by what the extraction found
// each point to be, or by its distance to the equipment (the deviation map). A node of the octree is drawn
// with the spacing of its level, so the squares grow until they close the gaps between the points
// when the view comes near, up to four times the size the user set.
shader_type spatial;
render_mode unshaded, cull_disabled, shadows_disabled;

uniform float point_size = 2.0;
// The distance between the points of the node, metres.
uniform float spacing = 0.05;
// 0: the colour of the scan; 1: the intensity; 2: the height; 3: the class; 4: the deviation,
// which is then the whole alpha (0 on the reference, 254 at the range, 255 beyond it).
uniform int mode = 0;
// True when the cloud has the class of each point: it is in the three low bits of the alpha, and
// the intensity in the other five.
uniform bool classes = false;
// The heights (Y of the window) the ramp goes over.
uniform float height_low = 0.0;
uniform float height_high = 10.0;
// The points outside this box are left out.
uniform vec3 clip_low = vec3(-1.0e9);
uniform vec3 clip_high = vec3(1.0e9);
// The hidden volumes of the cloud: boxes turned about the vertical, in the frame of the window
// (the centre, half the sizes, and the cosine and the sine of the turn). Their points are left out.
uniform int hide_count = 0;
uniform vec3 hide_centre[16];
uniform vec3 hide_half[16];
uniform vec2 hide_turn[16];

varying vec3 tone;
varying float cut;

vec3 ramp(float t) {
	t = clamp(t, 0.0, 1.0) * 4.0;
	if (t < 1.0) return mix(vec3(0.10, 0.25, 0.85), vec3(0.10, 0.75, 0.85), t);
	if (t < 2.0) return mix(vec3(0.10, 0.75, 0.85), vec3(0.20, 0.75, 0.25), t - 1.0);
	if (t < 3.0) return mix(vec3(0.20, 0.75, 0.25), vec3(0.95, 0.85, 0.15), t - 2.0);
	return mix(vec3(0.95, 0.85, 0.15), vec3(0.90, 0.20, 0.15), t - 3.0);
}

vec3 class_tone(int c) {
	if (c == 1) return vec3(0.55, 0.45, 0.33); // ground
	if (c == 2) return vec3(0.62, 0.62, 0.66); // walls and platforms
	if (c == 3) return vec3(0.18, 0.68, 0.36); // pipes
	if (c == 4) return vec3(0.20, 0.47, 0.90); // shells
	if (c == 5) return vec3(0.62, 0.36, 0.86); // spheres
	if (c == 6) return vec3(0.93, 0.56, 0.16); // bodies
	if (c == 7) return vec3(0.78, 0.80, 0.20); // fittings
	return vec3(0.30, 0.31, 0.33);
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
	int alpha = int(floor(COLOR.a * 255.0 + 0.5));
	if (mode == 1) {
		tone = classes ? vec3(float(alpha / 8) / 31.0) : vec3(COLOR.a);
	} else if (mode == 3) {
		tone = class_tone(classes ? alpha - (alpha / 8) * 8 : 0);
	} else if (mode == 2) {
		tone = ramp((world.y - height_low) / max(height_high - height_low, 0.001));
	} else if (mode == 4) {
		tone = alpha >= 255 ? vec3(0.34, 0.35, 0.37) : ramp(float(alpha) / 254.0);
	} else {
		tone = COLOR.rgb;
	}
	cut = (any(lessThan(world, clip_low)) || any(greaterThan(world, clip_high))) ? 1.0 : 0.0;
	for (int i = 0; i < 16; i++) {
		if (i >= hide_count) {
			break;
		}
		vec3 d = world - hide_centre[i];
		float u = hide_turn[i].x * d.x - hide_turn[i].y * d.z;
		float v = hide_turn[i].y * d.x + hide_turn[i].x * d.z;
		if (abs(u) <= hide_half[i].x && abs(d.y) <= hide_half[i].y && abs(v) <= hide_half[i].z) {
			cut = 1.0;
		}
	}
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
