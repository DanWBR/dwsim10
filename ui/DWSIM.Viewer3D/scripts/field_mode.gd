## The field operator: a person the trainee walks through the plant, seen from behind by a
## camera in perspective. WASD or the arrows walk, Shift runs, the right mouse button turns the
## view, the wheel brings it nearer or farther, and Esc leaves. While the mode is on, those keys
## do not reach the window's own shortcuts. The equipment, the model's items and the objects of the
## site at ground level stand in the way (boxes); the pipes over the rack do not. A field station
## starts in this mode; the window of DWSIM's computer enters it with F2.
extends Node3D

const _FieldOps = preload("res://scripts/field_ops.gd")
const _FieldRadio = preload("res://scripts/field_radio.gd")
const _FieldPpe = preload("res://scripts/field_ppe.gd")
## A bump into the same equipment tells DWSIM again after this long, s.
const TOUCH_AGAIN := 10.0

const WALK := 1.4
const RUN := 3.6
const TURN := 0.005
const RADIUS := 0.3
const HEIGHT := 1.75
## Higher than this above the ground, a box is overhead (a pipe on the rack) and does not stop anyone.
const OVERHEAD := 2.1
const MOVE_KEYS := [KEY_W, KEY_A, KEY_S, KEY_D, KEY_UP, KEY_DOWN, KEY_LEFT, KEY_RIGHT, KEY_SHIFT]

## The collision layer of the walls and fences (the equipment, the pipes and the bodies are on layer 1).
const WALL_LAYER := 2

var main: Node
## The valves and dials the operator turns and reads (field_ops.gd).
var ops: Node3D
## The radio to the board (field_radio.gd).
var radio: Node
## The protective equipment, the PPE areas and the warnings (field_ppe.gd).
var ppe: Node3D
## The bumps into equipment the window told DWSIM about (for the self-test).
var touches: Array = []
var _touched := {}
var _door := Vector3.INF
## The walk from the control-room door: when it started (ms, -1 before the first one) and how far it went (m).
## It starts again each time the operator comes back to the door.
var walk_started_ms := -1
var walk_meters := 0.0
var _walk_prev := Vector3.INF
var _clock := 0.0
## How many times the window told DWSIM where the operator stands (for the self-test).
var positions_sent := 0
var _last_sent_at := Vector3.INF
var _position_clock := 0.0
var active := false
var body: CharacterBody3D
var person: Node3D
var cam: Camera3D
## The camera's turn about the vertical (rad), its tilt, and its distance from the head (m).
var yaw := 0.0
var pitch := -0.32
var distance := 4.5
## The obstacles the last build made, by item id (for the self-test).
var obstacles := {}
## The segments of fences, walls and hedges the last build made.
var walls := 0
var _segments: Array = []
var _held := {}
var _looking := false
var _colliders: Node3D
var _hint: Label
var _anim := ""
var _check := 0.0
var _built_for := ""


func _init(owner_main: Node) -> void:
	main = owner_main


func _ready() -> void:
	cam = Camera3D.new()
	cam.fov = 60.0
	cam.near = 0.05
	cam.far = 4000.0
	add_child(cam)
	_colliders = Node3D.new()
	_colliders.name = "field_colliders"
	add_child(_colliders)
	ops = _FieldOps.new(main, self)
	ops.name = "field_ops"
	add_child(ops)
	radio = _FieldRadio.new(main)
	radio.name = "field_radio"
	add_child(radio)
	ppe = _FieldPpe.new(main, self)
	ppe.name = "field_ppe"
	add_child(ppe)


func build_hint(parent: Node) -> void:
	_hint = Label.new()
	_hint.text = "W A S D walk, Shift runs, E: valve or dial, T: radio, P: PPE at the door, right mouse looks, wheel zooms, Esc leaves"
	_hint.add_theme_font_size_override("font_size", 13)
	_hint.add_theme_color_override("font_color", Color(1, 1, 1))
	_hint.add_theme_color_override("font_outline_color", Color(0, 0, 0, 0.8))
	_hint.add_theme_constant_override("outline_size", 4)
	main.as_hint(_hint)
	_hint.visible = false
	parent.add_child(_hint)
	ops.build_ui(parent)
	radio.build_ui(parent)
	ppe.build_ui(parent)


func enter() -> void:
	if active:
		return
	active = true
	build_colliders()
	ops.rebuild()
	ppe.rebuild()
	if body == null:
		_make_body()
		_place_at_door()
		# the first time out: the protective equipment at the door
		ppe.open_kit()
	cam.make_current()
	_follow()
	if _hint != null:
		_hint.visible = true


func leave() -> void:
	if not active:
		return
	ops.leave()
	radio.close()
	if ppe.is_open():
		ppe.go()
	active = false
	_held.clear()
	_looking = false
	main.rig.camera.make_current()
	if _hint != null:
		_hint.visible = false
	_play("idle")


func _make_body() -> void:
	body = CharacterBody3D.new()
	body.name = "field_operator"
	body.motion_mode = CharacterBody3D.MOTION_MODE_FLOATING
	body.collision_mask = 1 | WALL_LAYER
	var shape := CollisionShape3D.new()
	var cap := CapsuleShape3D.new()
	cap.radius = RADIUS
	cap.height = HEIGHT
	shape.shape = cap
	shape.position.y = HEIGHT / 2.0
	body.add_child(shape)
	add_child(body)
	_make_person()


## The person in the body, in the style of the window (a capsule when the model is missing).
func _make_person() -> void:
	person = PlantPeople.make("character-worker", RandomNumberGenerator.new(), "operator")
	if person != null:
		body.add_child(person)
		PlantPeople.dress(person, "operator")
	else:
		var mi := MeshInstance3D.new()
		var cm := CapsuleMesh.new()
		cm.radius = RADIUS
		cm.height = HEIGHT
		mi.mesh = cm
		mi.position.y = HEIGHT / 2.0
		body.add_child(mi)
	_anim = ""
	_play("idle")


## The style of the window changed: the field operator is made again in the new one, facing the
## same way.
func restyle() -> void:
	if body == null:
		return
	var face := person.rotation.y if person != null else 0.0
	var shown := person.visible if person != null else true
	for c in body.get_children():
		if not (c is CollisionShape3D):
			c.queue_free()
	person = null
	_make_person()
	if person != null:
		person.rotation.y = face
		person.visible = shown


## Puts the operator at a place of the plant, on the ground there: where a scanner stood, to see
## the plant as the scan saw it. Enters the field when the operator is not in it.
func stand_at(at: Vector3) -> void:
	if not active:
		enter()
	if body == null:
		return
	at.y = SiteObjects.ground_at(at.x, at.z)
	body.global_position = at
	_start_walk(at)
	_follow()


## Out of the door of a control room, or in front of the plant when there is none.
func _place_at_door() -> void:
	var b: AABB = main._bounds()
	var at := Vector3(b.get_center().x, 0.0, b.end.z + 6.0)
	var out := Vector3(0, 0, -1)
	var doors: Array = main.props.doors if main.props != null else []
	if not doors.is_empty():
		out = (doors[0][1] as Vector3).normalized()
		at = (doors[0][0] as Vector3) + out * 1.5
	_door = at
	at = _inside_fence(at, b.get_center())
	at.y = SiteObjects.ground_at(at.x, at.z)
	body.global_position = at
	_start_walk(at)
	# a door that opens away from the plant: the operator turns along the front of the building
	var face := out
	var to_plant := b.get_center() - at
	to_plant.y = 0.0
	if out.dot(to_plant) < 0.0:
		face = Vector3(out.z, 0.0, -out.x)
		if face.dot(to_plant) < 0.0:
			face = -face
	yaw = atan2(-face.x, -face.z)
	if person != null:
		person.rotation.y = atan2(face.x, face.z)


## When a fence stands between a place and the plant, the place just inside the fence on the way.
func _inside_fence(at: Vector3, plant: Vector3) -> Vector3:
	var from := Vector2(at.x, at.z)
	var to := Vector2(plant.x, plant.z)
	var nearest := INF
	for seg in _segments:
		var hit = Geometry2D.segment_intersects_segment(from, to, seg[0], seg[1])
		if hit != null:
			nearest = minf(nearest, from.distance_to(hit))
	if nearest == INF:
		return at
	var p := from + (to - from).normalized() * (nearest + 1.5)
	return Vector3(p.x, at.y, p.y)


## A box for each thing at ground level that a person cannot walk through.
## The colliders of the plant for the people walking it, kept in step with the scene (the people of
## the rounds and of the maintenance jobs collide with them while the field mode is off as well).
func ensure_colliders() -> void:
	if _colliders != null and _built_for != _signature():
		build_colliders()


func build_colliders() -> void:
	for c in _colliders.get_children():
		c.free()
	obstacles.clear()
	walls = 0
	_segments.clear()
	for id in main.entries.keys():
		var e: Dictionary = main.entries[id]
		if e.get("kind", "") != "item":
			continue
		var data: Dictionary = e.get("data", {})
		var node: Node3D = e.get("node")
		if node == null or not is_instance_valid(node) or not node.is_visible_in_tree():
			continue
		if bool(data.get("inst", false)) or bool(data.get("badge", false)):
			continue
		var kind := str(data.get("site", ""))
		if data.has("site") and str(data.get("shape", SiteObjects.shape_of(kind))) == "line":
			_wall(node, data, kind)
			continue
		if data.has("site") and str(data.get("shape", "point")) != "point":
			continue
		if kind == "gate":
			# a gate stands open for the people of the plant
			continue
		var box := _bounds(node)
		if box.size == Vector3.ZERO:
			continue
		var ground := SiteObjects.ground_at(box.get_center().x, box.get_center().z)
		if box.position.y > ground + OVERHEAD:
			continue
		if str(data.get("cat", "")) == "Nature":
			# a tree stops someone at its trunk
			var c := box.get_center()
			box = AABB(Vector3(c.x - 0.3, box.position.y, c.z - 0.3), Vector3(0.6, box.size.y, 0.6))
		if box.size.x < 0.15 and box.size.z < 0.15:
			continue
		_box_collider(box, id)
		obstacles[id] = box
	_pipes()
	_model_solids()
	_built_for = _signature()


## The pipes of the lines that run lower than a person walks under: a box round each piece (a straight
## run, an elbow, a flange), since the lines turn at right angles and their boxes hug them.
func _pipes() -> void:
	for id in main.entries.keys():
		var e: Dictionary = main.entries[id]
		if e.get("kind", "") != "line":
			continue
		var node: Node3D = e.get("node")
		if node == null or not is_instance_valid(node) or not node.is_visible_in_tree():
			continue
		var n := 0
		for m in node.find_children("*", "MeshInstance3D", true, false):
			var mi := m as MeshInstance3D
			if not mi.is_visible_in_tree() or mi.mesh == null:
				continue
			var box: AABB = mi.global_transform * mi.get_aabb()
			if maxf(box.size.x, maxf(box.size.y, box.size.z)) < 0.3:
				continue
			var ground := SiteObjects.ground_at(box.get_center().x, box.get_center().z)
			if box.position.y > ground + OVERHEAD:
				continue
			_box_collider(box, str(id))
			obstacles["line:%s:%d" % [id, n]] = box
			n += 1


func _box_collider(box: AABB, id := "") -> void:
	var sb := StaticBody3D.new()
	var cs := CollisionShape3D.new()
	var shape := BoxShape3D.new()
	shape.size = Vector3(maxf(box.size.x, 0.1), maxf(box.size.y, 2.0), maxf(box.size.z, 0.1))
	cs.shape = shape
	sb.add_child(cs)
	_colliders.add_child(sb)
	sb.global_position = Vector3(box.get_center().x, box.position.y + shape.size.y / 2.0, box.get_center().z)
	if id != "":
		sb.set_meta("item", id)


## The equipment of the plant model that no item of the scene stands for (DWSIM sends its boxes,
## mm, Z up), while the model shows.
func _model_solids() -> void:
	var pm = main.plant_model
	if pm == null or not pm.has_model() or not pm.show_model:
		return
	var solids = pm.info.get("solids", [])
	if not (solids is Array):
		return
	var n := 0
	for s in solids:
		if not (s is Array) or s.size() != 6:
			continue
		var a: Vector3 = SceneBuilder.vec([s[0], s[1], s[2]])
		var b: Vector3 = SceneBuilder.vec([s[3], s[4], s[5]])
		var box := AABB(a, Vector3.ZERO).expand(b)
		var ground := SiteObjects.ground_at(box.get_center().x, box.get_center().z)
		if box.position.y > ground + OVERHEAD or (box.size.x < 0.15 and box.size.z < 0.15):
			continue
		_box_collider(box)
		obstacles["model:%d" % n] = box
		n += 1


## A fence, a wall or a hedge stops someone along each of its segments; a road or a path does not.
func _wall(node: Node3D, data: Dictionary, kind: String) -> void:
	var e := SiteObjects.entry(kind)
	var h := float(e.get("h", 0.0))
	if h < 1.0:
		return
	var thick := maxf(float(e.get("w", 0.1)), 0.2)
	var pts := SiteObjects.local_points(data)
	for i in range(1, pts.size()):
		var a: Vector3 = node.global_transform * pts[i - 1]
		var b: Vector3 = node.global_transform * pts[i]
		var along := Vector2(b.x - a.x, b.z - a.z)
		if along.length() < 0.05:
			continue
		var sb := StaticBody3D.new()
		var cs := CollisionShape3D.new()
		var shape := BoxShape3D.new()
		shape.size = Vector3(along.length(), h, thick)
		cs.shape = shape
		sb.add_child(cs)
		_colliders.add_child(sb)
		var mid := (a + b) / 2.0
		mid.y = SiteObjects.ground_at(mid.x, mid.z) + h / 2.0
		sb.global_position = mid
		sb.rotation.y = -atan2(along.y, along.x)
		sb.set_meta("wall", true)
		# the walls and fences on a layer of their own: the field operator meets them, the people of
		# the rounds go through the gates the path takes (PlantCrew.walk_to collides on layer 1 only)
		sb.collision_layer = WALL_LAYER
		walls += 1
		_segments.append([Vector2(a.x, a.z), Vector2(b.x, b.z)])


## The box of a node's visible meshes in the world.
static func _bounds(node: Node3D) -> AABB:
	var box := AABB()
	var first := true
	for m in node.find_children("*", "MeshInstance3D", true, false):
		var mi := m as MeshInstance3D
		if not mi.is_visible_in_tree() or mi.mesh == null:
			continue
		var b: AABB = mi.global_transform * mi.get_aabb()
		box = b if first else box.merge(b)
		first = false
	return box


func _signature() -> String:
	var pm = main.plant_model
	var model := "" if pm == null else "%s:%s:%s:%s" % [pm.glb, pm.has_model(), pm.show_model, pm.show_equipment]
	return "%d:%d:%s" % [main.entries.size(), main.scenes_loaded, model]


## The window's input while the mode is on: walking, looking and leaving.
func handle(event: InputEvent) -> bool:
	if not active:
		return false
	if event is InputEventKey:
		var k := event as InputEventKey
		if k.keycode == KEY_ESCAPE and k.pressed:
			if ppe.is_open():
				ppe.go()
			elif ops.busy():
				ops.cancel()
			else:
				leave()
			return true
		if k.keycode == KEY_E:
			if k.pressed and not k.echo:
				ops.use()
			return true
		if k.keycode == KEY_P:
			if k.pressed and not k.echo and not ops.busy() and not radio.is_open() and not ppe.is_open():
				ppe.change_at_door(position_now(), _door)
			return true
		if k.keycode == KEY_T:
			if k.pressed and not k.echo and not ops.busy() and not radio.is_open():
				radio.open()
			return true
		if k.keycode in MOVE_KEYS:
			_held[k.keycode] = k.pressed
			return true
		# the keys the mode keeps for itself
		return k.keycode == KEY_Q
	if event is InputEventMouseButton:
		var mb := event as InputEventMouseButton
		match mb.button_index:
			MOUSE_BUTTON_RIGHT:
				_looking = mb.pressed
			MOUSE_BUTTON_WHEEL_UP:
				distance = maxf(1.5, distance * 0.9)
			MOUSE_BUTTON_WHEEL_DOWN:
				distance = minf(15.0, distance / 0.9)
		return true
	if event is InputEventMouseMotion and _looking:
		var mm := event as InputEventMouseMotion
		yaw -= mm.relative.x * TURN
		pitch = clampf(pitch - mm.relative.y * TURN, -1.2, 0.35)
		return true
	return false


func _down(keys: Array) -> bool:
	for k in keys:
		if bool(_held.get(k, false)):
			return true
	return false


func _physics_process(delta: float) -> void:
	if not active or body == null:
		return
	_check -= delta
	if _check <= 0.0:
		_check = 2.0
		if _signature() != _built_for:
			build_colliders()
	var forward := Vector3(-sin(yaw), 0.0, -cos(yaw))
	var right := Vector3(cos(yaw), 0.0, -sin(yaw))
	var f := (1.0 if _down([KEY_W, KEY_UP]) else 0.0) - (1.0 if _down([KEY_S, KEY_DOWN]) else 0.0)
	var s := (1.0 if _down([KEY_D, KEY_RIGHT]) else 0.0) - (1.0 if _down([KEY_A, KEY_LEFT]) else 0.0)
	var move := forward * f + right * s
	if ops.busy() or radio.is_open() or ppe.is_open() or main.assistant_chat != null and main.assistant_chat.typing():
		# the hands are on a valve, the eyes on a dial, the radio or the chat: the feet stay
		move = Vector3.ZERO
	var running := _down([KEY_SHIFT])
	if move.length() > 0.01:
		move = move.normalized() * (RUN if running else WALK)
		if person != null:
			person.rotation.y = atan2(move.x, move.z)
		_play("walk", 1.9 if running else 1.0)
	elif not ops.busy():
		_play("idle")
	body.velocity = move
	body.move_and_slide()
	_report_touches(delta)
	var p := body.global_position
	p.y = SiteObjects.ground_at(p.x, p.z)
	body.global_position = p
	_count_walk(p)
	_follow()
	_tell_position(delta)


func _start_walk(at: Vector3) -> void:
	walk_started_ms = Time.get_ticks_msec()
	walk_meters = 0.0
	_walk_prev = at


## The distance walked since the door; back at the door the clock starts again.
func _count_walk(p: Vector3) -> void:
	if walk_started_ms < 0:
		return
	if _door != Vector3.INF and Vector2(p.x - _door.x, p.z - _door.z).length() < 2.0:
		_start_walk(p)
		return
	if _walk_prev != Vector3.INF:
		walk_meters += Vector2(p.x - _walk_prev.x, p.z - _walk_prev.z).length()
	_walk_prev = p


## The walk so far, for DWSIM: {walk_s, walk_m}, or {} before the operator left a door.
func walk() -> Dictionary:
	if walk_started_ms < 0:
		return {}
	return {"walk_s": snappedf((Time.get_ticks_msec() - walk_started_ms) / 1000.0, 0.1), "walk_m": snappedf(walk_meters, 0.1)}


## A bump into a piece of equipment goes to DWSIM, which answers when its surface is hot.
func _report_touches(delta: float) -> void:
	_clock += delta
	for i in body.get_slide_collision_count():
		var other = body.get_slide_collision(i).get_collider()
		if other == null or not (other is Node) or not (other as Node).has_meta("item"):
			continue
		var id := str((other as Node).get_meta("item"))
		if id.begins_with("site:") or id.begins_with("model:") or _clock < float(_touched.get(id, -1.0)):
			continue
		_touched[id] = _clock + TOUCH_AGAIN
		touches.append(id)
		if main.link != null:
			main.link.send({"type": "field.touch", "id": id})


## Tells DWSIM where the operator stands, once a second when the operator has moved half a metre
## (mm, DWSIM's frame: x east, y north, z up).
func _tell_position(delta: float) -> void:
	_position_clock -= delta
	if _position_clock > 0.0:
		return
	_position_clock = 1.0
	var p := body.global_position
	if _last_sent_at != Vector3.INF and p.distance_to(_last_sent_at) < 0.5:
		return
	_last_sent_at = p
	positions_sent += 1
	if main.link != null:
		main.link.send({"type": "field.position", "x": roundf(p.x * 1000.0), "y": roundf(-p.z * 1000.0), "z": roundf(p.y * 1000.0)})


func _process(_delta: float) -> void:
	if _hint != null and _hint.visible:
		# at the top centre, right of the title panel; it wraps to the room there when it is short
		var size: Vector2 = get_viewport().get_visible_rect().size
		var tp: Control = main.title_panel
		var left: float = tp.position.x + tp.size.x * tp.scale.x + 12.0 if tp.visible else 12.0
		var room := maxf(size.x - 12.0 - left, 160.0)
		var font := _hint.get_theme_font("font")
		var st := _hint.get_theme_stylebox("normal")
		var natural := font.get_string_size(_hint.text, HORIZONTAL_ALIGNMENT_LEFT, -1, _hint.get_theme_font_size("font_size")).x 			+ (st.get_minimum_size().x if st != null else 0.0) + 2.0
		var w := minf(natural, room)
		_hint.autowrap_mode = TextServer.AUTOWRAP_OFF if natural <= room else TextServer.AUTOWRAP_WORD_SMART
		_hint.custom_minimum_size.x = w
		_hint.size = Vector2(w, 0.0)
		_hint.position = Vector2(roundf(maxf(left, (size.x - w) / 2.0)), 18.0)


## The camera behind the operator's head, turned and tilted, at its distance.
func _follow() -> void:
	if body == null:
		return
	if ops != null and ops.inspect(cam):
		if person != null:
			# in front of a dial the operator would stand in the way of the camera
			person.visible = ops.reading.is_empty()
		return
	var head := body.global_position + Vector3(0, 1.6, 0)
	var back := Vector3(sin(yaw), 0.0, cos(yaw)) * cos(pitch) + Vector3(0, -sin(pitch), 0)
	# a wall or a tank behind the operator brings the camera in, in front of it
	var reach := distance
	var space := body.get_world_3d().direct_space_state
	if space != null:
		var q := PhysicsRayQueryParameters3D.create(head, head + back * (distance + 0.3))
		q.exclude = [body.get_rid()]
		var hit := space.intersect_ray(q)
		if not hit.is_empty():
			reach = clampf(head.distance_to(hit["position"]) - 0.3, 0.5, distance)
	cam.global_position = head + back * reach
	if person != null:
		# so close, the camera would look at the inside of the helmet
		person.visible = reach > 1.0
	cam.look_at(head + Vector3(-sin(yaw), 0.0, -cos(yaw)) * 2.0 * cos(pitch) + Vector3(0, -0.2, 0), Vector3.UP)


func _play(anim: String, speed := 1.0) -> void:
	if person == null or _anim == anim + str(speed):
		return
	_anim = anim + str(speed)
	PlantPeople.play(person, anim, speed)


## Where the operator stands (world).
func position_now() -> Vector3:
	return body.global_position if body != null else Vector3.ZERO
