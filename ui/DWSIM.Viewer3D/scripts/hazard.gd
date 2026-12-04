## The physical effect of a release that a process safety study sends ("hazard"): the flame of a
## jet fire (a frustum bent by the wind) or of a pool fire (a tilted cylinder over its pool), a
## fireball that grows, rises and fades, the cloud of a release along the wind (a puff moves down
## it), a blast that spreads to its outer ring, the jet of the leak, and the outlines and rings of
## the effect levels on the ground with their labels; and a flare stack at its real size with the
## radiation field of its flame (bands over the ground and on a vertical section, curves, labels and a
## legend). Lengths come in mm in the DWSIM frame; a new
## message replaces the effect, and one without items clears it.
extends Node3D

const _LabelBox = preload("res://scripts/label_box.gd")
const MM := 0.001

var main: Node3D
var title := ""
## What is drawn, for the self-test and the captures: "flame", "pool", "cloud"...
var kinds: Array = []
var _anim: Array = []
var _bounds := PackedVector3Array()
var _flame_shader: Shader
var _t0 := 0.0
## The item of the message the user can drag (a flare stack): its id, its base (Godot frame) and its parts.
var _movable_id := ""
var _movable_base := Vector3.ZERO
var _movable_parts: Array = []
var _dragging := false
var _drag_anchor := Vector3.ZERO
var _drag_offset := Vector3.ZERO
var _press_screen := Vector2.ZERO
## The last "hazard.move" the window sent (for the self-test).
var last_move: Dictionary = {}


func _init(owner_main: Node3D) -> void:
	main = owner_main


func _ready() -> void:
	_flame_shader = Shader.new()
	_flame_shader.code = """
shader_type spatial;
render_mode unshaded, blend_add, cull_disabled, depth_draw_never;
uniform float seed = 0.0;
uniform float fade = 1.0;
void fragment() {
	float flick = 0.82 + 0.18 * sin(TIME * 11.0 + UV.x * 25.0 + seed) * sin(TIME * 6.3 + UV.y * 11.0);
	vec3 hot = vec3(1.6, 0.95, 0.3);
	vec3 cool = vec3(1.1, 0.28, 0.04);
	float edge = clamp(abs(dot(NORMAL, VIEW)), 0.0, 1.0);
	ALBEDO = mix(hot, cool, UV.y) * flick;
	ALPHA = clamp(0.2 + 0.8 * edge * edge, 0.0, 1.0) * 0.55 * fade;
}
"""


## The legend of the colours, which the window places at its left side (main._process).
var legend_panel: Control


func clear() -> void:
	for c in get_children():
		c.queue_free()
	legend_panel = null
	_anim.clear()
	kinds.clear()
	_bounds.clear()
	title = ""
	_movable_id = ""
	_movable_parts.clear()
	_dragging = false
	position = Vector3.ZERO


## Draws the effect of a hazard message.
func show_effect(m: Dictionary) -> void:
	clear()
	var items: Array = m.get("items", [])
	if items.is_empty():
		return
	title = str(m.get("title", ""))
	_t0 = Time.get_ticks_msec() / 1000.0
	var k := 0
	for it in items:
		if not (it is Dictionary):
			continue
		k += 1
		match str(it.get("kind", "")):
			"flame":
				_flame(it, k)
			"pool":
				_pool(it)
			"fireball":
				_fireball(it, k)
			"cloud":
				_cloud(it)
			"contour":
				_outline(_ground_points(it.get("points", [])), _color(it, "#e8590c"), str(it.get("text", "")))
			"route":
				_outline(_ground_points(it.get("points", [])), _color(it, "#2b8a3e"), str(it.get("text", "")), false)
			"ring":
				_ring(it)
			"blast":
				_blast(it)
			"spray":
				_spray(it)
			"zone":
				_zone(it)
			"building":
				_building(it)
			"stack":
				_stack(it)
			"flare":
				_flare_flame(it)
			"heatmap":
				_heatmap(it)
			"section":
				_section(it)
			"polyline":
				_polyline(it)
			"label":
				_text_item(it)
		kinds.append(str(it.get("kind", "")))
	var lg = m.get("legend")
	if lg is Dictionary:
		_legend(lg)
	if title != "":
		# the title over the tallest part of the effect
		var at := SceneBuilder.vec(m.get("at", [0, 0, 0]))
		var top := at.y + 8.0
		var box := AABB(at, Vector3.ZERO)
		for p in _bounds:
			top = maxf(top, p.y + 6.0)
			box = box.expand(p)
		var mid := box.get_center()
		_label(title, Vector3(mid.x, top, mid.z), Color(0.15, 0.15, 0.18), 40)
		_keep(Vector3(mid.x, top + 4.0, mid.z))


## The points the effect reaches, for the view that frames it.
func bounds() -> PackedVector3Array:
	return _bounds


static func _color(it: Dictionary, fallback: String) -> Color:
	return Color.from_string(str(it.get("color", fallback)), Color.from_string(fallback, Color.ORANGE))


func _keep(p: Vector3) -> void:
	_bounds.append(p)


func _ground_points(pts) -> PackedVector3Array:
	var out := PackedVector3Array()
	for p in pts:
		if p is Array and p.size() >= 2:
			out.append(SceneBuilder.g(Vector3(float(p[0]), float(p[1]), 0.0) * MM) + Vector3(0, 0.08, 0))
	return out


# --- flames ------------------------------------------------------------------------------------

func _flame_material(seed: float) -> ShaderMaterial:
	var mat := ShaderMaterial.new()
	mat.shader = _flame_shader
	mat.set_shader_parameter("seed", seed)
	return mat


## The flame of a jet fire (a frustum from r1 to r2 along its axis) or of a pool fire (a tilted
## cylinder over the pool): particles that fly along the axis, a hot core, the smoke at the end (thin
## for a jet, black and heavy for a pool of liquid) and the light of the flame.
func _flame(it: Dictionary, _k: int) -> void:
	var a := SceneBuilder.vec(it.get("a", [0, 0, 0]))
	var b := SceneBuilder.vec(it.get("b", [0, 0, 1000]))
	var axis := b - a
	var length := axis.length()
	if length < 0.05:
		return
	var jet := str(it.get("shape", "")) == "frustum"
	var r1: float
	var r2: float
	if jet:
		r1 = maxf(float(it.get("r1", 0)) * MM, 0.05)
		r2 = maxf(float(it.get("r2", 0)) * MM, r1)
	else:
		r1 = maxf(float(it.get("r", 0)) * MM, 0.1)
		r2 = r1
	var run := Vector3(axis.x, 0, axis.z)
	var rise := axis.y
	var body := _ramp([
		[0.0, Color(1.0, 0.7, 0.2, 0.0)],
		[0.05, Color(1.0, 0.68, 0.16, 0.8)],
		[0.3, Color(1.0, 0.42, 0.04, 0.75)],
		[0.62, Color(0.82, 0.16, 0.02, 0.55)],
		[1.0, Color(0.3, 0.07, 0.03, 0.0)]], false)
	var core := _ramp([
		[0.0, Color(2.2, 1.7, 0.8, 0.0)],
		[0.08, Color(2.0, 1.5, 0.6, 0.7)],
		[0.5, Color(1.6, 0.8, 0.2, 0.45)],
		[1.0, Color(0.8, 0.25, 0.05, 0.0)]], true)
	var smoke: GradientTexture1D
	var drift := run.normalized() * length if run.length() > 0.05 else Vector3(length * 0.3, 0, 0)
	if jet:
		# the jet widens from r1 to r2 along its length
		var size := 2.0 * r2
		var ratio := clampf(r1 / r2, 0.15, 1.0)
		add_child(_flame_layer(a, run, rise, 1.0, 0.85, size, clampi(int(length * 14.0), 80, 500), body,
			_curve([[0.0, ratio], [0.5, 1.0], [1.0, 0.8]]), false, 3.0, true))
		add_child(_flame_layer(a, run * 0.6, rise * 0.6, 0.7, 0.9, size * 0.55, clampi(int(length * 6.0), 40, 200), core,
			_curve([[0.0, ratio], [0.5, 1.0], [1.0, 0.5]]), true, 2.0, true))
		smoke = _ramp([
			[0.0, Color(0.32, 0.31, 0.3, 0.0)],
			[0.15, Color(0.32, 0.31, 0.3, 0.3)],
			[1.0, Color(0.55, 0.55, 0.56, 0.0)]], false)
		add_child(_flame_layer(b, drift * 0.6, length * 0.5, 6.0, 1.0, size * 1.3, 50, smoke,
			_curve([[0.0, 0.5], [1.0, 2.2]]), false, 20.0))
	else:
		# a pool fire burns over the whole pool and narrows toward its top
		var size := clampf(1.2 * r1, 0.8, 0.45 * length + r1)
		add_child(_flame_layer(a, run, rise, 1.3, 0.85, size, clampi(int(length * r1 * 6.0), 120, 700), body,
			_curve([[0.0, 0.7], [0.35, 1.0], [1.0, 0.45]]), false, 4.0, true, r1 * 0.85))
		add_child(_flame_layer(a, run * 0.5, rise * 0.5, 0.8, 0.9, size * 0.6, clampi(int(length * r1 * 2.0), 40, 220), core,
			_curve([[0.0, 0.8], [0.5, 1.0], [1.0, 0.4]]), true, 4.0, true, r1 * 0.6))
		smoke = _ramp([
			[0.0, Color(0.07, 0.07, 0.08, 0.0)],
			[0.12, Color(0.07, 0.07, 0.08, 0.6)],
			[1.0, Color(0.25, 0.25, 0.27, 0.0)]], false)
		add_child(_flame_layer(b - axis * 0.1, drift * 0.8, length * 0.9, 7.0, 1.0, maxf(1.6 * r1, 1.5), clampi(int(r1 * 20.0), 50, 160), smoke,
			_curve([[0.0, 0.6], [1.0, 2.5]]), false, 15.0))
	var light := OmniLight3D.new()
	light.position = a + axis * 0.4
	light.light_color = Color(1.0, 0.55, 0.2)
	light.light_energy = clampf(length / 6.0, 2.0, 16.0)
	light.omni_range = length * 2.2
	add_child(light)
	_anim.append({"node": light, "kind": "glow", "energy": light.light_energy})
	_keep(a)
	_keep(b)
	kinds.append("flame")


func _pool(it: Dictionary) -> void:
	var at := SceneBuilder.vec(it.get("at", [0, 0, 0]))
	var d := float(it.get("d", 0)) * MM
	if d <= 0.0:
		return
	var mesh := CylinderMesh.new()
	mesh.top_radius = d / 2.0
	mesh.bottom_radius = d / 2.0
	mesh.height = 0.04
	mesh.radial_segments = 48
	var mat := StandardMaterial3D.new()
	mat.albedo_color = Color(0.05, 0.05, 0.06)
	mat.metallic = 0.4
	mat.roughness = 0.08
	var mi := MeshInstance3D.new()
	mi.mesh = mesh
	mi.material_override = mat
	mi.position = Vector3(at.x, 0.03, at.z)
	add_child(mi)
	_keep(at + Vector3(d / 2, 0, d / 2))
	_keep(at - Vector3(d / 2, 0, d / 2))


func _fireball(it: Dictionary, k: int) -> void:
	var at := SceneBuilder.vec(it.get("at", [0, 0, 0]))
	var r := float(it.get("d", 0)) * MM / 2.0
	var mesh := SphereMesh.new()
	mesh.radius = r
	mesh.height = 2.0 * r
	var mi := MeshInstance3D.new()
	mi.mesh = mesh
	mi.material_override = _flame_material(float(k) * 2.3)
	mi.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	mi.position = at
	add_child(mi)
	_anim.append({"node": mi, "kind": "fireball", "at": at, "t": maxf(1.0, float(it.get("t", 5)))})
	var light := OmniLight3D.new()
	light.position = at
	light.light_color = Color(1.0, 0.6, 0.25)
	light.light_energy = 16.0
	light.omni_range = r * 6.0
	add_child(light)
	_keep(at + Vector3(r, r, r))
	_keep(at - Vector3(r, at.y, r))


# --- clouds ------------------------------------------------------------------------------------

func _cloud(it: Dictionary) -> void:
	var secs: Array = it.get("sections", [])
	if secs.size() < 2:
		return
	var c := _color(it, "#f2c94c")
	var centres := PackedVector3Array()
	var widths := PackedFloat32Array()
	var heights := PackedFloat32Array()
	for s in secs:
		if not (s is Array) or s.size() < 5:
			continue
		centres.append(SceneBuilder.g(Vector3(float(s[0]), float(s[1]), float(s[2])) * MM))
		widths.append(maxf(0.02, float(s[3]) * MM))
		heights.append(maxf(0.02, float(s[4]) * MM))
	if centres.size() < 2:
		return
	var mat := StandardMaterial3D.new()
	mat.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	mat.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA
	mat.cull_mode = BaseMaterial3D.CULL_DISABLED
	mat.depth_draw_mode = BaseMaterial3D.DEPTH_DRAW_DISABLED
	mat.albedo_color = Color(c.r, c.g, c.b, 0.3)
	if bool(it.get("puff", false)):
		# a puff: a cloud that moves down the axis, as wide as the axis says where it is
		var mesh := SphereMesh.new()
		mesh.radius = 1.0
		mesh.height = 1.0
		mesh.is_hemisphere = true
		var mi := MeshInstance3D.new()
		mi.mesh = mesh
		mi.material_override = mat
		add_child(mi)
		_anim.append({"node": mi, "kind": "puff", "centres": centres, "widths": widths, "heights": heights})
		# and the track it leaves, faint
		var track := mat.duplicate() as StandardMaterial3D
		track.albedo_color = Color(c.r, c.g, c.b, 0.1)
		_tube(centres, widths, heights, track)
	else:
		_tube(centres, widths, heights, mat)
	for i in centres.size():
		_keep(centres[i] + Vector3(widths[i], heights[i], widths[i]))
		_keep(centres[i] - Vector3(widths[i], 0, widths[i]))


## A half-elliptic tube along points on the ground, with its half width and height at each.
func _tube(centres: PackedVector3Array, widths: PackedFloat32Array, heights: PackedFloat32Array, mat: Material) -> void:
	var n := 20
	var st := SurfaceTool.new()
	st.begin(Mesh.PRIMITIVE_TRIANGLES)
	var rings: Array = []
	for i in centres.size():
		var ahead := centres[mini(i + 1, centres.size() - 1)] - centres[maxi(i - 1, 0)]
		ahead.y = 0
		ahead = ahead.normalized() if ahead.length() > 1e-6 else Vector3.RIGHT
		var side := Vector3.UP.cross(ahead).normalized()
		var ring := PackedVector3Array()
		for j in n + 1:
			var a := PI * float(j) / float(n)
			ring.append(centres[i] + side * widths[i] * cos(a) + Vector3.UP * heights[i] * sin(a))
		rings.append(ring)
	for i in rings.size() - 1:
		var r0: PackedVector3Array = rings[i]
		var r1: PackedVector3Array = rings[i + 1]
		for j in n:
			st.add_vertex(r0[j])
			st.add_vertex(r1[j])
			st.add_vertex(r1[j + 1])
			st.add_vertex(r0[j])
			st.add_vertex(r1[j + 1])
			st.add_vertex(r0[j + 1])
	var mi := MeshInstance3D.new()
	mi.mesh = st.commit()
	mi.material_override = mat
	mi.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	add_child(mi)


## A hazardous area of IEC 60079-10-1: a sphere round the source, or for a heavy gas a low
## cylinder on the ground; zone 0 red, zone 1 orange, zone 2 yellow.
func _zone(it: Dictionary) -> void:
	var at := SceneBuilder.vec(it.get("at", [0, 0, 0]))
	var r := float(it.get("r", 0)) * MM
	if r <= 0.0:
		return
	var z := int(it.get("zone", 2))
	var c := Color(0.88, 0.19, 0.19, 0.35) if z == 0 else (Color(0.91, 0.35, 0.05, 0.3) if z == 1 else Color(0.99, 0.77, 0.1, 0.22))
	var mat := StandardMaterial3D.new()
	mat.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	mat.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA
	mat.cull_mode = BaseMaterial3D.CULL_DISABLED
	mat.depth_draw_mode = BaseMaterial3D.DEPTH_DRAW_DISABLED
	mat.albedo_color = c
	var mi := MeshInstance3D.new()
	if bool(it.get("heavy", false)):
		var cyl := CylinderMesh.new()
		cyl.top_radius = r
		cyl.bottom_radius = r
		cyl.height = minf(1.0, r)
		cyl.radial_segments = 32
		mi.mesh = cyl
		mi.position = Vector3(at.x, cyl.height / 2.0, at.z)
	else:
		var sph := SphereMesh.new()
		sph.radius = r
		sph.height = 2.0 * r
		sph.radial_segments = 24
		sph.rings = 12
		mi.mesh = sph
		mi.position = at
	mi.material_override = mat
	mi.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	add_child(mi)
	_keep(at + Vector3(r, r, r))
	_keep(at - Vector3(r, minf(r, at.y), r))


## A building of the site wrapped in a translucent box of its colour (the siting of the occupied buildings), with its label.
func _building(it: Dictionary) -> void:
	var at := SceneBuilder.vec(it.get("at", [0, 0, 0]))
	var w := float(it.get("w", 0)) * MM
	var d := float(it.get("d", 0)) * MM
	var h := float(it.get("h", 4000)) * MM
	if w <= 0.0 or d <= 0.0:
		return
	var c := _color(it, "#868e96")
	var mat := StandardMaterial3D.new()
	mat.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	mat.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA
	mat.cull_mode = BaseMaterial3D.CULL_DISABLED
	mat.depth_draw_mode = BaseMaterial3D.DEPTH_DRAW_DISABLED
	mat.albedo_color = Color(c.r, c.g, c.b, 0.45)
	var box := BoxMesh.new()
	box.size = Vector3(w + 1.0, h + 1.0, d + 1.0)
	var mi := MeshInstance3D.new()
	mi.mesh = box
	mi.material_override = mat
	mi.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	mi.position = Vector3(at.x, (h + 1.0) / 2.0, at.z)
	mi.rotation.y = deg_to_rad(float(it.get("rot", 0)))
	add_child(mi)
	var text := str(it.get("label", ""))
	if text != "":
		_label(text, Vector3(at.x, h + 4.0, at.z), c, 28)
	var r := 0.5 * sqrt(w * w + d * d)
	_keep(Vector3(at.x + r, h + 6.0, at.z + r))
	_keep(Vector3(at.x - r, 0.0, at.z - r))


func _spray(it: Dictionary) -> void:
	var at := SceneBuilder.vec(it.get("at", [0, 0, 0]))
	var d := SceneBuilder.dir(it.get("dir", [1, 0, 0]))
	var p := GPUParticles3D.new()
	p.position = at
	var pm := ParticleProcessMaterial.new()
	pm.direction = d
	pm.spread = 6.0
	pm.initial_velocity_min = 10.0
	pm.initial_velocity_max = 16.0
	pm.gravity = Vector3(0, -1.0, 0)
	pm.scale_min = 0.4
	pm.scale_max = 1.6
	var ramp := Gradient.new()
	ramp.set_color(0, Color(1, 1, 1, 0.8))
	ramp.set_color(ramp.get_point_count() - 1, Color(1, 1, 1, 0.0))
	var gt := GradientTexture1D.new()
	gt.gradient = ramp
	pm.color_ramp = gt
	p.process_material = pm
	var quad := QuadMesh.new()
	quad.size = Vector2(0.6, 0.6)
	var qm := StandardMaterial3D.new()
	qm.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	qm.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA
	qm.billboard_mode = BaseMaterial3D.BILLBOARD_PARTICLES
	qm.vertex_color_use_as_albedo = true
	qm.albedo_texture = PlantLife._radial(Color(1, 1, 1, 0.9))
	quad.material = qm
	p.draw_pass_1 = quad
	p.amount = 80
	p.lifetime = 0.8
	p.preprocess = 1.0
	add_child(p)


# --- blast, rings and outlines ------------------------------------------------------------------

func _blast(it: Dictionary) -> void:
	var at := SceneBuilder.vec(it.get("at", [0, 0, 0]))
	var r := float(it.get("r", 0)) * MM
	if r <= 0.0:
		return
	var mesh := SphereMesh.new()
	mesh.radius = 1.0
	mesh.height = 1.0
	mesh.is_hemisphere = true
	var mat := StandardMaterial3D.new()
	mat.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	mat.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA
	mat.cull_mode = BaseMaterial3D.CULL_DISABLED
	mat.depth_draw_mode = BaseMaterial3D.DEPTH_DRAW_DISABLED
	mat.albedo_color = Color(1.0, 0.85, 0.6, 0.25)
	var mi := MeshInstance3D.new()
	mi.mesh = mesh
	mi.material_override = mat
	mi.position = Vector3(at.x, 0.0, at.z)
	add_child(mi)
	_anim.append({"node": mi, "kind": "blast", "r": r, "mat": mat})
	_keep(at + Vector3(r, r, r))
	_keep(at - Vector3(r, 0, r))


func _ring(it: Dictionary) -> void:
	var at := SceneBuilder.vec(it.get("at", [0, 0, 0]))
	var r := float(it.get("r", 0)) * MM
	if r <= 0.0:
		return
	var pts := PackedVector3Array()
	var n := clampi(int(r * 1.5), 48, 256)
	for i in n:
		var a := TAU * float(i) / float(n)
		pts.append(Vector3(at.x + r * cos(a), 0.08, at.z + r * sin(a)))
	_outline(pts, _color(it, "#c92a2a"), str(it.get("text", "")))


## A closed outline on the ground: a flat ribbon (wide enough to see from afar), with its label at the far end.
func _outline(pts: PackedVector3Array, c: Color, text: String, closed: bool = true) -> void:
	if pts.size() < (3 if closed else 2):
		return
	var box := AABB(pts[0], Vector3.ZERO)
	for p in pts:
		box = box.expand(p)
	var w := clampf(maxf(box.size.x, box.size.z) / 250.0, 0.12, 3.0)
	var st := SurfaceTool.new()
	st.begin(Mesh.PRIMITIVE_TRIANGLES)
	var n := pts.size()
	var m := n if closed else n - 1
	for i in m:
		var p0 := pts[i]
		var p1 := pts[(i + 1) % n]
		var dirv := (p1 - p0)
		dirv.y = 0
		if dirv.length() < 1e-6:
			continue
		var side := Vector3.UP.cross(dirv.normalized()) * (w / 2.0)
		st.add_vertex(p0 - side)
		st.add_vertex(p1 - side)
		st.add_vertex(p1 + side)
		st.add_vertex(p0 - side)
		st.add_vertex(p1 + side)
		st.add_vertex(p0 + side)
	var mat := StandardMaterial3D.new()
	mat.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	mat.cull_mode = BaseMaterial3D.CULL_DISABLED
	mat.albedo_color = c
	mat.render_priority = 2
	var mi := MeshInstance3D.new()
	mi.mesh = st.commit()
	mi.material_override = mat
	mi.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	add_child(mi)
	for p in pts:
		_keep(p)
	if text != "":
		# the label at the point of the outline farthest down the +x side of the box
		var far := pts[0]
		for p in pts:
			if p.x > far.x:
				far = p
		_label(text, far + Vector3(0, 1.0, 0), c, 30)


func _label(text: String, at: Vector3, c: Color, size: int) -> void:
	# the text on a light panel with a border in the colour of what it names
	var label := _LabelBox.make(text, c, size, 0.0009, true)
	label.set_meta("declutter_rank", 1)
	label.position = at
	add_child(label)


# --- a flare stack and its radiation field ------------------------------------------------------

func _steel(c: Color, metal := 0.55) -> StandardMaterial3D:
	var mat := StandardMaterial3D.new()
	mat.albedo_color = c
	mat.metallic = metal
	mat.roughness = 0.5
	return mat


func _cylinder(a: Vector3, b: Vector3, r: float, mat: Material, segments := 24) -> void:
	var length := a.distance_to(b)
	if length < 0.01:
		return
	var mesh := CylinderMesh.new()
	mesh.top_radius = r
	mesh.bottom_radius = r
	mesh.height = length
	mesh.radial_segments = segments
	mesh.rings = 1
	var mi := MeshInstance3D.new()
	mi.mesh = mesh
	mi.material_override = mat
	mi.basis = _along((b - a).normalized())
	mi.position = (a + b) / 2.0
	add_child(mi)


## A flare stack at its real size: the foundation, the riser at its diameter, the tip with its wind
## shield, the platform under the tip with its rail and the ladder up to it, the top in red and white
## bands when the stack is taller than 45 m (aviation marking), and a derrick of three legs around a
## stack taller than 80 m.
func _stack(it: Dictionary) -> void:
	var base := SceneBuilder.vec(it.get("at", [0, 0, 0]))
	var h := float(it.get("h", 30000)) * MM
	var r := maxf(float(it.get("d", 600)) * MM / 2.0, 0.12)
	var rt := maxf(float(it.get("tip_d", 0)) * MM / 2.0, r)
	if h <= 0.5:
		return
	var first := get_child_count()
	var grey := _steel(Color(0.56, 0.58, 0.6))
	var dark := _steel(Color(0.25, 0.26, 0.28), 0.7)
	var concrete := _steel(Color(0.62, 0.61, 0.58), 0.0)
	concrete.roughness = 0.95
	# the foundation
	var foot := MeshInstance3D.new()
	var fb := BoxMesh.new()
	var fw := maxf(4.0 * r + 2.0, 3.0)
	fb.size = Vector3(fw, 0.6, fw)
	foot.mesh = fb
	foot.material_override = concrete
	foot.position = base + Vector3(0, 0.3, 0)
	add_child(foot)
	# the riser, banded near the top when it is tall
	var tip_len := maxf(3.0 * rt, 1.5)
	var riser_top := h - tip_len
	if h > 45.0:
		var banded := riser_top * 0.3
		_cylinder(base, base + Vector3(0, riser_top - banded, 0), r, grey)
		var red := _steel(Color(0.85, 0.16, 0.12), 0.2)
		var white := _steel(Color(0.95, 0.95, 0.93), 0.2)
		var n := 7
		for i in n:
			var y0 := riser_top - banded + banded * float(i) / float(n)
			var y1 := riser_top - banded + banded * float(i + 1) / float(n)
			_cylinder(base + Vector3(0, y0, 0), base + Vector3(0, y1, 0), r * 1.01, red if i % 2 == 0 else white)
	else:
		_cylinder(base, base + Vector3(0, riser_top, 0), r, grey)
	# the tip and its wind shield
	_cylinder(base + Vector3(0, riser_top, 0), base + Vector3(0, h, 0), rt, dark)
	_cylinder(base + Vector3(0, h - 0.35 * tip_len, 0), base + Vector3(0, h, 0), rt * 1.35, dark)
	# the pilot line up the riser
	_cylinder(base + Vector3(r + 0.12, 0.6, 0), base + Vector3(r + 0.12, h - 0.2, 0), 0.04, dark, 8)
	# the platform under the tip, its rail and the ladder
	var py := riser_top - 1.2
	var pr := r + 1.3
	var plat := MeshInstance3D.new()
	var pm := CylinderMesh.new()
	pm.top_radius = pr
	pm.bottom_radius = pr
	pm.height = 0.12
	pm.radial_segments = 32
	plat.mesh = pm
	plat.material_override = grey
	plat.position = base + Vector3(0, py, 0)
	add_child(plat)
	var rail := MeshInstance3D.new()
	var tm := TorusMesh.new()
	tm.inner_radius = pr - 0.04
	tm.outer_radius = pr + 0.04
	tm.rings = 48
	rail.mesh = tm
	rail.material_override = dark
	rail.position = base + Vector3(0, py + 1.1, 0)
	add_child(rail)
	for i in 8:
		var a := TAU * float(i) / 8.0
		var p := base + Vector3(pr * cos(a), py, pr * sin(a))
		_cylinder(p, p + Vector3(0, 1.1, 0), 0.03, dark, 6)
	var lx := -(r + 0.45)
	_cylinder(base + Vector3(lx, 0.6, -0.25), base + Vector3(lx, py, -0.25), 0.03, dark, 6)
	_cylinder(base + Vector3(lx, 0.6, 0.25), base + Vector3(lx, py, 0.25), 0.03, dark, 6)
	var rung := 0.6
	while rung < py:
		_cylinder(base + Vector3(lx, rung, -0.25), base + Vector3(lx, rung, 0.25), 0.02, dark, 4)
		rung += 0.6 if py < 30.0 else 1.2
	# a derrick around a tall stack
	if h > 80.0:
		var spread := 0.16 * h
		var top_r := r + 1.0
		var legs := []
		for i in 3:
			var a := TAU * float(i) / 3.0 + PI / 6.0
			legs.append([base + Vector3(spread * cos(a), 0, spread * sin(a)), base + Vector3(top_r * cos(a), riser_top, top_r * sin(a))])
			_cylinder(legs[i][0], legs[i][1], 0.35, grey, 8)
		var levels := int(riser_top / 12.0)
		for k in range(1, levels + 1):
			var f := float(k) / float(levels + 1)
			for i in 3:
				var p0: Vector3 = (legs[i][0] as Vector3).lerp(legs[i][1], f)
				var p1: Vector3 = (legs[(i + 1) % 3][0] as Vector3).lerp(legs[(i + 1) % 3][1], f)
				_cylinder(p0, p1, 0.12, grey, 6)
	var text := str(it.get("label", ""))
	if text != "":
		_label(text, base + Vector3(0, h * 0.5, 0) + Vector3(fw, 0, 0), Color(0.2, 0.22, 0.25), 28)
	_keep(base + Vector3(fw, 0, fw))
	_keep(base - Vector3(fw, 0, fw))
	_keep(base + Vector3(0, h + 2.0, 0))
	kinds.append("stack")
	# a stack DWSIM lets the user move: the parts it is made of, for the picking
	if bool(it.get("movable", false)) and str(it.get("id", "")) != "":
		_movable_id = str(it.get("id", ""))
		_movable_base = base
		_movable_parts.clear()
		for i in range(first, get_child_count()):
			_movable_parts.append(get_child(i))


## The colours of a field: a band for each level crossed, transparent below the first one.
static func _band_image(it: Dictionary, cols: int, rows: int, flip_rows: bool) -> Image:
	var vals: Array = it.get("values", [])
	var levels: Array = it.get("levels", [])
	var colors: Array = it.get("colors", [])
	var alpha := float(it.get("alpha", 0.4))
	var cs: Array = []
	for c in colors:
		var cc := Color.from_string(str(c), Color.ORANGE)
		cc.a = alpha
		cs.append(cc)
	var img := Image.create_empty(cols, rows, false, Image.FORMAT_RGBA8)
	img.fill(Color(0, 0, 0, 0))
	for j in rows:
		for i in cols:
			var k := j * cols + i
			if k >= vals.size():
				continue
			var v := float(vals[k])
			var band := -1
			for l in levels.size():
				if v >= float(levels[l]):
					band = l
			if band >= 0 and band < cs.size():
				img.set_pixel(i, rows - 1 - j if flip_rows else j, cs[band])
	return img


static func _field_material(img: Image) -> StandardMaterial3D:
	var mat := StandardMaterial3D.new()
	mat.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	mat.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA
	mat.cull_mode = BaseMaterial3D.CULL_DISABLED
	mat.depth_draw_mode = BaseMaterial3D.DEPTH_DRAW_DISABLED
	mat.albedo_texture = ImageTexture.create_from_image(img)
	mat.texture_filter = BaseMaterial3D.TEXTURE_FILTER_LINEAR
	mat.render_priority = 1
	return mat


## A field over the ground (or at an elevation), coloured by bands: the values come node by node, row
## by row from (x0, y0), in the DWSIM frame.
func _heatmap(it: Dictionary) -> void:
	var nx := int(it.get("nx", 0))
	var ny := int(it.get("ny", 0))
	var dx := float(it.get("dx", 0)) * MM
	var dy := float(it.get("dy", 0)) * MM
	if nx < 2 or ny < 2 or dx <= 0.0 or dy <= 0.0:
		return
	var x0 := float(it.get("x0", 0)) * MM
	var y0 := float(it.get("y0", 0)) * MM
	var z := float(it.get("z", 0)) * MM
	var w := dx * float(nx - 1)
	var d := dy * float(ny - 1)
	# the image's first row is the north edge (Godot -z)
	var mi := MeshInstance3D.new()
	var pm := PlaneMesh.new()
	pm.size = Vector2(w, d)
	mi.mesh = pm
	mi.material_override = _field_material(_band_image(it, nx, ny, true))
	mi.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	mi.position = SceneBuilder.g(Vector3(x0 + w / 2.0, y0 + d / 2.0, z)) + Vector3(0, 0.05, 0)
	add_child(mi)
	_keep(SceneBuilder.g(Vector3(x0, y0, z)))
	_keep(SceneBuilder.g(Vector3(x0 + w, y0 + d, z)))
	kinds.append("heatmap")


## A vertical section through a point along a direction, coloured by bands: the values come node by
## node, row by row from (s0, z0), with s along the direction.
func _section(it: Dictionary) -> void:
	var ns := int(it.get("ns", 0))
	var nz := int(it.get("nz", 0))
	var ds := float(it.get("ds", 0)) * MM
	var dz := float(it.get("dz", 0)) * MM
	if ns < 2 or nz < 2 or ds <= 0.0 or dz <= 0.0:
		return
	var at := SceneBuilder.vec(it.get("at", [0, 0, 0]))
	var dir_a: Array = it.get("dir", [1, 0])
	var u := SceneBuilder.g(Vector3(float(dir_a[0]), float(dir_a[1]), 0.0)).normalized()
	var s0 := float(it.get("s0", 0)) * MM
	var z0 := float(it.get("z0", 0)) * MM
	var w := ds * float(ns - 1)
	var h := dz * float(nz - 1)
	var mi := MeshInstance3D.new()
	var qm := QuadMesh.new()
	qm.size = Vector2(w, h)
	mi.mesh = qm
	# the image's first row is the top of the section
	mi.material_override = _field_material(_band_image(it, ns, nz, true))
	mi.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	mi.basis = Basis(u, Vector3.UP, u.cross(Vector3.UP))
	mi.position = at + u * (s0 + w / 2.0) + Vector3(0, z0 + h / 2.0, 0)
	add_child(mi)
	_keep(at + u * s0 + Vector3(0, z0 + h, 0))
	_keep(at + u * (s0 + w))
	kinds.append("section")


## A curve in space: a ribbon at right angles to a normal (up for a curve on the ground, the normal of
## its plane for a curve on a section), with its label at its highest point, or at its farthest point
## along +x when it is flat.
func _polyline(it: Dictionary) -> void:
	var pts := PackedVector3Array()
	for p in it.get("points", []):
		pts.append(SceneBuilder.vec(p))
	var closed := bool(it.get("closed", false))
	if pts.size() < (3 if closed else 2):
		return
	var nrm_a: Array = it.get("normal", [0, 0, 1])
	var nrm := SceneBuilder.g(Vector3(float(nrm_a[0]), float(nrm_a[1]), float(nrm_a[2]))).normalized()
	var flat := absf(nrm.dot(Vector3.UP)) > 0.9
	var box := AABB(pts[0], Vector3.ZERO)
	for p in pts:
		box = box.expand(p)
	var w := float(it.get("w", 0)) * MM
	if w <= 0.0:
		w = clampf(box.get_longest_axis_size() / 250.0, 0.12, 3.0)
	var lift := Vector3(0, 0.08, 0) if flat else nrm * 0.05
	var st := SurfaceTool.new()
	st.begin(Mesh.PRIMITIVE_TRIANGLES)
	var n := pts.size()
	var m := n if closed else n - 1
	for i in m:
		var p0 := pts[i] + lift
		var p1 := pts[(i + 1) % n] + lift
		var dv := p1 - p0
		if dv.length() < 1e-6:
			continue
		var side := dv.normalized().cross(nrm).normalized() * (w / 2.0)
		st.add_vertex(p0 - side)
		st.add_vertex(p1 - side)
		st.add_vertex(p1 + side)
		st.add_vertex(p0 - side)
		st.add_vertex(p1 + side)
		st.add_vertex(p0 + side)
	var c := _color(it, "#e8590c")
	var mat := StandardMaterial3D.new()
	mat.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	mat.cull_mode = BaseMaterial3D.CULL_DISABLED
	mat.albedo_color = c
	mat.render_priority = 2
	var mi := MeshInstance3D.new()
	mi.mesh = st.commit()
	mi.material_override = mat
	mi.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	add_child(mi)
	for p in pts:
		_keep(p)
	var text := str(it.get("text", ""))
	if text != "":
		var at := pts[0]
		for p in pts:
			if (flat and p.x > at.x) or (not flat and p.y > at.y):
				at = p
		_label(text, at + Vector3(0, 1.0, 0), c, int(it.get("size", 26)))


## A label in space, in its colour.
func _text_item(it: Dictionary) -> void:
	var text := str(it.get("text", ""))
	if text == "":
		return
	var at := SceneBuilder.vec(it.get("at", [0, 0, 0]))
	_label(text, at, _color(it, "#343a40"), int(it.get("size", 26)))
	_keep(at)


## The legend of the colours, at the left side of the window: a title and a swatch with a line for each entry.
func _legend(lg: Dictionary) -> void:
	var entries: Array = lg.get("items", [])
	if entries.is_empty():
		return
	var layer := CanvasLayer.new()
	layer.layer = 4
	# the labels of the plant keep out from under the legend
	layer.add_to_group("hud_layer")
	add_child(layer)
	var panel := PanelContainer.new()
	var style := StyleBoxFlat.new()
	style.bg_color = Color(1, 1, 1, 0.92)
	style.border_color = Color(0.3, 0.32, 0.35)
	style.set_border_width_all(1)
	style.set_corner_radius_all(6)
	style.content_margin_left = 10
	style.content_margin_right = 10
	style.content_margin_top = 8
	style.content_margin_bottom = 8
	panel.add_theme_stylebox_override("panel", style)
	var box := VBoxContainer.new()
	box.add_theme_constant_override("separation", 3)
	panel.add_child(box)
	var head := Label.new()
	head.text = str(lg.get("title", ""))
	head.add_theme_color_override("font_color", Color(0.1, 0.1, 0.12))
	head.add_theme_font_size_override("font_size", 15)
	if head.text != "":
		box.add_child(head)
	for e in entries:
		if not (e is Dictionary):
			continue
		var row := HBoxContainer.new()
		row.add_theme_constant_override("separation", 8)
		var sw := ColorRect.new()
		sw.color = Color.from_string(str(e.get("color", "#888888")), Color.GRAY)
		sw.custom_minimum_size = Vector2(22, 12)
		sw.size_flags_vertical = Control.SIZE_SHRINK_CENTER
		row.add_child(sw)
		var l := Label.new()
		l.text = str(e.get("text", ""))
		l.add_theme_color_override("font_color", Color(0.12, 0.12, 0.14))
		l.add_theme_font_size_override("font_size", 13)
		row.add_child(l)
		box.add_child(row)
	panel.name = "hazard_legend"
	layer.add_child(panel)
	legend_panel = panel


# --- the flame of a flare -----------------------------------------------------------------------

var _puff_tex: ImageTexture


## A soft puff with torn edges: a radial fall-off broken by noise, so that many of them overlap into
## a flame (or a smoke plume) and not into a row of discs.
func _puff() -> ImageTexture:
	if _puff_tex != null:
		return _puff_tex
	var n := 96
	var noise := FastNoiseLite.new()
	noise.seed = 7
	noise.frequency = 0.06
	noise.fractal_octaves = 4
	var img := Image.create_empty(n, n, false, Image.FORMAT_RGBA8)
	for j in n:
		for i in n:
			var dx := (float(i) + 0.5) / float(n) * 2.0 - 1.0
			var dy := (float(j) + 0.5) / float(n) * 2.0 - 1.0
			var r := sqrt(dx * dx + dy * dy)
			var torn := 0.75 + 0.45 * noise.get_noise_2d(float(i), float(j))
			var a := clampf((1.0 - r * 1.15) * torn * 1.6, 0.0, 1.0)
			a = a * a * (3.0 - 2.0 * a)
			img.set_pixel(i, j, Color(1, 1, 1, a))
	_puff_tex = ImageTexture.create_from_image(img)
	return _puff_tex


func _particle_quad(additive: bool, size: float) -> QuadMesh:
	var q := QuadMesh.new()
	q.size = Vector2.ONE * size
	var m := StandardMaterial3D.new()
	m.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	m.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA
	m.blend_mode = BaseMaterial3D.BLEND_MODE_ADD if additive else BaseMaterial3D.BLEND_MODE_MIX
	m.billboard_mode = BaseMaterial3D.BILLBOARD_PARTICLES
	m.billboard_keep_scale = true
	m.vertex_color_use_as_albedo = true
	m.albedo_texture = _puff()
	m.depth_draw_mode = BaseMaterial3D.DEPTH_DRAW_DISABLED
	m.cull_mode = BaseMaterial3D.CULL_DISABLED
	q.material = m
	return q


static func _ramp(stops: Array, hdr: bool) -> GradientTexture1D:
	var g := Gradient.new()
	g.offsets = PackedFloat32Array()
	g.colors = PackedColorArray()
	for s in stops:
		g.add_point(float(s[0]), s[1])
	var t := GradientTexture1D.new()
	t.use_hdr = hdr
	t.gradient = g
	return t


static func _curve(points: Array) -> CurveTexture:
	var c := Curve.new()
	for p in points:
		c.add_point(Vector2(float(p[0]), float(p[1])))
	var t := CurveTexture.new()
	t.curve = c
	return t


## One layer of the flame: particles leave the tip straight up and the wind bends them, so that after
## the given part of their life they reach the end of the flame axis (the Figure 10 extents).
## With straight, the particles fly along the axis itself (a jet fire, the tilted flame of a pool fire),
## and with a disc radius they leave the whole of a disc (the surface of a pool).
func _flame_layer(tip: Vector3, run: Vector3, rise: float, life: float, reach: float, size: float, amount: int,
		colors: GradientTexture1D, grow: CurveTexture, additive: bool, spread: float, straight := false, disc := 0.0) -> GPUParticles3D:
	var t := life * reach
	var p := GPUParticles3D.new()
	p.position = tip
	var pm := ParticleProcessMaterial.new()
	if disc > 0.0:
		pm.emission_shape = ParticleProcessMaterial.EMISSION_SHAPE_RING
		pm.emission_ring_axis = Vector3.UP
		pm.emission_ring_radius = disc
		pm.emission_ring_inner_radius = 0.0
		pm.emission_ring_height = 0.1
	else:
		pm.emission_shape = ParticleProcessMaterial.EMISSION_SHAPE_SPHERE
		pm.emission_sphere_radius = maxf(size * 0.15, 0.1)
	pm.spread = spread
	if straight:
		var axis := run + Vector3(0, rise, 0)
		pm.direction = axis.normalized()
		pm.initial_velocity_min = axis.length() / t * 0.85
		pm.initial_velocity_max = axis.length() / t * 1.15
		pm.gravity = Vector3.ZERO
	else:
		pm.direction = Vector3.UP
		var v0 := maxf(rise, 0.3 * run.length()) / t
		pm.initial_velocity_min = v0 * 0.85
		pm.initial_velocity_max = v0 * 1.15
		# the horizontal pull of the wind, and the vertical slowing that keeps the end at the flame's height
		var acc_h := run * (2.0 / (t * t))
		var acc_v := 2.0 * (rise - v0 * t) / (t * t)
		pm.gravity = acc_h + Vector3(0, acc_v, 0)
	# a little turbulence tears the edges; more of it would brake the particles short of the flame's end
	pm.turbulence_enabled = true
	pm.turbulence_noise_strength = 1.0
	pm.turbulence_noise_scale = 4.0
	pm.turbulence_influence_min = 0.004
	pm.turbulence_influence_max = 0.015
	pm.angle_min = -180.0
	pm.angle_max = 180.0
	pm.angular_velocity_min = -40.0
	pm.angular_velocity_max = 40.0
	pm.scale_min = 0.8
	pm.scale_max = 1.2
	pm.scale_curve = grow
	pm.color_ramp = colors
	p.process_material = pm
	p.draw_pass_1 = _particle_quad(additive, size)
	p.amount = amount
	p.lifetime = life
	p.preprocess = life * 2.0
	p.fixed_fps = 30
	var ext := run.length() + absf(rise) + size * 3.0
	p.visibility_aabb = AABB(Vector3(-ext, -size * 2.0, -ext), Vector3(2.0 * ext, 2.0 * ext, 2.0 * ext))
	p.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	return p


## The flame of a flare from its tip (a) to the end of its axis (b): a white-hot core near the tip,
## the yellow and orange body that the wind bends, a dark red rim at the end, a thin smoke that drifts
## off with the wind, and the light of the flame on the plant.
func _flare_flame(it: Dictionary) -> void:
	var a := SceneBuilder.vec(it.get("a", [0, 0, 0]))
	var b := SceneBuilder.vec(it.get("b", [0, 0, 1000]))
	var axis := b - a
	var length := axis.length()
	if length < 0.5:
		return
	var run := Vector3(axis.x, 0, axis.z)
	var rise := axis.y
	var width := maxf(float(it.get("w", 0)) * MM, 0.08 * length)
	# the body: yellow at the tip, orange, then a dark red that fades
	var body := _ramp([
		[0.0, Color(1.0, 0.7, 0.2, 0.0)],
		[0.05, Color(1.0, 0.68, 0.16, 0.8)],
		[0.3, Color(1.0, 0.42, 0.04, 0.75)],
		[0.62, Color(0.82, 0.16, 0.02, 0.55)],
		[1.0, Color(0.3, 0.07, 0.03, 0.0)]], false)
	add_child(_flame_layer(a, run, rise, 1.4, 0.8, width, clampi(int(length * 9.0), 160, 700), body,
		_curve([[0.0, 0.3], [0.3, 1.0], [1.0, 0.75]]), false, 5.0))
	# the core: hot and bright (it blooms), short and narrow
	var core := _ramp([
		[0.0, Color(2.2, 1.7, 0.8, 0.0)],
		[0.08, Color(2.0, 1.5, 0.6, 0.7)],
		[0.5, Color(1.6, 0.8, 0.2, 0.45)],
		[1.0, Color(0.8, 0.25, 0.05, 0.0)]], true)
	add_child(_flame_layer(a, run * 0.55, rise * 0.55, 0.9, 0.9, width * 0.55, clampi(int(length * 3.0), 60, 200), core,
		_curve([[0.0, 0.5], [0.4, 1.0], [1.0, 0.4]]), true, 4.0))
	# the smoke: thin and grey, from the end of the flame, along the wind
	var smoke := _ramp([
		[0.0, Color(0.32, 0.31, 0.3, 0.0)],
		[0.15, Color(0.32, 0.31, 0.3, 0.32)],
		[1.0, Color(0.55, 0.55, 0.56, 0.0)]], false)
	var drift := run.normalized() * length * 0.8 if run.length() > 0.1 else Vector3(length * 0.3, 0, 0)
	add_child(_flame_layer(b - Vector3(0, length * 0.05, 0), drift, length * 0.5, 7.0, 1.0, width * 1.4, 70, smoke,
		_curve([[0.0, 0.5], [1.0, 2.2]]), false, 20.0))
	# the light of the flame
	var light := OmniLight3D.new()
	light.position = a + axis * 0.45
	light.light_color = Color(1.0, 0.6, 0.25)
	light.light_energy = clampf(length / 5.0, 3.0, 24.0)
	light.omni_range = length * 3.0
	light.omni_attenuation = 1.2
	add_child(light)
	_anim.append({"node": light, "kind": "glow", "energy": light.light_energy})
	_keep(a)
	_keep(b + Vector3(0, width, 0))
	kinds.append("flare")


# --- moving the stack ---------------------------------------------------------------------------

## The mouse on the movable stack: a press on it starts a drag, the whole effect follows the ground
## under the cursor on a 1 m grid (the field moves with its stack), and the release sends DWSIM the
## new base ("hazard.move"), which works the field out again for the new place. True when the event
## was the drag's.
func handle(event: InputEvent) -> bool:
	if _movable_id == "" or main == null:
		return false
	if event is InputEventMouseButton and (event as InputEventMouseButton).button_index == MOUSE_BUTTON_LEFT:
		var mb := event as InputEventMouseButton
		if mb.pressed and not mb.double_click:
			if not _hits_stack(mb.position):
				return false
			var g = _ground(mb.position)
			if g == null:
				return false
			_dragging = true
			_drag_anchor = g
			_drag_offset = Vector3.ZERO
			_press_screen = mb.position
			return true
		if not mb.pressed and _dragging:
			_dragging = false
			if _drag_offset.length() >= 0.5:
				var b := _movable_base + _drag_offset
				# back to the DWSIM frame (mm): Godot x is east, Godot -z is north
				last_move = {"type": "hazard.move", "id": _movable_id, "at": [snappedf(b.x * 1000.0, 1.0), snappedf(-b.z * 1000.0, 1.0), 0.0]}
				if main.link != null:
					main.link.send(last_move)
			return true
	if event is InputEventMouseMotion and _dragging:
		var g = _ground((event as InputEventMouseMotion).position)
		if g != null:
			var d: Vector3 = g - _drag_anchor
			_drag_offset = Vector3(snappedf(d.x, 1.0), 0.0, snappedf(d.z, 1.0))
			position = _drag_offset
		return true
	return false


## Whether the ray under the cursor meets one of the stack's parts.
func _hits_stack(screen: Vector2) -> bool:
	var cam: Camera3D = main.rig.camera
	var from := cam.project_ray_origin(screen)
	var dirv := cam.project_ray_normal(screen)
	for part in _movable_parts:
		if not is_instance_valid(part):
			continue
		var meshes: Array = part.find_children("*", "MeshInstance3D", true, false)
		if part is MeshInstance3D:
			meshes.append(part)
		for mi in meshes:
			var box: AABB = mi.global_transform * mi.get_aabb()
			# a thin riser is hard to hit: a little margin around it
			box = box.grow(0.8)
			if box.intersects_ray(from, dirv) != null:
				return true
	return false


## The point of the ground under the cursor (Godot frame), or null.
func _ground(screen: Vector2):
	var cam: Camera3D = main.rig.camera
	return Plane(Vector3.UP, 0.0).intersects_ray(cam.project_ray_origin(screen), cam.project_ray_normal(screen))


## A basis whose Y axis points along d.
static func _along(d: Vector3) -> Basis:
	var y := d.normalized()
	var helper := Vector3.FORWARD if absf(y.dot(Vector3.UP)) > 0.95 else Vector3.UP
	var x := helper.cross(y).normalized()
	var z := x.cross(y).normalized()
	return Basis(x, y, z)


# --- animation ---------------------------------------------------------------------------------

func _process(_delta: float) -> void:
	if _anim.is_empty():
		return
	var animate: bool = main.animate if main != null else true
	var t := Time.get_ticks_msec() / 1000.0 - _t0
	for a in _anim:
		var node: Node3D = a["node"]
		if not is_instance_valid(node):
			continue
		match a["kind"]:
			"flicker":
				var s := 1.0 + (0.05 * sin(t * 9.0) * sin(t * 4.1) if animate else 0.0)
				node.basis = (a["base"] as Basis).scaled(Vector3(s, 1.0 / s, s))
			"glow":
				(node as OmniLight3D).light_energy = float(a["energy"]) * (0.85 + 0.15 * sin(t * 13.0) * sin(t * 7.3) if animate else 1.0)
			"fireball":
				# grows in a fifth of its life, rises, and fades; then again after a pause
				var life := float(a["t"])
				# it starts grown, so that a still picture shows it whole
				var k := fmod(t + 0.4 * life, life + 2.0) / life if animate else 0.6
				var grow := clampf(k / 0.2, 0.15, 1.0)
				node.scale = Vector3.ONE * grow
				node.position = (a["at"] as Vector3) + Vector3(0, 0.3 * (a["at"] as Vector3).y * clampf(k, 0.0, 1.0), 0)
				node.visible = k <= 1.0
			"puff":
				var cs: PackedVector3Array = a["centres"]
				var ws: PackedFloat32Array = a["widths"]
				var hs: PackedFloat32Array = a["heights"]
				var k := fmod(t / 8.0, 1.0) if animate else 0.5
				var f := k * float(cs.size() - 1)
				var i := mini(int(f), cs.size() - 2)
				var u := f - float(i)
				node.position = cs[i].lerp(cs[i + 1], u)
				var w := lerpf(ws[i], ws[i + 1], u)
				var h := lerpf(hs[i], hs[i + 1], u)
				node.scale = Vector3(maxf(0.05, w), maxf(0.05, h), maxf(0.05, w))
			"blast":
				var k := fmod(t / 2.5, 1.0) if animate else 0.7
				var r := float(a["r"]) * clampf(k, 0.02, 1.0)
				node.scale = Vector3(r, 2.0 * r * 0.35, r)
				(a["mat"] as StandardMaterial3D).albedo_color.a = 0.35 * (1.0 - k)
