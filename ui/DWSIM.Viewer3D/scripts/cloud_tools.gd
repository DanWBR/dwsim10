## Measuring on a point cloud: the user clicks on the points and the window asks DWSIM, which
## looks in the cache of the cloud at its full detail (the window only holds what it draws), for
## the point under the click and for the shape round it. A point gives its place and elevation,
## two points a distance and a height difference, three an angle; a click on a pipe or on a shell
## gives the cylinder that fits it (the diameter with its nominal size, the length, the lean), a
## click on a line follows it through its bends, and a plane or a sphere is fitted the same way.
## A fitted cylinder or sphere becomes a unit operation of the flowsheet, or the selected object
## takes its place and size. The panel also moves and turns the cloud in the plant.
extends Node3D

signal picked_done
signal fitted_done
signal created_done

const TOOLS := [
	["Point", "point", "Click on a point for its place and elevation."],
	["Distance", "distance", "Click on two points for the distance and the height difference."],
	["Angle", "angle", "Click on three points for the angle at the second one."],
	["Pipe or shell", "cylinder", "Click on the side of a pipe or of a vessel for its diameter and length."],
	["Follow line", "line", "Click on a straight stretch of a pipe to follow it through its bends."],
	["Plane", "plane", "Click on a floor, a wall or a plate for its elevation and tilt."],
	["Sphere", "sphere", "Click on a spherical tank or on a head for its diameter."],
]
const TYPES := [["Separator vessel", "Vessel"], ["Tank", "Tank"], ["Distillation column", "DistillationColumn"], ["Absorption column", "AbsorptionColumn"]]
const NPS_NAMES := ["1/2\"", "3/4\"", "1\"", "1 1/4\"", "1 1/2\"", "2\"", "2 1/2\"", "3\"", "3 1/2\"", "4\"", "5\"", "6\"", "8\"", "10\"", "12\"", "14\"", "16\"", "18\"", "20\"", "22\"", "24\"", "26\"", "28\"", "30\"", "32\"", "34\"", "36\"", "40\"", "42\"", "48\""]
const NPS_OD := [21.3, 26.7, 33.4, 42.2, 48.3, 60.3, 73.0, 88.9, 101.6, 114.3, 141.3, 168.3, 219.1, 273.1, 323.9, 355.6, 406.4, 457.0, 508.0, 559.0, 610.0, 660.0, 711.0, 762.0, 813.0, 864.0, 914.0, 1016.0, 1067.0, 1219.0]
## The largest diameter that is read as a pipe, mm.
const PIPE_MOST := 1300.0
const INK := Color(1.0, 0.25, 0.7)
const INK_SOFT := Color(1.0, 0.75, 0.2)
const TEXT := Color(0.11, 0.15, 0.2)
const DIM := Color(0.27, 0.32, 0.38)

var main: Node
var active := false
var panel: PanelContainer
var mode := "point"
## The clicked points, in the frame of the plant (metres, Z up).
var points: Array = []
## The cloud the last click landed on.
var cloud_id := ""
## The last fitted shape, as DWSIM sent it.
var fit := {}
var busy := false
var last_text := ""

var _busy_since := 0
var _press := Vector2.ZERO
var _ref := 0
var _mesh := ImmediateMesh.new()
var _lines: MeshInstance3D
var _dots: Array = []
var _dot_mesh: SphereMesh
var _dot_mat: StandardMaterial3D
var _tool_pick: OptionButton
var _hint: Label
var _result: RichTextLabel
var _ins_row: HBoxContainer
var _ins: SpinBox
var _ins_text: Label
var _make_row: HBoxContainer
var _type_pick: OptionButton
var _assign: Button
var _ground: Button
var _east: SpinBox
var _north: SpinBox
var _up: SpinBox
var _turn: SpinBox
var _place_id := ""
var rows: Array = []


func _ready() -> void:
	var mat := StandardMaterial3D.new()
	mat.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	mat.vertex_color_use_as_albedo = true
	mat.no_depth_test = true
	mat.render_priority = 20
	_lines = MeshInstance3D.new()
	_lines.mesh = _mesh
	_lines.material_override = mat
	_lines.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	_lines.extra_cull_margin = 16384.0
	add_child(_lines)
	_dot_mesh = SphereMesh.new()
	_dot_mesh.radius = 1.0
	_dot_mesh.height = 2.0
	_dot_mesh.radial_segments = 12
	_dot_mesh.rings = 6
	_dot_mat = StandardMaterial3D.new()
	_dot_mat.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	_dot_mat.albedo_color = INK
	_dot_mat.no_depth_test = true
	_dot_mat.render_priority = 21
	visible = false


## The plant's (x, y, z) is the window's (x, z, -y).
static func to_window(p: Vector3) -> Vector3:
	return Vector3(p.x, p.z, -p.y)


static func to_plant(g: Vector3) -> Vector3:
	return Vector3(g.x, -g.z, g.y)


static func _vec(a) -> Vector3:
	if a is Array and a.size() == 3:
		return Vector3(float(a[0]), float(a[1]), float(a[2]))
	return Vector3.ZERO


static func _arr(v: Vector3) -> Array:
	return [v.x, v.y, v.z]


# --- entering and leaving ----------------------------------------------------------------------

func toggle() -> void:
	if active:
		leave()
	else:
		enter()


func enter() -> void:
	if not main.point_cloud.has_clouds():
		main._show_toast("Import a point cloud first.")
		return
	if main.model_review != null and main.model_review.active:
		main.model_review.leave()
	if main.get("cloud_bridge") != null and main.cloud_bridge != null and main.cloud_bridge.active:
		main.cloud_bridge.leave()
	if main.get("cloud_check") != null and main.cloud_check != null and main.cloud_check.active:
		main.cloud_check.leave()
	active = true
	visible = true
	panel.visible = true
	main.dock.close()
	sync_place()
	_show()


func leave() -> void:
	active = false
	visible = false
	panel.visible = false
	clear()


func clear() -> void:
	points = []
	fit = {}
	busy = false
	last_text = ""
	if panel != null:
		_show()


func set_tool(name: String) -> void:
	mode = name
	for i in TOOLS.size():
		if TOOLS[i][1] == name and _tool_pick != null:
			_tool_pick.select(i)
	clear()


# --- clicks ----------------------------------------------------------------------------------

func handle(event: InputEvent) -> bool:
	if not active:
		return false
	if event is InputEventKey and event.pressed and not event.echo and event.keycode == KEY_ESCAPE:
		if points.is_empty() and fit.is_empty():
			leave()
		else:
			clear()
		return true
	if not (event is InputEventMouseButton):
		return false
	var mb := event as InputEventMouseButton
	if mb.button_index != MOUSE_BUTTON_LEFT:
		return false
	if mb.pressed:
		_press = mb.position
		return true
	if mb.position.distance_to(_press) <= 4.0:
		click(mb.position)
	return true


func _connected() -> bool:
	if main.link == null or main.link.state != "connected":
		main._show_toast("Open the 3D window from DWSIM to measure on a point cloud.")
		return false
	return true


## Asks DWSIM for the point of the clouds under a place of the screen.
func click(screen: Vector2) -> void:
	if not _connected():
		return
	if busy and Time.get_ticks_msec() - _busy_since < 20000:
		return
	var cam: Camera3D = get_viewport().get_camera_3d()
	if cam == null:
		return
	var from := cam.project_ray_origin(screen)
	var dir := cam.project_ray_normal(screen)
	# the ray is three pixels wide: what a pixel is at the eye, and how it widens with the distance
	var from2 := cam.project_ray_origin(screen + Vector2(1, 0))
	var dir2 := cam.project_ray_normal(screen + Vector2(1, 0))
	var m := {
		"type": "cloud.pick", "ref": _next_ref(),
		"origin": _arr(to_plant(from)), "dir": _arr(to_plant(dir)),
		"width": maxf(from.distance_to(from2) * 3.0, 0.002), "widening": dir.angle_to(dir2) * 3.0,
	}
	var pc = main.point_cloud
	if pc.clip_on or pc.height_cut:
		var c: Array = pc._clip()
		var lo: Vector3 = c[0]
		var hi: Vector3 = c[1]
		m["clip"] = [lo.x, -hi.z, lo.y, hi.x, -lo.z, hi.y]
	_wait_answer()
	main.link.send(m)


func _next_ref() -> String:
	_ref += 1
	return "cm%d" % _ref


func _wait_answer() -> void:
	busy = true
	_busy_since = Time.get_ticks_msec()
	_show()


func on_picked(m: Dictionary) -> void:
	if str(m.get("ref", "")) != "cm%d" % _ref:
		return
	busy = false
	var p = m.get("point")
	if not (p is Array):
		main._show_toast("The click did not land on a point of the cloud.")
		_show()
		picked_done.emit()
		return
	cloud_id = str(m.get("id", ""))
	var at := _vec(p)
	var most := 1
	match mode:
		"distance": most = 2
		"angle": most = 3
	if points.size() >= most:
		points = []
	fit = {}
	points.append(at)
	if mode in ["cylinder", "line", "plane", "sphere"]:
		_wait_answer()
		main.link.send({"type": "cloud.fit", "ref": _next_ref(), "id": cloud_id, "kind": mode, "point": _arr(at)})
	_show()
	picked_done.emit()


func on_fitted(m: Dictionary) -> void:
	if str(m.get("ref", "")) != "cm%d" % _ref:
		return
	busy = false
	if not bool(m.get("ok", false)):
		fit = {}
		last_text = str(m.get("message", tr("DWSIM could not fit the shape.")))
		_show(last_text)
		fitted_done.emit()
		return
	fit = m
	if _ins != null:
		var nominal = m.get("nominal")
		_ins.set_value_no_signal(float(nominal.get("insulation", 0.0)) if nominal is Dictionary else 0.0)
	_show()
	fitted_done.emit()


func on_created(m: Dictionary) -> void:
	main._show_toast(str(m.get("text", "")))
	main._pending_select = str(m.get("id", ""))
	created_done.emit()


## Makes a unit operation from the fitted cylinder or sphere (object_type), or gives the fit to an
## object of the flowsheet (id).
func create(object_type: String, id := "") -> void:
	if fit.is_empty() or not (str(fit.get("kind", "")) in ["cylinder", "sphere"]) or not _connected():
		return
	var m := {"type": "cloud.create", "fit": fit}
	if id != "":
		m["id"] = id
	else:
		m["objectType"] = object_type
	main.link.send(m)


# --- the result ------------------------------------------------------------------------------

static func _len(v: float) -> String:
	return "%.3f m" % v


## A diameter: millimetres for a pipe, metres for a shell.
static func _dia(mm: float) -> String:
	return "%.1f mm" % mm if mm <= PIPE_MOST else "%.3f m" % (mm / 1000.0)


## The nominal size a bare outside diameter (mm) stands for, as text.
static func bare_text(od: float) -> String:
	var best := 0
	for i in NPS_OD.size():
		if absf(NPS_OD[i] - od) < absf(NPS_OD[best] - od):
			best = i
	if absf(NPS_OD[best] - od) <= maxf(3.0, 0.02 * NPS_OD[best]):
		return "%s (%.1f mm)" % [NPS_NAMES[best], NPS_OD[best]]
	var other := best + (1 if od > NPS_OD[best] else -1)
	if other < 0 or other >= NPS_OD.size():
		return TranslationServer.translate("outside the sizes of the table")
	return TranslationServer.translate("between %s and %s") % [NPS_NAMES[mini(best, other)], NPS_NAMES[maxi(best, other)]]


func _pipe_lines(radius: float, nominal) -> Array:
	var d := radius * 2000.0
	var out: Array = [tr("Outside diameter [b]%s[/b]") % _dia(d)]
	if d > PIPE_MOST or not (nominal is Dictionary):
		return out
	if bool(nominal.get("insulated", false)):
		var others: Array = nominal.get("others", [])
		var text := tr("Between nominal sizes: insulated? [b]%s[/b]") % str(nominal.get("text", ""))
		if not others.is_empty():
			text += ", " + tr("or %s") % ", ".join(PackedStringArray(others))
		out.append(text)
	else:
		out.append(tr("Nominal size [b]%s[/b]") % str(nominal.get("name", "")))
	return out


func result_text() -> String:
	var lines: Array = []
	if not fit.is_empty():
		match str(fit.get("kind", "")):
			"cylinder":
				var a := _vec(fit.get("a"))
				var b := _vec(fit.get("b"))
				var lean := float(fit.get("lean", 0.0))
				lines.append_array(_pipe_lines(float(fit.get("radius", 0.0)), fit.get("nominal")))
				lines.append(tr("Length [b]%s[/b]") % _len(float(fit.get("length", 0.0))))
				if lean < 45.0:
					lines.append(tr("Upright, %.1f° from the vertical, from %s to %s") % [lean, _len(minf(a.z, b.z)), _len(maxf(a.z, b.z))])
				else:
					lines.append(tr("Lying, %.1f° from the horizontal, axis at %s") % [90.0 - lean, _len((a.z + b.z) / 2.0)])
				lines.append(tr("Fit within %.1f mm over %d points, %d %% of the turn seen") % [float(fit.get("rms", 0.0)) * 1000.0, int(fit.get("count", 0)), int(round(float(fit.get("coverage", 0.0)) * 100.0))])
			"line":
				var path: Array = fit.get("path", [])
				lines.append_array(_pipe_lines(float(fit.get("radius", 0.0)), fit.get("nominal")))
				lines.append(tr("Length along the centre line [b]%s[/b]") % _len(float(fit.get("length", 0.0))))
				lines.append(tr("%d straight runs, %d bends") % [path.size() - 1, maxi(path.size() - 2, 0)])
				if path.size() >= 2:
					lines.append(tr("From %s to %s of elevation") % [_len(_vec(path[0]).z), _len(_vec(path[path.size() - 1]).z)])
			"plane":
				var p := _vec(fit.get("point"))
				lines.append(tr("Elevation [b]%s[/b]") % _len(_plane_height(points[0] if not points.is_empty() else p)))
				lines.append(tr("Tilt %.2f° from the horizontal") % float(fit.get("tilt", 0.0)))
				lines.append(tr("Fit within %.1f mm over %d points, %s round the click") % [float(fit.get("rms", 0.0)) * 1000.0, int(fit.get("count", 0)), _len(float(fit.get("reach", 0.0)))])
			"sphere":
				var c := _vec(fit.get("centre"))
				var r := float(fit.get("radius", 0.0))
				lines.append(tr("Diameter [b]%s[/b]") % _len(2.0 * r))
				lines.append(tr("Centre east %s, north %s, elevation %s") % [_len(c.x), _len(c.y), _len(c.z)])
				lines.append(tr("Fit within %.1f mm over %d points") % [float(fit.get("rms", 0.0)) * 1000.0, int(fit.get("count", 0))])
	elif mode == "point" and points.size() >= 1:
		var p: Vector3 = points[0]
		lines.append(tr("East %s, north %s") % [_len(p.x), _len(p.y)])
		lines.append(tr("Elevation [b]%s[/b]") % _len(p.z))
	elif mode == "distance" and points.size() >= 2:
		var d: Vector3 = points[1] - points[0]
		lines.append(tr("Distance [b]%s[/b]") % _len(d.length()))
		lines.append(tr("On the plan %s") % _len(Vector2(d.x, d.y).length()))
		lines.append(tr("Height difference [b]%s%s[/b]") % ["+" if d.z >= 0.0 else "", _len(d.z)])
	elif mode == "angle" and points.size() >= 3:
		var u: Vector3 = points[0] - points[1]
		var v: Vector3 = points[2] - points[1]
		lines.append(tr("Angle [b]%.1f°[/b]") % rad_to_deg(u.angle_to(v)))
		lines.append(tr("Legs of %s and %s") % [_len(u.length()), _len(v.length())])
	return "\n".join(PackedStringArray(lines))


## The height of the fitted plane under (or over) a point.
func _plane_height(at: Vector3) -> float:
	var p := _vec(fit.get("point"))
	var n := _vec(fit.get("normal"))
	if absf(n.z) < 0.2:
		return p.z
	return p.z - (n.x * (at.x - p.x) + n.y * (at.y - p.y)) / n.z


func _hint_text() -> String:
	for t in TOOLS:
		if t[1] == mode:
			var need := 1
			match mode:
				"distance": need = 2
				"angle": need = 3
			if need > 1 and points.size() > 0 and points.size() < need:
				return tr("%d of %d points. Esc starts again.") % [points.size(), need]
			return str(t[2])
	return ""


func _show(message := "") -> void:
	if panel == null:
		return
	var kind := str(fit.get("kind", ""))
	last_text = message if message != "" else result_text()
	_hint.text = "Looking in the cloud..." if busy else _hint_text()
	_result.text = last_text
	_result.visible = last_text != ""
	var pipe := kind in ["cylinder", "line"] and float(fit.get("radius", 0.0)) * 2000.0 <= PIPE_MOST
	_ins_row.visible = pipe
	if pipe:
		_refresh_insulation()
	_make_row.visible = kind in ["cylinder", "sphere"]
	_assign.visible = _make_row.visible
	_ground.visible = kind == "plane" or (mode == "point" and points.size() == 1 and fit.is_empty())
	# the panel is as tall as what it shows now
	panel.reset_size.call_deferred()
	_redraw()


func _refresh_insulation() -> void:
	var d := float(fit.get("radius", 0.0)) * 2000.0
	_ins_text.text = tr("bare pipe %s") % bare_text(d - 2.0 * _ins.value)


# --- the drawing over the cloud ----------------------------------------------------------------

func _circle(centre: Vector3, axis: Vector3, radius: float, color: Color) -> void:
	var u := axis.normalized()
	var e1 := u.cross(Vector3.UP if absf(u.y) < 0.9 else Vector3.RIGHT).normalized()
	var e2 := u.cross(e1)
	for i in 48:
		var a0 := TAU * i / 48.0
		var a1 := TAU * (i + 1) / 48.0
		_mesh.surface_set_color(color)
		_mesh.surface_add_vertex(centre + (e1 * cos(a0) + e2 * sin(a0)) * radius)
		_mesh.surface_set_color(color)
		_mesh.surface_add_vertex(centre + (e1 * cos(a1) + e2 * sin(a1)) * radius)


func _seg(a: Vector3, b: Vector3, color: Color) -> void:
	_mesh.surface_set_color(color)
	_mesh.surface_add_vertex(a)
	_mesh.surface_set_color(color)
	_mesh.surface_add_vertex(b)


func _cylinder(a: Vector3, b: Vector3, radius: float) -> void:
	var axis := b - a
	if axis.length() < 1e-6:
		return
	_seg(a, b, INK_SOFT)
	_circle(a, axis, radius, INK)
	_circle(b, axis, radius, INK)
	var u := axis.normalized()
	var e1 := u.cross(Vector3.UP if absf(u.y) < 0.9 else Vector3.RIGHT).normalized()
	var e2 := u.cross(e1)
	for i in 8:
		var o := (e1 * cos(TAU * i / 8.0) + e2 * sin(TAU * i / 8.0)) * radius
		_seg(a + o, b + o, INK)


func _redraw() -> void:
	_mesh.clear_surfaces()
	var dots: Array = []
	for p in points:
		dots.append(to_window(p))
	var any := false
	_mesh.surface_begin(Mesh.PRIMITIVE_LINES)
	if not fit.is_empty():
		var r := float(fit.get("radius", 0.0))
		match str(fit.get("kind", "")):
			"cylinder":
				_cylinder(to_window(_vec(fit.get("a"))), to_window(_vec(fit.get("b"))), r)
				any = true
			"line":
				for run in fit.get("runs", []):
					_cylinder(to_window(_vec(run.get("a"))), to_window(_vec(run.get("b"))), float(run.get("radius", r)))
				var path: Array = fit.get("path", [])
				for i in range(1, path.size()):
					_seg(to_window(_vec(path[i - 1])), to_window(_vec(path[i])), INK_SOFT)
					any = true
				for p in path:
					dots.append(to_window(_vec(p)))
			"plane":
				var c := to_window(_vec(fit.get("point")))
				var n := to_window(_vec(fit.get("normal")))
				var reach := clampf(float(fit.get("reach", 1.0)), 0.2, 3.0)
				_circle(c, n, reach, INK)
				_circle(c, n, reach * 0.5, INK)
				_seg(c, c + n.normalized() * reach * 0.5, INK_SOFT)
				any = true
			"sphere":
				var c := to_window(_vec(fit.get("centre")))
				_circle(c, Vector3.UP, r, INK)
				_circle(c, Vector3.RIGHT, r, INK)
				_circle(c, Vector3.BACK, r, INK)
				dots.append(c)
				any = true
	elif mode == "distance" and points.size() >= 2:
		var a := to_window(points[0])
		var b := to_window(points[1])
		_seg(a, b, INK)
		# the height difference and the distance on the plan, as the two legs
		var corner := Vector3(b.x, a.y, b.z)
		_seg(a, corner, INK_SOFT)
		_seg(corner, b, INK_SOFT)
		any = true
	elif mode == "angle" and points.size() >= 2:
		for i in range(1, points.size()):
			_seg(to_window(points[i - 1]), to_window(points[i]), INK)
			any = true
	if not any:
		# a surface needs a vertex: one line of no length
		_seg(Vector3.ZERO, Vector3.ZERO, Color(0, 0, 0, 0))
	_mesh.surface_end()
	while _dots.size() < dots.size():
		var mi := MeshInstance3D.new()
		mi.mesh = _dot_mesh
		mi.material_override = _dot_mat
		mi.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
		add_child(mi)
		_dots.append(mi)
	for i in _dots.size():
		(_dots[i] as MeshInstance3D).visible = i < dots.size()
		if i < dots.size():
			(_dots[i] as MeshInstance3D).position = dots[i]


func _process(_delta: float) -> void:
	if not active:
		return
	if busy and Time.get_ticks_msec() - _busy_since > 20000:
		busy = false
		_show(tr("DWSIM did not answer."))
	# the marks keep their size on the screen
	var cam := get_viewport().get_camera_3d()
	if cam == null:
		return
	var height := maxf(get_viewport().get_visible_rect().size.y, 1.0)
	for d in _dots:
		var mi := d as MeshInstance3D
		if not mi.visible:
			continue
		var per_pixel := cam.size / height
		if cam.projection == Camera3D.PROJECTION_PERSPECTIVE:
			per_pixel = 2.0 * tan(deg_to_rad(cam.fov) / 2.0) * cam.global_position.distance_to(mi.global_position) / height
		mi.scale = Vector3.ONE * maxf(per_pixel * 4.0, 0.001)


# --- the cloud in the plant --------------------------------------------------------------------

## The numbers of the placement rows, from the cloud picked in the Settings panel.
func sync_place() -> void:
	if _east == null:
		return
	var c = main.point_cloud.picked()
	if c == null:
		return
	_place_id = c.id
	_east.set_value_no_signal(c.off[0])
	_north.set_value_no_signal(c.off[1])
	_up.set_value_no_signal(c.off[2])
	_turn.set_value_no_signal(c.rot)


func apply_place() -> void:
	if _place_id == "" or not _connected():
		return
	# what was measured is where the cloud was
	clear()
	main.link.send({"type": "cloud.place", "id": _place_id, "off": [_east.value, _north.value, _up.value], "rot": _turn.value})


## Moves the cloud up or down so that the measured point, or the measured plane, is at elevation zero.
func ground_here() -> void:
	var z := 0.0
	if str(fit.get("kind", "")) == "plane":
		z = _plane_height(points[0] if not points.is_empty() else _vec(fit.get("point")))
	elif points.size() == 1:
		z = (points[0] as Vector3).z
	else:
		return
	sync_place()
	_up.value = snappedf(_up.value - z, 0.001)
	apply_place()


# --- the panel -------------------------------------------------------------------------------

func _label(text: String, width := 0.0) -> Label:
	var l := Label.new()
	l.text = text
	l.add_theme_color_override("font_color", DIM)
	l.size_flags_vertical = Control.SIZE_SHRINK_CENTER
	if width > 0.0:
		l.custom_minimum_size = Vector2(width, 0)
	return l


func _button(text: String, tip: String, pressed: Callable) -> Button:
	var b := Button.new()
	b.text = text
	b.tooltip_text = tip
	b.focus_mode = Control.FOCUS_NONE
	b.size_flags_vertical = Control.SIZE_SHRINK_CENTER
	b.pressed.connect(pressed)
	return b


func _spin(low: float, high: float, step: float, suffix: String, tip: String) -> SpinBox:
	var s := SpinBox.new()
	s.min_value = low
	s.max_value = high
	s.step = step
	s.suffix = suffix
	s.tooltip_text = tip
	s.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	s.size_flags_vertical = Control.SIZE_SHRINK_CENTER
	s.custom_minimum_size = Vector2(96, 0)
	s.select_all_on_focus = true
	return s


func _row(parent: Control) -> HBoxContainer:
	var r := HBoxContainer.new()
	r.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	parent.add_child(r)
	rows.append(r)
	return r


func build_panel(style: StyleBox) -> PanelContainer:
	panel = PanelContainer.new()
	panel.add_theme_stylebox_override("panel", style)
	panel.visible = false
	var v := VBoxContainer.new()
	v.custom_minimum_size = Vector2(340, 0)
	panel.add_child(v)

	var head := _row(v)
	var title := Label.new()
	title.text = "Measure on the point cloud"
	title.add_theme_font_size_override("font_size", 14)
	title.add_theme_color_override("font_color", TEXT)
	title.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	title.size_flags_vertical = Control.SIZE_SHRINK_CENTER
	head.add_child(title)
	head.add_child(_button("Close", "Leaves the measuring (Esc).", leave))

	var r := _row(v)
	r.add_child(_label("Tool", 74))
	_tool_pick = OptionButton.new()
	_tool_pick.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	_tool_pick.size_flags_vertical = Control.SIZE_SHRINK_CENTER
	_tool_pick.focus_mode = Control.FOCUS_NONE
	for t in TOOLS:
		_tool_pick.add_item(t[0])
	_tool_pick.item_selected.connect(func(i): set_tool(TOOLS[i][1]))
	r.add_child(_tool_pick)

	_hint = Label.new()
	_hint.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	_hint.custom_minimum_size = Vector2(320, 0)
	_hint.add_theme_color_override("font_color", DIM)
	v.add_child(_hint)

	_result = RichTextLabel.new()
	_result.bbcode_enabled = true
	_result.fit_content = true
	_result.scroll_active = false
	_result.custom_minimum_size = Vector2(320, 0)
	_result.add_theme_color_override("default_color", TEXT)
	v.add_child(_result)

	_ins_row = _row(v)
	_ins_row.add_child(_label("Insulation", 74))
	_ins = _spin(0.0, 300.0, 5.0, " mm", "The thickness of the insulation on the line. The scan measures the outside of the insulation, so the bare pipe is that much smaller on each side.")
	_ins.size_flags_horizontal = Control.SIZE_SHRINK_BEGIN
	_ins.value_changed.connect(func(_x): _refresh_insulation())
	_ins_row.add_child(_ins)
	_ins_text = Label.new()
	_ins_text.add_theme_color_override("font_color", TEXT)
	_ins_text.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	_ins_text.size_flags_vertical = Control.SIZE_SHRINK_CENTER
	_ins_text.clip_text = true
	_ins_row.add_child(_ins_text)

	_make_row = _row(v)
	_type_pick = OptionButton.new()
	_type_pick.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	_type_pick.size_flags_vertical = Control.SIZE_SHRINK_CENTER
	_type_pick.focus_mode = Control.FOCUS_NONE
	for t in TYPES:
		_type_pick.add_item(t[0])
	_type_pick.tooltip_text = "The kind of unit operation the measured shape becomes."
	_make_row.add_child(_type_pick)
	_make_row.add_child(_button("Create", "Adds the unit operation to the flowsheet where the shape stands, with its diameter and length (Ctrl+Z takes it back).", func():
		create(TYPES[_type_pick.selected][1])))
	_assign = _button("Give to the selected object", "The selected object of the flowsheet takes the place and the size of the measured shape.", func():
		if main.selected.size() != 1:
			main._show_toast("Select one object of the flowsheet first.")
			return
		create("", str(main.selected[0])))
	v.add_child(_assign)
	_ground = _button("Put this height at zero", "Moves the point cloud up or down so that what was measured is at the elevation zero of the plant.", ground_here)
	v.add_child(_ground)

	v.add_child(HSeparator.new())
	var place_title := _label("Where the cloud stands in the plant")
	v.add_child(place_title)
	r = _row(v)
	r.add_child(_label("East", 74))
	_east = _spin(-1.0e7, 1.0e7, 0.001, " m", "The move of the cloud to the east.")
	r.add_child(_east)
	r.add_child(_label("North", 44))
	_north = _spin(-1.0e7, 1.0e7, 0.001, " m", "The move of the cloud to the north.")
	r.add_child(_north)
	r = _row(v)
	r.add_child(_label("Up", 74))
	_up = _spin(-1.0e5, 1.0e5, 0.001, " m", "The move of the cloud upward.")
	r.add_child(_up)
	r.add_child(_label("Turn", 44))
	_turn = _spin(0.0, 360.0, 0.1, "°", "The turn of the cloud about the vertical, anticlockwise seen from above.")
	r.add_child(_turn)
	r = _row(v)
	var note := _label("of the cloud picked in Settings")
	note.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	r.add_child(note)
	r.add_child(_button("Apply", "Moves and turns the point cloud (Ctrl+Z takes it back).", apply_place))
	_show()
	return panel
