## The valves and dials of the field operator (field_mode.gd). Each valve the field operator may turn
## gets a handwheel: on top of a manual valve of the flowsheet, on a bypass valve beside a control
## valve, and on its own valve for those that exist only in the field. Each local indicator gets an
## analog dial with its scale and units, and the needle trembles a little with the process.
## Near one of them, E turns the valve or reads the dial. While turning, W and S (or the arrows) open
## and close the valve at the speed its size allows, and DWSIM gets the opening when the hands stop.
## While reading, the camera comes close to the dial and the operator types the value into the
## round log, which DWSIM sends to the training session.
extends Node3D

## How near (horizontally) the operator must stand to reach a valve or a dial, m.
const REACH := 2.2
## The wheel's label shows from this far, m.
const LABEL_RANGE := 8.0
## A turning valve tells DWSIM where it stands at least this often, s.
const SEND_EVERY := 3.0
const DIAL_RADIUS := 0.075
const WHEEL_COLOR := Color(0.72, 0.1, 0.08)

var main: Node
var fm: Node
## What the operator can reach: {kind ("valve", "bypass", "field", "gauge"), id, tag, pos, ...}.
var targets: Array = []
## The one in reach now, the valve being turned, the dial being read (empty when none).
var near := {}
var turning := {}
var reading := {}
## The opening of the valve being turned, %.
var opening := 0.0
## The readings written down: {time, tag, value, units}.
var round_log: Array = []
## The walk (when it started) and the valves whose time went to DWSIM on it, so that each valve counts once a walk.
var _walk_of := -1
var _walked := {}
## What the window sent to DWSIM (for the self-test).
var sent: Array = []
var _built_for := ""
var _check := 0.0
var _since_send := 0.0
var _last_sent := -1.0
var _was_moving := false
## Openings set here, preferred to DWSIM's readings for a moment (the session moves them on its next step).
var _local := {}
var _prompt: Label
var _panel: PanelContainer
var _edit: LineEdit
var _log_label: Label
var _title: Label
var _time := 0.0


func _init(owner_main: Node, owner_mode: Node) -> void:
	main = owner_main
	fm = owner_mode


func build_ui(parent: Node) -> void:
	_prompt = Label.new()
	_prompt.add_theme_font_size_override("font_size", 16)
	_prompt.add_theme_color_override("font_color", Color(1, 1, 1))
	_prompt.add_theme_color_override("font_outline_color", Color(0, 0, 0, 0.85))
	_prompt.add_theme_constant_override("outline_size", 5)
	main.as_hint(_prompt)
	_prompt.visible = false
	parent.add_child(_prompt)

	_panel = PanelContainer.new()
	_panel.add_theme_stylebox_override("panel", main._panel_style())
	_panel.theme = main._light_theme()
	_panel.visible = false
	var box := VBoxContainer.new()
	box.add_theme_constant_override("separation", 6)
	_panel.add_child(box)
	_title = Label.new()
	_title.add_theme_color_override("font_color", Color(0.1, 0.1, 0.1))
	box.add_child(_title)
	_edit = LineEdit.new()
	_edit.placeholder_text = "Value on the dial, then Enter"
	_edit.custom_minimum_size = Vector2(260, 0)
	_edit.text_submitted.connect(_on_submit)
	_edit.gui_input.connect(_on_edit_input)
	box.add_child(_edit)
	var heading := Label.new()
	heading.text = "Round log"
	heading.add_theme_color_override("font_color", Color(0.1, 0.1, 0.1))
	box.add_child(heading)
	_log_label = Label.new()
	_log_label.add_theme_color_override("font_color", Color(0.25, 0.25, 0.25))
	_log_label.add_theme_font_size_override("font_size", 12)
	box.add_child(_log_label)
	parent.add_child(_panel)


## Whether the operator's hands are on a valve or the eyes on a dial (the operator stands still).
func busy() -> bool:
	return not turning.is_empty() or not reading.is_empty()


## E: lets go of the valve, or takes the valve or the dial in reach.
func use() -> void:
	if not turning.is_empty():
		_let_go()
		return
	if not reading.is_empty() or near.is_empty():
		return
	# the operator faces what the hands or the eyes go to
	var here: Vector3 = fm.position_now()
	var p: Vector3 = near["pos"]
	if fm.person != null:
		fm.person.rotation.y = atan2(p.x - here.x, p.z - here.z)
	if str(near["kind"]) == "gauge":
		_start_reading(near)
	else:
		turning = near
		opening = _opening_of(turning)
		_last_sent = opening
		_since_send = 0.0
		fm._play("interact-right")


## Esc: lets go of the valve or closes the dial.
func cancel() -> void:
	if not turning.is_empty():
		_let_go()
	elif not reading.is_empty():
		_close_reading()


func leave() -> void:
	cancel()
	near = {}
	if _prompt != null:
		_prompt.visible = false


# --- the valves and dials of the scene ----------------------------------------------------------
func _signature() -> String:
	return "%d:%d:%d" % [main.entries.size(), main.scenes_loaded, str(main.field_info).hash()]


## Puts a handwheel on each valve and a dial on each indicator of the field information of the scene.
func rebuild() -> void:
	for c in get_children():
		c.free()
	targets.clear()
	near = {}
	var info: Dictionary = main.field_info if main.field_info is Dictionary else {}
	for v in info.get("valves", []):
		if not (v is Dictionary):
			continue
		var box := _item_box(str(v.get("id", "")))
		if box.size == Vector3.ZERO:
			continue
		if str(v.get("kind", "manual")) == "control":
			# the bypass: a hand valve beside the control valve
			var at := Vector3(box.end.x + 0.7, 0.0, box.get_center().z)
			at.y = SiteObjects.ground_at(at.x, at.z)
			_add_valve("bypass", str(v["id"]), tr("%s bypass") % str(v.get("tag", v["id"])), at, 50.0, true)
		else:
			# the handwheel the valve has takes the red one that turns; on top of the valve otherwise
			var top := Vector3(box.get_center().x, box.end.y, box.get_center().z)
			var own := _own_wheel(str(v["id"]))
			if own != null:
				top = own.global_position - Vector3(0, 0.12, 0)
				own.visible = false
			_add_valve("valve", str(v["id"]), str(v.get("tag", v["id"])), top, 100.0, false)
	var count := {}
	for v in info.get("fieldValves", []):
		if not (v is Dictionary):
			continue
		var at := _field_place(v, count, 0.0)
		if at == Vector3.INF:
			continue
		_add_valve("field", str(v["id"]), str(v.get("tag", v["id"])), at, float(v.get("size", 50.0)), true)
	for g in info.get("gauges", []):
		if not (g is Dictionary):
			continue
		var id := str(g.get("id", ""))
		var face := Vector3.INF
		if str(g.get("kind", "")) != "field":
			# the indicator DWSIM draws (a dial on a stem): the face in front of it
			var b := _item_box(id)
			if b.size != Vector3.ZERO:
				face = Vector3(b.get_center().x, b.get_center().y, b.end.z + 0.006)
		if face == Vector3.INF:
			var at := _field_place(g, count, 1.5)
			if at == Vector3.INF:
				continue
			_post(at)
			face = at + Vector3(0, 0, 0.03)
		_add_dial(g, face)
	_built_for = _signature()


## The handwheel an item draws (a ring lying flat), or null.
func _own_wheel(id: String) -> MeshInstance3D:
	var e: Dictionary = main.entries.get(id, {})
	var node: Node3D = e.get("node") if not e.is_empty() else null
	if node == null or not is_instance_valid(node):
		return null
	for m in node.find_children("*", "MeshInstance3D", true, false):
		if (m as MeshInstance3D).mesh is TorusMesh:
			return m
	return null


## The box of an item of the scene in the world, or an empty box.
func _item_box(id: String) -> AABB:
	var e: Dictionary = main.entries.get(id, {})
	if e.is_empty():
		return AABB()
	var node: Node3D = e.get("node")
	if node == null or not is_instance_valid(node):
		return AABB()
	return fm._bounds(node)


## Where a valve or an indicator of the field stands: its place, or beside the object it belongs to,
## each further one a step along; at a height above the ground.
func _field_place(d: Dictionary, count: Dictionary, height: float) -> Vector3:
	var at := Vector3.INF
	if d.get("place") is Array and (d["place"] as Array).size() >= 3:
		at = SceneBuilder.vec(d["place"])
		if float(d["place"][2]) == 0.0:
			at.y = SiteObjects.ground_at(at.x, at.z) + height
		return at
	var owner := str(d.get("at", ""))
	var box := _item_box(owner)
	if box.size == Vector3.ZERO:
		return at
	var n: int = count.get(owner, 0)
	count[owner] = n + 1
	at = Vector3(box.end.x + 0.6, 0.0, box.get_center().z + 0.7 * n)
	at.y = SiteObjects.ground_at(at.x, at.z) + height
	return at


func _mat(color: Color, metal := 0.3) -> StandardMaterial3D:
	var m := StandardMaterial3D.new()
	m.albedo_color = color
	m.metallic = metal
	m.roughness = 0.5
	return m


## A handwheel (with a small valve body under it when the valve is drawn here) at a place.
func _add_valve(kind: String, id: String, tag: String, at: Vector3, size: float, body: bool) -> void:
	var root := Node3D.new()
	add_child(root)
	root.global_position = at
	var wheel_at := 0.12
	if body:
		# a globe valve body on the ground, with its stem
		var b := MeshInstance3D.new()
		var cyl := CylinderMesh.new()
		cyl.top_radius = 0.09
		cyl.bottom_radius = 0.09
		cyl.height = 0.32
		b.mesh = cyl
		b.rotation.z = PI / 2.0
		b.position.y = 0.35
		b.material_override = _mat(Color(0.35, 0.37, 0.4))
		root.add_child(b)
		# the line it sits in, on a support
		var pipe := MeshInstance3D.new()
		var pc := CylinderMesh.new()
		pc.top_radius = 0.045
		pc.bottom_radius = 0.045
		pc.height = 1.4
		pipe.mesh = pc
		pipe.rotation.z = PI / 2.0
		pipe.position.y = 0.35
		pipe.material_override = _mat(Color(0.55, 0.56, 0.58), 0.6)
		root.add_child(pipe)
		for side in [-0.55, 0.55]:
			var leg := MeshInstance3D.new()
			var lb := BoxMesh.new()
			lb.size = Vector3(0.05, 0.3, 0.05)
			leg.mesh = lb
			leg.position = Vector3(side, 0.15, 0.0)
			leg.material_override = _mat(Color(0.3, 0.3, 0.3))
			root.add_child(leg)
		var stem := MeshInstance3D.new()
		var sc := CylinderMesh.new()
		sc.top_radius = 0.015
		sc.bottom_radius = 0.015
		sc.height = 0.6
		stem.mesh = sc
		stem.position.y = 0.65
		stem.material_override = _mat(Color(0.6, 0.6, 0.6), 0.8)
		root.add_child(stem)
		wheel_at = 0.95
	var wheel := Node3D.new()
	wheel.position.y = wheel_at
	root.add_child(wheel)
	var r := clampf(size * 0.0016 + 0.1, 0.12, 0.35)
	var rim := MeshInstance3D.new()
	var torus := TorusMesh.new()
	torus.inner_radius = r - 0.018
	torus.outer_radius = r
	rim.mesh = torus
	var red := _mat(WHEEL_COLOR, 0.2)
	rim.material_override = red
	wheel.add_child(rim)
	for i in 3:
		var spoke := MeshInstance3D.new()
		var bm := BoxMesh.new()
		bm.size = Vector3(2.0 * r - 0.02, 0.012, 0.016)
		spoke.mesh = bm
		spoke.rotation.y = i * PI / 3.0
		spoke.material_override = red
		wheel.add_child(spoke)
	var label := Label3D.new()
	label.billboard = BaseMaterial3D.BILLBOARD_ENABLED
	label.pixel_size = 0.0012
	label.font_size = 40
	label.outline_size = 10
	label.position.y = wheel_at + 0.28
	label.no_depth_test = false
	label.visible = false
	root.add_child(label)
	var stroke := 6.0 + size * 0.12
	targets.append({"kind": kind, "id": id, "tag": tag, "pos": root.global_position + Vector3(0, wheel_at, 0),
		"wheel": wheel, "label": label, "size": size, "stroke": stroke, "turns": maxf(2.0, size / 25.0)})


## A post with a bracket that holds a dial of the field.
func _post(at: Vector3) -> void:
	var ground := SiteObjects.ground_at(at.x, at.z)
	var post := MeshInstance3D.new()
	var cyl := CylinderMesh.new()
	cyl.top_radius = 0.025
	cyl.bottom_radius = 0.025
	cyl.height = at.y - ground
	post.mesh = cyl
	post.material_override = _mat(Color(0.75, 0.68, 0.2))
	add_child(post)
	post.global_position = Vector3(at.x, ground + cyl.height / 2.0, at.z - 0.04)


## An analog dial facing +Z at a place: face, bezel, scale, numbers, units, tag and needle.
func _add_dial(g: Dictionary, face: Vector3) -> void:
	var root := Node3D.new()
	add_child(root)
	root.global_position = face
	var lo := float(g.get("min", 0.0))
	var hi := float(g.get("max", 100.0))
	if hi <= lo:
		hi = lo + 1.0
	var divisions := clampi(int(g.get("divisions", 10)), 1, 20)
	var digital := str(g.get("kind", "")) == "digital"
	var disc := MeshInstance3D.new()
	var cyl := CylinderMesh.new()
	cyl.top_radius = DIAL_RADIUS
	cyl.bottom_radius = DIAL_RADIUS
	cyl.height = 0.012
	disc.mesh = cyl
	disc.rotation.x = PI / 2.0
	var white := _mat(Color(0.96, 0.96, 0.94), 0.0)
	disc.material_override = white
	root.add_child(disc)
	var bezel := MeshInstance3D.new()
	var torus := TorusMesh.new()
	torus.inner_radius = DIAL_RADIUS - 0.004
	torus.outer_radius = DIAL_RADIUS + 0.008
	bezel.mesh = torus
	bezel.rotation.x = PI / 2.0
	bezel.material_override = _mat(Color(0.12, 0.12, 0.12), 0.6)
	root.add_child(bezel)
	var black := _mat(Color(0.05, 0.05, 0.05), 0.0)
	var needle := Node3D.new()
	if not digital:
		# ticks: a long one per division and four short ones between
		for i in divisions * 5 + 1:
			var f := float(i) / float(divisions * 5)
			var a := _angle(f)
			var major := i % 5 == 0
			var length := 0.012 if major else 0.006
			var tick := MeshInstance3D.new()
			var bm := BoxMesh.new()
			bm.size = Vector3(0.0016 if major else 0.001, length, 0.001)
			tick.mesh = bm
			tick.material_override = black
			var rr := DIAL_RADIUS - 0.006 - length / 2.0
			tick.position = Vector3(-sin(a) * rr, cos(a) * rr, 0.0065)
			tick.rotation.z = a
			root.add_child(tick)
			if major:
				var n := Label3D.new()
				n.text = _scale_text(lo + (hi - lo) * f)
				n.pixel_size = 0.00022
				n.font_size = 40
				n.modulate = Color(0.05, 0.05, 0.05)
				n.outline_size = 0
				var rn := DIAL_RADIUS - 0.03
				n.position = Vector3(-sin(a) * rn, cos(a) * rn, 0.0068)
				root.add_child(n)
		var shaft := MeshInstance3D.new()
		var sm := CylinderMesh.new()
		sm.top_radius = 0.004
		sm.bottom_radius = 0.004
		sm.height = 0.004
		shaft.mesh = sm
		shaft.rotation.x = PI / 2.0
		shaft.position.z = 0.009
		shaft.material_override = black
		root.add_child(shaft)
		needle.position.z = 0.0085
		root.add_child(needle)
		var hand := MeshInstance3D.new()
		var hm := BoxMesh.new()
		hm.size = Vector3(0.0018, DIAL_RADIUS - 0.012, 0.001)
		hand.mesh = hm
		hand.position.y = (DIAL_RADIUS - 0.012) / 2.0 - 0.008
		hand.material_override = _mat(Color(0.75, 0.05, 0.05), 0.0)
		needle.add_child(hand)
	var units := Label3D.new()
	units.text = str(g.get("units", ""))
	units.pixel_size = 0.00025
	units.font_size = 40
	units.modulate = Color(0.1, 0.1, 0.1)
	units.outline_size = 0
	units.position = Vector3(0, -DIAL_RADIUS * 0.45, 0.0068)
	root.add_child(units)
	var number := Label3D.new()
	number.pixel_size = 0.0004
	number.font_size = 48
	number.modulate = Color(0.05, 0.05, 0.05)
	number.outline_size = 0
	number.position = Vector3(0, 0.005, 0.0068)
	number.visible = digital
	root.add_child(number)
	var tag := Label3D.new()
	tag.text = str(g.get("tag", g.get("id", "")))
	tag.pixel_size = 0.0004
	tag.font_size = 40
	tag.outline_size = 8
	tag.position = Vector3(0, DIAL_RADIUS + 0.025, 0.004)
	root.add_child(tag)
	targets.append({"kind": "gauge", "id": str(g["id"]), "tag": tag.text, "pos": face, "units": units.text,
		"min": lo, "max": hi, "divisions": divisions, "needle": needle, "number": number, "digital": digital,
		"shown": lo, "phase": randf() * TAU})


## The needle's turn for a fraction of the scale: from the lower left (min) to the lower right (max).
static func _angle(f: float) -> float:
	return deg_to_rad(135.0 - 270.0 * f)


static func _scale_text(v: float) -> String:
	if absf(v - roundf(v)) < 1e-6:
		return str(int(roundf(v)))
	return String.num(v, 2)


# --- every frame ----------------------------------------------------------------------------------
func _process(delta: float) -> void:
	_time += delta
	if not fm.active:
		return
	_check -= delta
	if _check <= 0.0:
		_check = 1.0
		if _signature() != _built_for:
			rebuild()
	var here: Vector3 = fm.position_now()
	_find_near(here)
	if not turning.is_empty():
		_turn(delta)
	for t in targets:
		if str(t["kind"]) == "gauge":
			_needle(t, delta)
		else:
			_wheel(t, here)
	_show_prompt()


func _find_near(here: Vector3) -> void:
	if busy():
		return
	near = {}
	var best := REACH
	for t in targets:
		var p: Vector3 = t["pos"]
		var d := Vector2(p.x - here.x, p.z - here.z).length()
		if d < best:
			best = d
			near = t


func _key_of(t: Dictionary) -> String:
	return str(t["kind"]) + ":" + str(t["id"])


## Where a valve stands, %: what this window set a moment ago, otherwise DWSIM's reading.
func _opening_of(t: Dictionary) -> float:
	var k := _key_of(t)
	if _local.has(k) and _time < float(_local[k][1]):
		return float(_local[k][0])
	var r: Dictionary = main.field_readings if main.field_readings is Dictionary else {}
	var group: String = str({"valve": "valves", "bypass": "bypass", "field": "fieldValves"}.get(str(t["kind"]), ""))
	var values = r.get(group, {})
	if values is Dictionary and values.has(t["id"]):
		return float(values[t["id"]])
	if _local.has(k):
		return float(_local[k][0])
	return 0.0


func _turn(delta: float) -> void:
	var dir := (1.0 if fm._down([KEY_W, KEY_UP, KEY_D, KEY_RIGHT]) else 0.0) - (1.0 if fm._down([KEY_S, KEY_DOWN, KEY_A, KEY_LEFT]) else 0.0)
	var moving := dir != 0.0
	if moving:
		opening = clampf(opening + dir * 100.0 / float(turning["stroke"]) * delta, 0.0, 100.0)
		_local[_key_of(turning)] = [opening, _time + 4.0]
		_since_send += delta
		if _since_send >= SEND_EVERY:
			_send_opening()
	elif _was_moving:
		# the hands stopped: DWSIM gets where the valve stands
		_send_opening()
	_was_moving = moving


func _send_opening() -> void:
	_since_send = 0.0
	var value := snappedf(opening, 0.1)
	if absf(value - _last_sent) < 0.05:
		return
	_last_sent = value
	_local[_key_of(turning)] = [value, _time + 4.0]
	var m := {"type": "field.operate", "id": turning["id"], "kind": turning["kind"], "target": value}
	# the walk from the control-room door goes with the first turn of each valve after it
	if fm != null and fm.has_method("walk"):
		if _walk_of != fm.walk_started_ms:
			_walk_of = fm.walk_started_ms
			_walked.clear()
		var key := _key_of(turning)
		var w: Dictionary = fm.walk()
		if not w.is_empty() and not _walked.has(key):
			m.merge(w)
			_walked[key] = true
	sent.append(m)
	if main.link != null:
		main.link.send(m)


func _let_go() -> void:
	_send_opening()
	turning = {}
	_was_moving = false
	fm._play("idle")


func _wheel(t: Dictionary, here: Vector3) -> void:
	var o := opening if t == turning else _opening_of(t)
	var wheel: Node3D = t["wheel"]
	# turning to open goes anticlockwise, seen from above
	wheel.rotation.y = o / 100.0 * float(t["turns"]) * TAU
	var label: Label3D = t["label"]
	var p: Vector3 = t["pos"]
	label.visible = Vector2(p.x - here.x, p.z - here.z).length() < LABEL_RANGE
	if label.visible:
		label.text = "%s  %d %%" % [t["tag"], roundi(o)]


func _needle(t: Dictionary, delta: float) -> void:
	var r: Dictionary = main.field_readings if main.field_readings is Dictionary else {}
	var gauges = r.get("gauges", {})
	var lo: float = t["min"]
	var hi: float = t["max"]
	var value := lo
	if gauges is Dictionary and gauges.has(t["id"]):
		value = float(gauges[t["id"]])
	if main.twin3d != null and main.twin3d.checks_gauge(str(t["id"])):
		# the round of a digital twin reads the real gauge: the model's value would only be a guess
		if bool(t["digital"]):
			(t["number"] as Label3D).text = "?"
			return
		value = lo
	var span := hi - lo
	var shown: float = t["shown"]
	shown += (value - shown) * minf(1.0, delta * 3.0)
	t["shown"] = shown
	if bool(t["digital"]):
		(t["number"] as Label3D).text = String.num(value, 2)
		return
	# the process is never still: a slow wander and a quick tremble, a fraction of the scale
	var ph: float = t["phase"]
	var noise := span * (0.004 * sin(_time * 1.3 + ph) + 0.0025 * sin(_time * 7.7 + ph * 2.0) + 0.0015 * sin(_time * 19.0 + ph * 3.0))
	var f := clampf((shown + noise - lo) / span, -0.02, 1.02)
	(t["needle"] as Node3D).rotation.z = _angle(f)


func _show_prompt() -> void:
	if _prompt == null:
		return
	var text := ""
	if not turning.is_empty():
		text = tr("%s: %d %%   W / S turn it open or shut, E or Esc lets go") % [turning["tag"], roundi(opening)]
	elif not reading.is_empty():
		text = ""
	elif not near.is_empty():
		text = tr("E: read %s") % near["tag"] if str(near["kind"]) == "gauge" else tr("E: turn %s") % near["tag"]
	_prompt.text = text
	_prompt.visible = text != ""
	var size: Vector2 = get_viewport().get_visible_rect().size
	_prompt.reset_size()
	# at the bottom centre, above the bottom row of icons where they cross it
	var px := (size.x - _prompt.size.x) / 2.0
	_prompt.position = Vector2(px, minf(size.y - 110.0, main.floor_y(px, px + _prompt.size.x) - _prompt.size.y - 40.0))
	if _panel.visible:
		var qx := (size.x - _panel.size.x) / 2.0
		_panel.position = Vector2(qx, minf(size.y - 40.0, main.floor_y(qx, qx + _panel.size.x) - 28.0) - _panel.size.y)


# --- reading a dial -------------------------------------------------------------------------------
func _start_reading(t: Dictionary) -> void:
	reading = t
	_title.text = "%s (%s)" % [t["tag"], t["units"]] if str(t["units"]) != "" else str(t["tag"])
	if main.twin3d != null and main.twin3d.checks_gauge(str(t["id"])):
		_title.text = tr("%s: type what the gauge in the plant reads") % _title.text
	_edit.text = ""
	_show_log()
	_panel.visible = true
	_edit.grab_focus()
	fm._play("idle")


func _close_reading() -> void:
	reading = {}
	_panel.visible = false
	_edit.release_focus()


func _on_submit(text: String) -> void:
	if reading.is_empty():
		return
	var t := text.strip_edges().replace(",", ".")
	if not t.is_valid_float():
		_title.text = tr("%s: type a number") % reading["tag"]
		return
	var value := t.to_float()
	round_log.append({"time": Time.get_time_string_from_system().substr(0, 5), "tag": reading["tag"], "value": value, "units": reading["units"]})
	var m := {"type": "field.read", "gauge": reading["id"], "value": value}
	if main.twin3d != null:
		main.twin3d.field_read(str(reading["id"]), value)
	sent.append(m)
	if main.link != null:
		main.link.send(m)
	_close_reading()


## Esc in the box closes the dial (the box keeps the key from the window otherwise).
func _on_edit_input(event: InputEvent) -> void:
	if event is InputEventKey and (event as InputEventKey).pressed and (event as InputEventKey).keycode == KEY_ESCAPE:
		_close_reading()
		_edit.accept_event()


func _show_log() -> void:
	var lines := PackedStringArray()
	for i in range(maxi(0, round_log.size() - 6), round_log.size()):
		var e: Dictionary = round_log[i]
		lines.append("%s  %s  %s %s" % [e["time"], e["tag"], _scale_text(float(e["value"])), e["units"]])
	_log_label.text = "\n".join(lines) if not lines.is_empty() else "(nothing yet)"


## The camera over the operator's shoulder on the wheel being turned, or close in front of the dial
## being read; false when the hands and the eyes are free.
func inspect(cam: Camera3D) -> bool:
	if not turning.is_empty():
		var w: Vector3 = turning["pos"]
		var here: Vector3 = fm.position_now()
		var away := Vector3(here.x - w.x, 0.0, here.z - w.z)
		if away.length() < 0.1:
			away = Vector3(0, 0, 1)
		away = away.normalized()
		# from the side, so that the operator and the wheel both show
		cam.global_position = w + away.cross(Vector3.UP) * 1.8 + away * 0.7 + Vector3(0, 0.8, 0)
		cam.look_at(w, Vector3.UP)
		return true
	if reading.is_empty():
		return false
	var p: Vector3 = reading["pos"]
	cam.global_position = p + Vector3(0, 0.0, 0.32)
	cam.look_at(p, Vector3.UP)
	return true
