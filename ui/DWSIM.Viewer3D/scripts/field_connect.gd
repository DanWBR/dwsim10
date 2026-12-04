## The panel a field station opens with (the window started with "--field", or "--connect" without a
## password): the address of DWSIM's computer, the port, the operator's name and the station's
## password. It shows again when the connection fails or the password is not right.
extends PanelContainer

var main: Node
var _host: LineEdit
var _port: SpinBox
var _name: LineEdit
var _password: LineEdit
var _tls: CheckBox
var _message: Label
## A screen of the control room ("--view") rather than a field station.
var _view := false


func build(owner_main: Node, style: StyleBox) -> void:
	main = owner_main
	_view = OS.get_cmdline_user_args().has("--view")
	add_theme_stylebox_override("panel", style)
	name = "field_connect"
	var v := VBoxContainer.new()
	v.custom_minimum_size = Vector2(340, 0)
	add_child(v)
	var title := Label.new()
	title.text = "Control room screen" if _view else "Field station"
	title.add_theme_font_size_override("font_size", 16)
	title.add_theme_color_override("font_color", Color(0.11, 0.15, 0.2))
	v.add_child(title)
	var note := Label.new()
	note.text = "Connect to the simulation DWSIM runs on another computer, to watch it. Its 3D window shows the address and the password under Screens." if _view else "Connect to the simulation the board operator runs in DWSIM. The board's 3D window shows the address and the password under Field station."
	note.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	note.custom_minimum_size = Vector2(320, 0)
	note.add_theme_font_size_override("font_size", 12)
	note.add_theme_color_override("font_color", Color(0.27, 0.32, 0.38))
	v.add_child(note)
	var g := GridContainer.new()
	g.columns = 2
	v.add_child(g)
	_host = _field(g, "Computer", main.link.host if main.link.host != "127.0.0.1" else "")
	_host.placeholder_text = "192.168.0.10"
	var lp := Label.new()
	lp.text = "Port"
	g.add_child(lp)
	_port = SpinBox.new()
	_port.min_value = 1024
	_port.max_value = 65535
	_port.value = main.link.port if main.link.port > 0 else (4852 if _view else 4851)
	g.add_child(_port)
	_name = _field(g, "Screen name" if _view else "Your name", main.link.station_name)
	_password = _field(g, "Password", "")
	_password.secret = true
	_password.text_submitted.connect(func(_t): _connect())
	_tls = CheckBox.new()
	_tls.text = "Encrypted (TLS)"
	_tls.button_pressed = main.link.use_tls
	_tls.tooltip_text = "When DWSIM started them with TLS. Copy link.crt from DWSIM's computer and start this window with --tls-cert=link.crt to check its certificate too."
	v.add_child(_tls)
	var b := Button.new()
	b.text = "Connect"
	b.pressed.connect(_connect)
	v.add_child(b)
	_message = Label.new()
	_message.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	_message.custom_minimum_size = Vector2(320, 0)
	_message.add_theme_color_override("font_color", Color(0.7, 0.15, 0.1))
	v.add_child(_message)


func _field(g: GridContainer, label: String, value: String) -> LineEdit:
	var l := Label.new()
	l.text = label
	g.add_child(l)
	var e := LineEdit.new()
	e.text = value
	e.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	g.add_child(e)
	return e


func _connect() -> void:
	var host := _host.text.strip_edges()
	if host == "" or _password.text == "" or _name.text.strip_edges() == "":
		_message.text = "Type the computer, the screen's name and the password." if _view else "Type the computer, your name and the password."
		return
	_message.text = "Connecting..."
	main.link.connect_to(host, int(_port.value), _password.text, _name.text.strip_edges(), _tls.button_pressed)


## The connection failed or DWSIM said why it refused it.
func fail(text: String) -> void:
	visible = true
	_message.text = text
