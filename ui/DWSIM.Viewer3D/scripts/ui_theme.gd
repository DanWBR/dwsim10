## The look of the window in one place: the colours and font sizes, the panels and the hints over
## the plant, the fields and buttons of the panels, the buttons of the bars ("BarButton") and the
## rows of the menus ("MenuRow"). A control takes a look by its theme_type_variation, so a change
## here changes every panel at once. The buttons of the panels also get the icon of their text from
## BUTTON_ICONS, beside the text (decorate).
class_name UiTheme
extends RefCounted

## the text of the panels
const INK := Color(0.11, 0.15, 0.2)
## the icons of the bars and the text of the menus
const DARK := Color(0.16, 0.2, 0.26)
## under the mouse, and a switch that is on
const BLUE := Color(0.05, 0.3, 0.6)
## the border of a field with the focus, and the fill under the mouse
const ACCENT := Color(0.24, 0.5, 0.84)
## the second text of a row: its key, its menu
const GREY := Color(0.4, 0.45, 0.52)
## a group that asks to be looked at (a new round of the twin)
const ATTENTION := Color(0.92, 0.6, 0.08, 0.35)
const FONT_SIZE := 12
const MENU_FONT := 13
## the side of a button of the bars, and of its icon
const BAR_BUTTON := 36.0
const BAR_ICON := 22.0
## the icon beside the text of a button of a panel
const BUTTON_ICON := 16

## The icon (assets/icons, Tabler Icons) beside the text of a button of a panel, by its English text
## (a button keeps that text whatever the language it shows).
const BUTTON_ICONS := {
	# the time of the digital twin and its rounds
	"Now": "clock", "What-if": "git-branch", "Optimum": "target",
	"Show me": "eye", "I'm going": "walk", "Cancel": "x", "Send": "send",
	# the chat with the DWSIM Assistant
	"Stop": "player-stop", "Save": "device-floppy", "Don't save": "x", "Close": "x",
	"Open in DWSIM": "external-link",
	# the point cloud and the plant model
	"Import...": "file-import", "Remove": "trash", "Measure": "ruler-measure", "Find plant": "scan",
	"To the simulation...": "arrow-right", "Existing plant...": "building-factory-2",
	"Match": "link", "Review": "list-check",
	# the review of the plant model
	"Accept": "check", "Clear": "eraser", "Create in flowsheet": "square-plus", "Assign": "tag",
	"Add": "plus", "Create": "plus", "Set role": "adjustments", "Join": "arrows-join",
	"Split": "arrows-split-2", "Cut": "scissors", "Connect ->": "plug-connected", "Connect <-": "plug-connected",
	# the bridge to the simulation, the clip box and the check of the existing plant
	"Apply": "check", "Write": "pencil", "Compare": "arrows-diff", "Check clashes": "alert-triangle",
	"Restore": "restore", "Restore all": "restore", "Go": "arrow-right", "Walk": "walk",
	"Hide the clip box": "box-off", "Put this height at zero": "arrow-bar-to-down",
	"Give to the selected object": "arrow-right",
	# the Place panel
	"Turn -90": "rotate", "Turn +90": "rotate-clockwise", "Follow drawing": "route",
	"Size from flowsheet": "dimensions", "Align X": "layout-align-middle",
	"Align Y": "layout-align-center", "Align elevation": "layout-align-bottom",
	# the field station and the field operator
	"Start": "player-play", "Connect": "plug-connected", "Go out": "door-exit",
	# the editor of a prop
	"Take out of the library": "trash",
}

static var _theme: Theme
static var _icons := {}


static func icon(name: String) -> Texture2D:
	if not _icons.has(name):
		var path := "res://assets/icons/%s.svg" % name
		_icons[name] = load(path) if ResourceLoader.exists(path) else null
	return _icons[name]


## A light panel of the window (the glass of main._glass shows through it when alpha is below 1).
static func panel_style(alpha := 1.0) -> StyleBoxFlat:
	var s := StyleBoxFlat.new()
	s.bg_color = Color(0.97, 0.98, 0.99, alpha)
	s.border_color = Color(1, 1, 1, alpha)
	s.set_border_width_all(1)
	s.set_corner_radius_all(8)
	s.content_margin_left = 10
	s.content_margin_right = 10
	s.content_margin_top = 8
	s.content_margin_bottom = 8
	return s


## The background of a text that tells what the keys do, over the plant: a dark translucent
## rectangle without a border, so the white text reads over the sky, the gravel and the night.
static func hint_style() -> StyleBoxFlat:
	var s := StyleBoxFlat.new()
	s.bg_color = Color(0.05, 0.07, 0.1, 0.62)
	s.set_border_width_all(0)
	s.set_corner_radius_all(6)
	s.content_margin_left = 12
	s.content_margin_right = 12
	s.content_margin_top = 6
	s.content_margin_bottom = 6
	return s


## A rounded fill without a border: the states of the buttons of the bars and of the rows of the
## menus. `margin` is the room around the content on every side.
static func fill_box(bg: Color, margin := (BAR_BUTTON - BAR_ICON) / 2.0) -> StyleBoxFlat:
	var s := StyleBoxFlat.new()
	s.bg_color = bg
	s.set_corner_radius_all(6)
	s.set_content_margin_all(margin)
	return s


## The theme every panel shares (main._glass gives it to them).
static func theme() -> Theme:
	if _theme != null:
		return _theme
	var t := Theme.new()
	_theme = t
	t.default_font_size = FONT_SIZE
	t.set_color("font_color", "Label", INK)
	var box := func(bg: Color, border: Color) -> StyleBoxFlat:
		var sb := StyleBoxFlat.new()
		sb.bg_color = bg
		sb.border_color = border
		sb.set_border_width_all(1)
		sb.set_corner_radius_all(4)
		sb.content_margin_left = 8
		sb.content_margin_right = 8
		sb.content_margin_top = 3
		sb.content_margin_bottom = 3
		return sb
	# the fields
	t.set_stylebox("normal", "LineEdit", box.call(Color(1, 1, 1), Color(0.78, 0.81, 0.85)))
	t.set_stylebox("focus", "LineEdit", box.call(Color(1, 1, 1), ACCENT))
	t.set_color("font_color", "LineEdit", INK)
	t.set_color("caret_color", "LineEdit", INK)
	t.set_color("font_placeholder_color", "LineEdit", GREY)
	# the buttons of the panels, with the icon of their text beside it
	t.set_stylebox("normal", "Button", box.call(Color(0.95, 0.96, 0.97), Color(0.78, 0.81, 0.85)))
	t.set_stylebox("hover", "Button", box.call(Color(0.9, 0.93, 0.97), ACCENT))
	t.set_stylebox("pressed", "Button", box.call(Color(0.84, 0.89, 0.96), ACCENT))
	t.set_stylebox("hover_pressed", "Button", box.call(Color(0.8, 0.86, 0.95), ACCENT))
	t.set_stylebox("disabled", "Button", box.call(Color(0.93, 0.94, 0.95, 0.6), Color(0.85, 0.87, 0.9)))
	t.set_color("font_disabled_color", "Button", Color(0.55, 0.58, 0.62))
	for c in ["font_color", "font_hover_color", "font_pressed_color", "font_hover_pressed_color", "font_focus_color"]:
		t.set_color(c, "Button", INK)
	for c in ["icon_normal_color", "icon_pressed_color", "icon_focus_color"]:
		t.set_color(c, "Button", DARK)
	for c in ["icon_hover_color", "icon_hover_pressed_color"]:
		t.set_color(c, "Button", BLUE)
	t.set_color("icon_disabled_color", "Button", Color(DARK, 0.35))
	t.set_constant("h_separation", "Button", 6)
	# the arrows of a number field are white in Godot's own theme, and the panels are light
	for c in ["up_icon_modulate", "up_hover_icon_modulate", "up_pressed_icon_modulate", "down_icon_modulate", "down_hover_icon_modulate", "down_pressed_icon_modulate"]:
		t.set_color(c, "SpinBox", Color(0.27, 0.32, 0.38))
	for c in ["up_disabled_icon_modulate", "down_disabled_icon_modulate"]:
		t.set_color(c, "SpinBox", Color(0.27, 0.32, 0.38, 0.35))
	# a button of the bars: a square icon, dark, blue under the mouse and when on
	t.set_type_variation("BarButton", "Button")
	t.set_stylebox("normal", "BarButton", fill_box(Color(1, 1, 1, 0)))
	t.set_stylebox("hover", "BarButton", fill_box(Color(ACCENT, 0.14)))
	t.set_stylebox("pressed", "BarButton", fill_box(Color(ACCENT, 0.26)))
	t.set_stylebox("hover_pressed", "BarButton", fill_box(Color(ACCENT, 0.32)))
	t.set_stylebox("disabled", "BarButton", fill_box(Color(1, 1, 1, 0)))
	t.set_stylebox("focus", "BarButton", StyleBoxEmpty.new())
	t.set_color("icon_normal_color", "BarButton", DARK)
	t.set_color("icon_focus_color", "BarButton", DARK)
	for c in ["icon_hover_color", "icon_pressed_color", "icon_hover_pressed_color"]:
		t.set_color(c, "BarButton", BLUE)
	t.set_color("icon_disabled_color", "BarButton", Color(DARK, 0.35))
	# a row of a menu: the icon and the text on the left, a flat fill under the mouse and when on
	t.set_type_variation("MenuRow", "Button")
	var plain := fill_box(Color(1, 1, 1, 0))
	plain.content_margin_left = 8
	plain.content_margin_right = 8
	plain.content_margin_top = 4
	plain.content_margin_bottom = 4
	var lit := plain.duplicate() as StyleBoxFlat
	lit.bg_color = Color(ACCENT, 0.14)
	var on := plain.duplicate() as StyleBoxFlat
	on.bg_color = Color(ACCENT, 0.24)
	t.set_stylebox("normal", "MenuRow", plain)
	t.set_stylebox("hover", "MenuRow", lit)
	t.set_stylebox("pressed", "MenuRow", on)
	t.set_stylebox("hover_pressed", "MenuRow", on)
	t.set_stylebox("disabled", "MenuRow", plain)
	t.set_stylebox("focus", "MenuRow", StyleBoxEmpty.new())
	t.set_font_size("font_size", "MenuRow", MENU_FONT)
	for c in ["font_color", "font_pressed_color", "font_hover_pressed_color", "font_focus_color"]:
		t.set_color(c, "MenuRow", DARK)
	t.set_color("font_hover_color", "MenuRow", BLUE)
	t.set_color("font_disabled_color", "MenuRow", Color(DARK, 0.4))
	for c in ["icon_normal_color", "icon_pressed_color", "icon_hover_pressed_color", "icon_focus_color"]:
		t.set_color(c, "MenuRow", DARK)
	t.set_color("icon_hover_color", "MenuRow", BLUE)
	t.set_color("icon_disabled_color", "MenuRow", Color(DARK, 0.35))
	t.set_constant("icon_max_width", "MenuRow", 18)
	t.set_constant("h_separation", "MenuRow", 10)
	return t


## Puts the icon of its text beside the text of a plain button of a panel (not the switches, the
## lists and the buttons that already have an icon of their own), and takes it off again when the
## text changes to one without an icon (Start and Stop of the same button).
static func decorate(b: Button) -> void:
	if b.get_class() != "Button" or b.theme_type_variation != &"":
		return
	if b.icon != null and not b.has_meta("auto_icon"):
		return
	var name: String = BUTTON_ICONS.get(b.text.strip_edges(), "")
	if name != "":
		if b.get_meta("auto_icon", "") != name:
			b.icon = icon(name)
			b.set_meta("auto_icon", name)
			# only the icons the theme puts are held to the size of the text: the pictures of the
			# tiles of the menus keep their own size
			b.add_theme_constant_override("icon_max_width", BUTTON_ICON)
	elif b.has_meta("auto_icon"):
		b.icon = null
		b.remove_meta("auto_icon")
		b.remove_theme_constant_override("icon_max_width")
