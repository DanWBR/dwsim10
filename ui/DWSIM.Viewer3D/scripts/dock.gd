## The bars of the window, as in a planetarium or a city builder: a column of icons down the left
## edge and a row of icons along the bottom, which meet at a button in the bottom left corner. The
## corner button shows and hides the two bars (the choice is kept between runs, in user://dock.cfg).
##
## An icon of the left bar opens a menu beside the bar with what the user puts or sees in the scene
## (equipment, the site, the layers, the surroundings); an icon of the bottom bar opens what the user
## does now (the selection, the views, the help) or runs a mode at once (edit, walk, flyby, follow,
## the assistant). A menu row does what its key does: the window gets the key, so a row and its
## key never behave apart. Only one menu is open at a time; Esc, a click on the scene or a second
## click on its icon closes it.
##
## The texts are English and go through Godot's translation (the controls translate their own text),
## so that a language added under res://locales shows here without changes to this script.
extends Node

## The side of a button of the bars, and the gap around the bars.
const BUTTON := 36.0
const ICON := 22
const GAP := 12.0
const ROW_W := 290.0
const ROW_H := 28.0
const DARK := Color(0.16, 0.2, 0.26)
const BLUE := Color(0.05, 0.3, 0.6)
const SETTINGS := "user://dock.cfg"

var main
## The column of the left edge, with the corner button at its foot.
var left_bar: PanelContainer
## The row along the bottom, from the corner to the right.
var bottom_bar: PanelContainer
var corner: Button
## The menu open beside a bar, or null.
var flyout: PanelContainer
var _flyout_id := ""
var _flyout_from: Button
var _left_box: VBoxContainer
var _bottom_box: HBoxContainer
var bars_shown := true
## id -> the button of the bars
var buttons := {}
var _icons := {}
var _rows: Array = []
## The groups that ask to be looked at.
var _attention := {}
## The second level of the open menu (the tiles of a category) and the row that opened it.
var sub: Control
var _sub_from: Control
## The search box of the open menu, when it has one.
var _search: LineEdit


func _init(owner_node) -> void:
	main = owner_node


## The groups of the bars. A group with "rows" opens a menu; one with "key" runs at once. A row has
## its icon, its text, the key it presses ([keycode, shift, ctrl]) and the key as the help shows it;
## "on" tells whether a switch is on, "edit" that it changes the layout (edit mode only) and "show"
## whether it applies to this window.
func _groups() -> Array:
	var m = main
	return [
		{"id": "equipment", "bar": "left", "icon": "cube-plus", "title": "Equipment", "hint": "P", "rows": _equipment_rows,
			"show": func(): return m.link == null or not (m.link.is_field() or m.link.is_view())},
		{"id": "site", "bar": "left", "icon": "building-community", "title": "Site", "hint": "U", "rows": _site_rows},
		{"id": "layers", "bar": "left", "icon": "stack-2", "title": "Layers", "rows": [
			{"icon": "tag", "text": "All labels", "key": [KEY_L], "hint": "L",
				"on": func(): return m.surroundings != null and m.surroundings.all_labels},
			{"icon": "numbers", "text": "Values on the plant", "key": [KEY_V], "hint": "V",
				"on": func(): return m.values_root != null and m.values_root.visible},
			{"icon": "gauge", "text": "Live gauges and twin labels", "key": [KEY_H], "hint": "H",
				"on": func(): return m.live != null and m.live.shown, "show": func(): return m.live != null},
			{"icon": "wall", "text": "Insulation", "key": [KEY_I], "hint": "I",
				"on": func(): return m.insulation_root != null and m.insulation_root.visible},
			{"icon": "building-bridge", "text": "Pipe rack", "key": [KEY_R], "hint": "R",
				"on": func(): return m.rack_root != null and m.rack_root.visible},
			{"icon": "grid-4x4", "text": "Grid", "key": [KEY_G], "hint": "G",
				"on": func(): return m.grid != null and m.grid.visible},
			{"icon": "player-play", "text": "Animation", "key": [KEY_A], "hint": "A",
				"on": func(): return m.animate},
		]},
		{"id": "environment", "bar": "left", "icon": "sun", "title": "Surroundings", "rows": [
			{"icon": "moon", "text": "Night", "key": [KEY_N], "hint": "N",
				"on": func(): return m.surroundings != null and m.surroundings._night},
			{"icon": "cloud-rain", "text": "Next weather", "key": [KEY_W], "hint": "W"},
			{"icon": "volume", "text": "Sound", "key": [KEY_M], "hint": "M",
				"on": func(): return m.surroundings != null and m.surroundings.sound_on},
		]},
		{"id": "edit", "bar": "bottom", "icon": "lock", "title": "Edit mode", "key": [KEY_F3], "hint": "F3",
			"on": func(): return m.edit_mode},
		{"id": "selection", "bar": "bottom", "icon": "click", "title": "Selection", "rows": [
			{"icon": "edit", "text": "Open the editor", "key": [KEY_ENTER], "hint": "Enter"},
			{"icon": "focus-centered", "text": "Frame the selection", "key": [KEY_F, true], "hint": "Shift+F"},
			{"icon": "sparkles", "text": "Ask the DWSIM Assistant", "key": [KEY_ENTER, true], "hint": "Shift+Enter",
				"show": func(): return m.ask_button != null and m.ask_button.visible},
			{"icon": "rotate-clockwise", "text": "Turn the selection", "key": [KEY_T], "hint": "T", "edit": true},
			{"icon": "rotate", "text": "Turn it back", "key": [KEY_T, true], "hint": "Shift+T", "edit": true},
			{"icon": "arrow-bar-up", "text": "Raise 0.5 m", "key": [KEY_PAGEUP], "hint": "PgUp", "edit": true},
			{"icon": "arrow-bar-down", "text": "Lower 0.5 m", "key": [KEY_PAGEDOWN], "hint": "PgDn", "edit": true},
			{"icon": "x", "text": "Clear the selection", "key": [KEY_ESCAPE], "hint": "Esc"},
		]},
		{"id": "view", "bar": "bottom", "icon": "cube", "title": "View", "rows": [
			{"icon": "box", "text": "Isometric, south-east", "key": [KEY_1], "hint": "1"},
			{"icon": "box", "text": "Isometric, south-west", "key": [KEY_2], "hint": "2"},
			{"icon": "box", "text": "Isometric, north-west", "key": [KEY_3], "hint": "3"},
			{"icon": "box", "text": "Isometric, north-east", "key": [KEY_4], "hint": "4"},
			{"icon": "layout-grid", "text": "Plan", "key": [KEY_5], "hint": "5"},
			{"icon": "square", "text": "Front", "key": [KEY_6], "hint": "6"},
			{"icon": "square", "text": "Right side", "key": [KEY_7], "hint": "7"},
			{"icon": "rotate", "text": "Turn 90 degrees left", "key": [KEY_Q], "hint": "Q"},
			{"icon": "rotate-clockwise", "text": "Turn 90 degrees right", "key": [KEY_E], "hint": "E"},
			{"icon": "maximize", "text": "Fit the plant", "key": [KEY_F], "hint": "F"},
			{"icon": "zoom-in", "text": "Zoom in", "key": [KEY_EQUAL], "hint": "+"},
			{"icon": "zoom-out", "text": "Zoom out", "key": [KEY_MINUS], "hint": "-"},
		]},
		{"id": "hidden", "bar": "bottom", "icon": "tag-off", "title": "Labels hidden for lack of room",
			"rows": func(): return m.hidden_label_rows(), "badge": func(): return m.hidden_labels.size(),
			"show": func(): return not m.hidden_labels.is_empty()},
		{"id": "walk", "bar": "bottom", "icon": "walk", "title": "Walk the plant (field operator)", "key": [KEY_F2], "hint": "F2",
			"on": func(): return m.field_mode != null and m.field_mode.active},
		{"id": "flyby", "bar": "bottom", "icon": "drone", "title": "Flyby of the plant", "key": [KEY_B], "hint": "B"},
		{"id": "follow", "bar": "bottom", "icon": "users", "title": "Follow a person", "key": [KEY_J], "hint": "J",
			"on": func(): return m.follow != null and m.follow.active},
		{"id": "chat", "bar": "bottom", "icon": "message-chatbot", "title": "Chat with the DWSIM Assistant", "key": [KEY_F12], "hint": "F12",
			"show": func(): return m.assistant_chat != null and m.assistant_chat.available},
		{"id": "round", "bar": "bottom", "icon": "clipboard-check", "title": "Round from the twin",
			"panel": func(): return m.twin3d.round_panel if m.twin3d != null else null,
			"show": func(): return m.twin3d != null and not m.twin3d.round.is_empty()},
		{"id": "fold", "bar": "bottom", "icon": "arrows-minimize", "title": "Fold the panels down to their titles",
			"action": func(): m.toggle_panels()},
		{"id": "search", "bar": "bottom", "icon": "search", "title": "Search the commands, the equipment and the tags", "hint": "Ctrl+K",
			"action": func(): m.command_search.open()},
		{"id": "help", "bar": "bottom", "icon": "keyboard", "title": "Keys and mouse", "hint": "F1",
			"panel": func(): return m.card},
	]


## The Equipment menu: the search, the groups of DWSIM's catalog (each opens its tiles beside the
## menu) and the commands of the flowsheet.
func _equipment_rows() -> Array:
	var m = main
	var rows: Array = []
	if m.tools != null and m.tools.has_catalog():
		rows.append({"search": true, "edit": true})
		for g in m.tools.groups():
			var name: String = g[0]
			rows.append({"icon": g[1], "text": name, "edit": true, "sub": func(): return m.tools.show_group(name)})
		rows.append({"sep": true})
	rows.append_array([
		{"icon": "plug-connected", "text": "Connect nozzles", "key": [KEY_C], "hint": "C", "edit": true},
		{"icon": "trash", "text": "Delete the selection", "key": [KEY_DELETE], "hint": "Del", "edit": true},
		{"icon": "arrow-back-up", "text": "Undo", "key": [KEY_Z, false, true], "hint": "Ctrl+Z", "edit": true},
		{"icon": "arrow-forward-up", "text": "Redo", "key": [KEY_Y, false, true], "hint": "Ctrl+Y", "edit": true},
	])
	return rows


## The Site menu: the categories of objects (each opens its tiles beside the menu), the bulldozer,
## the budget, and what shows around the plant.
func _site_rows() -> Array:
	var m = main
	var rows: Array = []
	var sb = m.site_builder
	if sb != null:
		for c in sb.categories():
			var cat: String = c
			rows.append({"icon": SiteBuilder.ICONS.get(cat, "box"), "text": cat, "edit": true,
				"sub": func(): return sb.show_category(cat)})
		rows.append({"sep": true})
		rows.append({"icon": "bulldozer", "text": "Demolish", "edit": true, "action": func(): sb.start_demolish()})
		rows.append({"icon": "coin", "text": "Site budget", "hint": func(): return SiteBuilder.money(sb.cost_total()),
			"on": func(): return sb.budget_panel.visible,
			"action": func(): sb.budget_panel.visible = not sb.budget_panel.visible})
	rows.append_array([
		{"icon": "trees", "text": "The site around the plant", "key": [KEY_O], "hint": "O",
			"on": func(): return m.site_root != null and m.site_root.visible},
		{"icon": "clipboard-list", "text": "Rounds and maintenance log", "key": [KEY_K], "hint": "K",
			"on": func(): return m.crew != null and m.crew.panel != null and m.crew.panel.visible},
	])
	return rows


func icon(name: String) -> Texture2D:
	if not _icons.has(name):
		var path := "res://assets/icons/%s.svg" % name
		_icons[name] = load(path) if ResourceLoader.exists(path) else null
	return _icons[name]


func _bar_style(left: bool) -> StyleBoxFlat:
	var s: StyleBoxFlat = main._panel_style()
	s.set_content_margin_all(4)
	# the two bars make one L: the column has a square corner where the row starts
	if left:
		s.corner_radius_bottom_right = 0
	else:
		s.corner_radius_top_left = 0
		s.corner_radius_bottom_left = 0
		s.border_width_left = 0
	return s


func _button_box(bg: Color) -> StyleBoxFlat:
	var s := StyleBoxFlat.new()
	s.bg_color = bg
	s.set_corner_radius_all(6)
	s.set_content_margin_all((BUTTON - ICON) / 2.0)
	return s


## A square button of the bars with its icon, tinted dark (blue under the mouse and when on).
func _bar_button(icon_name: String, tip: String) -> Button:
	var b := Button.new()
	b.focus_mode = Control.FOCUS_NONE
	b.icon = icon(icon_name)
	b.icon_alignment = HORIZONTAL_ALIGNMENT_CENTER
	b.expand_icon = true
	b.custom_minimum_size = Vector2(BUTTON, BUTTON)
	b.tooltip_text = tip
	b.add_theme_stylebox_override("normal", _button_box(Color(1, 1, 1, 0)))
	b.add_theme_stylebox_override("hover", _button_box(Color(0.24, 0.5, 0.84, 0.14)))
	b.add_theme_stylebox_override("pressed", _button_box(Color(0.24, 0.5, 0.84, 0.26)))
	b.add_theme_stylebox_override("hover_pressed", _button_box(Color(0.24, 0.5, 0.84, 0.32)))
	b.add_theme_stylebox_override("focus", StyleBoxEmpty.new())
	b.add_theme_color_override("icon_normal_color", DARK)
	b.add_theme_color_override("icon_hover_color", BLUE)
	b.add_theme_color_override("icon_pressed_color", BLUE)
	b.add_theme_color_override("icon_hover_pressed_color", BLUE)
	b.add_theme_color_override("icon_disabled_color", Color(DARK, 0.35))
	return b


func build(hud: CanvasLayer) -> void:
	_load()
	left_bar = PanelContainer.new()
	left_bar.name = "dock_left"
	left_bar.add_theme_stylebox_override("panel", _bar_style(true))
	main._glass(left_bar, 0.0)
	_left_box = VBoxContainer.new()
	_left_box.add_theme_constant_override("separation", 2)
	left_bar.add_child(_left_box)
	bottom_bar = PanelContainer.new()
	bottom_bar.name = "dock_bottom"
	bottom_bar.add_theme_stylebox_override("panel", _bar_style(false))
	main._glass(bottom_bar, 0.0)
	_bottom_box = HBoxContainer.new()
	_bottom_box.add_theme_constant_override("separation", 2)
	bottom_bar.add_child(_bottom_box)
	for g in _groups():
		var tip := str(g["title"]) + (("  (" + str(g["hint"]) + ")") if g.has("hint") else "")
		var b := _bar_button(str(g["icon"]), tip)
		b.name = "dock_" + str(g["id"])
		b.set_meta("group", g)
		# a switch and a menu show whether they are on (open)
		b.toggle_mode = g.has("on") or g.has("rows") or g.has("panel")
		b.pressed.connect(_on_bar_button.bind(b))
		buttons[str(g["id"])] = b
		if g.has("badge"):
			b.add_child(_badge())
		if g["bar"] == "left":
			_left_box.add_child(b)
		else:
			_bottom_box.add_child(b)
	var sep := HSeparator.new()
	sep.name = "dock_corner_rule"
	_left_box.add_child(sep)
	corner = _bar_button("menu-2", "Show or hide the bars")
	corner.name = "dock_corner"
	corner.pressed.connect(func(): set_bars_shown(not bars_shown))
	_left_box.add_child(corner)
	hud.add_child(left_bar)
	hud.add_child(bottom_bar)
	flyout = PanelContainer.new()
	flyout.name = "dock_menu"
	flyout.add_theme_stylebox_override("panel", main._panel_style())
	main._glass(flyout, ROW_W + 20.0)
	flyout.visible = false
	hud.add_child(flyout)
	_show_bars(bars_shown)


## Shows or hides the two bars (the corner button stays), and keeps the choice.
func set_bars_shown(on: bool) -> void:
	_show_bars(on)
	_save()


func _show_bars(on: bool) -> void:
	bars_shown = on
	for c in _left_box.get_children():
		if c != corner:
			(c as Control).visible = on
	bottom_bar.visible = on
	if not on:
		close()
	refresh()


## The buttons that apply to this window show; the switches show whether they are on.
func refresh() -> void:
	for id in buttons.keys():
		var b: Button = buttons[id]
		var g: Dictionary = b.get_meta("group")
		if bars_shown:
			b.visible = not g.has("show") or bool((g["show"] as Callable).call())
		if g.has("on"):
			b.set_pressed_no_signal(bool((g["on"] as Callable).call()))
		elif g.has("rows") or g.has("panel"):
			b.set_pressed_no_signal(_flyout_id == id)
		if g.has("badge"):
			var n := int((g["badge"] as Callable).call())
			(b.get_node("badge") as Label).text = str(n) if n < 100 else "99+"
		# a group that asks to be looked at (a new round of the twin) is tinted until it opens
		b.add_theme_stylebox_override("normal", _button_box(Color(0.92, 0.6, 0.08, 0.35) if _attention.has(id) else Color(1, 1, 1, 0)))
	if buttons.has("edit"):
		var e: Button = buttons["edit"]
		e.icon = icon("pencil" if main.edit_mode else "lock")
		e.tooltip_text = "Edit mode: the layout can change. Click (or F3) to lock it." if main.edit_mode \
			else "Simulation mode: the layout is locked. Click (or F3) to edit it."
	for r in _rows:
		_refresh_row(r)


func _on_bar_button(b: Button) -> void:
	var g: Dictionary = b.get_meta("group")
	var id := str(g["id"])
	if g.has("rows") or g.has("panel"):
		if _flyout_id == id:
			close()
		else:
			open(id)
	elif g.has("action"):
		close()
		(g["action"] as Callable).call()
	elif g.has("key"):
		close()
		press(g["key"])
	refresh()


## The count at the top right corner of a button of the bars (the labels hidden for lack of room).
func _badge() -> Label:
	var l := Label.new()
	l.name = "badge"
	l.add_theme_font_size_override("font_size", 12)
	l.add_theme_color_override("font_color", Color.WHITE)
	var st := StyleBoxFlat.new()
	st.bg_color = Color(0.75, 0.3, 0.05)
	st.set_corner_radius_all(8)
	st.content_margin_left = 4
	st.content_margin_right = 4
	l.add_theme_stylebox_override("normal", st)
	l.mouse_filter = Control.MOUSE_FILTER_IGNORE
	l.auto_translate_mode = Node.AUTO_TRANSLATE_MODE_DISABLED
	l.set_anchors_preset(Control.PRESET_TOP_RIGHT)
	l.grow_horizontal = Control.GROW_DIRECTION_BEGIN
	l.offset_top = -2.0
	l.offset_right = 2.0
	return l


## Gives the window a key, as if the user pressed it.
func press(key: Array) -> void:
	var ev := InputEventKey.new()
	ev.keycode = key[0]
	ev.physical_keycode = key[0]
	ev.pressed = true
	ev.shift_pressed = key.size() > 1 and bool(key[1])
	ev.ctrl_pressed = key.size() > 2 and bool(key[2])
	main._unhandled_input(ev)
	refresh()


## Opens the menu of a group beside its button ("help" shows the card of the keys).
func open(id: String) -> void:
	close()
	var b: Button = buttons.get(id)
	if b == null:
		return
	_flyout_id = id
	_flyout_from = b
	_attention.erase(id)
	var g: Dictionary = b.get_meta("group")
	if g.has("panel"):
		var panel: Control = (g["panel"] as Callable).call()
		if panel != null:
			panel.visible = true
			panel.move_to_front()
		refresh()
		return
	var box := VBoxContainer.new()
	box.add_theme_constant_override("separation", 1)
	var head := Label.new()
	head.text = str(g["title"])
	head.add_theme_font_size_override("font_size", 13)
	head.add_theme_color_override("font_color", DARK)
	box.add_child(head)
	for r in _rows_of(g):
		if r.has("show") and not bool((r["show"] as Callable).call()):
			continue
		if r.has("sep"):
			box.add_child(HSeparator.new())
		elif r.has("search"):
			box.add_child(_search_row(r))
		else:
			box.add_child(_row(r))
	flyout.add_child(box)
	flyout.size = Vector2.ZERO
	flyout.visible = true
	flyout.move_to_front()
	refresh()


## The rows of a group's menu (a list, or a Callable that makes it when the menu opens).
func _rows_of(g: Dictionary) -> Array:
	var rows = g.get("rows", [])
	return (rows as Callable).call() if rows is Callable else rows


func close() -> void:
	_close_sub()
	_flyout_id = ""
	_flyout_from = null
	_search = null
	_rows.clear()
	if flyout != null:
		for c in flyout.get_children():
			flyout.remove_child(c)
			c.queue_free()
		flyout.visible = false
	for id in buttons.keys():
		var g: Dictionary = (buttons[id] as Button).get_meta("group")
		if g.has("panel"):
			var panel = (g["panel"] as Callable).call()
			if panel != null and is_instance_valid(panel):
				(panel as Control).visible = false


## The panel or the list of the open menu.
func _menu_panel() -> Control:
	if _flyout_id == "" or not buttons.has(_flyout_id):
		return null
	var g: Dictionary = (buttons[_flyout_id] as Button).get_meta("group")
	if g.has("panel"):
		return (g["panel"] as Callable).call()
	return flyout


## Tints the icon of a group until the user opens it (a new round of the twin), and says so.
func call_attention(id: String, message := "") -> void:
	if not buttons.has(id) or _flyout_id == id:
		return
	_attention[id] = true
	if message != "":
		main._show_toast(message)
	refresh()


func is_open(id := "") -> bool:
	return _flyout_id != "" if id == "" else _flyout_id == id


## A row of a menu: a flat button with the icon and the text, and the key at its right end.
func _row(r: Dictionary) -> Button:
	var b := Button.new()
	b.focus_mode = Control.FOCUS_NONE
	b.flat = false
	b.text = str(r["text"])
	b.icon = icon(str(r["icon"]))
	b.alignment = HORIZONTAL_ALIGNMENT_LEFT
	b.custom_minimum_size = Vector2(ROW_W, ROW_H)
	b.add_theme_constant_override("icon_max_width", 18)
	b.add_theme_constant_override("h_separation", 10)
	b.add_theme_font_size_override("font_size", 13)
	var plain := _button_box(Color(1, 1, 1, 0))
	plain.content_margin_left = 8
	plain.content_margin_right = 8
	plain.content_margin_top = 4
	plain.content_margin_bottom = 4
	var lit := plain.duplicate() as StyleBoxFlat
	lit.bg_color = Color(0.24, 0.5, 0.84, 0.14)
	var on := plain.duplicate() as StyleBoxFlat
	on.bg_color = Color(0.24, 0.5, 0.84, 0.24)
	b.add_theme_stylebox_override("normal", plain)
	b.add_theme_stylebox_override("hover", lit)
	b.add_theme_stylebox_override("pressed", on)
	b.add_theme_stylebox_override("hover_pressed", on)
	b.add_theme_stylebox_override("disabled", plain)
	b.add_theme_stylebox_override("focus", StyleBoxEmpty.new())
	for c in ["font_color", "font_pressed_color", "font_hover_pressed_color", "font_focus_color"]:
		b.add_theme_color_override(c, DARK)
	b.add_theme_color_override("font_hover_color", BLUE)
	b.add_theme_color_override("font_disabled_color", Color(DARK, 0.4))
	for c in ["icon_normal_color", "icon_pressed_color", "icon_hover_pressed_color", "icon_focus_color"]:
		b.add_theme_color_override(c, DARK)
	b.add_theme_color_override("icon_hover_color", BLUE)
	b.add_theme_color_override("icon_disabled_color", Color(DARK, 0.35))
	var key := Label.new()
	var hint = r.get("hint", "")
	key.text = str((hint as Callable).call() if hint is Callable else hint)
	key.add_theme_font_size_override("font_size", 12)
	key.add_theme_color_override("font_color", Color(0.4, 0.45, 0.52))
	key.horizontal_alignment = HORIZONTAL_ALIGNMENT_RIGHT
	key.vertical_alignment = VERTICAL_ALIGNMENT_CENTER
	key.mouse_filter = Control.MOUSE_FILTER_IGNORE
	key.auto_translate_mode = Node.AUTO_TRANSLATE_MODE_DISABLED
	b.add_child(key)
	key.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	key.offset_right = -8
	if r.has("sub"):
		# a category: the arrow at its right end says it opens a panel beside the menu
		key.text = ""
		var arrow := TextureRect.new()
		arrow.texture = icon("chevron-right")
		arrow.expand_mode = TextureRect.EXPAND_IGNORE_SIZE
		arrow.stretch_mode = TextureRect.STRETCH_KEEP_ASPECT_CENTERED
		arrow.modulate = Color(0.4, 0.45, 0.52)
		arrow.mouse_filter = Control.MOUSE_FILTER_IGNORE
		b.add_child(arrow)
		arrow.set_anchors_and_offsets_preset(Control.PRESET_CENTER_RIGHT)
		arrow.offset_left = -24
		arrow.offset_right = -8
		arrow.offset_top = -8
		arrow.offset_bottom = 8
	if r.has("on") or r.has("sub"):
		b.toggle_mode = true
	b.set_meta("row", r)
	b.pressed.connect(func():
		if r.has("sub"):
			if sub != null and _sub_from == b:
				_close_sub()
			else:
				open_sub(b, (r["sub"] as Callable).call())
			refresh()
			return
		# a switch stays in its menu, to turn on the next one; a command closes it first (so that
		# its key, Esc for one, goes to the window and not to the menu)
		if not r.has("on"):
			close()
		if r.has("action"):
			(r["action"] as Callable).call()
			refresh()
		else:
			press(r["key"]))
	_rows.append(b)
	_refresh_row(b)
	return b


func _refresh_row(b: Button) -> void:
	if not is_instance_valid(b):
		return
	var r: Dictionary = b.get_meta("row")
	if r.has("on"):
		b.set_pressed_no_signal(bool((r["on"] as Callable).call()))
	elif r.has("sub"):
		b.set_pressed_no_signal(sub != null and _sub_from == b)
	if r.get("hint") is Callable:
		var key := b.get_child(0) as Label
		if key != null:
			key.text = str((r["hint"] as Callable).call())
	var locked: bool = bool(r.get("edit", false)) and not main.edit_mode
	b.disabled = locked
	b.tooltip_text = "Edit mode only: F3 (or the lock at the bottom) unlocks the layout." if locked else ""


## Opens the second level of the menu beside a row: the panel of tiles its owner filled.
func open_sub(from: Control, panel: Control) -> void:
	if sub != null and sub != panel and is_instance_valid(sub):
		sub.visible = false
	sub = panel
	_sub_from = from
	if panel == null:
		return
	panel.visible = true
	panel.move_to_front()


func _close_sub() -> void:
	if sub != null and is_instance_valid(sub):
		sub.visible = false
	sub = null
	_sub_from = null


## Opens a group's menu and the row of it with a text, as a click on the two would (an offline
## messages file opens the Site menu on a category this way).
func open_row(id: String, text: String) -> void:
	if not is_open(id):
		open(id)
	for b in _rows:
		if is_instance_valid(b) and (b as Button).text == text and not (b as Button).disabled:
			if not (sub != null and _sub_from == b):
				(b as Button).pressed.emit()
			return


## The row of a search box: it narrows the tiles of every group to what the user types (shown beside
## the menu); Enter places the only match, Esc clears it.
func _search_row(r: Dictionary) -> LineEdit:
	var e := LineEdit.new()
	e.name = "PaletteSearch"
	e.placeholder_text = "Search equipment (name or function)"
	e.clear_button_enabled = true
	e.custom_minimum_size = Vector2(ROW_W, ROW_H)
	e.add_theme_color_override("clear_button_color", DARK)
	e.add_theme_color_override("font_placeholder_color", Color(0.4, 0.45, 0.52))
	e.add_theme_font_size_override("font_size", 13)
	# the magnifier inside the box, on the left, drawn at the size of the row's icons
	for st_name in ["normal", "focus", "read_only"]:
		var st: StyleBox = main._light_theme().get_stylebox("focus" if st_name == "focus" else "normal", "LineEdit")
		if st != null:
			var mine := st.duplicate() as StyleBox
			mine.content_margin_left = 32
			e.add_theme_stylebox_override(st_name, mine)
	var glass := TextureRect.new()
	glass.texture = icon("search")
	glass.expand_mode = TextureRect.EXPAND_IGNORE_SIZE
	glass.stretch_mode = TextureRect.STRETCH_KEEP_ASPECT_CENTERED
	glass.modulate = Color(0.4, 0.45, 0.52)
	glass.mouse_filter = Control.MOUSE_FILTER_IGNORE
	e.add_child(glass)
	glass.set_anchors_and_offsets_preset(Control.PRESET_CENTER_LEFT)
	glass.offset_left = 9
	glass.offset_right = 25
	glass.offset_top = -8
	glass.offset_bottom = 8
	e.editable = not (bool(r.get("edit", false)) and not main.edit_mode)
	e.text_changed.connect(func(t: String):
		var panel = main.tools.search(t)
		if panel == null:
			_close_sub()
		else:
			open_sub(e, panel)
		refresh())
	e.text_submitted.connect(func(_t):
		if main.tools.place_only_match():
			e.release_focus())
	e.gui_input.connect(func(ev: InputEvent):
		if ev is InputEventKey and ev.pressed and (ev as InputEventKey).keycode == KEY_ESCAPE:
			e.accept_event()
			if e.text != "":
				e.clear()
				_close_sub()
			else:
				e.release_focus()
				close()
			refresh())
	_search = e
	return e


## Esc and a click on the scene close an open menu (and stop there); F1 opens and closes the help.
func handle(event: InputEvent) -> bool:
	if event is InputEventKey and event.pressed and not event.echo:
		var k := event as InputEventKey
		if k.keycode == KEY_F1:
			if is_open("help"):
				close()
			else:
				open("help")
			refresh()
			return true
		if k.keycode == KEY_ESCAPE and is_open():
			close()
			refresh()
			return true
	if event is InputEventMouseButton and event.pressed and is_open() \
			and (event as InputEventMouseButton).button_index in [MOUSE_BUTTON_LEFT, MOUSE_BUTTON_RIGHT]:
		close()
		refresh()
		return true
	return false


## The right edge of the left bar (where the panels of the left side start).
func left_edge() -> float:
	return left_bar.position.x + left_bar.size.x * left_bar.scale.x if left_bar.visible else 0.0


## The top of the bottom bar, for the panels whose width [x0, x1] crosses it; else the bottom of
## the window. A panel stands GAP above what it returns.
func floor_at(x0: float, x1: float, size: Vector2) -> float:
	var r := Rect2(left_bar.position, left_bar.size)
	var top := size.y
	if x0 < r.end.x and x1 > r.position.x:
		top = minf(top, r.position.y)
	if bottom_bar.visible:
		var b := Rect2(bottom_bar.position, bottom_bar.size)
		if x0 < b.end.x and x1 > b.position.x:
			top = minf(top, b.position.y)
	return top


## The vertical middle of the bottom bar, for a control that stands beside it on its line.
func bottom_middle() -> float:
	return bottom_bar.position.y + bottom_bar.size.y / 2.0


func bottom_end() -> float:
	return bottom_bar.position.x + bottom_bar.size.x if bottom_bar.visible else left_edge()


## The narrowest a panel of the top gets beside the title strip; narrower, it goes under the strip.
const TOP_MIN := 360.0

## Where the left column of panels starts and ends, as the last layout left them (for the panels
## that stand beside the column, such as the chat).
var column_top := GAP
## The bottom of the band at the top (the title strip and the panels beside it), where a message of
## the window can show without covering them.
var top_band := GAP
var column_right := 0.0


## Places everything the window shows over the plant, on every frame: the bars, the open menu and
## the panels of each region that main.dock_regions() names, in the order it gives them.
##
## - "title": the title strip, at the top left beside the column of icons.
## - "top": beside the title strip when the room there is wide enough (else under the strip); a
##   panel with the meta "dock_fit" (a Callable taking a width) fits itself to the room.
## - "right": down the right edge from the top, each one shrunk to the room it has.
## - "bottom_right": up from the bottom, left of the view cube.
## - "bar": on the line of the bottom row of icons, right of it, when it fits there (its meta
##   "dock_need" gives the narrowest it gets); else it joins the bottom centre.
## - "bottom": up from the bottom, in the middle.
## - "left": down the left side under the title; "left_bottom": up from the bottom of that side.
##   The two share the column and shrink alike when the window is short; the panels with the meta
##   "dock_match" take the width of the widest of them.
func layout(size: Vector2) -> void:
	_place_bars(size)
	var R: Dictionary = main.dock_regions()
	var lx := left_edge() + GAP
	# the view cube and the panels of the bottom right corner, up from the bottom
	var cube: Control = main.view_cube
	cube.position = Vector2(size.x - GAP - cube.size.x, size.y - GAP - cube.size.y)
	var br_y := size.y - GAP
	for p in _shown(R.get("bottom_right", [])):
		var x: float = cube.position.x - GAP - p.size.x
		br_y = minf(br_y, floor_at(x, x + p.size.x, size) - GAP)
		p.position = Vector2(roundf(x), roundf(br_y - p.size.y))
		br_y = p.position.y - GAP
	var right_floor := minf(cube.position.y, br_y + GAP) - GAP
	# the right column, down from the top
	var y := GAP
	var right_w := 0.0
	for p in _shown(R.get("right", [])):
		main._fit(p, Vector2(size.x * 0.45, maxf(right_floor - y, 60.0)))
		var w: float = p.size.x * p.scale.x
		p.position = Vector2(roundf(size.x - GAP - w), roundf(y))
		y += p.size.y * p.scale.y + GAP
		right_w = maxf(right_w, w)
	var right_edge := size.x - GAP - (right_w + GAP if right_w > 0.0 else 0.0)
	# the title strip
	var top_y := GAP
	var title: Control = R.get("title")
	if title != null and title.visible:
		main.fit_title(right_edge - lx)
		title.position = Vector2(lx, GAP)
		top_y = GAP + title.size.y + GAP
	# the panels of the top: beside the strip, or under it
	top_band = top_y
	for p in _shown(R.get("top", [])):
		var left: float = (title.position.x + title.size.x + GAP) if title != null and title.visible else lx
		if right_edge - left >= TOP_MIN:
			_fit_width(p, right_edge - left)
			p.position = Vector2(roundf(left + maxf(0.0, (right_edge - left - p.size.x) / 2.0)), GAP)
			top_band = maxf(top_band, GAP + p.size.y + GAP)
		else:
			_fit_width(p, right_edge - lx)
			p.position = Vector2(lx, top_y)
			top_y += p.size.y + GAP
			top_band = maxf(top_band, top_y)
	var left_bottom := _shown(R.get("left_bottom", []))
	_column(_shown(R.get("left", [])), left_bottom, lx, top_y, size)
	# what stands on the bottom of the window already: the cube, the corner on the right and the
	# bottom of the left column
	var blocks: Array = [Rect2(cube.position, cube.size)]
	for p in _shown(R.get("bottom_right", [])) + left_bottom:
		blocks.append(Rect2(p.position, p.size * p.scale))
	# the bar line, right of the bottom row; a panel that does not fit there joins the bottom centre
	var bottom: Array = []
	for p in _shown(R.get("bar", [])):
		var tl := bottom_end() + GAP
		var line := Rect2(tl, bottom_bar.position.y, size.x - tl, bottom_bar.size.y)
		var tr := size.x - GAP
		for b in blocks:
			if (b as Rect2).intersects(line) and (b as Rect2).position.x > tl:
				tr = minf(tr, (b as Rect2).position.x - GAP)
		var need: float = float((p.get_meta("dock_need") as Callable).call()) if p.has_meta("dock_need") else p.get_combined_minimum_size().x
		if bottom_bar.visible and tr - tl >= need:
			_fit_width(p, tr - tl)
			p.position = Vector2(roundf(tl + maxf(0.0, (tr - tl - p.size.x) / 2.0)), roundf(bottom_middle() - p.size.y / 2.0))
			blocks.append(Rect2(p.position, p.size))
		else:
			_fit_width(p, minf(size.x - 2.0 * GAP, 720.0))
			bottom.append(p)
	# the bottom centre, up from what stands under it: in the middle of the room right of the left
	# column, shrunk when wider than that room
	bottom.append_array(_shown(R.get("bottom", [])))
	var room_l := maxf(column_right, left_edge()) + GAP
	var room := size.x - GAP - room_l
	var by := INF
	for p in bottom:
		p.scale = Vector2.ONE
		if p.size.x > room:
			main._fit(p, Vector2(room, p.size.y))
		var pw: float = p.size.x * p.scale.x
		var x: float = room_l + maxf(0.0, (room - pw) / 2.0)
		var fy := floor_at(x, x + pw, size)
		for b in blocks:
			if (b as Rect2).position.x < x + pw and (b as Rect2).end.x > x:
				fy = minf(fy, (b as Rect2).position.y)
		by = minf(by, fy - GAP)
		p.position = Vector2(roundf(x), roundf(by - p.size.y * p.scale.y))
		by = p.position.y - GAP
	_place_menu(size)


## The panels in a list that show (a list may hold nulls and freed panels).
func _shown(list: Array) -> Array:
	var out := []
	for p in list:
		if p != null and is_instance_valid(p) and (p as Control).visible:
			out.append(p)
	return out


## Gives a panel a width: its own "dock_fit" when it has one, else no wider than the room.
func _fit_width(p: Control, room: float) -> void:
	if p.has_meta("dock_fit"):
		(p.get_meta("dock_fit") as Callable).call(room)
	else:
		p.size = Vector2.ZERO
		if p.size.x > room:
			main._fit(p, Vector2(room, p.size.y))


## The left column: the first list down from the top, the second up from the bottom (above the
## bottom row of icons), all of them shrunk alike when the room is short.
func _column(down: Array, up: Array, x: float, top: float, size: Vector2) -> void:
	var width: float = main.PANEL_W
	for p in down + up:
		if p.has_meta("dock_match"):
			var pc := p as PanelContainer
			var st := pc.get_theme_stylebox("panel")
			width = maxf(width, (pc.get_child(0) as Control).get_combined_minimum_size().x + (st.get_minimum_size().x if st != null else 0.0))
	var tall := 0.0
	var gaps := 0.0
	var widest := 0.0
	for p in down + up:
		var pc := p as Control
		if pc.has_meta("dock_match"):
			if pc.custom_minimum_size.x != width or pc.size.x != width:
				pc.custom_minimum_size.x = width
				pc.size = Vector2(width, 0.0)
			elif pc.size.y > pc.get_combined_minimum_size().y + 0.5:
				# wider, a wrapped text takes fewer lines: the panel comes down to its height
				pc.size.y = pc.get_combined_minimum_size().y
		tall += pc.size.y
		gaps += GAP
		widest = maxf(widest, pc.size.x)
	var fy := floor_at(x, x + widest, size)
	var s := clampf(minf((fy - top - gaps) / maxf(tall, 1.0), size.x * 0.45 / maxf(widest, 1.0)), 0.5, 1.0)
	column_top = top
	column_right = x + widest * s if widest > 0.0 else x - GAP
	var y := top
	for p in down:
		var pc := p as Control
		pc.scale = Vector2(s, s)
		pc.position = Vector2(x, roundf(y))
		y += pc.size.y * s + GAP
	y = fy - GAP
	for p in up:
		var pc := p as Control
		pc.scale = Vector2(s, s)
		pc.position = Vector2(x, roundf(y - pc.size.y * s))
		y = pc.position.y - GAP


## The bars in the bottom left corner: the row starts where the column ends and shares its foot
## (the corner button's line).
func _place_bars(size: Vector2) -> void:
	left_bar.size = Vector2.ZERO
	bottom_bar.size = Vector2.ZERO
	left_bar.position = Vector2(GAP, size.y - GAP - left_bar.size.y)
	bottom_bar.size.y = BUTTON + 8.0
	bottom_bar.position = Vector2(left_bar.position.x + left_bar.size.x, size.y - GAP - bottom_bar.size.y)


## The open menu beside its button: right of the column for an icon of the column, above the row
## for an icon of the row.
func _place_menu(size: Vector2) -> void:
	var menu := _menu_panel()
	if _flyout_id == "" or menu == null or not menu.visible or _flyout_from == null:
		return
	if menu == main.card:
		main._fit(menu, Vector2(size.x - left_edge() - 2.0 * GAP, bottom_bar.position.y - 2.0 * GAP))
	else:
		menu.scale = Vector2.ONE
		menu.size = Vector2.ZERO
		# a long menu in a short window gets smaller, so that it stays above the bottom row
		var room_h := bottom_bar.position.y - 6.0 - GAP
		if menu.size.y > room_h:
			main._fit(menu, Vector2(size.x, room_h))
	var w: float = menu.size.x * menu.scale.x
	var h: float = menu.size.y * menu.scale.y
	var from := _flyout_from
	var at: Vector2
	if from.get_parent() == _left_box:
		at = Vector2(left_edge() + 6.0, from.global_position.y)
		at.y = minf(at.y, bottom_bar.position.y - 6.0 - h)
	else:
		at = Vector2(from.global_position.x, bottom_bar.position.y - 6.0 - h)
		at.x = minf(at.x, size.x - GAP - w)
	menu.position = Vector2(roundf(at.x), roundf(maxf(GAP, at.y)))
	_place_sub(menu, size)


## The second level beside the menu, its top on the line of the row that opened it, fitted to the room
## right of the menu and above the bottom row of icons.
func _place_sub(menu: Control, size: Vector2) -> void:
	if sub == null or not is_instance_valid(sub) or not sub.visible or _sub_from == null or not is_instance_valid(_sub_from):
		return
	var x := menu.position.x + menu.size.x * menu.scale.x + 4.0
	var floor_y := bottom_bar.position.y - 6.0 if bottom_bar.visible else size.y - GAP
	var room := Vector2(size.x - GAP - x, floor_y - GAP)
	if sub is TilePanel:
		(sub as TilePanel).fit(room)
	else:
		sub.size = Vector2.ZERO
		main._fit(sub, room)
	var h: float = sub.size.y * sub.scale.y
	var y := _sub_from.global_position.y - 8.0
	y = minf(y, floor_y - h)
	sub.position = Vector2(roundf(x), roundf(maxf(GAP, y)))


func _load() -> void:
	var cfg := ConfigFile.new()
	if cfg.load(SETTINGS) == OK:
		bars_shown = bool(cfg.get_value("dock", "bars_shown", true))


func _save() -> void:
	var cfg := ConfigFile.new()
	cfg.set_value("dock", "bars_shown", bars_shown)
	cfg.save(SETTINGS)
