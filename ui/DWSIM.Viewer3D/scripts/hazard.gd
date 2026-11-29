## The physical effect of a release that a process safety study sends ("hazard"): the flame of a
## jet fire (a frustum bent by the wind) or of a pool fire (a tilted cylinder over its pool), a
## fireball that grows, rises and fades, the cloud of a release along the wind (a puff moves down
## it), a blast that spreads to its outer ring, the jet of the leak, and the outlines and rings of
## the effect levels on the ground with their labels. Lengths come in mm in the DWSIM frame; a new
## message replaces the effect, and one without items clears it.
extends Node3D

const MM := 0.001

var main: Node3D
var title := ""
## What is drawn, for the self-test and the captures: "flame", "pool", "cloud"...
var kinds: Array = []
var _anim: Array = []
var _bounds := PackedVector3Array()
var _flame_shader: Shader
var _t0 := 0.0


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


func clear() -> void:
	for c in get_children():
		c.queue_free()
	_anim.clear()
	kinds.clear()
	_bounds.clear()
	title = ""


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
		kinds.append(str(it.get("kind", "")))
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


func _flame(it: Dictionary, k: int) -> void:
	var a := SceneBuilder.vec(it.get("a", [0, 0, 0]))
	var b := SceneBuilder.vec(it.get("b", [0, 0, 1000]))
	var length := a.distance_to(b)
	if length < 0.05:
		return
	var r1: float
	var r2: float
	if str(it.get("shape", "")) == "frustum":
		r1 = float(it.get("r1", 0)) * MM
		r2 = float(it.get("r2", 0)) * MM
	else:
		r1 = float(it.get("r", 0)) * MM
		r2 = r1 * 0.55
	var mesh := CylinderMesh.new()
	mesh.bottom_radius = maxf(0.05, r1)
	mesh.top_radius = maxf(0.05, r2)
	mesh.height = length
	mesh.radial_segments = 32
	mesh.rings = 6
	var mi := MeshInstance3D.new()
	mi.mesh = mesh
	mi.material_override = _flame_material(float(k) * 1.7)
	mi.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	mi.basis = _along((b - a).normalized())
	mi.position = (a + b) / 2.0
	add_child(mi)
	_anim.append({"node": mi, "kind": "flicker", "base": mi.basis})
	var light := OmniLight3D.new()
	light.position = (a + b) / 2.0
	light.light_color = Color(1.0, 0.55, 0.2)
	light.light_energy = clampf(length / 6.0, 2.0, 16.0)
	light.omni_range = length * 1.8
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
	var label := Label3D.new()
	label.text = text
	label.billboard = BaseMaterial3D.BILLBOARD_ENABLED
	label.no_depth_test = true
	label.fixed_size = true
	label.font_size = size
	label.pixel_size = 0.0009
	label.outline_size = 10
	label.modulate = Color.WHITE
	label.outline_modulate = c.darkened(0.4)
	label.position = at
	label.render_priority = 10
	add_child(label)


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
