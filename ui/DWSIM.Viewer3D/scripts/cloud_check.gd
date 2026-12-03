## An existing plant against its scan. Volumes of the cloud are hidden (what was demolished, or
## what is in the way) and shown again; DWSIM writes the deviation map, which colours each point
## by its distance to the equipment of the flowsheet or to the plant model, for an as-built
## check; the new equipment and lines of the flowsheet are tested for points of the cloud inside
## them; and the view, or the field operator, goes to a place where the scanner stood.
extends Node3D

signal clashed

const INK := Color(1.0, 0.25, 0.7)
const TEXT := Color(0.11, 0.15, 0.2)
const DIM := Color(0.27, 0.32, 0.38)
const LABEL := 92.0

var main: Node
var active := false
var panel: PanelContainer
## What DWSIM answered to the last check: {ok, tolerance, tested, text, items}.
var clashes := {}
var busy := false

var _mesh := ImmediateMesh.new()
var _draw: MeshInstance3D
var _hide_pick: OptionButton
var _hide_button: Button
var _restore: Button
var _restore_all: Button
var _against: OptionButton
var _range: SpinBox
var _compare: Button
var _clear: Button
var _map_text: Label
var _tolerance: SpinBox
var _check: Button
var _clash_text: Label
var _clash_list: ItemList
var _station_pick: OptionButton
var _go: Button
var _walk: Button
var _mark = null
var _shown := ""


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
static func to_window(p: Array) -> Vector3:
	return Vector3(float(p[0]), float(p[2]), -float(p[1]))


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
	if main.cloud_tools != null and main.cloud_tools.active:
		main.cloud_tools.leave()
	if main.cloud_bridge != null and main.cloud_bridge.active:
		main.cloud_bridge.leave()
	active = true
	visible = true
	panel.visible = true
	main.card.visible = false
	_shown = ""
	refresh()


func leave() -> void:
	active = false
	visible = false
	panel.visible = false
	main.card.visible = true
	_mark = null
	_mesh.clear_surfaces()


func _cloud():
	return main.point_cloud.picked()


func _linked() -> bool:
	if main.link != null and main.link.state == "connected":
		return true
	main._show_toast("Open the 3D window from DWSIM to check the plant against a point cloud.")
	return false


func _process(_delta: float) -> void:
	if not active:
		return
	# the scene brings the hidden volumes, the map and the stations: the panel follows it
	var c = _cloud()
	var now := "" if c == null else str(c.id, "|", c.hides.size(), "|", c.stations.size(), "|", c.deviation, "|", c.deviation_text, "|", main.point_cloud.comparing, "|", main.point_cloud.clip_on)
	if now != _shown:
		_shown = now
		refresh()


# --- hidden volumes ----------------------------------------------------------------------------

func hides() -> Array:
	var c = _cloud()
	return c.hides if c != null else []


## Hides the points of the picked cloud inside the clip box; false when the clip box is off.
func hide_clip() -> bool:
	var c = _cloud()
	if c == null or not _linked():
		return false
	var box: Array = main.point_cloud.clip_in_plant()
	if box.is_empty():
		main._show_toast("Turn the clip box on and put it round what is to be hidden (Settings, Clip box).")
		return false
	if hides().size() >= main.point_cloud.MOST_HIDES:
		main._show_toast("A point cloud takes %d hidden volumes at most; restore one first." % main.point_cloud.MOST_HIDES)
		return false
	main.link.send({"type": "cloud.hide", "id": c.id, "box": box})
	# the clip box showed only what is hidden now: it goes off, and the rest of the cloud comes back
	main.point_cloud.set_clip(false, main.point_cloud.clip_box)
	return true


## Shows a hidden volume again, or all of them with -1.
func restore(index: int) -> void:
	var c = _cloud()
	if c == null or hides().is_empty() or not _linked():
		return
	var m := {"type": "cloud.restore", "id": c.id}
	if index >= 0:
		m["index"] = index
	main.link.send(m)


# --- the deviation map -------------------------------------------------------------------------

## Whether the flowsheet has a plant model that did not come from the cloud itself.
func has_model() -> bool:
	var pm = main.get("plant_model")
	if pm == null:
		return false
	var name := str(pm.info.get("name", ""))
	return name != "" and not name.to_lower().ends_with(".dwcloud")


func compare() -> void:
	var c = _cloud()
	if c == null or not _linked():
		return
	var against := "model" if _against.selected == 1 and has_model() else "flowsheet"
	main.link.send({"type": "cloud.deviation", "id": c.id, "range": _range.value / 1000.0, "against": against})


func clear_map() -> void:
	var c = _cloud()
	if c == null or not _linked():
		return
	main.link.send({"type": "cloud.deviation", "id": c.id, "clear": true})
	if main.point_cloud.color_mode == main.point_cloud.DEVIATION:
		main.point_cloud.set_color_mode(0)
		main.point_cloud._save_settings()


## What DWSIM says while it writes a map, and when it ends.
func on_status(state: String, text: String) -> void:
	if not active or _map_text == null:
		return
	if state == "comparing" or state == "compared" or (state == "failed" and text.contains("compare")):
		_map_text.text = text
	_shown = ""


# --- clashes -----------------------------------------------------------------------------------

func check() -> void:
	if busy or not _linked():
		return
	busy = true
	_clash_text.text = "Testing the new equipment and lines against the cloud..."
	_check.disabled = true
	main.link.send({"type": "cloud.clash", "tolerance": _tolerance.value / 1000.0})


func items() -> Array:
	var l = clashes.get("items", [])
	return l if l is Array else []


func on_clashes(m: Dictionary) -> void:
	busy = false
	clashes = m
	_mark = null
	if _check != null:
		_check.disabled = false
		_clash_text.text = str(m.get("text", ""))
		_clash_list.clear()
		for i in items():
			var kind := "line" if bool(i.get("line", false)) else "equipment"
			_clash_list.add_item("%s (%s): %d points inside, up to %d mm deep" % [str(i.get("tag", "")), kind, int(i.get("points", 0)), roundi(float(i.get("depth", 0.0)) * 1000.0)])
		_clash_list.visible = not items().is_empty()
	_redraw()
	clashed.emit()


## Takes the view to a clash and marks the middle of its points.
func show_clash(index: int) -> void:
	var all := items()
	if index < 0 or index >= all.size():
		return
	var at = all[index].get("at")
	if not (at is Array and at.size() == 3):
		return
	_mark = to_window(at)
	_look_at(_mark, 12.0)
	_redraw()


func _look_at(at: Vector3, size: float) -> void:
	var rig = main.rig
	rig.target = at
	rig.view_size = minf(rig.view_size, size)
	rig.apply()


func _redraw() -> void:
	_mesh.clear_surfaces()
	if not active or _mark == null:
		return
	var p: Vector3 = _mark
	_mesh.surface_begin(Mesh.PRIMITIVE_LINES)
	for axis in [Vector3(1, 0, 0), Vector3(0, 1, 0), Vector3(0, 0, 1)]:
		_mesh.surface_set_color(INK)
		_mesh.surface_add_vertex(p - axis * 0.8)
		_mesh.surface_set_color(INK)
		_mesh.surface_add_vertex(p + axis * 0.8)
	_mesh.surface_end()


# --- the places of the scanner -------------------------------------------------------------------

func stations() -> Array:
	var c = _cloud()
	return c.stations if c != null else []


func station_at(index: int):
	var all := stations()
	if index < 0 or index >= all.size():
		return null
	var at = all[index].get("at")
	return to_window(at) if at is Array and at.size() == 3 else null


## Takes the view to a place where the scanner stood.
func go(index: int) -> void:
	var at = station_at(index)
	if at == null:
		return
	if main.field_mode != null and main.field_mode.active:
		main.field_mode.stand_at(at)
		return
	_mark = at
	_look_at(at, 25.0)
	_redraw()


## The field operator starts from a place where the scanner stood.
func walk(index: int) -> void:
	var at = station_at(index)
	if at == null:
		return
	if main.link != null and main.link.is_view():
		main._show_toast("A screen of the control room looks; the field operator walks the plant.")
		return
	leave()
	main.field_mode.stand_at(at)


# --- the panel -----------------------------------------------------------------------------------

func refresh() -> void:
	if _hide_pick == null:
		return
	var c = _cloud()
	var was := _hide_pick.selected
	_hide_pick.clear()
	for h in hides():
		var half = h.get("h", [0, 0, 0])
		_hide_pick.add_item("%s (%.1f x %.1f x %.1f m)" % [str(h.get("name", "")), float(half[0]) * 2.0, float(half[1]) * 2.0, float(half[2]) * 2.0])
	var any := not hides().is_empty()
	if any:
		_hide_pick.select(clampi(was, 0, hides().size() - 1))
	else:
		_hide_pick.add_item("None")
		_hide_pick.select(0)
	_hide_pick.disabled = not any
	_restore.disabled = not any
	_restore_all.disabled = not any
	_hide_button.disabled = not main.point_cloud.clip_on

	var model := has_model()
	_against.set_item_disabled(1, not model)
	if not model and _against.selected == 1:
		_against.select(0)
	var writing: bool = main.point_cloud.comparing
	_compare.disabled = writing
	_clear.disabled = writing or c == null or c.deviation == "0"
	if not writing:
		_map_text.text = c.deviation_text if c != null and c.deviation != "0" and c.deviation_text != "" else "The cloud does not have a deviation map yet."

	was = _station_pick.selected
	_station_pick.clear()
	for s in stations():
		_station_pick.add_item("%s (%s points)" % [str(s.get("name", "")), main.point_cloud._millions(int(s.get("points", 0)))])
	any = not stations().is_empty()
	if any:
		_station_pick.select(clampi(was, 0, stations().size() - 1))
	else:
		_station_pick.add_item("The file does not say")
		_station_pick.select(0)
	_station_pick.disabled = not any
	_go.disabled = not any
	_walk.disabled = not any


func _label(text: String, width := 0.0) -> Label:
	var l := Label.new()
	l.text = text
	l.add_theme_color_override("font_color", DIM)
	l.size_flags_vertical = Control.SIZE_SHRINK_CENTER
	if width > 0.0:
		l.custom_minimum_size = Vector2(width, 0)
	return l


func _title(text: String) -> Label:
	var l := Label.new()
	l.text = text
	l.add_theme_color_override("font_color", TEXT)
	l.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	l.size_flags_vertical = Control.SIZE_SHRINK_CENTER
	return l


func _note(text: String) -> Label:
	var l := Label.new()
	l.text = text
	l.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	l.custom_minimum_size = Vector2(360, 0)
	l.add_theme_color_override("font_color", TEXT)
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


func _spin(low: float, high: float, step: float, value: float, tip: String) -> SpinBox:
	var s := SpinBox.new()
	s.min_value = low
	s.max_value = high
	s.step = step
	s.value = value
	s.suffix = " mm"
	s.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	s.size_flags_vertical = Control.SIZE_SHRINK_CENTER
	s.custom_minimum_size = Vector2(96, 0)
	s.select_all_on_focus = true
	s.tooltip_text = tip
	return s


func _row(parent: Control) -> HBoxContainer:
	var r := HBoxContainer.new()
	r.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	parent.add_child(r)
	return r


func build_panel(style: StyleBox) -> PanelContainer:
	panel = PanelContainer.new()
	panel.add_theme_stylebox_override("panel", style)
	panel.visible = false
	var v := VBoxContainer.new()
	v.custom_minimum_size = Vector2(380, 0)
	panel.add_child(v)

	var head := _row(v)
	head.add_child(_title("Existing plant"))
	head.add_child(_button("Close", "Closes the checks of the plant against its scan.", leave))

	# hidden volumes
	var r := _row(v)
	r.add_child(_label("Hidden", LABEL))
	_hide_pick = _option("The volumes of the picked cloud whose points are left out: of the drawing, of the clicks, of the clash list and of the deviation map. The flowsheet keeps them with the cloud.")
	r.add_child(_hide_pick)
	_restore = _button("Restore", "Shows the points of the volume picked beside again (Ctrl+Z takes it back).", func(): restore(_hide_pick.selected))
	r.add_child(_restore)
	r = _row(v)
	r.add_child(_label("", LABEL))
	_hide_button = _button("Hide the clip box", "Hides the points of the cloud inside the clip box: what was demolished, or what stands in the way of what is checked (Ctrl+Z takes it back). Put the clip box round it first, in Settings; the cuts by height bound it above and below.", func(): hide_clip())
	r.add_child(_hide_button)
	_restore_all = _button("Restore all", "Shows the points of every hidden volume of the cloud again (Ctrl+Z takes it back).", func(): restore(-1))
	r.add_child(_restore_all)

	# the deviation map
	v.add_child(HSeparator.new())
	r = _row(v)
	r.add_child(_label("Compare with", LABEL))
	_against = _option("What the cloud is measured against: the solids of the equipment and the lines of the flowsheet, or the triangles of the plant model the flowsheet has.")
	_against.add_item("Flowsheet")
	_against.add_item("Plant model")
	r.add_child(_against)
	r = _row(v)
	r.add_child(_label("Range", LABEL))
	_range = _spin(5.0, 10000.0, 5.0, 100.0, "The distance the colours go over: blue on the reference, red at this distance from it. A point farther than this is grey.")
	r.add_child(_range)
	_compare = _button("Compare", "DWSIM measures the distance of every point of the cloud to the reference and keeps it beside the cache of the cloud; the cloud is then coloured by it (Cloud colour, Deviation). The simulation is not changed.", compare)
	r.add_child(_compare)
	_clear = _button("Clear", "Takes the deviation map of the cloud away.", clear_map)
	r.add_child(_clear)
	_map_text = _note("")
	v.add_child(_map_text)

	# clashes
	v.add_child(HSeparator.new())
	r = _row(v)
	r.add_child(_label("Tolerance", LABEL))
	_tolerance = _spin(0.0, 5000.0, 5.0, 50.0, "A point of the cloud counts when it lies deeper than this under the surface of an object, so that what touches the plant (a support on the ground, a nozzle on a shell) is not a clash.")
	r.add_child(_tolerance)
	_check = _button("Check clashes", "Tests the new equipment and lines of the flowsheet against the clouds on show: the equipment the scan did not see, and the lines that start or end at one of them. The points of the hidden volumes are left out.", check)
	r.add_child(_check)
	_clash_text = _note("The new equipment and lines of the flowsheet have not been tested yet.")
	v.add_child(_clash_text)
	_clash_list = ItemList.new()
	_clash_list.custom_minimum_size = Vector2(360, 110)
	_clash_list.focus_mode = Control.FOCUS_NONE
	_clash_list.tooltip_text = "The objects with points of the cloud inside them, the one with the most points first. A click takes the view there."
	_clash_list.visible = false
	_clash_list.item_selected.connect(show_clash)
	v.add_child(_clash_list)

	# the places of the scanner
	v.add_child(HSeparator.new())
	r = _row(v)
	r.add_child(_label("Scan", LABEL))
	_station_pick = _option("The places where the scanner stood, when the file of the cloud says them (an E57 with the pose of each scan, a PTX).")
	r.add_child(_station_pick)
	_go = _button("Go", "Takes the view to the place where the scanner stood.", func(): go(_station_pick.selected))
	r.add_child(_go)
	_walk = _button("Walk", "The field operator starts from the place where the scanner stood, and sees the plant as the scan saw it.", func(): walk(_station_pick.selected))
	r.add_child(_walk)
	return panel
