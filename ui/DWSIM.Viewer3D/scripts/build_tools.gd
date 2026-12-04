## Building the flowsheet in the window: the equipment palette (the catalog DWSIM sends in its
## welcome), which the Equipment menu of the bars shows as categories, each opening a panel of tiles
## beside it (dock.gd, TilePanel), the place tool, which drops new equipment where the user clicks on
## the ground, and the
## connect tool, which joins the nozzles of two items with a new stream, or a nozzle to the battery
## limit with a feed or a product stream. Delete removes the selection. Everything goes to DWSIM,
## which changes the flowsheet (the 2D drawing follows) and sends the scene back.
class_name BuildTools
extends Node

enum Tool { SELECT, PLACE, CONNECT }

const PORT_RADIUS := 0.22
const PICK_PIXELS := 14.0
## The size of a tile of the palette.
const TILE := Vector2(104, 112)
## The icon of each group of the catalog in the Equipment menu.
const GROUP_ICONS := {"Pressure changers": "propeller", "Exchangers": "temperature", "Separators": "filter",
	"Mixers and splitters": "arrows-split-2", "Columns": "layout-rows", "Reactors": "flask", "Lines": "line",
	"Logical blocks": "adjustments-horizontal", "Solids": "grain", "Clean energy": "solar-panel", "Refining": "building-factory-2",
	"Biochemical": "leaf", "Premium": "star", "User models": "code", "Other": "dots", "Site": "building", "Extensions": "puzzle"}
## The order of the groups in the Equipment menu (DWSIM files the unit operations of the extensions
## under the classes of its 2D palette); a group that is not listed comes before "Site".
const GROUP_ORDER := ["Pressure changers", "Exchangers", "Separators", "Mixers and splitters", "Columns", "Reactors",
	"Lines", "Logical blocks", "Solids", "Clean energy", "Refining", "Biochemical", "Premium", "User models", "Other", "Site"]

var main: Node3D
var tool := Tool.SELECT
var place_type := ""
var place_name := ""
var place_external := ""

## The tiles of a group (or of a search), beside the Equipment menu.
var items_panel: TilePanel
## What the tool in hand does, at the bottom while it is on.
var hint_panel: PanelContainer
## The entries of the catalog: {group, name, type, external, tip, icon (a texture or null), text}.
var _entries: Array = []
var _tool_label: Label
var _ghost: MeshInstance3D
var _ports_root: Node3D
var _wire: MeshInstance3D
var _start: Dictionary = {}  # the first nozzle of a connection: id, k, i, p
var _mat_out: StandardMaterial3D
var _mat_in: StandardMaterial3D
var _mat_used: StandardMaterial3D
var _mat_hot: StandardMaterial3D
var _mat_energy: StandardMaterial3D


func _init(owner_main: Node3D) -> void:
	main = owner_main


func _ready() -> void:
	_mat_out = _flat(Color(0.2, 0.72, 0.35))
	_mat_in = _flat(Color(0.2, 0.5, 0.92))
	_mat_used = _flat(Color(0.55, 0.57, 0.6))
	_mat_hot = _flat(Color(1.0, 0.75, 0.15))
	_mat_energy = _flat(Color(0.98, 0.55, 0.1))
	_ports_root = Node3D.new()
	_ports_root.visible = false
	add_child(_ports_root)
	_ghost = MeshInstance3D.new()
	var gm := StandardMaterial3D.new()
	gm.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA
	gm.albedo_color = Color(0.24, 0.5, 0.84, 0.35)
	gm.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	var box := BoxMesh.new()
	box.size = Vector3(2, 2, 2)
	_ghost.mesh = box
	_ghost.material_override = gm
	_ghost.visible = false
	add_child(_ghost)
	_wire = MeshInstance3D.new()
	var wm := _flat(Color(1.0, 0.75, 0.15))
	wm.no_depth_test = true
	_wire.material_override = wm
	add_child(_wire)


func _flat(c: Color) -> StandardMaterial3D:
	var m := StandardMaterial3D.new()
	m.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	m.albedo_color = c
	m.no_depth_test = true
	m.render_priority = 6
	return m


# --- the palette -----------------------------------------------------------------------------

## The panel of tiles (the second level of the Equipment menu) and the strip that tells what the tool
## in hand does.
func build_panels(style: StyleBox) -> void:
	items_panel = TilePanel.new(style.duplicate(), TILE.x)
	items_panel.name = "palette_items"
	hint_panel = PanelContainer.new()
	hint_panel.name = "tool_hint"
	hint_panel.add_theme_stylebox_override("panel", style.duplicate())
	_tool_label = Label.new()
	_tool_label.add_theme_color_override("font_color", Color(0.27, 0.32, 0.38))
	_tool_label.add_theme_font_size_override("font_size", 12)
	_tool_label.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	_tool_label.custom_minimum_size = Vector2(360, 0)
	hint_panel.add_child(_tool_label)
	hint_panel.visible = false
	_update_label()


## Keeps DWSIM's catalog: {group, name, objectType} entries, with the icon (a base64 PNG) and the
## description of the 2D palette when DWSIM sends them.
func set_palette(entries: Array) -> void:
	_entries.clear()
	for e in entries:
		if not (e is Dictionary):
			continue
		var type := str(e.get("objectType", ""))
		var name := str(e.get("name", type))
		var group := str(e.get("group", ""))
		var tip := str(e.get("tip", ""))
		_entries.append({"group": group, "name": name, "type": type, "external": str(e.get("external", "")),
			"tip": tip, "icon": _icon(str(e.get("icon", ""))), "text": (name + " " + group + " " + tip).to_lower()})
	if items_panel != null and items_panel.visible:
		main.dock.close()
	main.dock.refresh()


func has_catalog() -> bool:
	return not _entries.is_empty()


## The groups of the catalog in its order, each with the icon of its row: [[group, icon]...].
func groups() -> Array:
	var out: Array = []
	var seen := {}
	for e in _entries:
		var g: String = e["group"]
		if not seen.has(g):
			seen[g] = true
			out.append([g, GROUP_ICONS.get(g, "box")])
	var rank := func(g: String) -> int:
		var i := GROUP_ORDER.find(g)
		return i if i >= 0 else GROUP_ORDER.size() - 1
	out.sort_custom(func(a, b): return rank.call(a[0]) < rank.call(b[0]))
	return out


## Fills the tiles with a group of the catalog and gives the panel to the menu.
func show_group(group: String) -> TilePanel:
	_fill(group, _entries.filter(func(e): return e["group"] == group))
	return items_panel


## Fills the tiles with the entries whose name, group or description holds every word of the
## search; null when the search is empty (the menu then closes the panel).
func search(text: String) -> TilePanel:
	var words := text.strip_edges().to_lower().split(" ", false)
	if words.is_empty():
		return null
	var found := _entries.filter(func(e):
		for w in words:
			if not (e["text"] as String).contains(w):
				return false
		return true)
	_fill(tr("Search: %s") % text.strip_edges(), found)
	return items_panel


## Enter in the search box places the entry the search narrowed the tiles down to, when there is one.
func place_only_match() -> bool:
	var left := items_panel.grid.get_children() if items_panel.visible else []
	if left.size() == 1:
		(left[0] as Button).pressed.emit()
		return true
	return false


func _fill(heading: String, list: Array) -> void:
	items_panel.clear()
	items_panel.title.text = heading
	if list.is_empty():
		var none := Label.new()
		none.text = "Nothing matches the search."
		none.add_theme_font_size_override("font_size", 12)
		none.add_theme_color_override("font_color", Color(0.4, 0.45, 0.5))
		items_panel.grid.add_child(none)
	for e in list:
		var type: String = e["type"]
		var name: String = e["name"]
		var external: String = e["external"]
		var b := Button.new()
		b.name = ("ext_" + external if external != "" else "add_" + type).validate_node_name()
		b.focus_mode = Control.FOCUS_NONE
		b.custom_minimum_size = TILE
		b.tooltip_text = e["tip"]
		b.set_meta("label", name)
		# the picture on top at a fixed size and the name under it in up to three lines, so every tile
		# has its picture and its name at the same places
		var box := VBoxContainer.new()
		box.mouse_filter = Control.MOUSE_FILTER_IGNORE
		box.add_theme_constant_override("separation", 4)
		b.add_child(box)
		box.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
		box.offset_left = 4
		box.offset_right = -4
		box.offset_top = 6
		box.offset_bottom = -4
		var pic := TextureRect.new()
		pic.mouse_filter = Control.MOUSE_FILTER_IGNORE
		pic.expand_mode = TextureRect.EXPAND_IGNORE_SIZE
		pic.stretch_mode = TextureRect.STRETCH_KEEP_ASPECT_CENTERED
		pic.custom_minimum_size = Vector2(0, 40)
		var icon = e["icon"]
		if icon == null:
			icon = main.dock.icon(GROUP_ICONS.get(e["group"], "box"))
			pic.modulate = Color(0.16, 0.2, 0.26)
		pic.texture = icon
		box.add_child(pic)
		var label := Label.new()
		label.mouse_filter = Control.MOUSE_FILTER_IGNORE
		label.text = name
		label.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
		label.horizontal_alignment = HORIZONTAL_ALIGNMENT_CENTER
		label.max_lines_visible = 3
		label.text_overrun_behavior = TextServer.OVERRUN_TRIM_ELLIPSIS
		label.custom_minimum_size = Vector2(1, 0)
		label.add_theme_font_size_override("font_size", 12)
		label.add_theme_color_override("font_color", Color(0.16, 0.2, 0.26))
		box.add_child(label)
		# the menu closes first, so the next click goes to the ground
		b.pressed.connect(func():
			main.dock.close()
			start_place(type, name, external))
		items_panel.grid.add_child(b)


## A palette icon from its base64 PNG, or null.
func _icon(base64: String) -> Texture2D:
	if base64 == "":
		return null
	var image := Image.new()
	if image.load_png_from_buffer(Marshalls.base64_to_raw(base64)) != OK:
		return null
	return ImageTexture.create_from_image(image)


# --- tools -----------------------------------------------------------------------------------

func set_tool(t: Tool) -> void:
	tool = t
	_start = {}
	_wire.mesh = null
	_ghost.visible = false
	_ports_root.visible = t == Tool.CONNECT
	if t == Tool.CONNECT:
		refresh_ports()
	_update_label()


func start_place(type: String, name: String, external := "") -> void:
	place_type = type
	place_name = name
	place_external = external
	set_tool(Tool.PLACE)


func _update_label() -> void:
	if _tool_label == null:
		return
	hint_panel.visible = tool != Tool.SELECT
	match tool:
		Tool.PLACE:
			_tool_label.text = tr("Click on the ground to place the %s (Esc cancels).") % place_name
		Tool.CONNECT:
			if _start.is_empty():
				_tool_label.text = "Click a nozzle (green: outlet, blue: inlet, orange: energy), then another nozzle, or the ground for a feed or a product stream."
			else:
				_tool_label.text = tr("Now click the other nozzle, or the ground for a product stream (Esc cancels).") if str(_start["k"]).ends_with("out") \
					else tr("Now click the other nozzle, or the ground for a feed stream (Esc cancels).")
		_:
			_tool_label.text = ""


func delete_selection() -> void:
	var ids := []
	for id in main.selected:
		if not str(id).begins_with("line#"):
			ids.append(id)
	if not ids.is_empty():
		main.link.send({"type": "delete", "ids": ids})


## The nozzles of every item, coloured by kind; refreshed with every new scene while connecting.
func refresh_ports() -> void:
	for c in _ports_root.get_children():
		c.queue_free()
	if tool != Tool.CONNECT:
		return
	for id in main.entries.keys():
		var e: Dictionary = main.entries[id]
		if e["kind"] != "item":
			continue
		for p in e["data"].get("ports", []):
			var mi := MeshInstance3D.new()
			var s := SphereMesh.new()
			s.radius = PORT_RADIUS
			s.height = PORT_RADIUS * 2.0
			s.radial_segments = 12
			s.rings = 6
			mi.mesh = s
			var k := str(p.get("k"))
			mi.material_override = _mat_used if bool(p.get("used", false)) else (_mat_energy if k.begins_with("e") else (_mat_out if k == "out" else _mat_in))
			mi.position = SceneBuilder.vec(p.get("p"))
			mi.set_meta("port", {"id": id, "k": str(p.get("k")), "i": int(p.get("i", 0)), "used": bool(p.get("used", false))})
			_ports_root.add_child(mi)


func _port_at(screen: Vector2) -> MeshInstance3D:
	var cam: Camera3D = main.rig.camera
	var best: MeshInstance3D = null
	var best_d := PICK_PIXELS
	for mi in _ports_root.get_children():
		var d := cam.unproject_position(mi.global_position).distance_to(screen)
		if d < best_d:
			best_d = d
			best = mi
	return best


func _ground(screen: Vector2):
	var cam: Camera3D = main.rig.camera
	var dir := cam.project_ray_normal(screen)
	if absf(dir.y) < 0.05:
		return null
	return Plane(Vector3.UP, 0.0).intersects_ray(cam.project_ray_origin(screen), dir)


## Handles the input of the place and connect tools, and Delete; true when it took the event.
func handle(event: InputEvent) -> bool:
	if event is InputEventKey and event.pressed and not event.echo:
		var k := (event as InputEventKey).keycode
		match k:
			KEY_ESCAPE:
				if tool != Tool.SELECT:
					set_tool(Tool.SELECT)
					return true
			KEY_C:
				set_tool(Tool.SELECT if tool == Tool.CONNECT else Tool.CONNECT)
				return true
			KEY_P:
				# the palette is the Equipment menu of the bars
				if main.dock.is_open("equipment"):
					main.dock.close()
				else:
					main.dock.open("equipment")
				main.dock.refresh()
				return true
			KEY_DELETE:
				delete_selection()
				return true
		return false
	if tool == Tool.SELECT:
		return false
	if event is InputEventMouseMotion:
		var at := (event as InputEventMouseMotion).position
		if tool == Tool.PLACE:
			var g = _ground(at)
			_ghost.visible = g != null
			if g != null:
				_ghost.position = Vector3(snappedf(g.x, 0.5), 1.0, snappedf(g.z, 0.5))
		elif tool == Tool.CONNECT:
			for mi in _ports_root.get_children():
				mi.scale = Vector3.ONE
			var hot := _port_at(at)
			if hot != null:
				hot.scale = Vector3.ONE * 1.6
			_draw_wire(at)
		return false
	if event is InputEventMouseButton and event.pressed:
		var mb := event as InputEventMouseButton
		if mb.button_index == MOUSE_BUTTON_RIGHT:
			set_tool(Tool.SELECT)
			return true
		if mb.button_index != MOUSE_BUTTON_LEFT:
			return false
		if tool == Tool.PLACE:
			var g = _ground(mb.position)
			if g != null:
				var add := {"type": "add", "objectType": place_type,
					"x": roundf(snappedf(g.x, 0.5) * 1000.0), "y": roundf(-snappedf(g.z, 0.5) * 1000.0), "z": 0, "rot": 0}
				if place_external != "":
					add["external"] = place_external
				main.link.send(add)
				if not mb.shift_pressed:
					set_tool(Tool.SELECT)
			return true
		if tool == Tool.CONNECT:
			_click_connect(mb.position)
			return true
	if event is InputEventMouseButton and not event.pressed and tool != Tool.SELECT:
		return (event as InputEventMouseButton).button_index == MOUSE_BUTTON_LEFT
	return false


func _click_connect(at: Vector2) -> void:
	var hit := _port_at(at)
	if _start.is_empty():
		if hit == null:
			main._show_toast("Click a nozzle to start a connection.")
			return
		var p: Dictionary = hit.get_meta("port")
		if p["used"]:
			main._show_toast("That nozzle already carries a stream.")
			return
		_start = p.duplicate()
		_start["at"] = hit.global_position
		_update_label()
		return
	var m := {"type": "connect"}
	var energy := str(_start["k"]).begins_with("e")
	var outward := str(_start["k"]).ends_with("out")
	if energy:
		m["energy"] = true
	if hit == null:
		if _ground(at) == null:
			return
		# the ground: a product stream from an outlet, a feed stream to an inlet
		if outward:
			m["from"] = _start["id"]
			m["fromPort"] = _start["i"]
		else:
			m["to"] = _start["id"]
			m["toPort"] = _start["i"]
	else:
		var p: Dictionary = hit.get_meta("port")
		var pk := str(p["k"])
		if p["used"] or p["id"] == _start["id"] or pk.begins_with("e") != energy or pk.ends_with("out") == outward:
			main._show_toast("Join an outlet to a free inlet of another item, material to material, energy to energy.")
			return
		var out_p: Dictionary = _start if outward else p
		var in_p: Dictionary = p if outward else _start
		m["from"] = out_p["id"]
		m["fromPort"] = out_p["i"]
		m["to"] = in_p["id"]
		m["toPort"] = in_p["i"]
	main.link.send(m)
	_start = {}
	_wire.mesh = null
	_update_label()


func _draw_wire(at: Vector2) -> void:
	if _start.is_empty():
		_wire.mesh = null
		return
	var end = null
	var hot := _port_at(at)
	if hot != null:
		end = hot.global_position
	else:
		end = _ground(at)
	if end == null:
		return
	var im := ImmediateMesh.new()
	im.surface_begin(Mesh.PRIMITIVE_LINES)
	im.surface_add_vertex(_start["at"])
	im.surface_add_vertex(end)
	im.surface_end()
	_wire.mesh = im
