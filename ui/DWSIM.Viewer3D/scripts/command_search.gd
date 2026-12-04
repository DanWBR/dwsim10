## The command search of the window (Ctrl+K, or the magnifier of the bottom row): one box that
## finds every command of the menus of the bars (with its menu and its key), the categories and
## the objects of the Equipment and Site menus, and the objects of the plant by their tags. The
## arrows move through the results, Enter runs the one that is lit, a click runs any of them, and Esc
## or a click outside closes the box.
class_name CommandSearch
extends PanelContainer

const WIDTH := 560.0
const ROW_H := 30.0
const MAX_RESULTS := 12
const DARK := UiTheme.DARK
const GREY := UiTheme.GREY
const LIT := Color(UiTheme.ACCENT, 0.18)

var main
var field: LineEdit
var list: VBoxContainer
var empty: Label
## the results on show: [{icon, text, where, hint, edit, run}]
var results: Array = []
## the result Enter runs
var current := 0


func _init(owner_node) -> void:
	main = owner_node
	name = "command_search"


func build(hud: CanvasLayer) -> void:
	add_theme_stylebox_override("panel", main._panel_style())
	main._glass(self, WIDTH)
	var box := VBoxContainer.new()
	box.add_theme_constant_override("separation", 4)
	add_child(box)
	field = LineEdit.new()
	field.name = "CommandSearchField"
	field.placeholder_text = "Search commands, equipment and tags"
	field.clear_button_enabled = true
	field.custom_minimum_size = Vector2(WIDTH - 16.0, 34.0)
	field.add_theme_font_size_override("font_size", 14)
	field.add_theme_color_override("font_placeholder_color", GREY)
	field.add_theme_color_override("clear_button_color", DARK)
	# the magnifier inside the box, on the left
	for st_name in ["normal", "focus"]:
		var st: StyleBox = main._light_theme().get_stylebox(st_name, "LineEdit")
		if st != null:
			var mine := st.duplicate() as StyleBox
			mine.content_margin_left = 34
			field.add_theme_stylebox_override(st_name, mine)
	var glass := TextureRect.new()
	glass.texture = main.dock.icon("search")
	glass.expand_mode = TextureRect.EXPAND_IGNORE_SIZE
	glass.stretch_mode = TextureRect.STRETCH_KEEP_ASPECT_CENTERED
	glass.modulate = GREY
	glass.mouse_filter = Control.MOUSE_FILTER_IGNORE
	field.add_child(glass)
	glass.set_anchors_and_offsets_preset(Control.PRESET_CENTER_LEFT)
	glass.offset_left = 9
	glass.offset_right = 27
	glass.offset_top = -9
	glass.offset_bottom = 9
	field.text_changed.connect(func(t: String): _show(t))
	field.text_submitted.connect(func(_t): run(current))
	field.gui_input.connect(_field_key)
	box.add_child(field)
	list = VBoxContainer.new()
	list.add_theme_constant_override("separation", 1)
	box.add_child(list)
	empty = Label.new()
	empty.text = "Nothing matches the search."
	empty.add_theme_font_size_override("font_size", 13)
	empty.add_theme_color_override("font_color", GREY)
	empty.visible = false
	box.add_child(empty)
	visible = false
	hud.add_child(self)


func is_open() -> bool:
	return visible


func open() -> void:
	main.dock.close()
	visible = true
	move_to_front()
	field.text = ""
	_show("")
	field.grab_focus()


func close() -> void:
	if not visible:
		return
	visible = false
	field.release_focus()


func toggle() -> void:
	if visible:
		close()
	else:
		open()


## Ctrl+K opens and closes the box; a click outside it closes it.
func handle(event: InputEvent) -> bool:
	if event is InputEventKey and event.pressed and not event.echo:
		var k := event as InputEventKey
		if k.keycode == KEY_K and (k.ctrl_pressed or k.meta_pressed):
			toggle()
			return true
	if visible and event is InputEventMouseButton and event.pressed:
		if not get_global_rect().has_point((event as InputEventMouseButton).position):
			close()
			return true
	return false


func _field_key(ev: InputEvent) -> void:
	if not (ev is InputEventKey) or not ev.pressed:
		return
	var k := ev as InputEventKey
	match k.keycode:
		KEY_DOWN:
			_light(mini(current + 1, results.size() - 1))
		KEY_UP:
			_light(maxi(current - 1, 0))
		KEY_ESCAPE:
			if field.text != "":
				field.clear()
				_show("")
			else:
				close()
		KEY_K:
			if k.ctrl_pressed or k.meta_pressed:
				close()
			else:
				return
		_:
			return
	field.accept_event()


## Everything the box can find, in the order of the bars: the commands of each menu, the menus
## themselves, the objects of the palette and the objects of the plant.
func commands() -> Array:
	var out := []
	var d = main.dock
	for g in d._groups():
		var id := str(g["id"])
		if g.has("show") and not bool((g["show"] as Callable).call()):
			continue
		var title := str(g["title"])
		var where := "Left bar" if g["bar"] == "left" else "Bottom row"
		# what the row shows of where it is, in the language of the window
		var where_text := tr("Left bar") if g["bar"] == "left" else tr("Bottom row")
		if g.has("rows") or g.has("panel"):
			out.append({"icon": str(g["icon"]), "text": title, "where": where + ", menu", "hint": str(g.get("hint", "")),
				"where_text": tr("%s, menu") % where_text, "run": _open_menu.bind(id)})
		elif g.has("action") or g.has("key"):
			var tip := title
			out.append({"icon": str(g["icon"]), "text": tip, "where": where, "hint": str(g.get("hint", "")),
				"where_text": where_text, "run": _bar_button.bind(id)})
		if not g.has("rows") or id == "hidden":
			continue
		for r in d._rows_of(g):
			if r.has("sep") or r.has("search"):
				continue
			if r.has("show") and not bool((r["show"] as Callable).call()):
				continue
			var hint = r.get("hint", "")
			var e := {"icon": str(r["icon"]), "text": str(r["text"]), "where": title, "where_text": tr(title),
				"hint": str((hint as Callable).call() if hint is Callable else hint), "edit": bool(r.get("edit", false))}
			if r.has("sub"):
				var text := str(r["text"])
				e["run"] = _open_row.bind(id, text)
			elif r.has("action"):
				e["run"] = r["action"]
			elif r.has("key"):
				var key: Array = r["key"]
				e["run"] = d.press.bind(key)
			else:
				continue
			out.append(e)
	# the objects of the palette: a click puts one in the hand, as its tile does
	var tools = main.tools
	if tools != null and main.link != null and not (main.link.is_field() or main.link.is_view()):
		for p in tools._entries:
			var type: String = p["type"]
			var pname: String = p["name"]
			var external: String = p["external"]
			out.append({"icon": BuildTools.GROUP_ICONS.get(p["group"], "box"), "text": tr("Place %s") % pname, "where": "Equipment, " + str(p["group"]),
				"where_text": tr("Equipment, %s") % tr(str(p["group"])),
				"hint": "", "edit": true, "find": str(p["text"]),
				"run": tools.start_place.bind(type, pname, external)})
	# the objects of the plant, by their tags: a click selects and centres the object
	for oid in main.entries.keys():
		var en: Dictionary = main.entries[oid]
		var tag := str(en["data"].get("tag", ""))
		if tag == "" or (en["data"].has("site") and en.get("label") == null):
			continue
		var kind := str(en.get("kind", "item"))
		var where := "Line on the plant" if kind == "line" else "On the plant"
		var where_text := tr("Line on the plant") if kind == "line" else tr("On the plant")
		var obj_id := str(oid)
		out.append({"icon": "line" if kind == "line" else "cube", "text": tag, "where": where, "where_text": where_text, "hint": "",
			"run": _select.bind(obj_id)})
	return out


func _open_menu(id: String) -> void:
	main.dock.open(id)
	main.dock.refresh()


func _bar_button(id: String) -> void:
	main.dock._on_bar_button(main.dock.buttons[id])


func _open_row(id: String, text: String) -> void:
	main.dock.open_row(id, text)
	main.dock.refresh()


func _select(id: String) -> void:
	main._set_selection([id], true)
	main._focus(id)


## The results of a search: every word of it must be in the text, the menu or the description;
## a text that starts with a word comes first, then one with a word that starts with it, then the
## rest, each in the order of the bars. An empty search lists the menus and the plant.
func search(text: String) -> Array:
	var words := text.strip_edges().to_lower().split(" ", false)
	var all := commands()
	if words.is_empty():
		return all.filter(func(e): return str(e["where"]).ends_with("menu"))
	var scored := []
	var i := 0
	for e in all:
		i += 1
		# the words of the window's language and the English ones both find a command
		var t := tr(str(e["text"])).to_lower()
		var hay := t + " " + str(e["text"]).to_lower() + " " + str(e["where"]).to_lower() + " " + str(e.get("where_text", "")).to_lower() \
			+ " " + str(e.get("find", "")) + " " + str(e["hint"]).to_lower()
		var score := 0
		var ok := true
		for w in words:
			if not hay.contains(w):
				ok = false
				break
			if t.begins_with(w):
				score += 0
			elif t.contains(" " + w) or t.contains("-" + w):
				score += 1
			elif t.contains(w):
				score += 2
			else:
				score += 4
		if ok:
			scored.append([score, i, e])
	scored.sort_custom(func(a, b): return a[0] < b[0] or (a[0] == b[0] and a[1] < b[1]))
	return scored.map(func(s): return s[2])


func _show(text: String) -> void:
	for c in list.get_children():
		list.remove_child(c)
		c.queue_free()
	results = search(text)
	# as many rows as fit between the top of the box and the bottom row of icons
	var room: float = main.dock.bottom_bar.position.y - _top() - 60.0
	var rows := clampi(int(room / (ROW_H + 1.0)), 3, MAX_RESULTS)
	results = results.slice(0, rows)
	for k in results.size():
		list.add_child(_row(results[k], k))
	empty.visible = results.is_empty()
	current = 0
	_light(0)
	size = Vector2.ZERO


func _row(e: Dictionary, k: int) -> Button:
	var b := Button.new()
	b.focus_mode = Control.FOCUS_NONE
	b.text = str(e["text"])
	b.icon = main.dock.icon(str(e["icon"]))
	b.alignment = HORIZONTAL_ALIGNMENT_LEFT
	b.text_overrun_behavior = TextServer.OVERRUN_TRIM_ELLIPSIS
	b.custom_minimum_size = Vector2(WIDTH - 16.0, ROW_H)
	b.theme_type_variation = &"MenuRow"
	# the menu it belongs to and its key, at the right end
	var side := Label.new()
	side.text = str(e.get("where_text", e["where"])) + (("   " + str(e["hint"])) if str(e["hint"]) != "" else "")
	if bool(e.get("edit", false)) and not main.edit_mode:
		side.text += "   " + tr("(edit mode)")
	# the column of the menu is as wide as its text (up to 60 % of the row), so the name of the
	# command gives way when a language has longer names
	var side_w := clampf(get_theme_font("font", "Label").get_string_size(side.text, HORIZONTAL_ALIGNMENT_LEFT, -1, 12).x + 4.0, 80.0, WIDTH * 0.6)
	# the row of the menus, with room on the right for the menu and the key
	var plain := (UiTheme.theme().get_stylebox("normal", "MenuRow") as StyleBoxFlat).duplicate() as StyleBoxFlat
	plain.content_margin_right = side_w + 20.0
	var lit := plain.duplicate() as StyleBoxFlat
	lit.bg_color = LIT
	b.set_meta("plain", plain)
	b.set_meta("lit", lit)
	for s in ["normal", "pressed", "focus"]:
		b.add_theme_stylebox_override(s, plain)
	b.add_theme_stylebox_override("hover", lit)
	b.add_theme_stylebox_override("hover_pressed", lit)
	# the lit row says which one Enter runs: its text stays dark under the mouse too
	for c in ["font_hover_color", "icon_hover_color"]:
		b.add_theme_color_override(c, DARK)
	side.add_theme_font_size_override("font_size", 12)
	side.add_theme_color_override("font_color", GREY)
	side.horizontal_alignment = HORIZONTAL_ALIGNMENT_RIGHT
	side.vertical_alignment = VERTICAL_ALIGNMENT_CENTER
	side.text_overrun_behavior = TextServer.OVERRUN_TRIM_ELLIPSIS
	side.mouse_filter = Control.MOUSE_FILTER_IGNORE
	side.auto_translate_mode = Node.AUTO_TRANSLATE_MODE_DISABLED
	b.add_child(side)
	side.set_anchors_and_offsets_preset(Control.PRESET_RIGHT_WIDE)
	side.offset_left = -(side_w + 8.0)
	side.offset_right = -8
	b.pressed.connect(func(): run(k))
	b.mouse_entered.connect(func(): _light(k))
	return b


func _light(k: int) -> void:
	current = k
	var rows := list.get_children()
	for i in rows.size():
		var b := rows[i] as Button
		b.add_theme_stylebox_override("normal", b.get_meta("lit" if i == k else "plain"))


## Runs a result: the box closes first, so that what the command opens takes the keys. A command
## that changes the layout only says how to edit while the layout is locked.
func run(k: int) -> void:
	if k < 0 or k >= results.size():
		return
	var e: Dictionary = results[k]
	close()
	if bool(e.get("edit", false)) and not main.edit_mode:
		main._show_toast("Simulation mode: the layout is locked. Press F3 to edit it.")
		return
	(e["run"] as Callable).call()
	main.dock.refresh()


func _top() -> float:
	return main.dock.top_band + 8.0


func _process(_delta: float) -> void:
	if not visible:
		return
	var view: Vector2 = main._viewport_size()
	var w := size.x * scale.x
	position = Vector2(roundf((view.x - w) / 2.0), roundf(_top()))
