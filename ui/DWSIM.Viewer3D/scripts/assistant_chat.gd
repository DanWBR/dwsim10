## The chat with the DWSIM Assistant inside the 3D window (main.gd): a panel with the conversation,
## an input line and a Send button, which talks to the assistant's server itself over its WebSocket,
## the same way the assistant's page does. DWSIM gives the address of the server (with the
## session's token) through the link when the panel opens; the address is kept in memory only.
## Every question carries a short note with what the user sees in the window (the selection, the
## field operator), so that the assistant answers about it. "Open in DWSIM" hands the selection to
## the assistant's page in the DWSIM window, for a long answer, a report or a file.
extends Node

const PANEL_W := 400.0
## The most messages the panel keeps; the older ones leave it (the assistant keeps the conversation).
const MAX_ITEMS := 120

var main: Node
var panel: PanelContainer
## Whether the window can talk to the assistant itself (the welcome says so).
var available := false
## off: not connected; endpoint: waiting for DWSIM's address; connecting; ready; busy: a turn runs.
var state := "off"
## What the window sent to the assistant and what it showed (for the self-test).
var sent: Array = []
var shown: Array = []

var _ws: WebSocketPeer
var _language := "en"
var _queue: Array = []
var _list: VBoxContainer
var _scroll: ScrollContainer
var _status: Label
var _edit: LineEdit
var _send: Button
var _confirm_row: HBoxContainer
var _confirm_label: Label
## The answer being written: its text and the label that shows it.
var _answer := ""
var _answer_label: RichTextLabel
var _dirty := false
var _to_bottom := 0
var _was_open := false
## Where the panel stood when it connected: the stored conversation goes there, above the question
## that was asked while it connected.
var _mark_child := 0
var _mark_shown := 0


func _init(owner_main: Node) -> void:
	main = owner_main


func build_ui(parent: Node) -> void:
	panel = PanelContainer.new()
	panel.name = "assistant_chat"
	panel.add_theme_stylebox_override("panel", main._panel_style())
	main._glass(panel, PANEL_W)
	panel.visible = false
	var box := VBoxContainer.new()
	box.add_theme_constant_override("separation", 6)
	panel.add_child(box)

	var head := HBoxContainer.new()
	head.add_theme_constant_override("separation", 6)
	box.add_child(head)
	var title := Label.new()
	title.text = "DWSIM Assistant"
	title.add_theme_font_size_override("font_size", 14)
	title.vertical_alignment = VERTICAL_ALIGNMENT_CENTER
	# as tall as the buttons, so that the centres of the row are on one line
	title.size_flags_vertical = Control.SIZE_FILL
	title.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	head.add_child(title)
	var in_dwsim := Button.new()
	in_dwsim.name = "open_in_dwsim"
	in_dwsim.text = "Open in DWSIM"
	in_dwsim.focus_mode = Control.FOCUS_NONE
	in_dwsim.tooltip_text = "Opens the assistant's page in the DWSIM window with a question about the selection, for a long answer, a report or a file."
	in_dwsim.pressed.connect(func() -> void: main.ask_in_dwsim())
	head.add_child(in_dwsim)
	var close_b := Button.new()
	close_b.name = "close_chat"
	close_b.text = "Close"
	close_b.focus_mode = Control.FOCUS_NONE
	close_b.tooltip_text = "Closes the panel (F12 opens it again); the conversation stays."
	close_b.pressed.connect(close)
	head.add_child(close_b)

	_scroll = ScrollContainer.new()
	_scroll.size_flags_vertical = Control.SIZE_EXPAND_FILL
	_scroll.horizontal_scroll_mode = ScrollContainer.SCROLL_MODE_DISABLED
	box.add_child(_scroll)
	_list = VBoxContainer.new()
	_list.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	_list.add_theme_constant_override("separation", 8)
	_scroll.add_child(_list)

	_status = Label.new()
	_status.name = "chat_status"
	_status.add_theme_color_override("font_color", Color(0.4, 0.45, 0.5))
	_status.add_theme_font_size_override("font_size", 11)
	_status.text_overrun_behavior = TextServer.OVERRUN_TRIM_ELLIPSIS
	box.add_child(_status)

	_confirm_row = HBoxContainer.new()
	_confirm_row.add_theme_constant_override("separation", 6)
	_confirm_row.visible = false
	box.add_child(_confirm_row)
	_confirm_label = Label.new()
	_confirm_label.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	_confirm_label.vertical_alignment = VERTICAL_ALIGNMENT_CENTER
	_confirm_label.size_flags_vertical = Control.SIZE_FILL
	_confirm_label.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	_confirm_row.add_child(_confirm_label)
	for yes in [true, false]:
		var b := Button.new()
		b.name = "confirm_yes" if yes else "confirm_no"
		b.text = "Save" if yes else "Don't save"
		b.focus_mode = Control.FOCUS_NONE
		b.pressed.connect(func() -> void: _answer_confirm(yes))
		_confirm_row.add_child(b)

	var row := HBoxContainer.new()
	row.add_theme_constant_override("separation", 6)
	box.add_child(row)
	_edit = LineEdit.new()
	_edit.name = "chat_input"
	_edit.placeholder_text = "Ask about the plant, then Enter (Esc leaves the box)"
	_edit.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	_edit.text_submitted.connect(func(t: String) -> void: submit(t))
	_edit.gui_input.connect(func(event: InputEvent) -> void:
		if event is InputEventKey and (event as InputEventKey).pressed and (event as InputEventKey).keycode == KEY_ESCAPE:
			_edit.release_focus()
			_edit.accept_event())
	row.add_child(_edit)
	_send = Button.new()
	_send.name = "chat_send"
	_send.text = "Send"
	_send.focus_mode = Control.FOCUS_NONE
	_send.custom_minimum_size = Vector2(64, 0)
	_send.pressed.connect(func() -> void:
		if state == "busy":
			stop()
		else:
			submit(_edit.text))
	row.add_child(_send)
	parent.add_child(panel)
	_update_status()


func is_open() -> bool:
	return panel != null and panel.visible


## Whether the user is typing in the panel: the keys of the window and of the field operator wait.
func typing() -> bool:
	return is_open() and _edit.has_focus()


## Opens the panel, connects to the assistant when it isn't connected and asks the question, when
## there is one.
func open(question := "") -> void:
	panel.visible = true
	_was_open = true
	if state == "off":
		_connect()
	if question.strip_edges() != "":
		submit(question)
	else:
		_edit.grab_focus()


func close() -> void:
	panel.visible = false
	_edit.release_focus()


func toggle() -> void:
	if is_open():
		close()
	else:
		open()


## Sends a question to the assistant, with a note of what the window shows; it waits for the
## connection when the panel is still connecting.
func submit(text: String) -> void:
	text = text.strip_edges()
	if text == "":
		return
	if state == "busy":
		main._show_toast("The assistant is still answering; Stop ends the answer.")
		return
	_edit.text = ""
	_add_user(text)
	if state != "ready":
		_queue.append(text)
		if state == "off":
			_connect()
		return
	_send_question(text)


## Ends the answer that is being written.
func stop() -> void:
	if state == "busy" and _ws != null:
		_ws.send_text(JSON.stringify({"type": "cancel"}))


## The address of the assistant from DWSIM, or why it can't be reached.
func on_endpoint(m: Dictionary) -> void:
	if m.has("error") or str(m.get("url", "")) == "":
		state = "off"
		_queue.clear()
		_add_note("The assistant can't be reached: " + str(m.get("error", "DWSIM didn't give its address")) + ". \"Open in DWSIM\" asks it in the DWSIM window.", true)
		_update_status()
		return
	_language = str(m.get("language", "en"))
	_ws = WebSocketPeer.new()
	# the answers carry pictures of the tools, which are larger than the default buffer
	_ws.inbound_buffer_size = 1 << 24
	_ws.max_queued_packets = 4096
	var err := _ws.connect_to_url(str(m["url"]))
	if err != OK:
		state = "off"
		_add_note("The assistant can't be reached (error %d)." % err, true)
	else:
		state = "connecting"
	_update_status()


func _connect() -> void:
	if main.link == null:
		return
	state = "endpoint"
	_mark_child = _list.get_child_count()
	_mark_shown = shown.size()
	main.link.send({"type": "assistant.connect"})
	_update_status()


func _send_question(text: String) -> void:
	var payload := {"message": _context_note() + "\n\n" + text, "model": "", "language": _language}
	sent.append(payload)
	_ws.send_text(JSON.stringify(payload))
	state = "busy"
	_answer = ""
	_answer_label = null
	_status_text("Thinking...")
	_update_status()


## What the user sees in the window, ahead of the question.
func _context_note() -> String:
	var note := "[DWSIM 3D window] I'm looking at the plant in the DWSIM 3D window"
	var tag: String = main.selection_tag()
	if tag != "":
		note += ", with " + tag + " selected"
	if main.field_mode != null and main.field_mode.active:
		note += ", walking the plant as the field operator"
	return note + "."


func _process(delta: float) -> void:
	if _ws != null:
		_ws.poll()
		var st := _ws.get_ready_state()
		if st == WebSocketPeer.STATE_OPEN:
			if state == "connecting":
				state = "ready"
				_update_status()
				if not _queue.is_empty():
					_send_question(str(_queue.pop_front()))
			while _ws.get_available_packet_count() > 0:
				var raw := _ws.get_packet().get_string_from_utf8()
				var m = JSON.parse_string(raw)
				if m is Dictionary:
					_on_message(m)
		elif st == WebSocketPeer.STATE_CLOSED:
			var was := state
			_ws = null
			state = "off"
			_queue.clear()
			_confirm_row.visible = false
			if was == "connecting":
				_add_note("The assistant didn't accept the connection.", true)
			else:
				_add_note("The connection to the assistant closed; the next question opens it again.", false)
			_update_status()
	if _dirty and _answer_label != null:
		_dirty = false
		_answer_label.text = md_to_bbcode(_answer)
		_to_bottom = 3
	if _to_bottom > 0:
		# the list grows a frame or two after its text: the view follows it down
		_to_bottom -= 1
		_scroll.scroll_vertical = int(_scroll.get_v_scroll_bar().max_value)
	if panel != null and panel.visible:
		_place()


func _place() -> void:
	var size: Vector2 = main._viewport_size()
	var h := clampf(size.y - 160.0, 240.0, 620.0)
	var tp: Control = main.title_panel
	var x := tp.position.x + tp.size.x * tp.scale.x + 12.0
	if x + PANEL_W > size.x - 12.0:
		# a narrow window: the panel stands under the title panel
		x = main.left_x()
		h = minf(h, size.y - (tp.position.y + tp.size.y * tp.scale.y) - 24.0)
	panel.custom_minimum_size = Vector2(PANEL_W, h)
	panel.size = Vector2(PANEL_W, h)
	# above the bottom bar, where the panel crosses it
	var base: float = main.floor_y(x, x + PANEL_W)
	h = minf(h, base - 12.0)
	panel.custom_minimum_size = Vector2(PANEL_W, h)
	panel.size = Vector2(PANEL_W, h)
	panel.position = Vector2(x, base - h)
	# over the panels that open after it (the trend of the selection), so that the box stays free
	if panel.get_index() != panel.get_parent().get_child_count() - 1:
		panel.move_to_front()


func _on_message(m: Dictionary) -> void:
	match str(m.get("type", "")):
		"session":
			var past: Array = m.get("transcript", [])
			if bool(m.get("restore", false)) and not past.is_empty():
				var n0 := _list.get_child_count()
				var s0 := shown.size()
				_add_note("This flowsheet's conversation continues here (%d messages before)." % past.size(), false)
				for t in past.slice(maxi(0, past.size() - 4)):
					if t is Dictionary:
						if str(t.get("role", "")) == "user":
							_add_user(_strip_note(str(t.get("text", ""))))
						else:
							_add_answer(str(t.get("text", "")))
				# above what was asked while the panel connected
				var mark := mini(_mark_child, n0)
				for i in _list.get_child_count() - n0:
					_list.move_child(_list.get_child(n0 + i), mark + i)
				var ms := mini(_mark_shown, s0)
				shown = shown.slice(0, ms) + shown.slice(s0) + shown.slice(ms, s0)
		"token":
			if _answer_label == null:
				_answer_label = _add_answer("")
			_answer += str(m.get("content", ""))
			_dirty = true
			_status_text("Writing...")
		"replace":
			if _answer_label == null:
				_answer_label = _add_answer("")
			_answer = str(m.get("content", ""))
			_dirty = true
		"tool_call":
			var name := _tool_label(str(m.get("name", "")))
			_add_note("Tool: " + name, false)
			_status_text("Running " + name + "...")
			# the text after the tool goes in a new block, below the tool
			if _answer_label != null:
				_answer_label.text = md_to_bbcode(_answer)
			_answer_label = null
			_answer = ""
		"tool_result":
			for img in m.get("images", []):
				if img is Dictionary:
					_add_picture(str(img.get("src", "")), str(img.get("caption", "")))
			_status_text("Thinking...")
		"confirm_file_write":
			_confirm_label.text = "Save " + str(m.get("description", "a file")) + " to " + str(m.get("path", "?")) + "?"
			_confirm_row.visible = true
			_status_text("The assistant asks before it saves a file.")
		"error":
			_add_note(str(m.get("content", m.get("message", "The assistant failed."))), true)
			_end_turn()
		"cancelled":
			_add_note("Stopped.", false)
			_end_turn()
		"done":
			if _answer_label == null and str(m.get("full_response", "")) != "" and _answer == "":
				_answer_label = _add_answer(str(m.get("full_response", "")))
			_end_turn()


func _end_turn() -> void:
	if _answer_label != null:
		_answer_label.text = md_to_bbcode(_answer)
	_answer_label = null
	_answer = ""
	_dirty = false
	_confirm_row.visible = false
	if _ws != null and _ws.get_ready_state() == WebSocketPeer.STATE_OPEN:
		state = "ready"
		if not _queue.is_empty():
			_send_question(str(_queue.pop_front()))
	_update_status()


func _answer_confirm(yes: bool) -> void:
	_confirm_row.visible = false
	if _ws != null:
		_ws.send_text(JSON.stringify({"type": "confirm_response", "confirmed": yes}))
	_add_note("Saved." if yes else "Not saved.", false)
	_status_text("Thinking...")


func _update_status() -> void:
	if _send == null:
		return
	_send.text = "Stop" if state == "busy" else "Send"
	match state:
		"off":
			_status_text("")
		"endpoint":
			_status_text("Starting the assistant in DWSIM...")
		"connecting":
			_status_text("Connecting to the assistant...")
		"ready":
			_status_text("Ready.")


func _status_text(t: String) -> void:
	if _status != null:
		_status.text = t


func _tool_label(name: String) -> String:
	for p in ["dwsim_", "pi_", "opc_"]:
		if name.begins_with(p):
			name = name.substr(p.length())
	return name.replace("_", " ")


## A question from the user that came back in the stored conversation, without the note of the window.
func _strip_note(t: String) -> String:
	if t.begins_with("[DWSIM 3D window]"):
		var i := t.find("\n\n")
		if i >= 0:
			return t.substr(i + 2)
	return t


func _add_user(text: String) -> void:
	var l := _rich(Color(0.05, 0.3, 0.6))
	l.text = "[b]You:[/b] " + text.replace("[", "[lb]")
	shown.append({"who": "user", "text": text})
	_append(l)


func _add_answer(text: String) -> RichTextLabel:
	var l := _rich(Color(0.11, 0.15, 0.2))
	l.text = md_to_bbcode(text)
	shown.append({"who": "assistant", "label": l})
	_append(l)
	return l


func _add_note(text: String, bad: bool) -> void:
	var l := Label.new()
	l.text = text
	l.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	l.add_theme_font_size_override("font_size", 11)
	l.add_theme_color_override("font_color", Color(0.65, 0.12, 0.12) if bad else Color(0.42, 0.46, 0.52))
	shown.append({"who": "note", "text": text})
	_append(l)


func _add_picture(src: String, caption: String) -> void:
	var comma := src.find(",")
	if comma < 0:
		return
	var bytes := Marshalls.base64_to_raw(src.substr(comma + 1))
	var img := Image.new()
	var err := img.load_png_from_buffer(bytes) if src.begins_with("data:image/png") else img.load_jpg_from_buffer(bytes)
	if err != OK:
		return
	var tr := TextureRect.new()
	tr.texture = ImageTexture.create_from_image(img)
	tr.expand_mode = TextureRect.EXPAND_IGNORE_SIZE
	tr.stretch_mode = TextureRect.STRETCH_KEEP_ASPECT_CENTERED
	var w := PANEL_W - 40.0
	tr.custom_minimum_size = Vector2(w, w * float(img.get_height()) / maxf(1.0, float(img.get_width())))
	tr.tooltip_text = caption
	shown.append({"who": "picture", "text": caption})
	_append(tr)


func _rich(color: Color) -> RichTextLabel:
	var l := RichTextLabel.new()
	l.bbcode_enabled = true
	l.fit_content = true
	l.scroll_active = false
	l.selection_enabled = true
	l.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	l.add_theme_color_override("default_color", color)
	for f in ["normal_font_size", "bold_font_size", "italics_font_size"]:
		l.add_theme_font_size_override(f, 12)
	l.add_theme_font_size_override("mono_font_size", 11)
	return l


func _append(c: Control) -> void:
	_list.add_child(c)
	while _list.get_child_count() > MAX_ITEMS:
		var old := _list.get_child(0)
		_list.remove_child(old)
		old.queue_free()
	_to_bottom = 3


## The text of the panel (for the self-test): what the user asked, the answers and the notes.
func transcript() -> Array:
	var out: Array = []
	for e in shown:
		if e.has("label"):
			out.append({"who": e["who"], "text": (e["label"] as RichTextLabel).get_parsed_text()})
		else:
			out.append(e)
	return out


static var _re_bold := RegEx.create_from_string("\\*\\*(.+?)\\*\\*")
static var _re_italic := RegEx.create_from_string("(?<![\\*\\w])\\*(?!\\s)(.+?)(?<!\\s)\\*(?![\\*\\w])")
static var _re_code := RegEx.create_from_string("`([^`]+)`")
static var _re_link := RegEx.create_from_string("\\[lb\\]([^\\]]+)\\]\\(([^)]+)\\)")


## The assistant's markdown as the BBCode of a RichTextLabel: headings and bold, italics, code,
## lists and tables as plain rows; a link shows its text.
static func md_to_bbcode(md: String) -> String:
	var out := PackedStringArray()
	var in_code := false
	for raw in md.split("\n"):
		var line: String = raw.replace("\r", "").replace("[", "[lb]")
		if line.strip_edges().begins_with("```"):
			in_code = not in_code
			out.append("[code]" if in_code else "[/code]")
			continue
		if in_code:
			out.append(line)
			continue
		var t := line.strip_edges()
		if t.begins_with("|") and t.replace("|", "").replace("-", "").replace(":", "").strip_edges() == "":
			continue
		if t.begins_with("|"):
			var cells := t.trim_prefix("|").trim_suffix("|").split("|")
			for i in cells.size():
				cells[i] = cells[i].strip_edges()
			line = "   ".join(cells)
		elif t.begins_with("#"):
			line = "[b]" + t.lstrip("#").strip_edges() + "[/b]"
		elif t.begins_with("- ") or t.begins_with("* ") or t.begins_with("+ "):
			var indent := line.length() - line.lstrip(" ").length()
			line = " ".repeat(indent) + "• " + t.substr(2)
		elif t == "---" or t == "***":
			line = ""
		line = _re_link.sub(line, "[u]$1[/u]", true)
		line = _re_code.sub(line, "[code]$1[/code]", true)
		line = _re_bold.sub(line, "[b]$1[/b]", true)
		line = _re_italic.sub(line, "[i]$1[/i]", true)
		out.append(line)
	if in_code:
		out.append("[/code]")
	return "\n".join(out)
