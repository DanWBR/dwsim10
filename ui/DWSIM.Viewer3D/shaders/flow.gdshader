// The flow in a line, drawn on a thin sleeve over the pipe and moving at the real velocity of
// each phase (m/s in the scene is m/s on the screen). The mesh is a cylinder from the start of a
// straight piece of the line to its end, along its local Y (from -seg_len/2 to +seg_len/2);
// "start" is the length of line before the piece, so the pattern carries on across the elbows.
//
// Each phase has a look of its own:
//   liquid: a soft gradient over a light tint, brightening toward the front of each wave;
//   gas: thin bright streaks in lanes round the pipe, faster and sparser than the liquid waves;
//   a second, heavier liquid: a layer of another tint under the lighter one;
//   solids: dark grains carried by the liquid, or by the gas when there isn't any liquid.
// When a horizontal line carries gas and liquid (or two liquids), they flow in layers: the liquid
// fills the lower part of the pipe as seen on the screen, up to the level its holdup gives, with a
// rippling surface. In a vertical line, or when one phase is only a trace, the minor phase flows
// dispersed in the other one, as bubbles or droplets.
shader_type spatial;
render_mode unshaded, cull_back, depth_draw_never, blend_mix;

uniform vec3 liquid_color : source_color = vec3(0.6, 0.78, 0.97);
uniform vec3 heavy_color : source_color = vec3(0.45, 0.9, 0.78);
uniform vec3 gas_color : source_color = vec3(1.0, 0.97, 0.9);
uniform vec3 solid_color : source_color = vec3(0.24, 0.17, 0.1);
uniform vec3 solid_halo : source_color = vec3(0.95, 0.88, 0.72);
// how strong the whole flow shows over the pipes, set in the environment panel
uniform float opacity : hint_range(0.0, 1.0) = 0.6;
// the clock of the flow, s: the window advances it at the speed set in the environment panel
uniform float flow_time = 0.0;

instance uniform float seg_len = 1.0;
instance uniform float start = 0.0;
// the outside radius of the pipe, m
instance uniform float rad = 0.05;
// velocities of the gas, of the liquids and of the solids, m/s
instance uniform float v_g = 0.0;
instance uniform float v_l = 0.0;
instance uniform float v_s = 0.0;
// in-situ fractions of gas, lighter liquid, heavier liquid and solid
instance uniform float f_g = 0.0;
instance uniform float f_l = 0.0;
instance uniform float f_h = 0.0;
instance uniform float f_s = 0.0;
// the liquid surface and the top of the heavier liquid across the pipe as seen on the screen,
// from -1 at its lower edge to 1 at its upper edge; strat is 1 when the phases flow in layers
instance uniform float lvl = 1.0;
instance uniform float lvl_h = -1.0;
instance uniform float strat = 0.0;

varying float along;

void vertex() {
	along = VERTEX.y + seg_len * 0.5;
}

float hash(vec2 p) {
	return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453);
}

// waves of liquid: 0 at the tail of each, 1 at its front (the front is downstream)
float waves(float s, float v, float t) {
	float spacing = clamp(v * 0.8, 0.8, 6.0);
	float ph = fract((s - t * v) / spacing);
	return smoothstep(0.0, 0.8, ph) * (1.0 - smoothstep(0.8, 1.0, ph));
}

// gas streaks in lanes round the pipe, each brightening from its tail to its head
float streaks(float s, float u, float v, float t) {
	float lanes = 6.0;
	float lane = floor(u * lanes);
	float x = fract(u * lanes) - 0.5;
	float len = clamp(v * 0.25, 0.5, 6.0);
	float period = len * (2.0 + 3.0 * hash(vec2(lane, 9.1)));
	float ph = fract((s - t * v) / period + hash(vec2(lane, 1.7)));
	float seg = len / period;
	float b = smoothstep(0.0, seg, ph) * (1.0 - smoothstep(seg, seg * 1.08, ph));
	return b * (1.0 - smoothstep(0.1, 0.4, abs(x)));
}

// round spots on a grid round and along the pipe (bubbles, droplets or grains): cell is their
// spacing in m, density the share of cells with one, size their radius in cells
float spots(float s, float u, float v, float t, float r, float cell, float density, float size, float seed) {
	float n = max(4.0, floor(6.2832 * r / cell));
	vec2 p = vec2(u * n, (s - t * v) / cell);
	vec2 c = floor(p);
	vec2 f = fract(p);
	if (hash(c + seed) > density) {
		return 0.0;
	}
	vec2 o = vec2(hash(c + seed + 3.1), hash(c + seed + 7.7)) * 0.5 + 0.25;
	float rr = size * (0.6 + 0.4 * hash(c + seed + 5.3));
	return 1.0 - smoothstep(rr * 0.6, rr, length(f - o));
}

// lays a layer of colour c and opacity x over what is there (premultiplied)
void over(inout vec3 col, inout float a, vec3 c, float x) {
	col = c * x + col * (1.0 - x);
	a = x + a * (1.0 - x);
}

// solid grains: a dark core in a light halo, so they read on light and dark pipes alike
void grains(inout vec3 col, inout float a, float s, float u, float t, float where) {
	float cell = clamp(rad * 0.5, 0.03, 0.1);
	float density = clamp(1.5 * sqrt(f_s), 0.15, 0.9);
	float halo = spots(s, u, v_s, t, rad, cell, density, 0.36, 11.0);
	float core = spots(s, u, v_s, t, rad, cell, density, 0.24, 11.0);
	over(col, a, solid_halo, where * 0.7 * halo);
	over(col, a, solid_color, where * 0.95 * core);
}

void fragment() {
	float t = flow_time;
	float s = start + along;
	float u = UV.x;
	float liquid = f_l + f_h;
	vec3 col = vec3(0.0);
	float a = 0.0;

	if (f_g + liquid + f_s > 0.0) {
		// where this point sits across the pipe as seen: -1 at the lower edge, 1 at the upper one
		vec3 axis = normalize((VIEW_MATRIX * MODEL_MATRIX * vec4(0.0, 1.0, 0.0, 0.0)).xyz);
		vec2 perp = length(axis.xy) > 1e-3 ? normalize(vec2(-axis.y, axis.x)) : vec2(0.0, 1.0);
		vec2 down = (VIEW_MATRIX * vec4(0.0, -1.0, 0.0, 0.0)).xy;
		if (length(down) < 0.05) {
			down = vec2(0.0, -1.0);
		}
		if (dot(perp, down) > 0.0) {
			perp = -perp;
		}
		float across = dot(NORMAL.xy, perp);
		float vert = smoothstep(0.55, 0.85, abs(normalize(MODEL_MATRIX[1].xyz).y));
		float layered = strat * (1.0 - vert);

		// in layers
		vec3 c1 = vec3(0.0);
		float a1 = 0.0;
		if (layered > 0.0) {
			float ripple = 0.035 * sin((s - t * v_l) * 6.2832 / max(0.4, 8.0 * rad));
			float wet = liquid > 0.0 ? 1.0 - smoothstep(lvl + ripple - 0.03, lvl + ripple + 0.03, across) : 0.0;
			float heavy = f_h > 0.0 ? 1.0 - smoothstep(lvl_h - 0.03, lvl_h + 0.03, across) : 0.0;
			if (f_g > 0.0) {
				over(c1, a1, gas_color, (1.0 - wet) * 0.8 * streaks(s, u, v_g, t));
			}
			if (liquid > 0.0) {
				vec3 lc = mix(liquid_color, heavy_color, heavy);
				over(c1, a1, lc, wet * (0.12 + 0.36 * waves(s, v_l, t)));
				if (f_g > 0.0 && lvl < 0.97) {
					// the surface of the liquid
					float edge = 1.0 - smoothstep(0.0, 0.05, abs(across - lvl - ripple));
					over(c1, a1, mix(lc, vec3(1.0), 0.6), 0.5 * edge);
				}
			}
			if (f_s > 0.0) {
				float carrier = liquid > 0.0 ? wet : 1.0;
				grains(c1, a1, s, u, t, carrier);
			}
		}

		// dispersed: the major phase everywhere, the minor one as bubbles or droplets in it
		vec3 c2 = vec3(0.0);
		float a2 = 0.0;
		if (layered < 1.0) {
			float spot = clamp(rad * 0.8, 0.03, 0.2);
			if (liquid >= f_g) {
				vec3 lc = f_h > f_l ? heavy_color : liquid_color;
				over(c2, a2, lc, 0.12 + 0.36 * waves(s, v_l, t));
				if (f_l > 0.0 && f_h > 0.0) {
					over(c2, a2, f_h > f_l ? liquid_color : heavy_color,
						0.6 * spots(s, u, v_l, t, rad, spot * 0.6, clamp(4.0 * min(f_l, f_h), 0.1, 0.8), 0.3, 23.0));
				}
				if (f_g > 0.0) {
					float b = spots(s, u, v_g, t, rad, spot, clamp(3.0 * f_g, 0.08, 0.9), 0.35, 37.0);
					// a bubble: a faint body with a brighter rim
					over(c2, a2, gas_color, 0.3 * b + 1.2 * b * (1.0 - b));
				}
			} else {
				over(c2, a2, gas_color, 0.8 * streaks(s, u, v_g, t));
				if (liquid > 0.0) {
					over(c2, a2, f_h > f_l ? heavy_color : liquid_color,
						0.65 * spots(s, u, v_l, t, rad, spot * 0.5, clamp(6.0 * liquid, 0.08, 0.9), 0.25, 51.0));
				}
			}
			if (f_s > 0.0) {
				grains(c2, a2, s, u, t, 1.0);
			}
		}

		col = mix(c2, c1, layered);
		a = mix(a2, a1, layered);
	}

	// the sides of the pipe, seen edge on, fade out, so the sleeve leaves no outline
	float facing = clamp(abs(dot(NORMAL, VIEW)), 0.0, 1.0);
	a *= smoothstep(0.0, 0.45, facing);
	ALBEDO = a > 1e-4 ? col / max(a, 1e-4) : vec3(0.0);
	// the opacity goes on the coverage only: the colour above is already divided by it
	ALPHA = a * opacity;
}
