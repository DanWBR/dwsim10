## The field operator's radio (field_mode.gd): T opens it, a ready phrase or a typed message goes to
## the board through DWSIM, and Enter or a click sends it. What the board and the field say shows in
## a short log at the lower right, which lights up for a moment when a message comes in.
extends Node

const PHRASES := ["On my way.", "In the area.", "Valve opened.", "Valve closed.", "Reading taken.",
	"I see a leak.", "Say again, please.", "Copy."]
const LOG_LINES := 6

var main: Node
## What the window sent (for the self-test).
var sent: Array = []
## The messages of the session: {time, who, text}.
var messages: Array = []
var _panel: PanelContainer
var _edit: LineEdit
var _log: Label
var _flash := 0.0


func _init(owner_main: Node) -> void:
	main = owner_main


func build_ui(parent: Node) -> void:
	_panel = PanelContainer.new()
	_panel.add_theme_stylebox_override("panel", main._panel_style())
	_panel.theme = main._light_theme()
	_panel.visible = false
	var box := VBoxContainer.new()
	box.add_theme_constant_override("separation", 6)
	_panel.add_child(box)
	var title := Label.new()
	title.text = "Radio to the board"
	title.add_theme_color_override("font_color", Color(0.1, 0.1, 0.1))
	box.add_child(title)
	var grid := GridContainer.new()
	grid.columns = 2
	box.add_child(grid)
	for p in PHRASES:
		var b := Button.new()
		b.text = p
		b.focus_mode = Control.FOCUS_NONE
		b.pressed.connect(func() -> void:
			say(tr(p))
			close())
		grid.add_child(b)
	_edit = LineEdit.new()
	_edit.placeholder_text = "Or type a message, then Enter (Esc closes)"
	_edit.custom_minimum_size = Vector2(360, 0)
	_edit.text_submitted.connect(func(t: String) -> void:
		if t.strip_edges() != "":
			say(t.strip_edges())
		close())
	_edit.gui_input.connect(func(event: InputEvent) -> void:
		if event is InputEventKey and (event as InputEventKey).pressed and (event as InputEventKey).keycode == KEY_ESCAPE:
			close()
			_edit.accept_event())
	box.add_child(_edit)
	parent.add_child(_panel)

	_log = Label.new()
	_log.add_theme_font_size_override("font_size", 14)
	_log.add_theme_color_override("font_color", Color(1, 1, 1))
	_log.add_theme_color_override("font_outline_color", Color(0, 0, 0, 0.85))
	_log.add_theme_constant_override("outline_size", 5)
	main.as_hint(_log)
	_log.horizontal_alignment = HORIZONTAL_ALIGNMENT_RIGHT
	_log.visible = false
	parent.add_child(_log)


func is_open() -> bool:
	return _panel != null and _panel.visible


func open() -> void:
	_edit.text = ""
	_panel.visible = true
	_edit.grab_focus()


func close() -> void:
	_panel.visible = false
	_edit.release_focus()


## Sends a message to the board.
func say(text: String) -> void:
	var m := {"type": "field.radio", "text": text}
	sent.append(m)
	if main.link != null:
		main.link.send(m)
	_add(tr("You"), text)


## A message of the board (or the instructor) on the radio.
func receive(m: Dictionary) -> void:
	_add(str(m.get("who", tr("Board"))), str(m.get("text", "")))
	_flash = 4.0


func _add(who: String, text: String) -> void:
	messages.append({"time": Time.get_time_string_from_system().substr(0, 5), "who": who, "text": text})
	var lines := PackedStringArray()
	for i in range(maxi(0, messages.size() - LOG_LINES), messages.size()):
		var e: Dictionary = messages[i]
		lines.append("%s  %s: %s" % [e["time"], e["who"], e["text"]])
	_log.text = "\n".join(lines)
	_log.visible = true


func _process(delta: float) -> void:
	if _log == null or not _log.visible:
		return
	var size: Vector2 = main.get_viewport().get_visible_rect().size
	_log.reset_size()
	_log.position = Vector2(size.x - _log.size.x - 20.0, size.y - _log.size.y - 150.0)
	if _flash > 0.0:
		_flash -= delta
		var on := fmod(_flash, 0.5) > 0.25
		_log.add_theme_color_override("font_color", Color(1, 0.85, 0.3) if on else Color(1, 1, 1))
	else:
		_log.add_theme_color_override("font_color", Color(1, 1, 1))
	if _panel.visible:
		var qx := (size.x - _panel.size.x) / 2.0
		_panel.position = Vector2(qx, minf(size.y - 140.0, main.floor_y(qx, qx + _panel.size.x) - 100.0) - _panel.size.y)
