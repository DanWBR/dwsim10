## The field station, from the 3D window of DWSIM's own computer: a row of the environment panel
## that starts and stops it (port and password) and says where the field operator connects and
## who did. A field station's own window does not show it.
extends Node

const DEFAULT_PORT := 4851

var main: Node
var running := false
var _label: Label
var _row: HBoxContainer
var _port: SpinBox
var _password: LineEdit
var _button: Button
var _status: Label


func add_rows(g: GridContainer, owner_main: Node) -> void:
	main = owner_main
	_label = Label.new()
	_label.text = "Field station"
	_label.add_theme_color_override("font_color", Color(0.27, 0.32, 0.38))
	g.add_child(_label)
	var v := VBoxContainer.new()
	v.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	g.add_child(v)
	_row = HBoxContainer.new()
	v.add_child(_row)
	_port = SpinBox.new()
	_port.min_value = 1024
	_port.max_value = 65535
	_port.value = DEFAULT_PORT
	_port.tooltip_text = "The port the field operator's 3D window connects to."
	_row.add_child(_port)
	_password = LineEdit.new()
	_password.placeholder_text = "password"
	_password.text = _suggest()
	_password.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	_password.tooltip_text = "The password the field operator types (4 characters or more)."
	_row.add_child(_password)
	_button = Button.new()
	_button.text = "Start"
	_button.focus_mode = Control.FOCUS_NONE
	_button.tooltip_text = "Lets the 3D window of a field operator on another computer connect to this simulation over the network."
	_button.pressed.connect(_toggle)
	_row.add_child(_button)
	_status = Label.new()
	_status.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	_status.custom_minimum_size = Vector2(200, 0)
	_status.add_theme_font_size_override("font_size", 11)
	_status.add_theme_color_override("font_color", Color(0.27, 0.32, 0.38))
	_status.text = "Stopped."
	v.add_child(_status)


## A password easy to read out over the radio: two words of letters and a number.
static func _suggest() -> String:
	var letters := "abcdefghjkmnpqrstuvwxyz"
	var s := ""
	for i in 4:
		s += letters[randi() % letters.length()]
	return s + "-" + str(10 + randi() % 90)


## Shown only in the window of DWSIM's own computer.
func set_role(role: String) -> void:
	var mine := role != "field"
	if _label != null:
		_label.visible = mine
		_row.get_parent().visible = mine


func _toggle() -> void:
	if main.link == null or main.link.state != "connected":
		main._show_toast("Open the 3D window from DWSIM to start a field station.")
		return
	if running:
		main.link.send({"type": "station.stop"})
	else:
		main.link.send({"type": "station.start", "port": int(_port.value), "password": _password.text.strip_edges()})


func on_status(m: Dictionary) -> void:
	running = bool(m.get("running", false))
	_button.text = "Stop" if running else "Start"
	_port.editable = not running
	_password.editable = not running
	if not running:
		_status.text = "Stopped."
		return
	var addresses: Array = m.get("addresses", [])
	var where := ", ".join(addresses.map(func(a): return "%s:%d" % [str(a), int(m.get("port", 0))]))
	if bool(m.get("connected", false)):
		_status.text = "%s is in the field (connect at %s)." % [str(m.get("name", "The field operator")), where]
	else:
		_status.text = "Waiting for the field operator at %s." % where
