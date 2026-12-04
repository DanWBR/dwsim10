## From the field to the simulation: what DWSIM found in a point cloud (Find plant) beside what
## the flowsheet has. A line of the field gives the hydraulic profile of a Pipe Segment (its legs
## with length and rise, the elbows, the tees and the pipe); the scan only sees the outside of
## the pipe, so the user chooses the schedule here. A piece of equipment gives its diameter, its
## length, its orientation and its elevation beside the ones of the object it stands for. Nothing
## is written until the user says so: Apply for a line, Write for the quantities ticked.
extends Node3D

signal listed
signal applied

const INK := Color(1.0, 0.25, 0.7)
const TEXT := Color(0.11, 0.15, 0.2)
const DIM := Color(0.27, 0.32, 0.38)
const DIFF := Color(0.75, 0.2, 0.1)
const NAMES := {"diameter": "Diameter", "length": "Length", "orientation": "Orientation", "elevation": "Elevation"}

var main: Node
var active := false
var panel: PanelContainer
## What DWSIM answered: {id, extracted, lines, equipment, pipes}.
var info := {}
var busy := false
## The text of the last answer to an Apply or a Write.
var last_text := ""
var rows: Array = []

var _mesh := ImmediateMesh.new()
var _draw: MeshInstance3D
var _line_pick: OptionButton
var _line_text: RichTextLabel
var _schedule: OptionButton
var _ins_on: CheckBox
var _ins: SpinBox
var _target: OptionButton
var _reverse: CheckBox
var _apply: Button
var _unit_pick: OptionButton
var _grid: GridContainer
var _note: Label
var _write: Button
var _targets: Array = []
var _checks := {}
var _want_line := ""
var _want_unit := ""
var _want_schedule := "40"


func _ready() -> void:
	var mat := StandardMaterial3D.new()
	mat.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	mat.vertex_color_use_as_albedo = true
	mat.no_depth_test = true
	mat.render_priority = 20
	_draw = MeshInstance3D.new()
	_draw.mesh = _mesh
	_draw.material_override = mat
	_draw.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	_draw.extra_cull_margin = 16384.0
	add_child(_draw)
	visible = false


## The plant's (x, y, z) is the window's (x, z, -y).
static func to_window(p: Vector3) -> Vector3:
	return Vector3(p.x, p.z, -p.y)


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
	if main.link == null or main.link.state != "connected":
		main._show_toast("Open the 3D window from DWSIM to compare a point cloud with the simulation.")
		return
	if main.model_review != null and main.model_review.active:
		main.model_review.leave()
	if main.cloud_tools != null and main.cloud_tools.active:
		main.cloud_tools.leave()
	if main.get("cloud_check") != null and main.cloud_check != null and main.cloud_check.active:
		main.cloud_check.leave()
	active = true
	visible = true
	panel.visible = true
	main.dock.close()
	request()


func leave() -> void:
	active = false
	visible = false
	panel.visible = false
	_mesh.clear_surfaces()


## Asks DWSIM for the lines and the equipment of the picked cloud, with the schedule chosen.
func request() -> void:
	var c = main.point_cloud.picked()
	if c == null or main.link == null:
		return
	busy = true
	main.link.send({"type": "cloud.bridge", "id": c.id, "schedule": _want_schedule})


func lines() -> Array:
	var l = info.get("lines", [])
	return l if l is Array else []


func equipment() -> Array:
	var e = info.get("equipment", [])
	return e if e is Array else []


func line() -> Dictionary:
	var all := lines()
	if _line_pick == null or _line_pick.selected < 0 or _line_pick.selected >= all.size():
		return {}
	return all[_line_pick.selected]


func unit() -> Dictionary:
	var all := equipment()
	if _unit_pick == null or _unit_pick.selected < 0 or _unit_pick.selected >= all.size():
		return {}
	return all[_unit_pick.selected]


# --- the answers of DWSIM ----------------------------------------------------------------------

func on_bridged(m: Dictionary) -> void:
	busy = false
	info = m
	_line_pick.clear()
	var pick := 0
	var all := lines()
	for i in all.size():
		var l: Dictionary = all[i]
		var text := "%s, %.1f m" % [str(l.get("name", "")), float(l.get("length", 0.0))]
		if l.get("targetTag") != null:
			text = "%s: %s" % [str(l["targetTag"]), text]
		_line_pick.add_item(text)
		if str(l.get("name", "")) == _want_line:
			pick = i
	if not all.is_empty():
		_line_pick.select(pick)
	_unit_pick.clear()
	pick = 0
	var units := equipment()
	for i in units.size():
		var u: Dictionary = units[i]
		var where := str(u["equipment"]) if u.get("equipment") != null else tr("a fitted shape")
		_unit_pick.add_item("%s (%s)" % [str(u.get("tag", "")), where])
		if str(u.get("id", "")) == _want_unit:
			pick = i
	if not units.is_empty():
		_unit_pick.select(pick)
	_show_line()
	_show_unit()
	listed.emit()


func on_applied(m: Dictionary) -> void:
	last_text = str(m.get("text", ""))
	main._show_toast(last_text)
	if bool(m.get("created", false)):
		main._pending_select = str(m.get("id", ""))
	applied.emit()
	if active:
		request()


# --- a line -------------------------------------------------------------------------------------

func _plural(n: int, one: String, many: String) -> String:
	return "%d %s" % [n, one if n == 1 else many]


## What the panel says of the picked line.
func line_text() -> String:
	var l := line()
	if l.is_empty():
		if not bool(info.get("extracted", false)):
			return "[color=#455261]%s[/color]" % tr("Find plant has not run on this cloud yet, so there is not a line to take. The button is in Settings, on the row of the point cloud.")
		return "[color=#455261]%s[/color]" % tr("The extraction did not find a line in this cloud.")
	var sizes: Array = l.get("sizes", [])
	var pipes := PackedStringArray()
	for s in sizes:
		if not pipes.has(str(s.get("text", ""))):
			pipes.append(str(s.get("text", "")))
	var text := tr("[b]%.2f m[/b] of %s, %.2f m of rise") % [float(l.get("length", 0.0)), (" " + tr("and") + " ").join(pipes), float(l.get("rise", 0.0))] + "\n"
	var parts := PackedStringArray([_plural(int(l.get("elbows90", 0)), tr("elbow of 90°"), tr("elbows of 90°"))])
	if int(l.get("elbows45", 0)) > 0:
		parts.append(_plural(int(l["elbows45"]), tr("elbow of 45°"), tr("elbows of 45°")))
	if int(l.get("reducers", 0)) > 0:
		parts.append(_plural(int(l["reducers"]), tr("reducer"), tr("reducers")))
	if int(l.get("tees", 0)) > 0:
		parts.append(_plural(int(l["tees"]), tr("tee"), tr("tees")))
	text += ", ".join(parts) + "\n"
	if l.get("target") != null:
		text += tr("It joins %s and %s, as %s does in the flowsheet.") % [str(l.get("fromTag", "")), str(l.get("toTag", "")), str(l.get("targetTag", ""))] + "\n"
		var now = l.get("now")
		if now is Dictionary:
			text += tr("%s has now %.2f m, %.2f m of rise and %.1f mm inside.") % [str(l.get("targetTag", "")), float(now.get("length", 0.0)), float(now.get("rise", 0.0)), float(now.get("diameter", 0.0))] + "\n"
	else:
		var ends := PackedStringArray()
		if l.get("from") != null:
			ends.append(str(l["from"]))
		if l.get("to") != null:
			ends.append(str(l["to"]))
		if ends.is_empty():
			text += tr("Its ends do not reach a piece of equipment of the scan.") + "\n"
		else:
			text += tr("It reaches %s; the flowsheet does not join the same two objects.") % (" " + tr("and") + " ").join(ends) + "\n"
	for n in l.get("notes", []):
		text += "[color=#455261]%s[/color]\n" % str(n)
	return text.strip_edges()


func _show_line() -> void:
	var l := line()
	_line_text.text = line_text()
	_want_line = str(l.get("name", ""))
	# the schedules of the first pipe of the line
	_schedule.clear()
	var pick := -1
	var list: Array = l.get("schedules", [])
	for i in list.size():
		_schedule.add_item(str(list[i]))
		if str(list[i]) == _want_schedule:
			pick = i
	if pick < 0 and not list.is_empty():
		# the pipe of the line does not have the schedule chosen: the answer says which wall was taken
		var sizes: Array = l.get("sizes", [])
		var named := str(sizes[0].get("schedule", "")) if not sizes.is_empty() else ""
		for i in list.size():
			if str(list[i]) == named or ("SCH " + str(list[i])) == named:
				pick = i
		pick = maxi(pick, 0)
	if pick >= 0:
		_schedule.select(pick)
	# where the profile goes: the object the flowsheet has between the same two, then the Pipe Segments
	_targets = []
	_target.clear()
	if l.get("target") != null:
		var kind := tr("fills it") if str(l.get("targetKind", "")) == "pipe" else tr("a new Pipe Segment in its place")
		_targets.append(str(l["target"]))
		_target.add_item("%s (%s)" % [str(l.get("targetTag", "")), kind])
	for p in info.get("pipes", []):
		if str(p.get("id", "")) in _targets:
			continue
		_targets.append(str(p.get("id", "")))
		_target.add_item(str(p.get("tag", "")))
	_targets.append("")
	_target.add_item("The selected stream or Pipe Segment")
	_target.select(0)
	_reverse.set_pressed_no_signal(bool(l.get("reversed", false)))
	for r in rows:
		(r as Control).visible = not l.is_empty()
	_apply.visible = not l.is_empty()
	_redraw()


func apply_line() -> void:
	var l := line()
	if l.is_empty() or main.link == null:
		return
	var target := str(_targets[_target.selected]) if _target.selected >= 0 and _target.selected < _targets.size() else ""
	if target == "":
		if main.selected.size() != 1:
			main._show_toast("Select one stream or one Pipe Segment of the flowsheet first.")
			return
		target = str(main.selected[0])
	var m := {
		"type": "cloud.line.apply", "id": str(info.get("id", "")), "line": str(l.get("name", "")), "target": target,
		"schedule": _schedule.get_item_text(_schedule.selected) if _schedule.selected >= 0 else "40",
		"reversed": _reverse.button_pressed,
	}
	if _ins_on.button_pressed:
		m["insulation"] = _ins.value
	main.link.send(m)


# --- a piece of equipment -----------------------------------------------------------------------

func _value(r: Dictionary, side: String) -> String:
	var word = r.get(side + "Text")
	if word != null:
		return str(word)
	var v = r.get(side)
	if v == null:
		return "-"
	if str(r.get("unit", "")) == "mm":
		return "%d mm" % roundi(float(v))
	return "%.3f %s" % [float(v), str(r.get("unit", ""))]


func _cell(text: String, color: Color) -> Label:
	var l := Label.new()
	l.text = text
	l.add_theme_color_override("font_color", color)
	l.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	l.size_flags_vertical = Control.SIZE_SHRINK_CENTER
	return l


func _show_unit() -> void:
	for c in _grid.get_children():
		_grid.remove_child(c)
		c.queue_free()
	_checks = {}
	var u := unit()
	_want_unit = str(u.get("id", ""))
	_note.text = ""
	_write.visible = false
	_unit_pick.visible = not u.is_empty()
	_note.visible = true
	if u.is_empty():
		_note.text = "An object appears here once a piece of equipment of the scan stands for it: accept it in the review of the plant model, or give it a fitted shape in Measure."
		return
	for head in ["", "Simulation", "Field", "Take"]:
		_grid.add_child(_cell(head, DIM))
	var any := false
	for r in u.get("rows", []):
		var name := str(r.get("name", ""))
		_grid.add_child(_cell(str(NAMES.get(name, name)), DIM))
		_grid.add_child(_cell(_value(r, "simulation"), TEXT))
		_grid.add_child(_cell(_value(r, "field"), DIFF if bool(r.get("differs", false)) else TEXT))
		if bool(r.get("writable", false)):
			var box := CheckBox.new()
			box.focus_mode = Control.FOCUS_NONE
			box.size_flags_horizontal = Control.SIZE_SHRINK_BEGIN
			box.size_flags_vertical = Control.SIZE_SHRINK_CENTER
			box.tooltip_text = "Ticked, Write gives the object the field value of this quantity."
			_grid.add_child(box)
			_checks[name] = box
			any = true
		else:
			_grid.add_child(_cell("", DIM))
	if u.get("note") != null:
		_note.text = str(u["note"])
	_note.visible = _note.text != ""
	_write.visible = any


func accept() -> void:
	var u := unit()
	if u.is_empty() or main.link == null:
		return
	var names := []
	for n in _checks:
		if (_checks[n] as CheckBox).button_pressed:
			names.append(n)
	if names.is_empty():
		main._show_toast("Tick the quantities the object takes from the field first.")
		return
	main.link.send({"type": "cloud.accept", "id": str(info.get("id", "")), "object": str(u.get("id", "")), "accept": names})


# --- the picked line over the cloud --------------------------------------------------------------

func _redraw() -> void:
	_mesh.clear_surfaces()
	var path: Array = line().get("path", [])
	if not active or path.size() < 2:
		return
	_mesh.surface_begin(Mesh.PRIMITIVE_LINES)
	for i in path.size() - 1:
		var a: Array = path[i]
		var b: Array = path[i + 1]
		_mesh.surface_set_color(INK)
		_mesh.surface_add_vertex(to_window(Vector3(float(a[0]), float(a[1]), float(a[2]))))
		_mesh.surface_set_color(INK)
		_mesh.surface_add_vertex(to_window(Vector3(float(b[0]), float(b[1]), float(b[2]))))
	_mesh.surface_end()


# --- the panel -----------------------------------------------------------------------------------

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


func _option(tip: String) -> OptionButton:
	var o := OptionButton.new()
	o.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	o.size_flags_vertical = Control.SIZE_SHRINK_CENTER
	o.focus_mode = Control.FOCUS_NONE
	o.clip_text = true
	o.custom_minimum_size = Vector2(90, 0)
	o.tooltip_text = tip
	return o


func _row(parent: Control, of_line := true) -> HBoxContainer:
	var r := HBoxContainer.new()
	r.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	parent.add_child(r)
	if of_line:
		rows.append(r)
	return r


func _title(text: String) -> Label:
	var t := Label.new()
	t.text = text
	t.add_theme_font_size_override("font_size", 14)
	t.add_theme_color_override("font_color", TEXT)
	t.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	t.size_flags_vertical = Control.SIZE_SHRINK_CENTER
	return t


func build_panel(style: StyleBox) -> PanelContainer:
	panel = PanelContainer.new()
	panel.add_theme_stylebox_override("panel", style)
	panel.visible = false
	var v := VBoxContainer.new()
	v.custom_minimum_size = Vector2(380, 0)
	panel.add_child(v)

	var head := _row(v, false)
	head.add_child(_title("From the field to the simulation"))
	head.add_child(_button("Close", "Closes the comparison.", leave))

	var r := _row(v, false)
	r.add_child(_label("Line", 74))
	_line_pick = _option("The lines Find plant made of the pipes of the cloud. A line that joins two pieces of equipment the flowsheet also joins comes first, with the object its profile would go to.")
	_line_pick.item_selected.connect(func(_i): _show_line())
	r.add_child(_line_pick)

	_line_text = RichTextLabel.new()
	_line_text.bbcode_enabled = true
	_line_text.fit_content = true
	_line_text.scroll_active = false
	_line_text.custom_minimum_size = Vector2(360, 0)
	_line_text.add_theme_color_override("default_color", TEXT)
	v.add_child(_line_text)

	r = _row(v)
	r.add_child(_label("Schedule", 74))
	_schedule = _option("The schedule of the pipe. The scan only sees the outside of the pipe, so the wall, and with it the inside diameter, comes from the schedule chosen here.")
	_schedule.item_selected.connect(func(i):
		_want_schedule = _schedule.get_item_text(i)
		request())
	r.add_child(_schedule)

	r = _row(v)
	r.add_child(_label("Insulation", 74))
	_ins_on = CheckBox.new()
	_ins_on.text = "known"
	_ins_on.focus_mode = Control.FOCUS_NONE
	_ins_on.size_flags_vertical = Control.SIZE_SHRINK_CENTER
	_ins_on.tooltip_text = "Ticked, the thickness beside it is taken off the measured diameter before the nominal size is read. Unticked, DWSIM reads the insulation from the measure itself."
	r.add_child(_ins_on)
	_ins = SpinBox.new()
	_ins.min_value = 0.0
	_ins.max_value = 500.0
	_ins.step = 5.0
	_ins.suffix = " mm"
	_ins.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	_ins.size_flags_vertical = Control.SIZE_SHRINK_CENTER
	_ins.custom_minimum_size = Vector2(96, 0)
	_ins.select_all_on_focus = true
	_ins.tooltip_text = "The thickness of the insulation on the line. The scan measures the outside of the insulation."
	r.add_child(_ins)

	r = _row(v)
	r.add_child(_label("Goes to", 74))
	_target = _option("The Pipe Segment that takes the profile. A stream takes a new Pipe Segment in its place: the stream feeds it, and a new stream goes on from it.")
	r.add_child(_target)

	r = _row(v)
	_reverse = CheckBox.new()
	_reverse.text = "the fluid goes from the end of the line to its start"
	_reverse.focus_mode = Control.FOCUS_NONE
	_reverse.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	_reverse.size_flags_vertical = Control.SIZE_SHRINK_CENTER
	_reverse.tooltip_text = "A scan does not say which way the fluid goes. DWSIM takes the way of the flowsheet when it knows the two ends; turn the line round here when it does not."
	r.add_child(_reverse)
	_apply = _button("Apply", "Writes the profile of the line to the Pipe Segment (Ctrl+Z takes it back). Its sections take the place of the ones the Pipe Segment has.", apply_line)
	r.add_child(_apply)

	v.add_child(HSeparator.new())
	r = _row(v, false)
	r.add_child(_label("Object", 74))
	_unit_pick = _option("The objects of the flowsheet that a piece of equipment of the scan stands for.")
	_unit_pick.item_selected.connect(func(_i): _show_unit())
	r.add_child(_unit_pick)
	_grid = GridContainer.new()
	_grid.columns = 4
	_grid.add_theme_constant_override("h_separation", 12)
	v.add_child(_grid)
	_note = Label.new()
	_note.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	_note.custom_minimum_size = Vector2(360, 0)
	_note.add_theme_color_override("font_color", DIM)
	v.add_child(_note)
	r = _row(v, false)
	var gap := Control.new()
	gap.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	r.add_child(gap)
	_write = _button("Write", "Gives the object the field values of the quantities ticked (Ctrl+Z takes it back). The others keep what the simulation has.", accept)
	r.add_child(_write)
	_show_line()
	_show_unit()
	return panel
