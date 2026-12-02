// The sky of the plant: a gradient from the horizon to the zenith that follows the sun, the sun with
// its halo, the glow of dawn and dusk on the side of the sun, clouds that drift with the wind and
// take the light of the sun on the side facing it, and round stars and the moon at night.
// PlantEnvironment sets the uniforms from the hour and the weather: a clear day keeps a few fair
// weather clouds, a cloudy one covers half the sky, and rain and storms close it with low, dark
// clouds. The clouds are a noise texture (NoiseTexture2D) seen on a plane above the plant, so the
// window doesn't load any picture of a sky.
shader_type sky;
render_mode use_debanding;

// toward the sun and the moon (Godot frame), and the elevation of the sun in degrees
uniform vec3 sun_dir = vec3(0.0, 1.0, 0.0);
uniform vec3 moon_dir = vec3(0.0, 1.0, 0.0);
uniform float sun_el = 45.0;
// 0 at night, 1 in daylight
uniform float day : hint_range(0.0, 1.0) = 1.0;
// how much of the sky the clouds cover, and how heavy and dark they are (rain, storm)
uniform float cover : hint_range(0.0, 1.0) = 0.25;
uniform float heavy : hint_range(0.0, 1.0) = 0.0;
// the drift of the clouds, in noise units a second
uniform vec2 wind = vec2(0.0035, 0.0012);
uniform vec3 ground_color : source_color = vec3(0.32, 0.33, 0.3);
uniform sampler2D noise : filter_linear_mipmap, repeat_enable;

float hash(vec3 p) {
	p = fract(p * 0.3183099 + vec3(0.1, 0.2, 0.3));
	p *= 17.0;
	return fract(p.x * p.y * p.z * (p.x + p.y + p.z));
}

float fbm(vec2 p, bool cheap) {
	float a = texture(noise, p).r;
	if (cheap) {
		return a;
	}
	a += 0.5 * texture(noise, p * 2.03 + vec2(0.37, 0.11)).r;
	a += 0.25 * texture(noise, p * 4.07 + vec2(0.71, 0.53)).r;
	return a / 1.75;
}

void sky() {
	vec3 d = EYEDIR;
	float up = max(d.y, 0.0);
	// the dusk: the sun near the horizon, just above or below it
	float dusk = (1.0 - smoothstep(2.0, 20.0, sun_el)) * smoothstep(-9.0, -1.0, sun_el);
	float horizon = pow(1.0 - up, 4.0);

	vec3 zen = mix(vec3(0.0015, 0.0025, 0.008), vec3(0.11, 0.27, 0.66), day);
	vec3 hor = mix(vec3(0.010, 0.016, 0.035), vec3(0.50, 0.66, 0.86), day);
	vec3 col = mix(zen, hor, horizon);
	// the glow of dawn and dusk, strongest low on the side of the sun
	vec2 flat_d = normalize(d.xz + vec2(1e-5));
	vec2 flat_s = normalize(sun_dir.xz + vec2(1e-5));
	float toward = 0.5 + 0.5 * dot(flat_d, flat_s);
	col = mix(col, vec3(1.0, 0.42, 0.16), dusk * horizon * (0.25 + 0.75 * toward * toward) * 0.9);
	col = mix(col, vec3(0.32, 0.22, 0.42) * max(day, 0.15), dusk * (1.0 - horizon) * 0.35);

	// the sun and its halo, warmer when low
	float sd = max(dot(d, sun_dir), 0.0);
	vec3 sun_col = mix(vec3(1.0, 0.55, 0.25), vec3(1.0, 0.96, 0.9), smoothstep(3.0, 30.0, sun_el));
	float above = smoothstep(-2.0, 1.0, sun_el);
	vec3 halo = sun_col * (pow(sd, 400.0) * 0.6 + pow(sd, 24.0) * 0.18 + pow(sd, 4.0) * 0.06 * day) * above;
	float disk = smoothstep(0.99985, 0.99993, sd) * above;

	// stars and the moon, at night
	float night = 1.0 - smoothstep(0.0, 0.35, day);
	vec3 stars = vec3(0.0);
	if (night > 0.0 && d.y > 0.0 && !AT_CUBEMAP_PASS) {
		vec3 p = d * 260.0;
		vec3 cell = floor(p);
		float h = hash(cell);
		if (h > 0.9965) {
			vec3 c = cell + 0.5 + (vec3(hash(cell + 1.3), hash(cell + 2.7), hash(cell + 5.1)) - 0.5) * 0.5;
			float r = length(p - c);
			float b = (h - 0.9965) / 0.0035;
			stars = vec3(0.9, 0.93, 1.0) * smoothstep(0.42, 0.05, r) * (0.25 + 0.75 * b) * 1.6;
		}
		stars *= night * smoothstep(0.0, 0.25, d.y);
	}
	float md = max(dot(d, moon_dir), 0.0);
	vec3 moon = vec3(0.85, 0.88, 0.95) * (smoothstep(0.99975, 0.99988, md) * 1.4 + pow(md, 60.0) * 0.06) * night;

	// the clouds, on a plane above the plant
	float dens = 0.0;
	if (d.y > 0.0) {
		// a plane that bends down toward the horizon, so the clouds there don't stretch into streaks
		vec2 uv = d.xz / (d.y + 0.22) * 0.16 + wind * TIME;
		float n = fbm(uv, AT_CUBEMAP_PASS);
		float thr = 1.0 - cover;
		dens = smoothstep(thr - 0.06, thr + 0.22, n + 0.15 * heavy);
		// thin toward the horizon, where the plane runs far away
		dens *= smoothstep(0.0, 0.06, d.y);
		// lighter on the side toward the sun: less cloud a little further toward it
		float n2 = fbm(uv + normalize(sun_dir.xz + vec2(1e-4)) * 0.025, true);
		float lit = clamp(0.55 + (n - n2) * 5.0, 0.0, 1.0) * (1.0 - 0.75 * heavy);
		vec3 bright = mix(vec3(1.0), vec3(1.0, 0.62, 0.42), dusk) * mix(0.05, 1.05, day) * (1.0 - 0.6 * heavy);
		vec3 shade = mix(vec3(0.50, 0.53, 0.60), vec3(0.11, 0.12, 0.135), heavy) * mix(0.03, 0.95, day);
		// the heavy clouds keep the swirls of their underside
		shade *= 1.0 - 0.25 * heavy * (n - 0.5);
		vec3 cloud = mix(shade, bright, lit);
		cloud += sun_col * pow(sd, 12.0) * 0.35 * (1.0 - heavy) * day;
		col = mix(col, cloud, dens);
	}
	col += (halo * (1.0 - dens) + sun_col * disk * 6.0 * (1.0 - dens * 0.98)) ;
	col += (stars + moon) * (1.0 - dens);
	// a closed sky of rain hides the gradient under the haze at the horizon too
	col = mix(col, mix(vec3(0.015, 0.016, 0.02), vec3(0.26, 0.275, 0.29), day), heavy * horizon * 0.6);

	if (d.y < 0.0) {
		// below the horizon: the ground, lit by the day
		col = mix(hor, ground_color * mix(0.02, 0.5, day), smoothstep(0.0, 0.15, -d.y));
	}
	COLOR = col;
}
