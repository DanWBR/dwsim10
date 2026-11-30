## The view cube in the bottom right corner: a small cube that turns with the camera and shows the
## side of the plant the view looks from. A click on a face turns the view to the plan or to an
## elevation, on a top corner to the isometric view from that corner, and on an edge to the view
## halfway between its two faces. A drag on the cube orbits the view as the right mouse button does.
class_name ViewCube
extends TextureRect

const SIZE := 104.0
## How near the border of a face (of 1, the half side) a click counts as an edge or a corner.
const EDGE := 0.55

var main: Node3D
var _vp: SubViewport
var _cam: Camera3D
var _faces := {}          # DWSIM axis name -> MeshInstance3D
var _mats := {}           # DWSIM axis name -> StandardMaterial3D
var _hover := ""
var _press := Vector2.ZERO
var _dragged := false

const FACE_COLOR := Color(0.86, 0.89, 0.93)
const TOP_COLOR := Color(0.93, 0.95, 0.97)
const HOVER_COLOR := Color(0.62, 0.78, 0.96)

## The faces in the DWSIM frame (X right, Y to the back, Z up): name, normal, label.
const FACES := [
	["top", Vector3(0, 0, 1), "TOP"],
	["bottom", Vector3(0, 0, -1), "BOTTOM"],
	["front", Vector3(0, -1, 0), "FRONT"],
	["back", Vector3(0, 1, 0), "BACK"],
	["right", Vector3(1, 0, 0), "RIGHT"],
	["left", Vector3(-1, 0, 0), "LEFT"],
]


func _init(owner_main: Node3D) -> void:
	main = owner_main
	name = "view_cube"
	custom_minimum_size = Vector2(SIZE, SIZE)
	size = Vector2(SIZE, SIZE)
	expand_mode = TextureRect.EXPAND_IGNORE_SIZE
	stretch_mode = TextureRect.STRETCH_SCALE
	mouse_filter = Control.MOUSE_FILTER_STOP
	tooltip_text = "Click a face for the plan or an elevation, a top corner for an isometric view, an edge for the view between two faces; drag to orbit."


func _ready() -> void:
	_vp = SubViewport.new()
	_vp.own_world_3d = true
	_vp.transparent_bg = true
	_vp.msaa_3d = Viewport.MSAA_4X
	_vp.render_target_update_mode = SubViewport.UPDATE_ALWAYS
	add_child(_vp)
	var env := WorldEnvironment.new()
	env.environment = Environment.new()
	env.environment.background_mode = Environment.BG_CLEAR_COLOR
	env.environment.ambient_light_source = Environment.AMBIENT_SOURCE_COLOR
	env.environment.ambient_light_color = Color.WHITE
	env.environment.ambient_light_energy = 1.0
	_vp.add_child(env)
	_cam = Camera3D.new()
	_cam.projection = Camera3D.PROJECTION_ORTHOGONAL
	_cam.size = 3.3
	_cam.near = 0.1
	_cam.far = 20.0
	_vp.add_child(_cam)
	_cam.current = true
	for f in FACES:
		_add_face(f[0], f[1], f[2])
	# the edges of the cube, so its corners read at every angle
	var edges := MeshInstance3D.new()
	var box := BoxMesh.new()
	box.size = Vector3(2.02, 2.02, 2.02)
	edges.mesh = box
	var em := StandardMaterial3D.new()
	em.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	em.albedo_color = Color(0.45, 0.5, 0.58)
	em.cull_mode = BaseMaterial3D.CULL_FRONT
	edges.material_override = em
	_vp.add_child(edges)
	texture = _vp.get_texture()
	_resize()


## A face: a square slightly inside the edge box, with its name on it.
func _add_face(key: String, n: Vector3, text: String) -> void:
	var normal := CameraRig.g(n)
	var quad := MeshInstance3D.new()
	var q := QuadMesh.new()
	q.size = Vector2(1.96, 1.96)
	quad.mesh = q
	var m := StandardMaterial3D.new()
	m.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	m.albedo_color = TOP_COLOR if key == "top" else FACE_COLOR
	quad.material_override = m
	_vp.add_child(quad)
	# the quad faces +Z; turn it to the normal, with its up along the plant's up (or the back for top and bottom)
	var up := Vector3.UP if absf(normal.y) < 0.9 else Vector3(0, 0, -1) * signf(normal.y)
	var basis := Basis.looking_at(-normal, up)
	quad.transform = Transform3D(basis, normal * 1.0)
	var label := Label3D.new()
	label.text = text
	label.font_size = 64
	label.outline_size = 0
	label.pixel_size = 0.0058
	label.modulate = Color(0.18, 0.22, 0.28)
	label.double_sided = false
	label.shaded = false
	label.transform = Transform3D(basis, normal * 1.012)
	_vp.add_child(label)
	_faces[key] = quad
	_mats[key] = m


## The picture of the cube is drawn at the size the cube takes on the screen, in pixels.
func _resize() -> void:
	var f := get_window().content_scale_factor if is_inside_tree() else 1.0
	_vp.size = Vector2i(int(SIZE * f), int(SIZE * f))


func _process(_delta: float) -> void:
	if _vp == null or main.rig == null or main.rig.camera == null:
		return
	var want := Vector2i(int(SIZE * get_window().content_scale_factor), int(SIZE * get_window().content_scale_factor))
	if _vp.size != want:
		_vp.size = want
	var b: Basis = main.rig.camera.global_transform.basis
	_cam.global_transform = Transform3D(b, b.z * 6.0)


## Where a point of the cube (Godot frame, the cube from -1 to 1) shows in the window's canvas.
func screen_point(p: Vector3) -> Vector2:
	var px := _cam.unproject_position(p)
	return global_position + px / Vector2(_vp.size) * size


## The direction (DWSIM frame, components -1, 0 or 1) of the part of the cube under a point of the control.
func _pick(local: Vector2) -> Vector3:
	var p := local / size * Vector2(_vp.size)
	var o := _cam.project_ray_origin(p)
	var d := _cam.project_ray_normal(p)
	# the ray against the box [-1, 1]^3
	var t0 := -INF
	var t1 := INF
	for i in 3:
		if absf(d[i]) < 1e-9:
			if absf(o[i]) > 1.0:
				return Vector3.ZERO
			continue
		var a := (-1.0 - o[i]) / d[i]
		var c := (1.0 - o[i]) / d[i]
		t0 = maxf(t0, minf(a, c))
		t1 = minf(t1, maxf(a, c))
	if t0 > t1:
		return Vector3.ZERO
	var h := o + d * t0
	var gdir := Vector3(
		signf(h.x) if absf(h.x) > EDGE else 0.0,
		signf(h.y) if absf(h.y) > EDGE else 0.0,
		signf(h.z) if absf(h.z) > EDGE else 0.0)
	# Godot frame (x, y up, z front) to DWSIM (x, y back, z up)
	return Vector3(gdir.x, -gdir.z, gdir.y)


## The face a direction falls on, for the highlight.
static func _face_of(d: Vector3) -> String:
	if d == Vector3.ZERO:
		return ""
	if d.z > 0.0:
		return "top"
	if d.z < 0.0 and d.x == 0.0 and d.y == 0.0:
		return "bottom"
	if d.y < 0.0:
		return "front"
	if d.y > 0.0:
		return "back"
	return "right" if d.x > 0.0 else "left"


func _gui_input(event: InputEvent) -> void:
	if event is InputEventMouseMotion:
		var mm := event as InputEventMouseMotion
		if mm.button_mask & MOUSE_BUTTON_MASK_LEFT:
			if mm.position.distance_to(_press) > 4.0:
				_dragged = true
			if _dragged:
				main.rig.orbit(mm.relative.x, mm.relative.y)
		_set_hover(_face_of(_pick(mm.position)))
		accept_event()
	elif event is InputEventMouseButton:
		var mb := event as InputEventMouseButton
		if mb.button_index == MOUSE_BUTTON_LEFT:
			if mb.pressed:
				_press = mb.position
				_dragged = false
			elif not _dragged:
				go(_pick(mb.position))
		accept_event()


func _notification(what: int) -> void:
	if what == NOTIFICATION_MOUSE_EXIT:
		_set_hover("")


func _set_hover(key: String) -> void:
	if key == _hover:
		return
	if _hover != "" and _mats.has(_hover):
		(_mats[_hover] as StandardMaterial3D).albedo_color = TOP_COLOR if _hover == "top" else FACE_COLOR
	_hover = key
	if key != "" and _mats.has(key):
		(_mats[key] as StandardMaterial3D).albedo_color = HOVER_COLOR


## Turns the view to look from a direction of the cube (DWSIM frame); the view stays above the ground.
func go(d: Vector3) -> void:
	if d == Vector3.ZERO:
		return
	var rig = main.rig
	var el := rad_to_deg(asin(clampf(d.z / d.length(), -1.0, 1.0)))
	if absf(d.x) > 0.0 and absf(d.y) > 0.0 and d.z > 0.0:
		el = CameraRig.ISO_ELEVATION
	el = clampf(el, 0.0, 90.0)
	var az: float = rig.azimuth
	if absf(d.x) > 0.0 or absf(d.y) > 0.0:
		az = rad_to_deg(atan2(d.x, -d.y))
		while az - rig.azimuth > 180.0:
			az -= 360.0
		while az - rig.azimuth < -180.0:
			az += 360.0
	rig.animate_to(az, el, true)
