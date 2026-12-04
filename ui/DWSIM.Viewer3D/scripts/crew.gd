## The rounds: every so often an operator or an engineer comes out of a control room in protective
## equipment, walks through the plant round the equipment, stops at two to four units, looks them over and
## writes a note on a clipboard (the values the window has for the unit, or the alarm or the error
## it is in), and goes back in. Units in alarm are visited first. The notes appear over the head of
## whoever writes them and in the Rounds panel (K). At most four people are out at a time.
class_name PlantCrew
extends Node3D

const OPERATORS := ["character-worker"]
const ENGINEERS := ["character-male-a", "character-female-a", "character-male-b", "character-female-b", "character-male-c", "character-female-c"]
const MAX_OUT := 4
const SPEED := 1.3
const LOG_LINES := 7
## A person's half width and the height of a head (m): what stands lower than that is in the way.
const BODY := 0.35
const HEAD := 2.0
## Where the clipboard sits from the fist of a realistic character (the grip points along +z), in metres.
const CLIP_GRIP := Vector3(0.0, 0.0, 0.12)
const CLIP_TILT := Vector3(-90.0, 0.0, 0.0)

var main: Node3D
var panel: PanelContainer
var _lines: VBoxContainer
var _people: Array = []
var _next := 3.0
var _rng := RandomNumberGenerator.new()
var _count := {"Operator": 0, "Engineer": 0}
var _log: Array = []


func _init(owner_main: Node3D) -> void:
	main = owner_main
	_rng.seed = 7


func build_panel(style: StyleBox) -> PanelContainer:
	panel = PanelContainer.new()
	panel.add_theme_stylebox_override("panel", style)
	panel.name = "rounds_panel"
	var vb := VBoxContainer.new()
	panel.add_child(vb)
	var title := Label.new()
	title.text = "Rounds and maintenance"
	title.add_theme_color_override("font_color", Color(0.11, 0.15, 0.2))
	vb.add_child(title)
	_lines = VBoxContainer.new()
	vb.add_child(_lines)
	panel.visible = false
	return panel


## Everyone goes back in: the scene changed and the paths with it.
func clear() -> void:
	for p in _people:
		if is_instance_valid(p["node"]):
			p["node"].queue_free()
	_people.clear()
	_next = 3.0


# --- the path round the plant ----------------------------------------------------------------

## The units the rounds visit: equipment with a body, not badges, instruments or buildings.
func _units() -> Array:
	var ids := []
	for id in main.entries.keys():
		var e: Dictionary = main.entries[id]
		var d: Dictionary = e["data"]
		if e["kind"] == "item" and not bool(d.get("badge", false)) and not bool(d.get("inst", false)) and not d.has("site"):
			ids.append(id)
	return ids


## The rectangle the path follows: the equipment grown by 2.5 m (Godot frame, x and z).
func _ring() -> Rect2:
	var box := AABB()
	var first := true
	for id in _units():
		var b: AABB = main._node_bounds(main.entries[id]["node"])
		box = b if first else box.merge(b)
		first = false
	return Rect2(box.position.x - 2.5, box.position.z - 2.5, box.size.x + 5.0, box.size.z + 5.0)


static func _corners(r: Rect2) -> Array:
	return [Vector2(r.position.x, r.position.y), Vector2(r.end.x, r.position.y), Vector2(r.end.x, r.end.y), Vector2(r.position.x, r.end.y)]


## The distance along the path (from the first corner, clockwise in x, z) of the point nearest to p.
static func _along(r: Rect2, p: Vector2) -> float:
	var c := _corners(r)
	var best := INF
	var best_s := 0.0
	var s0 := 0.0
	for k in 4:
		var a: Vector2 = c[k]
		var b: Vector2 = c[(k + 1) % 4]
		var q := Geometry2D.get_closest_point_to_segment(p, a, b)
		var d := q.distance_to(p)
		if d < best:
			best = d
			best_s = s0 + a.distance_to(q)
		s0 += a.distance_to(b)
	return best_s


static func _point(r: Rect2, s: float) -> Vector2:
	var c := _corners(r)
	var per := 2.0 * (r.size.x + r.size.y)
	s = fposmod(s, per)
	for k in 4:
		var a: Vector2 = c[k]
		var b: Vector2 = c[(k + 1) % 4]
		var l := a.distance_to(b)
		if s <= l:
			return a.lerp(b, s / maxf(l, 0.001))
		s -= l
	return c[0]


## The points to walk from one place on the path to another, the shorter way round.
static func _walk_along(r: Rect2, s0: float, s1: float) -> Array:
	var per := 2.0 * (r.size.x + r.size.y)
	var fwd := fposmod(s1 - s0, per)
	var dir := 1.0 if fwd <= per / 2.0 else -1.0
	var span := fwd if dir > 0.0 else per - fwd
	var pts := []
	var c := _corners(r)
	# the corners passed on the way
	var corner_s := [0.0, r.size.x, r.size.x + r.size.y, 2.0 * r.size.x + r.size.y]
	var stops := []
	for k in 4:
		var d := fposmod((corner_s[k] - s0) * dir, per)
		if d > 0.01 and d < span:
			stops.append([d, c[k]])
	stops.sort_custom(func(a, b): return a[0] < b[0])
	for st in stops:
		pts.append(st[1])
	pts.append(_point(r, s1))
	return pts


# --- people ----------------------------------------------------------------------------------

func _spawn() -> void:
	var doors: Array = main.props.doors if main.props != null else []
	var units := _units()
	if doors.is_empty() or units.is_empty():
		return
	var engineer := _rng.randf() < 0.45
	var role := "Engineer" if engineer else "Operator"
	_count[role] += 1
	var model: String = (ENGINEERS[_rng.randi() % ENGINEERS.size()] if engineer else OPERATORS[0])
	var n := PlantPeople.make(model, _rng, "engineer" if engineer else "operator")
	if n == null:
		return
	var door: Array = doors[_rng.randi() % doors.size()]
	var at: Vector3 = door[0]
	var out: Vector3 = door[1]
	var y: float = main._bounds().position.y
	at.y = y
	add_child(n)
	PlantPeople.dress(n, "engineer" if engineer else "operator")
	var k: float = n.get_meta("k")
	n.position = at
	var cm := BoxMesh.new()
	cm.size = Vector3(0.24, 0.32, 0.02)
	var cmat := StandardMaterial3D.new()
	cmat.albedo_color = Color(0.62, 0.48, 0.3)
	var clip: Node3D
	if PlantPeople.is_real(n):
		# a realistic character holds up the clipboard in the left hand, by its lower edge
		clip = Node3D.new()
		var board := MeshInstance3D.new()
		board.mesh = cm
		board.material_override = cmat
		board.position = CLIP_GRIP
		board.rotation_degrees = CLIP_TILT
		clip.add_child(board)
		PlantPeople.hold(n, clip, true)
	else:
		var flat := MeshInstance3D.new()
		flat.mesh = cm
		flat.material_override = cmat
		flat.scale = Vector3.ONE / k
		flat.position = Vector3(0.1, 1.12, 0.3) / k
		flat.rotation.x = deg_to_rad(-35.0)
		n.add_child(flat)
		clip = flat
	clip.visible = false
	var bubble := Label3D.new()
	bubble.billboard = BaseMaterial3D.BILLBOARD_ENABLED
	bubble.fixed_size = true
	bubble.pixel_size = 0.0009
	bubble.font_size = 32
	bubble.outline_size = 6
	bubble.outline_render_priority = 10
	bubble.modulate = Color(0.08, 0.2, 0.4)
	bubble.outline_modulate = Color(1, 1, 1, 0.92)
	bubble.no_depth_test = true
	bubble.render_priority = 11
	bubble.visible = false
	# what a person says claims its place on the screen before the labels
	bubble.set_meta("declutter_rank", 0)
	bubble.add_to_group("screen_label")
	add_child(bubble)

	# the units of this round: alarms first, then two or three others
	var picks := []
	for id in main.alarms.keys():
		if units.has(id) and picks.size() < 2:
			picks.append(id)
	var rest := units.filter(func(u): return not picks.has(u))
	var want := _rng.randi_range(2, 4)
	while picks.size() < want and not rest.is_empty():
		picks.append(rest.pop_at(_rng.randi() % rest.size()))

	var r := _ring()
	var blocks := _blocks(y)
	var units_only := _blocks(y, false)
	var equipment := _blocks(y, false, false)
	var steps := []
	var outside := at + out.normalized() * 2.0
	steps.append({"walk": outside})
	# with their protective equipment on, the people of the rounds go through the area itself, from
	# the door to each unit and from one unit to the next, round the equipment in between
	var here := Vector2(outside.x, outside.z)
	for id in picks:
		var b: AABB = (main._node_bounds(main.entries[id]["node"]) as AABB).grow(1.0)
		var stand := _stand(main._node_bounds(main.entries[id]["node"]), here, y, blocks)
		var spot := Vector2(stand.x, stand.z)
		for q in route(here, spot, units_only, r, blocks, equipment):
			steps.append({"walk": Vector3(q.x, y, q.y)})
		steps.append({"look": id, "face": b.get_center(), "dur": _rng.randf_range(5.0, 8.0), "at": spot})
		here = spot
	for q in route(here, Vector2(outside.x, outside.z), units_only, r, blocks, equipment):
		steps.append({"walk": Vector3(q.x, y, q.y)})
	steps.append({"walk": at})
	steps.append({"enter": true})
	_people.append({"node": n, "clip": clip, "bubble": bubble, "steps": steps, "i": 0, "t": 0.0,
		"name": (tr("Engineer %d") if role == "Engineer" else tr("Operator %d")) % _count[role], "anim": ""})


## The ground plans of what a person cannot stand in: the items of the scene and the pieces of the
## lines that come lower than a head, on the ground at height y. With lines false, the items alone;
## with site false, the equipment without the objects of the site.
func _blocks(y: float, lines := true, site := true) -> Array:
	var out := []
	for id in main.entries.keys():
		var e: Dictionary = main.entries[id]
		var node: Node3D = e.get("node")
		if node == null or not is_instance_valid(node) or not node.is_visible_in_tree():
			continue
		var d: Dictionary = e.get("data", {})
		if e.get("kind", "") == "item":
			if bool(d.get("badge", false)):
				continue
			var box: AABB = main._node_bounds(node)
			if d.has("site") and not site:
				continue
			if d.has("site"):
				# the objects of the site that stand at a point (a parked loader, drums, a building),
				# as the field operator meets them; the fences and walls are left to the gates
				var kind := str(d.get("site", ""))
				if str(d.get("shape", SiteObjects.shape_of(kind))) != "point" or kind == "gate":
					continue
				if str(d.get("cat", "")) == "Nature":
					# a tree stops someone at its trunk
					var c := box.get_center()
					box = AABB(Vector3(c.x - 0.3, box.position.y, c.z - 0.3), Vector3(0.6, box.size.y, 0.6))
			if box.size != Vector3.ZERO and box.position.y < y + HEAD and (box.size.x > 0.15 or box.size.z > 0.15):
				out.append(Rect2(box.position.x, box.position.z, box.size.x, box.size.z))
		elif lines and e.get("kind", "") == "line":
			for m in node.find_children("*", "MeshInstance3D", true, false):
				var mi := m as MeshInstance3D
				if mi.mesh == null or not mi.is_visible_in_tree():
					continue
				var pb: AABB = mi.global_transform * mi.get_aabb()
				if pb.position.y < y + HEAD:
					out.append(Rect2(pb.position.x, pb.position.z, pb.size.x, pb.size.z))
	return out


## Where a round stands to look a unit over: the point nearest to the path, a metre or more out
## from the unit's footprint, where a person does not stand in another unit or under a low pipe;
## a metre out on the side of the path if there is not such a point within a few metres.
func _stand(b: AABB, gate: Vector2, y: float, blocks: Array) -> Vector3:
	var foot := Rect2(b.position.x, b.position.z, b.size.x, b.size.z)
	# a spot no one else stands on first; then any clear one, even one a colleague stands on
	for taken in [_taken(), []]:
		for out in [1.0, 1.5, 2.2, 3.0, 4.0, 6.0, 8.0]:
			var ring := foot.grow(out)
			var best := Vector2.INF
			for q in _around(ring, 0.4):
				if not _clear(q, blocks) or taken.any(func(t): return (t as Vector2).distance_to(q) < 1.0):
					continue
				if best == Vector2.INF or q.distance_to(gate) < best.distance_to(gate):
					best = q
			if best != Vector2.INF:
				return Vector3(best.x, y, best.y)
	var g := foot.grow(1.0)
	return Vector3(clampf(gate.x, g.position.x, g.end.x), y, clampf(gate.y, g.position.y, g.end.y))


## The way on the ground from one point to another: a search on a grid of half a metre over the
## plant that never goes through the equipment (hard) and goes under or over a low pipe (soft) only
## when the way round is much longer, with the corners cut wherever a straight line is clear. The
## points come after the start, the last one is the end. A straight line when the equipment closes
## every way.
static func route(from: Vector2, to: Vector2, hard: Array, area: Rect2, soft: Array = [], fallback = null) -> Array:
	const CELL := 0.5
	var box := area.grow(1.0).expand(from).expand(to).grow(1.0)
	var g := AStarGrid2D.new()
	g.region = Rect2i(0, 0, int(ceil(box.size.x / CELL)) + 1, int(ceil(box.size.y / CELL)) + 1)
	g.cell_size = Vector2.ONE
	g.diagonal_mode = AStarGrid2D.DIAGONAL_MODE_ONLY_IF_NO_OBSTACLES
	g.update()
	var top := g.region.size - Vector2i.ONE
	var cells_of := func(blk: Rect2) -> Rect2i:
		var rb := blk.grow(BODY)
		var c0 := Vector2i(floori((rb.position.x - box.position.x) / CELL), floori((rb.position.y - box.position.y) / CELL)).clamp(Vector2i.ZERO, top)
		var c1 := Vector2i(ceili((rb.end.x - box.position.x) / CELL), ceili((rb.end.y - box.position.y) / CELL)).clamp(Vector2i.ZERO, top)
		return Rect2i(c0, c1 - c0 + Vector2i.ONE)
	for blk in soft:
		var cr: Rect2i = cells_of.call(blk)
		for cx in range(cr.position.x, cr.end.x):
			for cy in range(cr.position.y, cr.end.y):
				g.set_point_weight_scale(Vector2i(cx, cy), 8.0)
	for blk in hard:
		g.fill_solid_region(cells_of.call(blk), true)
	var a := Vector2i(roundi((from.x - box.position.x) / CELL), roundi((from.y - box.position.y) / CELL)).clamp(Vector2i.ZERO, top)
	var e := Vector2i(roundi((to.x - box.position.x) / CELL), roundi((to.y - box.position.y) / CELL)).clamp(Vector2i.ZERO, top)
	# the ends stand where the round stands, even under the edge of a block, and the cells right round
	# them stay open: a person standing in a narrow gap would be shut in by the rounding to cells
	for c: Vector2i in [a, e]:
		for dx in range(-1, 2):
			for dy in range(-1, 2):
				var q := (c + Vector2i(dx, dy)).clamp(Vector2i.ZERO, top)
				g.set_point_solid(q, false)
	var cells := g.get_id_path(a, e)
	if cells.size() < 2:
		# closed in: again with only the equipment hard (fallback), before a straight line
		if fallback is Array:
			return route(from, to, fallback, area, soft)
		return [to]
	var pts := []
	for c in cells:
		pts.append(box.position + Vector2(c) * CELL)
	pts[0] = from
	pts[pts.size() - 1] = to
	# from each point, straight on to the farthest one in sight
	var out := []
	var i := 0
	while i < pts.size() - 1:
		var j := pts.size() - 1
		while j > i + 1 and not (_clear_line(pts[i], pts[j], hard) and _clear_line(pts[i], pts[j], soft)):
			j -= 1
		out.append(pts[j])
		i = j
	return out


# --- anti-collision -------------------------------------------------------------------------

static var _body_shape: CylinderShape3D


## One step of a person toward a point, at most move metres, without walking into the equipment,
## the low pipes or the field operator (layer 1 of the physics, the colliders FieldMode builds) or
## into the other people. Another person coming the same way makes both step aside, and one too
## close pushes away. A person who can't move for a second and a half squeezes through, so a
## narrow place never holds anyone for good. True when the person reaches the point.
static func walk_to(p: Dictionary, to: Vector3, move: float, delta: float, main: Node) -> bool:
	var n: Node3D = p["node"]
	var here := n.global_position
	var d := to - here
	d.y = 0.0
	if d.length() <= maxf(move, 0.05):
		n.global_position = Vector3(to.x, here.y, to.z)
		p["stuck"] = 0.0
		return true
	var dir := d.normalized()
	var right := dir.cross(Vector3.UP)
	var push := Vector3.ZERO
	for o in _walkers(main):
		if o == n:
			continue
		var off: Vector3 = (o as Node3D).global_position - here
		off.y = 0.0
		var dist := off.length()
		if dist < 0.01 or dist > 1.8:
			continue
		var side := off.dot(right)
		if off.dot(dir) > 0.0 and absf(side) < 0.8:
			# in the lane ahead: step to the side away from the other (to the right when head on)
			push -= right * (signf(side) if absf(side) > 0.05 else -1.0) * (1.0 - dist / 1.8)
		if dist < 0.6:
			push -= off / dist * (0.6 - dist) * 2.0
	if push.length() > 0.0:
		dir = (dir + push).normalized()
	var motion := dir * move
	var ok := _slide(n, motion)
	if ok.length() < move * 0.2:
		p["stuck"] = float(p.get("stuck", 0.0)) + delta
		if float(p["stuck"]) > 1.5:
			ok = d.normalized() * move
	else:
		p["stuck"] = 0.0
	n.global_position = here + ok
	if ok.length() > 1e-4:
		n.rotation.y = atan2(ok.x, ok.z)
	return false


## The people walking the plant now: the rounds and the maintenance jobs.
static func _walkers(main: Node) -> Array:
	var out := []
	for holder in [main.crew, main.maintenance]:
		if holder == null:
			continue
		for c in (holder as Node).get_children():
			if c is Node3D and c.has_meta("k") and (c as Node3D).visible:
				out.append(c)
	return out


## The part of a step a body can take: up to the first thing in the way, then along it.
static func _slide(n: Node3D, motion: Vector3) -> Vector3:
	var world := n.get_world_3d()
	if world == null:
		return motion
	var space := world.direct_space_state
	if _body_shape == null:
		_body_shape = CylinderShape3D.new()
		_body_shape.radius = 0.28
		_body_shape.height = 1.4
	var q := PhysicsShapeQueryParameters3D.new()
	q.shape = _body_shape
	q.collision_mask = 1
	var start := n.global_position + Vector3(0, 0.95, 0)
	q.transform = Transform3D(Basis(), start)
	# already in something (at a door, under the edge of a pipe): out the way it was going
	if not space.intersect_shape(q, 1).is_empty():
		return motion
	q.motion = motion
	var r := space.cast_motion(q)
	if r[0] >= 1.0:
		return motion
	var done := motion * r[0]
	q.transform.origin = start + motion * r[1]
	q.motion = Vector3.ZERO
	var info := space.get_rest_info(q)
	if info.is_empty():
		return done
	var nrm: Vector3 = info["normal"]
	nrm.y = 0.0
	if nrm.length() < 1e-3:
		return done
	nrm = nrm.normalized()
	var rest := motion * (1.0 - r[0])
	var along := rest - nrm * rest.dot(nrm)
	q.transform.origin = start + done
	q.motion = along
	var r2 := space.cast_motion(q)
	return done + along * r2[0]


## Whether a person can walk straight from a to b without touching a block.
static func _clear_line(a: Vector2, b: Vector2, blocks: Array) -> bool:
	var n := maxi(1, int(ceil(a.distance_to(b) / 0.25)))
	for k in range(1, n):
		if not _clear(a.lerp(b, float(k) / n), blocks):
			return false
	return true


## The spots where the people out now stand to read a unit or to work, so a new round doesn't stand
## on someone else's.
func _taken() -> Array:
	var out := []
	for p in _people:
		for st in p["steps"]:
			if st.has("look") and st.has("at"):
				out.append(st["at"])
	if main.maintenance != null:
		for j in main.maintenance._jobs:
			var s: Vector3 = j["stand"]
			out.append(Vector2(s.x, s.z))
	return out


static func _around(r: Rect2, step: float) -> Array:
	var pts := []
	var c := _corners(r)
	for k in 4:
		var a: Vector2 = c[k]
		var e: Vector2 = c[(k + 1) % 4]
		var n := maxi(1, int(ceil(a.distance_to(e) / step)))
		for i in n:
			pts.append(a.lerp(e, float(i) / n))
	return pts


static func _clear(q: Vector2, blocks: Array) -> bool:
	var body := Rect2(q.x - BODY, q.y - BODY, 2.0 * BODY, 2.0 * BODY)
	for r in blocks:
		if (r as Rect2).intersects(body):
			return false
	return true


func _play(p: Dictionary, anim: String) -> void:
	if p["anim"] == anim:
		return
	p["anim"] = anim
	PlantPeople.play(p["node"], anim)


func _process(delta: float) -> void:
	if not main.animate:
		return
	# the colliders the people walk round, in step with the scene
	if main.field_mode != null and (not _people.is_empty() or (main.maintenance != null and not main.maintenance._jobs.is_empty())):
		main.field_mode.ensure_colliders()
	_next -= delta
	if _next <= 0.0:
		_next = _rng.randf_range(20.0, 45.0)
		if _people.size() < MAX_OUT:
			_spawn()
	for p in _people.duplicate():
		_step(p, delta)


func _step(p: Dictionary, delta: float) -> void:
	if not is_instance_valid(p["node"]):
		_people.erase(p)
		return
	var n: Node3D = p["node"]
	var st: Dictionary = p["steps"][p["i"]]
	if st.has("walk"):
		_play(p, "walk")
		if walk_to(p, st["walk"], SPEED * delta, delta, main):
			p["i"] += 1
	elif st.has("look"):
		var id: String = st["look"]
		if p["t"] == 0.0:
			var f: Vector3 = st["face"]
			n.rotation.y = atan2(f.x - n.position.x, f.z - n.position.z)
			_play(p, "holding-right")
			n.set_meta("reading", true)
			p["clip"].visible = true
			var note := _note(id)
			p["bubble"].text = p["name"] + "\n" + note
			p["bubble"].visible = true
			_write(p["name"], note)
		p["t"] += delta
		p["bubble"].position = n.position + Vector3(0, 2.4, 0)
		if p["t"] >= float(st["dur"]):
			p["t"] = 0.0
			p["clip"].visible = false
			p["bubble"].visible = false
			n.set_meta("reading", false)
			p["i"] += 1
	else:
		p["bubble"].queue_free()
		n.queue_free()
		_people.erase(p)


# --- notes -----------------------------------------------------------------------------------

## What the round notes at a unit: its alarm or its error first, else its main values.
func _note(id: String) -> String:
	if not main.entries.has(id):
		return id
	var d: Dictionary = main.entries[id]["data"]
	var tag := str(d.get("tag", id))
	if main.alarms.has(id):
		return tr("%s: alarm, reported to the control room") % tag
	if main.errors.has(id):
		return tr("%s: calculation error, to check") % tag
	var props = d.get("props", {})
	var parts := []
	if props is Dictionary:
		for pair in [["Operating temperature (C)", "%s C"], ["Operating pressure (bar)", "%s bar"], ["Power (kW)", "%s kW"], ["Duty (kW)", "%s kW"]]:
			if props.has(pair[0]) and parts.size() < 2:
				parts.append(pair[1] % str(props[pair[0]]))
	if parts.is_empty():
		return tr("%s: looked over, normal") % tag
	return tr("%s: %s, normal") % [tag, ", ".join(parts)]


func _write(who: String, note: String) -> void:
	var hour: float = main.surroundings.hour if main.surroundings != null else 0.0
	var line := "%02d:%02d  %s  -  %s" % [int(hour), int(fmod(hour, 1.0) * 60.0), who, note]
	_log.append(line)
	while _log.size() > LOG_LINES:
		_log.pop_front()
	if _lines == null:
		return
	for c in _lines.get_children():
		c.queue_free()
	for l in _log:
		var lab := Label.new()
		lab.text = l
		lab.add_theme_font_size_override("font_size", 12)
		lab.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
		lab.custom_minimum_size = Vector2(main.PANEL_W * 1.6 - 20.0, 0)
		lab.add_theme_color_override("font_color", Color(0.2, 0.26, 0.33))
		_lines.add_child(lab)
	panel.size = Vector2.ZERO
