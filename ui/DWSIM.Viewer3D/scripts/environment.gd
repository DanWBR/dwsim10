## The surroundings of the plant: the sun and the moon by the hour, the sky, the ground (a concrete
## pad under the plant, a gravel band around it, grass beyond), the lamps of the site and aircraft warning
## lights that come on at night, the weather (cloud, rain, storm, snow, fog, with wind), the
## ambient sounds that go with the hour and the weather, and the quality of the picture.
## The settings are kept between runs (user://environment.cfg).
class_name PlantEnvironment
extends Node3D

enum Weather { CLEAR, CLOUDY, RAIN, STORM, SNOW, FOG }
const WEATHER_NAMES := ["Clear", "Cloudy", "Rain", "Storm", "Snow", "Fog"]
enum Quality { LOW, MEDIUM, HIGH }
const QUALITY_NAMES := ["Low", "Medium", "High"]
## The look of what the window draws from its own models: the Kenney low-poly kits, or realistic
## models where the window has them (the people and some vehicles), with the Kenney ones elsewhere.
enum Style { STYLIZED, REALISTIC }
const STYLE_NAMES := ["Stylized", "Realistic"]

## Southern latitude of a Brazilian plant, degrees; the plot plan's Y is north.
const LATITUDE := -22.9
const SETTINGS := "user://environment.cfg"

var main: Node3D
var env: Environment
var sun: DirectionalLight3D
var moon: DirectionalLight3D
var flash: DirectionalLight3D
var sky_mat: ShaderMaterial

var hour := 10.0
## Hours of plant time per second of real time; 0 keeps the hour.
var cycle_speed := 0.0
var weather := Weather.CLEAR
var wind := 3.0
var quality := Quality.MEDIUM
var style := Style.STYLIZED
## The mascot of the plant (mascot.gd): its id ("" for none), its name and whether it wears its PPE.
## It belongs to the plant: the scene brings it from the flowsheet's site, and a change in the panel
## goes back to DWSIM (site.mascot). "--mascot=<id|none>" sets it for one run.
var mascot_id := ""
var mascot_name := ""
var mascot_ppe := true
var _mascot_arg := false
var _mascot_opt: OptionButton
var _mascot_name: LineEdit
var _mascot_box: CheckBox
## Whether the window asks the system for HDR output, on a display that has it.
var hdr_display := false
## Whether every item shows its tag, or only the selected ones (L, or All labels in the panel).
var all_labels := false
var _labels_box: CheckBox
var sound_on := true
## The flow drawn along the lines: off until the user turns it on, and how strong it shows (0.1 to 1).
var show_flow := false
var flow_opacity := 0.6
## How fast the fastest flow of the plant moves on the screen, from 0.1 to 10 m/s; the other
## phases move in proportion to their velocities (SceneBuilder.advance_flow).
var flow_speed := 2.0
var volume := 0.6
## How bright the picture is, over the exposure the hour and the weather give (1: as they give).
var brightness := 1.0
## How far the light and dark parts of the picture stand apart (1: as the tone mapping leaves them).
var contrast := 1.0
## Seconds the flyby stays on each unit (B in the window, and the recorded videos).
var flyby_hold := 4.0

var pad: MeshInstance3D
var gravel: MeshInstance3D
var _ground_mat: StandardMaterial3D
var _pad_mat: StandardMaterial3D
var _gravel_mat: StandardMaterial3D
var _beacons_root: Node3D
var _rain: GPUParticles3D
var _snow: GPUParticles3D
var _players := {}
var _next_flash := 8.0
var _flash_time := -1.0
var _night := false
var _panel: PanelContainer
var _time_slider: HSlider
var _time_label: Label
var _updating := false


func _init(owner_main: Node3D, environment: Environment, sun_light: DirectionalLight3D) -> void:
	main = owner_main
	env = environment
	sun = sun_light


func _ready() -> void:
	sky_mat = ShaderMaterial.new()
	sky_mat.shader = load("res://shaders/sky.gdshader")
	sky_mat.set_shader_parameter("noise", _cloud_noise())
	env.sky.sky_material = sky_mat
	# the clouds drift, so the light of the sky is taken again every frame (at the size that allows)
	env.sky.process_mode = Sky.PROCESS_MODE_REALTIME
	env.sky.radiance_size = Sky.RADIANCE_SIZE_256
	env.ambient_light_sky_contribution = 1.0

	moon = DirectionalLight3D.new()
	moon.light_color = Color(0.62, 0.7, 0.95)
	moon.shadow_enabled = true
	moon.directional_shadow_mode = DirectionalLight3D.SHADOW_PARALLEL_2_SPLITS
	moon.sky_mode = DirectionalLight3D.SKY_MODE_LIGHT_ONLY
	add_child(moon)
	flash = DirectionalLight3D.new()
	flash.light_color = Color(0.85, 0.88, 1.0)
	flash.light_energy = 0.0
	flash.sky_mode = DirectionalLight3D.SKY_MODE_LIGHT_ONLY
	flash.rotation_degrees = Vector3(-70, 30, 0)
	add_child(flash)

	_ground_mat = _textured("grass", 6.0)
	_pad_mat = _textured("concrete", 3.0)
	_gravel_mat = _textured("gravel", 2.5)
	main.ground.material_override = _ground_mat
	pad = MeshInstance3D.new()
	pad.mesh = PlaneMesh.new()
	pad.material_override = _pad_mat
	add_child(pad)
	gravel = MeshInstance3D.new()
	gravel.mesh = PlaneMesh.new()
	gravel.material_override = _gravel_mat
	add_child(gravel)
	_beacons_root = Node3D.new()
	add_child(_beacons_root)
	_rain = _particles(true)
	_snow = _particles(false)
	for layer in ["wind", "birds_day", "crickets_night", "rain", "storm"]:
		var p := AudioStreamPlayer.new()
		var stream = load("res://assets/sounds/%s.ogg" % layer)
		if stream is AudioStreamOggVorbis:
			stream.loop = true
		p.stream = stream
		p.volume_db = -80.0
		add_child(p)
		_players[layer] = p
	_load_settings()
	_apply_args()
	PlantPeople.realistic = style == Style.REALISTIC
	SiteObjects.realistic = style == Style.REALISTIC
	SceneBuilder.set_flow_opacity(flow_opacity)
	SceneBuilder.flow_speed = flow_speed
	set_quality(quality)
	set_hdr_display(hdr_display)
	_apply()


# --- settings --------------------------------------------------------------------------------

func _load_settings() -> void:
	var cfg := ConfigFile.new()
	if cfg.load(SETTINGS) != OK:
		if RenderingServer.get_current_rendering_method() == "gl_compatibility":
			quality = Quality.LOW
		return
	hour = float(cfg.get_value("env", "hour", hour))
	cycle_speed = float(cfg.get_value("env", "cycle_speed", cycle_speed))
	weather = int(cfg.get_value("env", "weather", weather))
	quality = int(cfg.get_value("env", "quality", quality))
	style = clampi(int(cfg.get_value("env", "style", style)), 0, STYLE_NAMES.size() - 1)
	sound_on = bool(cfg.get_value("env", "sound", sound_on))
	volume = float(cfg.get_value("env", "volume", volume))
	brightness = clampf(float(cfg.get_value("env", "brightness", brightness)), 0.5, 2.0)
	contrast = clampf(float(cfg.get_value("env", "contrast", contrast)), 0.5, 1.5)
	flyby_hold = clampf(float(cfg.get_value("env", "flyby_hold", flyby_hold)), 1.0, 30.0)
	hdr_display = bool(cfg.get_value("env", "hdr_display", hdr_display))
	all_labels = bool(cfg.get_value("env", "all_labels", all_labels))
	show_flow = bool(cfg.get_value("env", "flow", show_flow))
	flow_opacity = clampf(float(cfg.get_value("env", "flow_opacity", flow_opacity)), 0.1, 1.0)
	flow_speed = clampf(float(cfg.get_value("env", "flow_speed", flow_speed)), 0.1, 10.0)


func save_settings() -> void:
	var cfg := ConfigFile.new()
	cfg.set_value("env", "hour", hour)
	cfg.set_value("env", "cycle_speed", cycle_speed)
	cfg.set_value("env", "weather", weather)
	cfg.set_value("env", "quality", quality)
	cfg.set_value("env", "style", style)
	cfg.set_value("env", "sound", sound_on)
	cfg.set_value("env", "volume", volume)
	cfg.set_value("env", "brightness", brightness)
	cfg.set_value("env", "contrast", contrast)
	cfg.set_value("env", "flyby_hold", flyby_hold)
	cfg.set_value("env", "hdr_display", hdr_display)
	cfg.set_value("env", "all_labels", all_labels)
	cfg.set_value("env", "flow", show_flow)
	cfg.set_value("env", "flow_opacity", flow_opacity)
	cfg.set_value("env", "flow_speed", flow_speed)
	cfg.save(SETTINGS)


## "--time=21.5 --weather=rain --quality=high --flow=0.8 --style=realistic" (for pictures) win over
## the saved settings.
func _apply_args() -> void:
	for arg in OS.get_cmdline_user_args():
		if arg.begins_with("--time="):
			hour = clampf(float(arg.get_slice("=", 1)), 0.0, 24.0)
			cycle_speed = 0.0
		elif arg.begins_with("--weather="):
			var w := WEATHER_NAMES.find(arg.get_slice("=", 1).capitalize())
			if w >= 0:
				weather = w
		elif arg.begins_with("--flow="):
			# "--flow=0.8" shows the flow that strong, "--flow=off" leaves it out
			var fv := arg.get_slice("=", 1)
			show_flow = fv != "off"
			if fv.is_valid_float():
				flow_opacity = clampf(float(fv), 0.1, 1.0)
		elif arg.begins_with("--flow-speed="):
			flow_speed = clampf(float(arg.get_slice("=", 1)), 0.1, 10.0)
		elif arg.begins_with("--mascot="):
			# "--mascot=luna" puts that pet out, "--mascot=none" none
			var mid := arg.get_slice("=", 1)
			mascot_id = "" if mid == "none" else mid
			_mascot_arg = true
		elif arg.begins_with("--style="):
			var st := STYLE_NAMES.find(arg.get_slice("=", 1).capitalize())
			if st >= 0:
				style = st
		elif arg.begins_with("--quality="):
			var q := QUALITY_NAMES.find(arg.get_slice("=", 1).capitalize())
			if q >= 0:
				quality = q
		elif arg.begins_with("--brightness="):
			brightness = clampf(float(arg.get_slice("=", 1)), 0.5, 2.0)
		elif arg.begins_with("--contrast="):
			contrast = clampf(float(arg.get_slice("=", 1)), 0.5, 1.5)
		elif arg == "--mute":
			sound_on = false
		elif arg == "--all-labels":
			all_labels = true


# --- materials and pieces --------------------------------------------------------------------

func _textured(name: String, tile_m: float) -> StandardMaterial3D:
	var m := StandardMaterial3D.new()
	m.albedo_texture = load("res://assets/textures/%s_albedo.jpg" % name)
	m.normal_enabled = true
	m.normal_texture = load("res://assets/textures/%s_normal.jpg" % name)
	m.roughness_texture = load("res://assets/textures/%s_roughness.jpg" % name)
	m.roughness_texture_channel = BaseMaterial3D.TEXTURE_CHANNEL_RED
	m.uv1_triplanar = true
	m.uv1_world_triplanar = true
	m.uv1_scale = Vector3.ONE / tile_m
	m.texture_filter = BaseMaterial3D.TEXTURE_FILTER_LINEAR_WITH_MIPMAPS_ANISOTROPIC
	m.set_meta("albedo", m.albedo_color)
	return m


## The noise the clouds are drawn from: smooth simplex noise in a few octaves, tiling, so the
## sky repeats it without a seam as the clouds drift.
func _cloud_noise() -> NoiseTexture2D:
	var fn := FastNoiseLite.new()
	fn.noise_type = FastNoiseLite.TYPE_SIMPLEX_SMOOTH
	fn.seed = 11
	fn.frequency = 0.008
	fn.fractal_type = FastNoiseLite.FRACTAL_FBM
	fn.fractal_octaves = 5
	fn.fractal_gain = 0.5
	var t := NoiseTexture2D.new()
	t.width = 512
	t.height = 512
	t.seamless = true
	t.generate_mipmaps = true
	t.noise = fn
	return t


## The direction toward a light at an elevation and an azimuth (DWSIM frame: Y north, X east, Z up).
static func toward(el_deg: float, az_deg: float) -> Vector3:
	var el := deg_to_rad(el_deg)
	var az := deg_to_rad(az_deg)
	return CameraRig.g(Vector3(cos(el) * sin(az), cos(el) * cos(az), sin(el))).normalized()


## The picture of a rain streak: white, opaque along its middle, fading across its width and
## toward both ends.
func _streak() -> ImageTexture:
	var img := Image.create_empty(8, 64, false, Image.FORMAT_RGBA8)
	for x in 8:
		var across := 1.0 - absf((x + 0.5) / 4.0 - 1.0)
		for y in 64:
			var along := sin(PI * (y + 0.5) / 64.0)
			img.set_pixel(x, y, Color(1, 1, 1, pow(across, 1.5) * pow(along, 0.7)))
	return ImageTexture.create_from_image(img)


func _particles(rain: bool) -> GPUParticles3D:
	var p := GPUParticles3D.new()
	var pm := ParticleProcessMaterial.new()
	pm.emission_shape = ParticleProcessMaterial.EMISSION_SHAPE_BOX
	pm.direction = Vector3(0, -1, 0)
	pm.spread = 3.0 if rain else 15.0
	pm.initial_velocity_min = 14.0 if rain else 0.8
	pm.initial_velocity_max = 18.0 if rain else 1.6
	pm.gravity = Vector3(0, -9.8, 0) if rain else Vector3(0, -0.6, 0)
	# the streaks of the rain turn round their own length to face the camera (billboard below)
	pm.particle_flag_align_y = false
	if not rain:
		pm.turbulence_enabled = true
		pm.turbulence_noise_strength = 0.6
	p.process_material = pm
	var mesh: Mesh
	var mat := StandardMaterial3D.new()
	mat.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	mat.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA
	if rain:
		# a thin streak, brightest along its middle and fading to its ends and edges, upright and
		# turned to the camera
		var quad := QuadMesh.new()
		quad.size = Vector2(0.015, 0.55)
		mesh = quad
		mat.albedo_texture = _streak()
		mat.albedo_color = Color(0.86, 0.9, 0.97, 0.5)
		mat.billboard_mode = BaseMaterial3D.BILLBOARD_FIXED_Y
		mat.billboard_keep_scale = true
		mat.cull_mode = BaseMaterial3D.CULL_DISABLED
	else:
		var s := SphereMesh.new()
		s.radius = 0.035
		s.height = 0.07
		s.radial_segments = 6
		s.rings = 3
		mesh = s
		mat.albedo_color = Color(1, 1, 1, 0.95)
	mesh.surface_set_material(0, mat)
	p.draw_pass_1 = mesh
	# a drop falls from the top of the box to the ground in under two seconds
	p.lifetime = 1.9 if rain else 14.0
	p.preprocess = p.lifetime
	p.amount = 6000 if rain else 3000
	p.visibility_aabb = AABB(Vector3(-400, -100, -400), Vector3(800, 200, 800))
	p.emitting = false
	p.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	add_child(p)
	return p


## The pad, the gravel band and the warning lights, for the plant's bounds.
func fit(box: AABB) -> void:
	var c := box.get_center()
	var y := box.position.y
	(pad.mesh as PlaneMesh).size = Vector2(box.size.x + 8.0, box.size.z + 8.0)
	pad.position = Vector3(c.x, y + 0.012, c.z)
	(gravel.mesh as PlaneMesh).size = Vector2(box.size.x + 30.0, box.size.z + 30.0)
	gravel.position = Vector3(c.x, y + 0.006, c.z)
	_place_beacons()
	_apply()


var _lamps_on := false


## Lights the lamps and the windows of the site at night, and puts them out by day; called again
## whenever the site is built anew.
func relight() -> void:
	for n in get_tree().get_nodes_in_group("lamp_light"):
		(n as SpotLight3D).light_energy = 3.5 if _lamps_on else 0.0
	# the lamp posts are objects of the site (site_objects.gd)
	for head in get_tree().get_nodes_in_group("lamp_head"):
		if head.has_meta("lamp"):
			(head.get_meta("lamp") as StandardMaterial3D).emission_energy_multiplier = 8.0 if _night else 0.0
	_beacons_root.visible = _night
	for n in get_tree().get_nodes_in_group("night_glow"):
		var gm := (n as MeshInstance3D).material_override as StandardMaterial3D
		if gm != null:
			gm.emission_energy_multiplier = 1.8 * float(gm.get_meta("night_glow", 1.5)) if _night else 0.0


## A blinking red light on top of each item taller than 15 m, lit at night.
func _place_beacons() -> void:
	for c in _beacons_root.get_children():
		c.queue_free()
	var mat := StandardMaterial3D.new()
	mat.albedo_color = Color(0.9, 0.1, 0.08)
	mat.emission_enabled = true
	mat.emission = Color(1.0, 0.12, 0.08)
	mat.emission_energy_multiplier = 10.0
	for id in main.entries.keys():
		var e: Dictionary = main.entries[id]
		if e["kind"] != "item" or bool(e["data"].get("badge", false)):
			continue
		var b: AABB = main._node_bounds(e["node"])
		if b.size.y < 15.0:
			continue
		var s := MeshInstance3D.new()
		var sm := SphereMesh.new()
		sm.radius = 0.18
		sm.height = 0.36
		s.mesh = sm
		s.material_override = mat
		s.position = Vector3(b.get_center().x, b.end.y + 0.25, b.get_center().z)
		s.add_to_group("blink")
		s.set_meta("rate", 0.5)
		s.set_meta("phase", 0.0)
		_beacons_root.add_child(s)


# --- the hour and the weather ----------------------------------------------------------------

func set_hour(h: float) -> void:
	hour = fposmod(h, 24.0)
	_apply()


func set_weather(w: int) -> void:
	weather = w
	_apply()
	save_settings()


## Shows the tags of all items, or only of the selected ones.
func set_all_labels(on: bool) -> void:
	all_labels = on
	if _labels_box != null:
		_labels_box.set_pressed_no_signal(on)
	main.refresh_labels()


## Whether the system can show this window in HDR (Godot asks the display driver).
func hdr_supported() -> bool:
	return DisplayServer.has_feature(DisplayServer.FEATURE_HDR_OUTPUT) and DisplayServer.window_is_hdr_output_supported()


## Asks for HDR output, or goes back to the usual range; the choice is kept even where the display
## cannot do it, for the next display that can.
func set_hdr_display(on: bool) -> void:
	hdr_display = on
	if hdr_supported():
		main.get_window().hdr_output_requested = on


## The look of the people and of the vehicles that have realistic models: the people out on the
## plant go back in and the next ones come out in the new style, while the field operator and the
## vehicles change at once. The High quality uses the high resolution realistic models.
func set_style(s: int) -> void:
	if s == style:
		return
	style = s
	_redraw_models()


## Draws again what depends on the style and on the quality: the people (the ones out go back in),
## the field operator and the vehicles of the site.
func _redraw_models() -> void:
	PlantPeople.realistic = style == Style.REALISTIC
	SiteObjects.realistic = style == Style.REALISTIC
	PlantPeople.high = quality == Quality.HIGH
	SiteObjects.high = quality == Quality.HIGH
	# before the first scene there is nothing to draw again
	if main.props == null or main.entries.is_empty():
		return
	# the site: the one the window draws by itself, and the objects of the flowsheet's own site
	main.props.refresh()
	for id in main.entries.keys():
		var e: Dictionary = main.entries[id]
		if (e["data"] as Dictionary).has("site"):
			SiteObjects.restyle(e["node"], e["data"])
	if main.crew != null:
		main.crew.clear()
	if main.maintenance != null:
		main.maintenance.clear()
	if main.field_mode != null:
		main.field_mode.restyle()


## Puts the chosen mascot out, with its name and its equipment; a choice made in the panel (tell)
## goes to DWSIM, which keeps it in the flowsheet's site.
func _apply_mascot(tell := false) -> void:
	if main.mascot != null:
		main.mascot.rebuild()
	if tell and main.link != null:
		main.link.send({"type": "site.mascot", "id": mascot_id, "name": mascot_name, "ppe": mascot_ppe})


## The mascot the scene brings from the flowsheet ({id, name, ppe} or none), unless --mascot set
## one for this run; the panel shows it.
func mascot_from_scene(m) -> void:
	if _mascot_arg:
		return
	var before := [mascot_id, mascot_name, mascot_ppe]
	if m is Dictionary:
		mascot_id = str(m.get("id", ""))
		mascot_name = str(m.get("name", ""))
		mascot_ppe = bool(m.get("ppe", true))
	else:
		mascot_id = ""
		mascot_name = ""
		mascot_ppe = true
	if _mascot_opt != null:
		var sel := 0
		for i in PlantMascot.PETS.size():
			if PlantMascot.PETS[i]["id"] == mascot_id:
				sel = i + 1
		_mascot_opt.select(sel)
		_mascot_name.text = mascot_name
		_mascot_box.set_pressed_no_signal(mascot_ppe)
	# a change while a scene is up (an undo, say): the pet changes at once
	if before != [mascot_id, mascot_name, mascot_ppe] and main.mascot != null and not main.entries.is_empty():
		main.mascot.rebuild()


func set_quality(q: int) -> void:
	quality = q
	# High also loads the high resolution models of the realistic style
	if (q == Quality.HIGH) != SiteObjects.high:
		_redraw_models()
	var vp := main.get_viewport()
	match q:
		Quality.LOW:
			vp.msaa_3d = Viewport.MSAA_DISABLED
			env.ssao_enabled = false
			env.ssil_enabled = false
			env.glow_enabled = false
			RenderingServer.directional_shadow_atlas_set_size(2048, true)
		Quality.MEDIUM:
			vp.msaa_3d = Viewport.MSAA_2X
			env.ssao_enabled = true
			env.ssil_enabled = false
			env.glow_enabled = true
			RenderingServer.directional_shadow_atlas_set_size(4096, true)
		Quality.HIGH:
			vp.msaa_3d = Viewport.MSAA_4X
			env.ssao_enabled = true
			env.ssil_enabled = true
			env.glow_enabled = true
			RenderingServer.directional_shadow_atlas_set_size(8192, true)
	if main.builder != null:
		main.builder.set_detail(q != Quality.LOW)
	var k := 0.35 if q == Quality.LOW else (1.0 if q == Quality.MEDIUM else 1.5)
	_rain.amount = int(6000 * k)
	_snow.amount = int(3000 * k)
	_apply()


## The sun's elevation and azimuth (degrees, azimuth from north towards east) at an hour, at the
## equinox, for the plant's latitude.
static func sun_angles(h: float) -> Vector2:
	var lat := deg_to_rad(LATITUDE)
	var hour_angle := deg_to_rad((h - 12.0) * 15.0)
	var el := asin(cos(lat) * cos(hour_angle))
	var az := atan2(sin(hour_angle), cos(hour_angle) * sin(lat))
	return Vector2(rad_to_deg(el), fposmod(rad_to_deg(az) + 180.0, 360.0))


## A light shining from elevation and azimuth (DWSIM frame: Y north, X east, Z up).
static func aim(light: DirectionalLight3D, el_deg: float, az_deg: float) -> void:
	var el := deg_to_rad(el_deg)
	var az := deg_to_rad(az_deg)
	var to_light := CameraRig.g(Vector3(cos(el) * sin(az), cos(el) * cos(az), sin(el)))
	light.basis = Basis.looking_at(-to_light, Vector3.UP if absf(to_light.y) < 0.99 else Vector3.FORWARD)


func _apply() -> void:
	if sky_mat == null:
		return
	var a := sun_angles(hour)
	var el := a.x
	var cloud: float = [0.0, 0.55, 0.7, 0.85, 0.6, 0.5][weather]
	var day := smoothstep(-6.0, 12.0, el)
	_night = el < -2.0

	aim(sun, maxf(el, 0.5), a.y)
	var warm := Color(1.0, 0.62, 0.35).lerp(Color(1.0, 0.97, 0.92), smoothstep(2.0, 30.0, el))
	sun.light_color = warm
	sun.light_energy = smoothstep(-1.0, 10.0, el) * 1.3 * (1.0 - 0.75 * cloud)
	sun.visible = el > -1.0
	sun.shadow_enabled = quality != Quality.LOW or el > 5.0
	aim(moon, 45.0, fposmod(a.y + 180.0, 360.0))
	moon.light_energy = (1.0 - day) * 0.22 * (1.0 - 0.6 * cloud)
	moon.visible = moon.light_energy > 0.01

	# how much of the sky the clouds cover and how heavy they are, by the weather: a clear day keeps
	# a few fair weather clouds, rain and storms close the sky with low, dark ones
	var cover: float = [0.38, 0.66, 1.0, 1.0, 0.92, 0.85][weather]
	var heavy: float = [0.0, 0.15, 0.8, 1.0, 0.35, 0.45][weather]
	sky_mat.set_shader_parameter("sun_dir", toward(el, a.y))
	sky_mat.set_shader_parameter("moon_dir", toward(45.0, fposmod(a.y + 180.0, 360.0)))
	sky_mat.set_shader_parameter("sun_el", el)
	sky_mat.set_shader_parameter("day", day)
	sky_mat.set_shader_parameter("cover", cover)
	sky_mat.set_shader_parameter("heavy", heavy)
	sky_mat.set_shader_parameter("wind", Vector2(0.0035, 0.0012) * (2.5 if weather == Weather.STORM else 1.0))
	env.ambient_light_source = Environment.AMBIENT_SOURCE_SKY
	env.ambient_light_color = Color(0.32, 0.38, 0.55)
	env.ambient_light_sky_contribution = lerpf(0.55, 1.0, day)
	env.ambient_light_energy = lerpf(0.25, 0.9, day) * lerpf(1.0, 0.8, cloud)
	# ACES keeps the sunlit concrete near white at 0.9; the night takes more exposure
	env.tonemap_exposure = lerpf(1.3, 0.9, day) * brightness
	# the adjustment pass runs only when the user moved the contrast away from 1
	env.adjustment_enabled = not is_equal_approx(contrast, 1.0)
	env.adjustment_contrast = contrast

	# under the heavy clouds of rain the veil takes their dark grey, and lies thinner on the sky,
	# which already shows them
	env.fog_light_color = Color(0.62, 0.66, 0.7).lerp(Color(0.3, 0.32, 0.35), heavy).lerp(Color(0.05, 0.06, 0.09), 1.0 - day)
	env.fog_sky_affect = 0.5 * (1.0 - 0.6 * heavy)
	env.volumetric_fog_enabled = false
	_fog()

	var raining := weather == Weather.RAIN or weather == Weather.STORM
	_rain.emitting = raining
	_snow.emitting = weather == Weather.SNOW
	wind = [2.0, 5.0, 6.0, 14.0, 4.0, 1.0][weather]
	(_rain.process_material as ParticleProcessMaterial).direction = Vector3(wind * 0.03, -1, 0).normalized()
	(_snow.process_material as ParticleProcessMaterial).gravity = Vector3(wind * 0.08, -0.6, 0)

	# wet ground is darker and shinier; snow covers it
	for m in [_ground_mat, _pad_mat, _gravel_mat]:
		var base: Color = Color.WHITE
		if raining:
			m.albedo_color = base * 0.62
			m.roughness = 0.35
		elif weather == Weather.SNOW:
			m.albedo_color = base.lerp(Color(2.2, 2.25, 2.4), 0.75)
			m.roughness = 0.8
		else:
			m.albedo_color = base
			m.roughness = 1.0

	_lamps_on = _night or (weather == Weather.FOG and el < 8.0)
	relight()
	if _time_label != null:
		_time_label.text = "%02d:%02d" % [int(hour), int(fmod(hour, 1.0) * 60.0)]


## How much the weather veils the plant: a fraction of the light lost on the way to the camera.
## The camera of the fixed views stands far back, so the density comes from that distance, and
## the veil is the same whatever the zoom.
func _fog() -> void:
	var veil: float = [0.0, 0.0, 0.18, 0.3, 0.22, 0.62][weather]
	env.fog_enabled = veil > 0.0
	if veil > 0.0:
		# the camera rig may not be built yet when the window opens in rain or fog
		var reach: float = main.rig.distance if main.rig != null else 200.0
		env.fog_density = -log(1.0 - veil) / maxf(reach, 1.0)


var _last_size := -1.0
var _last_persp := false


## Whether the window looks through a perspective camera now (a person followed, the field
## operator) instead of the parallel view of the plant.
func _perspective() -> bool:
	var cam := get_viewport().get_camera_3d()
	return cam != null and cam.projection == Camera3D.PROJECTION_PERSPECTIVE


## Drops and flakes a couple of pixels across at any zoom.
func _scale_particles() -> void:
	var size: float = main.rig.view_size
	var persp := _perspective()
	if persp == _last_persp and absf(size - _last_size) < _last_size * 0.1:
		return
	_last_size = size
	_last_persp = persp
	var k := size / 900.0
	var drop := _rain.draw_pass_1 as QuadMesh
	var flake := _snow.draw_pass_1 as SphereMesh
	if persp:
		# a camera among the people sees drops and flakes at their own size
		drop.size = Vector2(0.012, 0.5)
		flake.radius = 0.02
		flake.height = flake.radius * 2.0
		_fog()
		return
	drop.size = Vector2(maxf(0.02, 1.4 * k), maxf(0.8, 16.0 * k))
	flake.radius = maxf(0.04, 3.6 * k)
	flake.height = flake.radius * 2.0
	_fog()


func _process(delta: float) -> void:
	if cycle_speed > 0.0:
		hour = fposmod(hour + cycle_speed * delta, 24.0)
		_apply()
		if _time_slider != null:
			_updating = true
			_time_slider.value = hour
			_updating = false
	# the weather follows the view: round the middle of the plant view, or round a perspective
	# camera and a little ahead of it
	var t: Vector3 = main.rig.target
	var span: float = main.rig.view_size * 1.3 + 20.0
	var top := 28.0
	if _perspective():
		var cam := get_viewport().get_camera_3d()
		var ahead := -cam.global_transform.basis.z
		ahead.y = 0.0
		t = cam.global_position + ahead.normalized() * 12.0 if ahead.length() > 1e-3 else cam.global_position
		span = 16.0
		top = 16.0
	for p in [_rain, _snow]:
		p.position = Vector3(t.x, t.y + top, t.z)
		(p.process_material as ParticleProcessMaterial).emission_box_extents = Vector3(span, 6.0, span)
	_scale_particles()
	_storm(delta)
	_sounds(delta)


func _storm(delta: float) -> void:
	if weather != Weather.STORM:
		flash.light_energy = 0.0
		return
	_next_flash -= delta
	if _next_flash <= 0.0:
		_next_flash = randf_range(6.0, 16.0)
		_flash_time = 0.0
	if _flash_time >= 0.0:
		_flash_time += delta
		# two quick strokes
		var on := (_flash_time < 0.08) or (_flash_time > 0.16 and _flash_time < 0.24)
		flash.light_energy = 3.0 if on else 0.0
		if _flash_time > 0.3:
			_flash_time = -1.0


func _sounds(delta: float) -> void:
	var el := sun_angles(hour).x
	var day := smoothstep(-4.0, 6.0, el)
	var target := {
		"wind": clampf(wind / 14.0, 0.15, 1.0),
		"birds_day": day * (1.0 if weather in [Weather.CLEAR, Weather.CLOUDY] else 0.0),
		"crickets_night": (1.0 - day) * (1.0 if weather in [Weather.CLEAR, Weather.CLOUDY, Weather.FOG] else 0.0),
		"rain": 1.0 if weather == Weather.RAIN else 0.0,
		"storm": 1.0 if weather == Weather.STORM else 0.0,
	}
	for layer in _players.keys():
		var p: AudioStreamPlayer = _players[layer]
		if p.stream == null:
			continue
		var want: float = target[layer] * volume if sound_on else 0.0
		var now := db_to_linear(p.volume_db)
		now = move_toward(now, want, delta * 0.4)
		p.volume_db = linear_to_db(maxf(now, 0.0001))
		if now > 0.001 and not p.playing:
			p.play()
			print_verbose("sound: %s starts" % layer)
		elif now <= 0.001 and p.playing:
			p.stop()
			print_verbose("sound: %s stops" % layer)


# --- the panel -------------------------------------------------------------------------------

func build_panel(style: StyleBox) -> PanelContainer:
	_panel = PanelContainer.new()
	_panel.add_theme_stylebox_override("panel", style)
	var g := GridContainer.new()
	g.columns = 2
	_panel.add_child(g)
	_label(g, "Hour")
	var row := HBoxContainer.new()
	row.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	g.add_child(row)
	_time_slider = HSlider.new()
	_time_slider.min_value = 0.0
	_time_slider.max_value = 24.0
	_time_slider.step = 0.25
	_time_slider.value = hour
	_time_slider.custom_minimum_size = Vector2(90, 0)
	_time_slider.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	_time_slider.focus_mode = Control.FOCUS_NONE
	_time_slider.value_changed.connect(func(v):
		if not _updating:
			set_hour(v)
			save_settings())
	row.add_child(_time_slider)
	_time_label = Label.new()
	_time_label.add_theme_color_override("font_color", Color(0.11, 0.15, 0.2))
	row.add_child(_time_label)
	_label(g, "Brightness")
	var brow := HBoxContainer.new()
	brow.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	g.add_child(brow)
	var bright := HSlider.new()
	bright.min_value = 0.5
	bright.max_value = 2.0
	bright.step = 0.05
	bright.value = brightness
	bright.custom_minimum_size = Vector2(90, 0)
	bright.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	bright.focus_mode = Control.FOCUS_NONE
	bright.tooltip_text = "Makes the whole picture brighter or darker, by day and by night."
	var bright_label := Label.new()
	bright_label.add_theme_color_override("font_color", Color(0.11, 0.15, 0.2))
	bright_label.custom_minimum_size = Vector2(40, 0)
	bright_label.text = "%d%%" % roundi(brightness * 100.0)
	bright.value_changed.connect(func(v):
		brightness = v
		bright_label.text = "%d%%" % roundi(v * 100.0)
		_apply()
		save_settings())
	brow.add_child(bright)
	brow.add_child(bright_label)
	_label(g, "Contrast")
	var crow := HBoxContainer.new()
	crow.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	g.add_child(crow)
	var con := HSlider.new()
	con.min_value = 0.5
	con.max_value = 1.5
	con.step = 0.05
	con.value = contrast
	con.custom_minimum_size = Vector2(90, 0)
	con.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	con.focus_mode = Control.FOCUS_NONE
	con.tooltip_text = "Sets the light and dark parts of the picture further apart (more contrast) or closer together (less)."
	var con_label := Label.new()
	con_label.add_theme_color_override("font_color", Color(0.11, 0.15, 0.2))
	con_label.custom_minimum_size = Vector2(40, 0)
	con_label.text = "%d%%" % roundi(contrast * 100.0)
	con.value_changed.connect(func(v):
		contrast = v
		con_label.text = "%d%%" % roundi(v * 100.0)
		_apply()
		save_settings())
	crow.add_child(con)
	crow.add_child(con_label)
	_label(g, "Day cycle")
	var cyc := CheckBox.new()
	cyc.button_pressed = cycle_speed > 0.0
	cyc.focus_mode = Control.FOCUS_NONE
	cyc.text = "24 h in 4 min"
	cyc.add_theme_color_override("font_color", Color(0.11, 0.15, 0.2))
	cyc.toggled.connect(func(on):
		cycle_speed = 0.1 if on else 0.0
		save_settings())
	g.add_child(cyc)
	_label(g, "Weather")
	# "Clear" is a weather here and a button elsewhere: the names of the weather have a context of their own
	g.add_child(_options(WEATHER_NAMES.map(func(n: String) -> String: return tr(n, "weather")), weather, func(i): set_weather(i)))
	_label(g, "Quality")
	g.add_child(_options(QUALITY_NAMES, quality, func(i):
		set_quality(i)
		save_settings()))
	_label(g, "Style")
	var so := _options(STYLE_NAMES, self.style, func(i):
		set_style(i)
		save_settings())
	so.tooltip_text = "Stylized draws the people and the site with low-poly models; Realistic draws the people with realistic models."
	g.add_child(so)
	_label(g, "Mascot")
	var mrow := HBoxContainer.new()
	mrow.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	g.add_child(mrow)
	var names := ["None"]
	var sel := 0
	for i in PlantMascot.PETS.size():
		names.append(PlantMascot.PETS[i]["label"])
		if PlantMascot.PETS[i]["id"] == mascot_id:
			sel = i + 1
	var mname := LineEdit.new()
	mname.placeholder_text = "name"
	mname.text = mascot_name
	mname.custom_minimum_size = Vector2(60, 0)
	mname.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	mname.tooltip_text = "The name on the mascot's badge and over its house."
	var mo := _options(names, sel, func(i):
		mascot_id = "" if i == 0 else str(PlantMascot.PETS[i - 1]["id"])
		if i > 0 and mname.text == "":
			mascot_name = str(PlantMascot.PETS[i - 1]["name"])
			mname.text = mascot_name
		_apply_mascot(true))
	_mascot_opt = mo
	_mascot_name = mname
	mo.tooltip_text = "A pet that lives in a doghouse by the control room door."
	mrow.add_child(mo)
	mrow.add_child(mname)
	mname.text_submitted.connect(func(t):
		mascot_name = t
		_apply_mascot(true))
	var mppe := CheckBox.new()
	mppe.text = "PPE"
	mppe.focus_mode = Control.FOCUS_NONE
	mppe.button_pressed = mascot_ppe
	mppe.add_theme_color_override("font_color", Color(0.11, 0.15, 0.2))
	mppe.tooltip_text = "A small hard hat, a high-visibility vest and a badge on its collar."
	mppe.toggled.connect(func(on):
		mascot_ppe = on
		_apply_mascot(true))
	mrow.add_child(mppe)
	_mascot_box = mppe
	_label(g, "Labels")
	_labels_box = CheckBox.new()
	_labels_box.focus_mode = Control.FOCUS_NONE
	_labels_box.button_pressed = all_labels
	_labels_box.text = "all (L)"
	_labels_box.add_theme_color_override("font_color", Color(0.11, 0.15, 0.2))
	_labels_box.tooltip_text = "Shows the tag of every item. When it is off, only the selected items show their tags."
	_labels_box.toggled.connect(func(on):
		set_all_labels(on)
		save_settings())
	g.add_child(_labels_box)
	_label(g, "HDR display")
	var hdr := CheckBox.new()
	hdr.focus_mode = Control.FOCUS_NONE
	hdr.button_pressed = hdr_display and hdr_supported()
	hdr.disabled = not hdr_supported()
	hdr.text = "on" if hdr_supported() else "not on this display"
	hdr.add_theme_color_override("font_color", Color(0.11, 0.15, 0.2))
	hdr.tooltip_text = "Sends the picture to the display in high dynamic range, so lamps, flames and the sun can be brighter than white."
	hdr.toggled.connect(func(on):
		set_hdr_display(on)
		save_settings())
	g.add_child(hdr)
	_label(g, "Sound")
	var srow := HBoxContainer.new()
	srow.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	g.add_child(srow)
	var snd := CheckBox.new()
	snd.button_pressed = sound_on
	snd.focus_mode = Control.FOCUS_NONE
	snd.toggled.connect(func(on):
		sound_on = on
		save_settings())
	srow.add_child(snd)
	var vol := HSlider.new()
	vol.min_value = 0.0
	vol.max_value = 1.0
	vol.step = 0.05
	vol.value = volume
	vol.custom_minimum_size = Vector2(80, 0)
	vol.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	vol.focus_mode = Control.FOCUS_NONE
	vol.value_changed.connect(func(v):
		volume = v
		save_settings())
	srow.add_child(vol)
	_label(g, "Flow")
	var flrow := HBoxContainer.new()
	flrow.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	g.add_child(flrow)
	var flow_box := CheckBox.new()
	flow_box.button_pressed = show_flow
	flow_box.focus_mode = Control.FOCUS_NONE
	flow_box.tooltip_text = "Draws the flow moving along the lines, at the velocity and with the phases of each one."
	flow_box.toggled.connect(func(on):
		show_flow = on
		save_settings())
	flrow.add_child(flow_box)
	var fop := HSlider.new()
	fop.min_value = 0.1
	fop.max_value = 1.0
	fop.step = 0.05
	fop.value = flow_opacity
	fop.custom_minimum_size = Vector2(80, 0)
	fop.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	fop.focus_mode = Control.FOCUS_NONE
	fop.tooltip_text = "How strong the flow shows over the pipes."
	fop.value_changed.connect(func(v):
		flow_opacity = v
		SceneBuilder.set_flow_opacity(v)
		save_settings())
	flrow.add_child(fop)
	_label(g, "Flow speed")
	var fsrow := HBoxContainer.new()
	fsrow.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	g.add_child(fsrow)
	# the slider runs on the logarithm of the speed, so 1 m/s sits in the middle of 0.1 and 10
	var fsp := HSlider.new()
	fsp.min_value = -1.0
	fsp.max_value = 1.0
	fsp.step = 0.05
	fsp.value = log(flow_speed) / log(10.0)
	fsp.custom_minimum_size = Vector2(90, 0)
	fsp.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	fsp.focus_mode = Control.FOCUS_NONE
	fsp.tooltip_text = "How fast the fastest flow of the plant moves on the screen. The other phases move in proportion to their velocities."
	var fsp_label := Label.new()
	fsp_label.add_theme_color_override("font_color", Color(0.11, 0.15, 0.2))
	fsp_label.custom_minimum_size = Vector2(56, 0)
	var speed_text := func(sp: float) -> String:
		return ("%.1f m/s" % sp) if sp < 9.95 else "10 m/s"
	fsp_label.text = speed_text.call(flow_speed)
	fsp.value_changed.connect(func(v):
		flow_speed = clampf(pow(10.0, v), 0.1, 10.0)
		SceneBuilder.flow_speed = flow_speed
		fsp_label.text = speed_text.call(flow_speed)
		save_settings())
	fsrow.add_child(fsp)
	fsrow.add_child(fsp_label)
	_label(g, "Flyby stop")
	var frow := HBoxContainer.new()
	frow.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	g.add_child(frow)
	var hold := SpinBox.new()
	hold.min_value = 1.0
	hold.max_value = 30.0
	hold.step = 0.5
	hold.value = flyby_hold
	hold.suffix = tr("s per unit")
	hold.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	hold.value_changed.connect(func(v):
		flyby_hold = v
		save_settings())
	frow.add_child(hold)
	_apply()
	return _panel


func _label(parent: Control, text: String) -> void:
	var l := Label.new()
	l.text = text
	l.add_theme_color_override("font_color", Color(0.27, 0.32, 0.38))
	parent.add_child(l)


func _options(names: Array, selected: int, picked: Callable) -> OptionButton:
	var o := OptionButton.new()
	o.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	for n in names:
		o.add_item(n)
	o.select(selected)
	o.focus_mode = Control.FOCUS_NONE
	o.item_selected.connect(picked)
	return o


## N jumps between noon and night, W steps through the weather, M turns the sound off and on.
func handle_key(k: int) -> bool:
	match k:
		KEY_N:
			set_hour(22.0 if not _night else 12.0)
			if _time_slider != null:
				_updating = true
				_time_slider.value = hour
				_updating = false
			save_settings()
			return true
		KEY_W:
			set_weather((weather + 1) % WEATHER_NAMES.size())
			return true
		KEY_M:
			sound_on = not sound_on
			save_settings()
			return true
	return false
