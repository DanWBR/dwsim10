## What moves with the running plant, and the plant against the model.
##
## From the "dyn" values of each item: a sight glass beside vessels and tanks with the liquid level, a
## bar over valves with their opening, a disc that spins on pumps, compressors and expanders while they
## run, and the burner glow of fired heaters following their duty. With a digital twin ("twin" in the
## values), each object with plant tags gets a label with the plant and model values and a halo coloured
## by how far apart they are: green, amber from 2 %, red from 5 %, grey when the plant data is not good.
## A selected object shows its trend (the plant and the model of its tags, or its own values) in a panel.
## H hides and shows all of it.
extends Node3D

const _LabelBox = preload("res://scripts/label_box.gd")

const LIQUID := Color(0.16, 0.48, 0.82)
const GLASS := Color(0.85, 0.9, 0.95, 0.35)
const OK_COLOR := Color(0.18, 0.62, 0.3)
const WARN_COLOR := Color(0.92, 0.6, 0.08)
const BAD_COLOR := Color(0.85, 0.15, 0.12)
const GREY := Color(0.55, 0.58, 0.62)
const TREND_PRIORITY := ["Liquid level (%)", "Opening (%)", "Speed (rpm)", "Duty (kW)", "Temperature (C)", "Pressure (bar)", "Mass flow (kg/h)"]

var main
var shown := true
var twin := {}
var _dyn := {}
var _gauges := {}
var _rotors := {}
var _burners := {}
var _duty_max := {}
var _twin_root: Node3D
## the twin at another moment (twin.at in the past), drawn in place of the live one; {} shows the live twin
var view_twin := {}
## the other state over the live one (twin.at ahead, the what-if or the optimum): [{id, inst, label, units, now, value, change, limit?}]
var ghost := []
const GHOST_COLOR := Color(0.52, 0.27, 0.78)
## The icon on a halo of the twin for each of its colours.
const HALO_ICONS := {BAD_COLOR: "alert-triangle", WARN_COLOR: "alert-circle", OK_COLOR: "circle-check",
	GREY: "help-circle", GHOST_COLOR: "arrow-move-right"}
var _twin_labels := {}
var _materials := {}
var trend_panel: PanelContainer
var _chart
var _trend_title: Label
var _trend_id := ""
var _trend_wait := 0.0


func _init(owner_main) -> void:
	main = owner_main


func _ready() -> void:
	_twin_root = Node3D.new()
	add_child(_twin_root)
	_build_trend_panel()


func _mat(color: Color, glow := 0.0) -> StandardMaterial3D:
	var key := str(color) + str(glow)
	if _materials.has(key):
		return _materials[key]
	var m := StandardMaterial3D.new()
	m.albedo_color = color
	if color.a < 1.0:
		m.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA
	if glow > 0.0:
		m.emission_enabled = true
		m.emission = Color(color.r, color.g, color.b)
		m.emission_energy_multiplier = glow
	_materials[key] = m
	return m


## The bounds of an item's solids in its own coordinates.
static func _local_bounds(node: Node3D) -> AABB:
	var box := AABB()
	var first := true
	for mi in node.find_children("*", "MeshInstance3D", true, false):
		if mi.has_meta("live"):
			continue
		var b: AABB = node.global_transform.affine_inverse() * mi.global_transform * mi.get_aabb()
		if first:
			box = b
			first = false
		else:
			box = box.merge(b)
	return box


func _box(parent: Node3D, size: Vector3, at: Vector3, mat: Material) -> MeshInstance3D:
	var mesh := BoxMesh.new()
	mesh.size = size
	var mi := MeshInstance3D.new()
	mi.mesh = mesh
	mi.material_override = mat
	mi.position = at
	mi.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	mi.set_meta("live", true)
	parent.add_child(mi)
	return mi


# --- the scene -------------------------------------------------------------------------------

## The items were built again: the gauges went with them; build them again from the last values.
func refresh() -> void:
	_gauges.clear()
	_rotors.clear()
	for b in _burners.values():
		if is_instance_valid(b):
			b.queue_free()
	_burners.clear()
	for id in _twin_labels.keys():
		_drop_twin(id)
	for id in _dyn.keys():
		_apply_dyn(id)
	_draw_twin()


## New values from DWSIM.
func apply(m: Dictionary) -> void:
	var items = m.get("items", {})
	if items is Dictionary:
		for id in items.keys():
			var v = items[id]
			if v is Dictionary and v.has("dyn"):
				_dyn[id] = v["dyn"]
				_apply_dyn(id)
	var t = m.get("twin", null)
	twin = t if t is Dictionary else {}
	_draw_twin()


func set_shown(on: bool) -> void:
	shown = on
	for g in _gauges.values():
		if is_instance_valid(g["root"]):
			g["root"].visible = on
	for r in _rotors.values():
		if is_instance_valid(r["node"]):
			r["node"].visible = on
	_twin_root.visible = on
	if not on:
		trend_panel.visible = false


# --- what moves --------------------------------------------------------------------------------

func _apply_dyn(id: String) -> void:
	if not main.entries.has(id):
		return
	var e: Dictionary = main.entries[id]
	var node: Node3D = e["node"]
	if not is_instance_valid(node):
		return
	var d: Dictionary = _dyn[id]
	if d.has("level"):
		_gauge(id, node, "level", float(d["level"]))
	if d.has("open"):
		_gauge(id, node, "open", float(d["open"]))
	if d.has("on"):
		_rotor(id, node, bool(d["on"]), float(d.get("rpm", 1500.0)))
	if d.has("duty") and str(e["data"].get("style", "")) == "fired":
		_burner(id, node, float(d["duty"]))


## A sight glass beside a vessel (level, vertical) or a bar over a valve (opening, horizontal).
func _gauge(id: String, node: Node3D, kind: String, f: float) -> void:
	f = clampf(f, 0.0, 1.0)
	var g: Dictionary = _gauges.get(id, {})
	if g.is_empty() or not is_instance_valid(g["root"]):
		var b := _local_bounds(node)
		if b.size == Vector3.ZERO:
			return
		var root := Node3D.new()
		root.name = "live_" + kind
		node.add_child(root)
		root.visible = shown
		if kind == "level":
			var h := b.size.y * 0.8
			root.position = Vector3(b.end.x + 0.25, b.position.y + b.size.y * 0.1, b.get_center().z)
			_box(root, Vector3(0.16, h, 0.16), Vector3(0, h / 2.0, 0), _mat(GLASS))
			var fill := _box(root, Vector3(0.11, h, 0.11), Vector3(0, h / 2.0, 0), _mat(LIQUID, 0.6))
			g = {"root": root, "fill": fill, "len": h, "kind": kind}
		else:
			var w := maxf(0.6, minf(1.2, maxf(b.size.x, b.size.z)))
			root.position = Vector3(b.get_center().x, b.end.y + 0.25, b.get_center().z)
			_box(root, Vector3(w, 0.1, 0.1), Vector3.ZERO, _mat(Color(0.2, 0.22, 0.25, 0.5)))
			var fill := _box(root, Vector3(w, 0.07, 0.07), Vector3.ZERO, _mat(OK_COLOR, 0.8))
			g = {"root": root, "fill": fill, "len": w, "kind": kind}
		_gauges[id] = g
	var fill: MeshInstance3D = g["fill"]
	var length: float = g["len"]
	var s := maxf(0.001, f)
	if g["kind"] == "level":
		fill.scale = Vector3(1, s, 1)
		fill.position = Vector3(0, length * s / 2.0, 0)
	else:
		fill.scale = Vector3(s, 1, 1)
		fill.position = Vector3(-length / 2.0 + length * s / 2.0, 0, 0)
		fill.material_override = _mat(OK_COLOR if f > 0.05 else BAD_COLOR, 0.8)


## A striped disc over a machine that spins while it runs.
func _rotor(id: String, node: Node3D, on: bool, rpm: float) -> void:
	var r: Dictionary = _rotors.get(id, {})
	if r.is_empty() or not is_instance_valid(r["node"]):
		var b := _local_bounds(node)
		if b.size == Vector3.ZERO:
			return
		var disc := Node3D.new()
		disc.name = "live_rotor"
		disc.position = Vector3(b.get_center().x, b.end.y + 0.15, b.get_center().z)
		node.add_child(disc)
		disc.visible = shown
		var rad := clampf(minf(b.size.x, b.size.z) * 0.35, 0.15, 0.6)
		var cyl := CylinderMesh.new()
		cyl.top_radius = rad
		cyl.bottom_radius = rad
		cyl.height = 0.05
		var mi := MeshInstance3D.new()
		mi.mesh = cyl
		mi.material_override = _mat(Color(0.25, 0.28, 0.32))
		mi.set_meta("live", true)
		disc.add_child(mi)
		_box(disc, Vector3(rad * 2.0, 0.06, rad * 0.25), Vector3(0, 0.01, 0), _mat(Color(1.0, 0.78, 0.2), 1.2))
		r = {"node": disc, "speed": 0.0}
		_rotors[id] = r
	# a visible turn rate: one turn a second at 1500 rpm
	r["speed"] = (TAU * clampf(rpm / 1500.0, 0.2, 2.5)) if on else 0.0


## The burner glow of a fired heater, brighter with more duty (relative to the most it had).
func _burner(id: String, node: Node3D, duty: float) -> void:
	var m := maxf(float(_duty_max.get(id, 0.0)), absf(duty))
	_duty_max[id] = m
	var light: OmniLight3D = _burners.get(id, null)
	if light == null or not is_instance_valid(light):
		var b := _local_bounds(node)
		light = OmniLight3D.new()
		light.light_color = Color(1.0, 0.55, 0.2)
		light.omni_range = maxf(3.0, b.size.y)
		light.position = Vector3(b.get_center().x, b.position.y + b.size.y * 0.2, b.get_center().z)
		node.add_child(light)
		_burners[id] = light
	light.light_energy = 4.0 * (absf(duty) / m if m > 0.0 else 0.0)


func _process(delta: float) -> void:
	for r in _rotors.values():
		if is_instance_valid(r["node"]) and float(r["speed"]) > 0.0:
			r["node"].rotate_y(float(r["speed"]) * delta)
	_trend_tick(delta)


# --- the twin ----------------------------------------------------------------------------------

## The colour of a tag: how far the model is from the plant.
static func tag_color(t: Dictionary, mirror: bool) -> Color:
	if str(t.get("q", "")) != "Good":
		return GREY
	if not mirror or not t.has("rel"):
		return Color(0.15, 0.38, 0.62)
	var rel := absf(float(t["rel"]))
	if rel >= 5.0:
		return BAD_COLOR
	if rel >= 2.0:
		return WARN_COLOR
	return OK_COLOR


static func _fmt(v) -> String:
	if v == null:
		return "-"
	var x := float(v)
	if absf(x) >= 1000.0:
		return "%.0f" % x
	if absf(x) >= 10.0:
		return "%.1f" % x
	return "%.3f" % x


## Where a tag shows: on its transmitter or gauge when the scene draws the instruments (in the real place
## when a plant model gives it one), else on the object it measures.
## A transmitter that is also a unit of the flowsheet has two entries: the unit, and the instrument
## drawn on the line it measures ("<id>#2"); the instrument wins.
func instrument_of(t: Dictionary) -> String:
	var inst := str(t.get("inst", ""))
	if inst != "":
		for key in [inst, inst + "#2", inst + "#3"]:
			if main.entries.has(key):
				var d = main.entries[key].get("data", {})
				if d is Dictionary and bool(d.get("inst", false)):
					return key
		if main.entries.has(inst):
			return inst
	return str(t.get("id", ""))


## A tag the reconciliation found suspect comes first, then the most deviating.
static func _twin_order(a: Dictionary, b: Dictionary) -> bool:
	var sa := bool(a.get("suspect", false))
	var sb := bool(b.get("suspect", false))
	if sa != sb:
		return sa
	return absf(float(a.get("rel", 0.0))) > absf(float(b.get("rel", 0.0)))


## The twin over the plant: one boxed label per object with its measured tags (the most deviating
## first, three at most), and a halo around items in the colour of the worst one. The inputs (set
## points, outputs, modes) stay off the plant; the info panel and the trends show them. A label is
## drawn again only when its text or colour changed, since each one is a small picture.
func _draw_twin() -> void:
	var wanted := {}
	var tw: Dictionary = view_twin if not view_twin.is_empty() else twin
	if not tw.is_empty():
		var mirror := bool(tw.get("mirror", false))
		var by_id := {}
		for t in tw.get("tags", []):
			if not (t is Dictionary):
				continue
			var id := instrument_of(t)
			if not by_id.has(id):
				by_id[id] = []
			by_id[id].append(t)
		# the parameters the twin follows, on the equipment they describe
		var params_by_id := {}
		for pp in tw.get("params", []):
			if pp is Dictionary:
				var pid := str(pp.get("id", ""))
				if not params_by_id.has(pid):
					params_by_id[pid] = []
				params_by_id[pid].append(pp)
				if not by_id.has(pid):
					by_id[pid] = []
		# the latest optimum on the objects it moves and on those whose limit holds it
		var opt_by_id := {}
		var opt = tw.get("opt", null)
		if opt is Dictionary:
			for v in opt.get("vars", []):
				if v is Dictionary and bool(v.get("changes", false)):
					var vid := instrument_of(v)
					if not opt_by_id.has(vid):
						opt_by_id[vid] = []
					opt_by_id[vid].append(tr("%s  %s to %s %s at the optimum") % [str(v.get("tag", "")), _fmt(v.get("now", null)), _fmt(v.get("rec", null)), str(v.get("units", ""))])
					if not by_id.has(vid):
						by_id[vid] = []
			for c in opt.get("active", []):
				if c is Dictionary:
					var cid := instrument_of(c)
					if not opt_by_id.has(cid):
						opt_by_id[cid] = []
					var lim := (tr("max %s") % _fmt(c["max"])) if c.has("max") else (tr("min %s") % _fmt(c.get("min", null)))
					opt_by_id[cid].append(tr("%s  at its limit (%s %s) at the optimum") % [str(c.get("target", "")), lim, str(c.get("units", ""))])
					if not by_id.has(cid):
						by_id[cid] = []
		# the other state: "-> value" on the objects, in purple, and a purple halo where it moves
		var ghost_by_id := {}
		for g in ghost:
			if not (g is Dictionary):
				continue
			var gid := instrument_of(g)
			if not ghost_by_id.has(gid):
				ghost_by_id[gid] = []
			ghost_by_id[gid].append(g)
			if not by_id.has(gid):
				by_id[gid] = []
		for id in by_id.keys():
			if not main.entries.has(id):
				continue
			# what the plant measures on the object and the soft sensors; its inputs only when it has neither (a hand valve)
			var tags: Array = by_id[id].filter(func(x): return str(x.get("role", "")) != "Input")
			if tags.is_empty():
				tags = by_id[id]
			tags.sort_custom(_twin_order)
			var lines := []
			var worst := -1
			var worst_color := GREY
			var any_suspect := false
			for t in tags:
				var suspect := bool(t.get("suspect", false))
				any_suspect = any_suspect or suspect
				var c := BAD_COLOR if suspect else tag_color(t, mirror)
				var rank := 3 if c == GREY else (2 if c == BAD_COLOR else (1 if c == WARN_COLOR else 0))
				if rank > worst:
					worst = rank
					worst_color = c
				if lines.size() >= 3:
					continue
				if str(t.get("role", "")) == "Output":
					# a soft sensor: the model's value, which the plant doesn't measure
					lines.append(tr("%s  ~%s %s (model)") % [str(t.get("label", "")), _fmt(t.get("model", null)), str(t.get("units", ""))])
					continue
				var text := "%s  %s" % [str(t.get("label", "")), _fmt(t.get("plant", null))]
				if mirror:
					text += " / %s" % _fmt(t.get("model", null))
				text += " " + str(t.get("units", ""))
				if mirror and t.has("rel"):
					text += "  %+.1f %%" % float(t["rel"])
				if str(t.get("q", "")) != "Good":
					text += "  " + str(t.get("q", ""))
				if t.has("norm") and (suspect or absf(float(t["norm"])) >= 2.0):
					text += "  " + tr("reconciled %s (%.1f sigmas)") % [_fmt(t.get("rec", null)), absf(float(t["norm"]))]
				if suspect:
					text += "  " + tr("suspect (reconciliation)")
				lines.append(text)
			if tags.size() > 3:
				lines.append(tr("+%d more") % (tags.size() - 3))
			for pp in params_by_id.get(id, []):
				var pct := float(pp.get("pct", 100.0))
				lines.append((tr("%s  %.0f %% of nominal") if bool(pp.get("steady", true)) else tr("%s  %.0f %% of nominal (waiting)")) % [str(pp.get("label", "")), pct])
				var off := absf(pct - 100.0)
				var pc := BAD_COLOR if off >= 25.0 else (WARN_COLOR if off >= 10.0 else OK_COLOR)
				var prank := 2 if pc == BAD_COLOR else (1 if pc == WARN_COLOR else 0)
				if prank > worst:
					worst = prank
					worst_color = pc
			if ghost.is_empty():
				for ol in opt_by_id.get(id, []):
					lines.append(ol)
			var moves := false
			for g in ghost_by_id.get(id, []):
				var gl := "%s  -> %s %s" % [str(g.get("label", "")), _fmt(g.get("value", null)), str(g.get("units", ""))]
				if g.has("now") and bool(g.get("change", false)):
					gl += "  " + tr("(now %s)") % _fmt(g["now"])
				if bool(g.get("limit", false)):
					gl += "  " + tr("at its limit")
				lines.append(gl)
				moves = moves or bool(g.get("change", false))
			if lines.is_empty():
				continue
			if not mirror and not any_suspect:
				worst_color = Color(0.15, 0.38, 0.62)
			if ghost_by_id.has(id):
				wanted[id] = {"text": "\n".join(lines), "color": GHOST_COLOR if moves else worst_color, "halo": moves}
				continue
			wanted[id] = {"text": "\n".join(lines), "color": worst_color, "halo": mirror and ghost.is_empty()}
	for id in _twin_labels.keys():
		if not wanted.has(id) or not main.entries.has(id):
			_drop_twin(id)
	for id in wanted.keys():
		var w: Dictionary = wanted[id]
		var e: Dictionary = main.entries[id]
		var have: Dictionary = _twin_labels.get(id, {})
		var at = _twin_anchor(e)
		if at == null:
			continue
		if have.is_empty() or have["text"] != w["text"] or have["color"] != w["color"] or not is_instance_valid(have["label"]):
			_drop_twin(id)
			var label: Node3D = _LabelBox.make(w["text"], w["color"], 26, 0.0011, true, 520.0)
			label.set_meta("owner_id", id)
			_twin_root.add_child(label)
			have = {"text": w["text"], "color": w["color"], "label": label, "halo": null}
			if w["halo"] and e["kind"] != "line":
				have["halo"] = _halo(main._node_bounds(e["node"]), w["color"])
			_twin_labels[id] = have
			main.declutter_soon()
		have["label"].position = at


func _twin_anchor(e: Dictionary):
	if e["kind"] == "line":
		var path: Array = e["data"].get("path", [])
		if path.size() < 2:
			return null
		var mid := int(path.size() / 2)
		return (SceneBuilder.vec(path[mid - 1]) + SceneBuilder.vec(path[mid])) / 2.0 + Vector3(0, 1.1, 0)
	var b: AABB = main._node_bounds(e["node"])
	return Vector3(b.get_center().x, b.end.y + 1.2, b.get_center().z)


func _drop_twin(id) -> void:
	var have: Dictionary = _twin_labels.get(id, {})
	if not have.is_empty():
		if is_instance_valid(have["label"]):
			have["label"].queue_free()
		if have["halo"] != null and is_instance_valid(have["halo"]):
			have["halo"].queue_free()
	_twin_labels.erase(id)


## A see-through box around an item in the colour of its worst tag.
func _halo(b: AABB, c: Color) -> MeshInstance3D:
	var mesh := BoxMesh.new()
	mesh.size = b.size + Vector3(0.3, 0.3, 0.3)
	var mi := MeshInstance3D.new()
	mi.mesh = mesh
	mi.material_override = _mat(Color(c.r, c.g, c.b, 0.16), 0.4)
	mi.position = b.get_center()
	mi.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	# an icon on the top corner says what the colour says: an alarm, a warning, all good, no
	# reading, or a move of the what-if
	var badge := _LabelBox.make_icon(load("res://assets/icons/%s.svg" % HALO_ICONS.get(c, "circle-check")), c, 52.0)
	badge.name = "halo_icon"
	badge.position = mesh.size / 2.0
	# it claims its place on the screen first and stays on its corner; the labels step around it
	badge.set_meta("declutter_rank", 0)
	badge.set_meta("declutter_fixed", true)
	badge.add_to_group("screen_label")
	mi.add_child(badge)
	_twin_root.add_child(mi)
	return mi


# --- trends ------------------------------------------------------------------------------------

class Chart extends Control:
	## name -> [[t, v], ...] for plain series; twin series are [[t, plant, model], ...]
	var series := {}
	var twin_mode := false
	## a twin's forecast and what-if for the same names: [[t, v], ...] after the history
	var forecast := {}
	var whatif := {}
	const FORECAST_COLOR := Color(0.06, 0.62, 0.6)
	const WHATIF_COLOR := Color(0.56, 0.27, 0.68)
	const COLORS := [Color(0.16, 0.48, 0.82), Color(0.85, 0.35, 0.1), Color(0.3, 0.6, 0.25), Color(0.55, 0.3, 0.7)]

	static func _num(v: float) -> String:
		if absf(v) >= 1000.0:
			return "%.0f" % v
		if absf(v) >= 10.0:
			return "%.1f" % v
		return "%.3f" % v

	## Each series in a band of its own with its own scale: a temperature and a duty side by side
	## would flatten each other on one axis.
	func _draw() -> void:
		var area := Rect2(Vector2(50, 4), size - Vector2(58, 24))
		var font := ThemeDB.fallback_font
		var axis := Color(0.35, 0.38, 0.44)
		if series.is_empty():
			draw_rect(area, Color(1, 1, 1, 0.55))
			draw_string(font, area.position + Vector2(8, 20), tr("No history yet"), HORIZONTAL_ALIGNMENT_LEFT, -1, 12, Color(0.4, 0.44, 0.5))
			return
		var t0 := INF
		var t1 := -INF
		for k in series.keys():
			for p in series[k]:
				t0 = minf(t0, float(p[0]))
				t1 = maxf(t1, float(p[0]))
			for ahead in [forecast, whatif]:
				for p in ahead.get(k, []):
					t1 = maxf(t1, float(p[0]))
		if t1 <= t0:
			return
		var n := series.size()
		var band_h := (area.size.y - 6.0 * (n - 1)) / n
		var i := 0
		for k in series.keys():
			var r := Rect2(Vector2(area.position.x, area.position.y + i * (band_h + 6.0)), Vector2(area.size.x, band_h))
			draw_rect(r, Color(1, 1, 1, 0.55))
			draw_rect(r, Color(0.6, 0.64, 0.7), false, 1.0)
			var v0 := INF
			var v1 := -INF
			for p in series[k]:
				for j in range(1, p.size()):
					if p[j] != null:
						v0 = minf(v0, float(p[j]))
						v1 = maxf(v1, float(p[j]))
			for ahead in [forecast, whatif]:
				for p in ahead.get(k, []):
					if p.size() > 1 and p[1] != null:
						v0 = minf(v0, float(p[1]))
						v1 = maxf(v1, float(p[1]))
			if v0 == INF:
				i += 1
				continue
			if v1 - v0 < 1e-9 * maxf(1.0, absf(v1)):
				v0 -= 0.5
				v1 += 0.5
			var pad := (v1 - v0) * 0.1
			v0 -= pad
			v1 += pad
			var cols := 3 if twin_mode else 2
			var x_caption := r.position.x + 6
			for j in range(1, cols):
				var pts := PackedVector2Array()
				for p in series[k]:
					if p.size() <= j or p[j] == null:
						continue
					var x := r.position.x + (float(p[0]) - t0) / (t1 - t0) * r.size.x
					var yy := r.end.y - (float(p[j]) - v0) / (v1 - v0) * r.size.y
					pts.append(Vector2(x, yy))
				var c: Color = COLORS[i % COLORS.size()]
				if j == 2:
					c = c.lightened(0.4)
				if pts.size() >= 2:
					draw_polyline(pts, c, 2.0 if j == 1 else 1.5, true)
				var caption := str(k) + ("  " + tr("plant") if twin_mode and j == 1 else ("  " + tr("model") if j == 2 else ""))
				draw_string(font, Vector2(x_caption, r.position.y + 13), caption, HORIZONTAL_ALIGNMENT_LEFT, -1, 11, c)
				x_caption += font.get_string_size(caption, HORIZONTAL_ALIGNMENT_LEFT, -1, 11).x + 14
			# the forecast and the what-if, dashed, from where they started
			for pair in [[forecast, FORECAST_COLOR, tr("forecast")], [whatif, WHATIF_COLOR, tr("what-if")]]:
				var pts_a: Array = pair[0].get(k, [])
				if pts_a.size() < 2:
					continue
				var prev := Vector2.INF
				for p in pts_a:
					if p.size() < 2 or p[1] == null:
						prev = Vector2.INF
						continue
					var pt := Vector2(r.position.x + (float(p[0]) - t0) / (t1 - t0) * r.size.x, r.end.y - (float(p[1]) - v0) / (v1 - v0) * r.size.y)
					if prev != Vector2.INF:
						draw_dashed_line(prev, pt, pair[1], 1.6, 4.0, true)
					prev = pt
				var x_start := r.position.x + (float(pts_a[0][0]) - t0) / (t1 - t0) * r.size.x
				draw_dashed_line(Vector2(x_start, r.position.y), Vector2(x_start, r.end.y), Color(0.55, 0.58, 0.64), 1.0, 3.0)
				draw_string(font, Vector2(x_caption, r.position.y + 13), pair[2], HORIZONTAL_ALIGNMENT_LEFT, -1, 11, pair[1])
				x_caption += font.get_string_size(pair[2], HORIZONTAL_ALIGNMENT_LEFT, -1, 11).x + 14
			draw_string(font, Vector2(2, r.position.y + 10), _num(v1), HORIZONTAL_ALIGNMENT_LEFT, 46, 10, axis)
			draw_string(font, Vector2(2, r.end.y), _num(v0), HORIZONTAL_ALIGNMENT_LEFT, 46, 10, axis)
			i += 1
		draw_string(font, Vector2(area.position.x, area.end.y + 14), "%.0f s" % t0, HORIZONTAL_ALIGNMENT_LEFT, -1, 10, axis)
		draw_string(font, Vector2(area.end.x - 60, area.end.y + 14), "%.0f s" % t1, HORIZONTAL_ALIGNMENT_RIGHT, 60, 10, axis)


func _build_trend_panel() -> void:
	trend_panel = PanelContainer.new()
	trend_panel.add_theme_stylebox_override("panel", main._panel_style())
	main._glass(trend_panel)
	trend_panel.visible = false
	var vb := VBoxContainer.new()
	trend_panel.add_child(vb)
	_trend_title = Label.new()
	_trend_title.add_theme_font_size_override("font_size", 12)
	_trend_title.add_theme_color_override("font_color", Color(0.11, 0.15, 0.2))
	vb.add_child(_trend_title)
	_chart = Chart.new()
	_chart.custom_minimum_size = Vector2(420, 190)
	vb.add_child(_chart)
	main.hud.add_child(trend_panel)


## While one object is selected, ask DWSIM for its history every two seconds.
func _trend_tick(delta: float) -> void:
	var id := ""
	if shown and main.selected.size() == 1:
		id = str(main.selected[0])
	if id != _trend_id:
		_trend_id = id
		_trend_wait = 0.0
		_chart.series = {}
		_chart.queue_redraw()
		trend_panel.visible = false
	if _trend_id == "" or main.link == null:
		return
	_trend_wait -= delta
	if _trend_wait > 0.0:
		return
	_trend_wait = 2.0
	main.link.send({"type": "trend.get", "id": _trend_id})


## A series the chart can draw a line for: two points at least (a steady-state result has one).
func _drawable(series) -> bool:
	return series is Array and series.size() >= 2


## The answer to trend.get: the twin's plant and model when there are any, else the object's own values.
func on_trend(m: Dictionary) -> void:
	if str(m.get("id", "")) != _trend_id or _trend_id == "":
		return
	var tw = m.get("twin", null)
	var chosen := {}
	var twin_mode := false
	if tw is Dictionary and tw.get("series", {}) is Dictionary:
		for k in tw["series"].keys():
			if chosen.size() >= 2:
				break
			if _drawable(tw["series"][k]):
				chosen[k] = tw["series"][k]
		twin_mode = not chosen.is_empty()
	if chosen.is_empty():
		var s = m.get("series", {})
		if s is Dictionary:
			for k in TREND_PRIORITY:
				if s.has(k) and chosen.size() < 2 and _drawable(s[k]):
					chosen[k] = s[k]
	if chosen.is_empty():
		trend_panel.visible = false
		return
	var e: Dictionary = main.entries.get(_trend_id, {})
	var tag := str(e.get("data", {}).get("tag", _trend_id)) if not e.is_empty() else _trend_id
	_trend_title.text = (tr("%s  -  plant and model") if twin_mode else tr("%s  -  trend")) % tag
	_chart.series = chosen
	_chart.twin_mode = twin_mode
	_chart.forecast = tw.get("forecast", {}) if twin_mode and tw.get("forecast", {}) is Dictionary else {}
	_chart.whatif = tw.get("whatif", {}) if twin_mode and tw.get("whatif", {}) is Dictionary else {}
	_chart.queue_redraw()
	# the dock places it at the bottom centre (dock.gd)
	trend_panel.visible = true
