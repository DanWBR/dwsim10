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


func _init(owner_node) -> void:
	main = owner_node


## The groups of the bars. A group with "rows" opens a menu; one with "key" runs at once. A row has
## its icon, its text, the key it presses ([keycode, shift, ctrl]) and the key as the help shows it;
## "on" tells whether a switch is on, "edit" that it changes the layout (edit mode only) and "show"
## whether it applies to this window.
func _groups() -> Array:
	var m = main
	return [
		{"id": "equipment", "bar": "left", "icon": "cube-plus", "title": "Equipment", "rows": [
			{"icon": "cube-plus", "text": "Equipment palette", "key": [KEY_P], "hint": "P", "edit": true},
			{"icon": "plug-connected", "text": "Connect nozzles", "key": [KEY_C], "hint": "C", "edit": true},
			{"icon": "trash", "text": "Delete the selection", "key": [KEY_DELETE], "hint": "Del", "edit": true},
			{"icon": "arrow-back-up", "text": "Undo", "key": [KEY_Z, false, true], "hint": "Ctrl+Z", "edit": true},
			{"icon": "arrow-forward-up", "text": "Redo", "key": [KEY_Y, false, true], "hint": "Ctrl+Y", "edit": true},
		]},
		{"id": "site", "bar": "left", "icon": "building-community", "title": "Site", "rows": [
			{"icon": "bulldozer", "text": "Build bar of the site", "key": [KEY_U], "hint": "U", "edit": true},
			{"icon": "trees", "text": "The site around the plant", "key": [KEY_O], "hint": "O",
				"on": func(): return m.site_root != null and m.site_root.visible},
			{"icon": "clipboard-list", "text": "Rounds and maintenance log", "key": [KEY_K], "hint": "K",
				"on": func(): return m.crew != null and m.crew.panel != null and m.crew.panel.visible},
		]},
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
		{"id": "walk", "bar": "bottom", "icon": "walk", "title": "Walk the plant (field operator)", "key": [KEY_F2], "hint": "F2",
			"on": func(): return m.field_mode != null and m.field_mode.active},
		{"id": "flyby", "bar": "bottom", "icon": "drone", "title": "Flyby of the plant", "key": [KEY_B], "hint": "B"},
		{"id": "follow", "bar": "bottom", "icon": "users", "title": "Follow a person", "key": [KEY_J], "hint": "J",
			"on": func(): return m.follow != null and m.follow.active},
		{"id": "chat", "bar": "bottom", "icon": "message-chatbot", "title": "Chat with the DWSIM Assistant", "key": [KEY_F12], "hint": "F12",
			"show": func(): return m.assistant_chat != null and m.assistant_chat.available},
		{"id": "help", "bar": "bottom", "icon": "keyboard", "title": "Keys and mouse", "hint": "F1"},
	]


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
		b.toggle_mode = g.has("on") or g.has("rows") or g["id"] == "help"
		b.pressed.connect(_on_bar_button.bind(b))
		buttons[str(g["id"])] = b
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
		elif g.has("rows") or id == "help":
			b.set_pressed_no_signal(_flyout_id == id)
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
	if g.has("rows") or id == "help":
		if _flyout_id == id:
			close()
		else:
			open(id)
	elif g.has("key"):
		close()
		press(g["key"])
	refresh()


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
	if id == "help":
		main.card.visible = true
		main.card.move_to_front()
		refresh()
		return
	var g: Dictionary = b.get_meta("group")
	var box := VBoxContainer.new()
	box.add_theme_constant_override("separation", 1)
	var head := Label.new()
	head.text = str(g["title"])
	head.add_theme_font_size_override("font_size", 13)
	head.add_theme_color_override("font_color", DARK)
	box.add_child(head)
	for r in g["rows"]:
		if r.has("show") and not bool((r["show"] as Callable).call()):
			continue
		box.add_child(_row(r))
	flyout.add_child(box)
	flyout.size = Vector2.ZERO
	flyout.visible = true
	flyout.move_to_front()
	refresh()


func close() -> void:
	_flyout_id = ""
	_flyout_from = null
	_rows.clear()
	if flyout != null:
		for c in flyout.get_children():
			flyout.remove_child(c)
			c.queue_free()
		flyout.visible = false
	if main.card != null:
		main.card.visible = false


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
	key.text = str(r.get("hint", ""))
	key.add_theme_font_size_override("font_size", 12)
	key.add_theme_color_override("font_color", Color(0.4, 0.45, 0.52))
	key.horizontal_alignment = HORIZONTAL_ALIGNMENT_RIGHT
	key.vertical_alignment = VERTICAL_ALIGNMENT_CENTER
	key.mouse_filter = Control.MOUSE_FILTER_IGNORE
	key.auto_translate_mode = Node.AUTO_TRANSLATE_MODE_DISABLED
	b.add_child(key)
	key.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	key.offset_right = -8
	if r.has("on"):
		b.toggle_mode = true
	b.set_meta("row", r)
	b.pressed.connect(func():
		# a switch stays in its menu, to turn on the next one; a command closes it first (so that
		# its key, Esc for one, goes to the window and not to the menu)
		if not r.has("on"):
			close()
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
	var locked: bool = bool(r.get("edit", false)) and not main.edit_mode
	b.disabled = locked
	b.tooltip_text = "Edit mode only: F3 (or the lock at the bottom) unlocks the layout." if locked else ""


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


## Places the bars in the bottom left corner and the open menu beside its button.
func layout(size: Vector2) -> void:
	left_bar.size = Vector2.ZERO
	bottom_bar.size = Vector2.ZERO
	left_bar.position = Vector2(GAP, size.y - GAP - left_bar.size.y)
	# the row starts where the column ends and shares its foot (the corner button's line)
	bottom_bar.size.y = BUTTON + 8.0
	bottom_bar.position = Vector2(left_bar.position.x + left_bar.size.x, size.y - GAP - bottom_bar.size.y)
	var menu: Control = main.card if _flyout_id == "help" else flyout
	if _flyout_id == "" or menu == null or not menu.visible or _flyout_from == null:
		return
	menu.size = Vector2.ZERO
	var from := _flyout_from
	var at: Vector2
	if from.get_parent() == _left_box:
		# beside the column, level with the button, kept above the row
		at = Vector2(left_edge() + 6.0, from.global_position.y)
		at.y = minf(at.y, bottom_bar.position.y - 6.0 - menu.size.y)
	else:
		# above the row, starting at the button
		at = Vector2(from.global_position.x, bottom_bar.position.y - 6.0 - menu.size.y)
		at.x = minf(at.x, size.x - GAP - menu.size.x)
	menu.position = Vector2(roundf(at.x), roundf(maxf(GAP, at.y)))


func _load() -> void:
	var cfg := ConfigFile.new()
	if cfg.load(SETTINGS) == OK:
		bars_shown = bool(cfg.get_value("dock", "bars_shown", true))


func _save() -> void:
	var cfg := ConfigFile.new()
	cfg.set_value("dock", "bars_shown", bars_shown)
	cfg.save(SETTINGS)
