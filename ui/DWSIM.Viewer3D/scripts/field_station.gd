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
## The screens of the control room: read-only windows on other computers.
var screens_running := false
var _view_label: Label
var _view_row: HBoxContainer
var _view_port: SpinBox
var _view_password: LineEdit
var _view_tls: CheckBox
var _view_button: Button
var _view_status: Label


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
	_status.add_theme_font_size_override("font_size", 12)
	_status.add_theme_color_override("font_color", Color(0.27, 0.32, 0.38))
	_status.text = "Stopped."
	v.add_child(_status)
	# the screens: as many read-only windows as the control room has, on one port
	_view_label = Label.new()
	_view_label.text = "Screens"
	_view_label.add_theme_color_override("font_color", Color(0.27, 0.32, 0.38))
	g.add_child(_view_label)
	var vv := VBoxContainer.new()
	vv.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	g.add_child(vv)
	_view_row = HBoxContainer.new()
	vv.add_child(_view_row)
	_view_port = SpinBox.new()
	_view_port.min_value = 1024
	_view_port.max_value = 65535
	_view_port.value = 4852
	_view_port.tooltip_text = "The port the screens of the control room connect to."
	_view_row.add_child(_view_port)
	_view_password = LineEdit.new()
	_view_password.placeholder_text = "password"
	_view_password.text = _suggest()
	_view_password.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	_view_password.tooltip_text = "The password the screens use (4 characters or more)."
	_view_row.add_child(_view_password)
	_view_tls = CheckBox.new()
	_view_tls.text = "TLS"
	_view_tls.tooltip_text = "Encrypts the link to the screens with DWSIM's own certificate."
	_view_row.add_child(_view_tls)
	_view_button = Button.new()
	_view_button.text = "Start"
	_view_button.focus_mode = Control.FOCUS_NONE
	_view_button.tooltip_text = "Lets read-only 3D windows on other computers (the screens of a control room) watch this simulation."
	_view_button.pressed.connect(_toggle_view)
	_view_row.add_child(_view_button)
	_view_status = Label.new()
	_view_status.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	_view_status.custom_minimum_size = Vector2(200, 0)
	_view_status.add_theme_font_size_override("font_size", 12)
	_view_status.add_theme_color_override("font_color", Color(0.27, 0.32, 0.38))
	_view_status.text = "Stopped."
	vv.add_child(_view_status)


## A password easy to read out over the radio: two words of letters and a number.
static func _suggest() -> String:
	var letters := "abcdefghjkmnpqrstuvwxyz"
	var s := ""
	for i in 4:
		s += letters[randi() % letters.length()]
	return s + "-" + str(10 + randi() % 90)


## Shown only in the window of DWSIM's own computer.
func set_role(role: String) -> void:
	var mine := role == "window"
	if _label != null:
		_label.visible = mine
		_row.get_parent().visible = mine
	if _view_label != null:
		_view_label.visible = mine
		_view_row.get_parent().visible = mine


func _toggle_view() -> void:
	if main.link == null or main.link.state != "connected":
		main._show_toast("Open the 3D window from DWSIM to start the screens.")
		return
	if screens_running:
		main.link.send({"type": "view.stop"})
	else:
		main.link.send({"type": "view.start", "port": int(_view_port.value), "password": _view_password.text.strip_edges(), "tls": _view_tls.button_pressed})


func on_view_status(m: Dictionary) -> void:
	screens_running = bool(m.get("running", false))
	_view_button.text = "Stop" if screens_running else "Start"
	_view_port.editable = not screens_running
	_view_password.editable = not screens_running
	_view_tls.disabled = screens_running
	if not screens_running:
		_view_status.text = "Stopped."
		return
	var addresses: Array = m.get("addresses", [])
	var where := ", ".join(addresses.map(func(a): return "%s:%d" % [str(a), int(m.get("port", 0))]))
	var names: Array = m.get("screens", [])
	var text := tr("Screens connect at %s: %s watching.") % [where, ", ".join(names)] if names.size() > 0 \
		else tr("Screens connect at %s; none yet.") % where
	if bool(m.get("tls", false)):
		text += " " + tr("TLS certificate %s, fingerprint %s.") % [str(m.get("certificate", "")), str(m.get("fingerprint", "")).substr(0, 23) + "..."]
	_view_status.text = text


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
		_status.text = tr("%s is in the field (connect at %s).") % [str(m.get("name", tr("The field operator"))), where]
	else:
		_status.text = tr("Waiting for the field operator at %s.") % where
