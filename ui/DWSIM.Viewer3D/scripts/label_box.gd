## A floating label on a rounded panel with a border, for the texts that a study puts over the
## plant (the pins of a HAZOP cause, the names of the effects, buildings and routes of a PHA).
## A Label3D has neither a background nor a border, so it gets lost over the gravel, the
## pipe rack and the flames; this draws the text on a light panel in a SubViewport and shows the
## picture on a billboard sprite. The picture is drawn at twice its size, so it stays sharp when
## the camera comes close.
extends RefCounted

const SCALE := 2.0


## A sprite with the text, in the colour of `accent` (the border, and the text a shade darker).
## `pixel_size` and `fixed_size` mean the same as in a Label3D with that `font_size`, so the panel
## takes the place of one; `max_width` (in pixels of the font) wraps longer lines.
## `anchor_bottom` puts the bottom of the panel at the node's position, as a Label3D with
## VERTICAL_ALIGNMENT_BOTTOM does (only for labels that are not of a fixed size).
static func make(text: String, accent: Color, font_size: int, pixel_size: float, fixed_size: bool, max_width: float = 0.0, anchor_bottom: bool = false) -> Sprite3D:
	var s := SCALE
	var size := int(round(font_size * s))
	var pad := Vector2(round(0.45 * size), round(0.22 * size))
	var border := maxi(2, int(round(0.09 * size)))

	var label := Label.new()
	label.text = text
	label.horizontal_alignment = HORIZONTAL_ALIGNMENT_CENTER
	label.vertical_alignment = VERTICAL_ALIGNMENT_CENTER
	label.add_theme_font_size_override("font_size", size)
	label.add_theme_color_override("font_color", _text_colour(accent))
	var font: Font = label.get_theme_font("font")
	var natural := font.get_multiline_string_size(text, HORIZONTAL_ALIGNMENT_CENTER, -1, size)
	var width := natural.x
	if max_width > 0.0 and width > max_width * s:
		width = max_width * s
		label.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	var text_size := font.get_multiline_string_size(text, HORIZONTAL_ALIGNMENT_CENTER, width, size,
		-1, TextServer.BREAK_MANDATORY | TextServer.BREAK_WORD_BOUND | TextServer.BREAK_ADAPTIVE)
	text_size.x = minf(maxf(text_size.x, 1.0), width + 1.0)
	var box := Vector2i(ceili(text_size.x + 2.0 * pad.x + 2.0), ceili(text_size.y + 2.0 * pad.y))

	var style := StyleBoxFlat.new()
	style.bg_color = Color(1.0, 1.0, 1.0, 0.93)
	style.border_color = accent
	style.set_border_width_all(border)
	style.set_corner_radius_all(int(round(0.3 * size)))
	style.anti_aliasing = true
	var panel := Panel.new()
	panel.add_theme_stylebox_override("panel", style)
	panel.position = Vector2.ZERO
	panel.size = Vector2(box)
	label.position = Vector2(pad.x, pad.y)
	label.size = Vector2(box) - 2.0 * pad
	panel.add_child(label)

	var view := SubViewport.new()
	view.size = box
	view.transparent_bg = true
	view.disable_3d = true
	view.render_target_update_mode = SubViewport.UPDATE_ONCE
	view.add_child(panel)

	var sprite := Sprite3D.new()
	sprite.add_child(view)
	sprite.texture = view.get_texture()
	sprite.billboard = BaseMaterial3D.BILLBOARD_ENABLED
	sprite.no_depth_test = true
	sprite.fixed_size = fixed_size
	sprite.set_meta("text", text)
	if fixed_size:
		# the declutter of the window keeps it clear of the other labels and of the panels
		sprite.add_to_group("screen_label")
		# faded out until the declutter finds it a place, so a new label doesn't flash over the others
		sprite.transparency = 1.0
	sprite.pixel_size = pixel_size / s
	sprite.shaded = false
	sprite.double_sided = true
	sprite.texture_filter = BaseMaterial3D.TEXTURE_FILTER_LINEAR
	sprite.render_priority = 10
	sprite.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	if anchor_bottom:
		sprite.centered = true
		sprite.offset = Vector2(0, box.y / 2.0)
	return sprite


## A round light badge with an icon in the accent, on a billboard sprite of a fixed size on the
## screen: it says what a colour means (an alarm, a warning, all good) for those who can't tell the
## colours apart. `size` is its diameter in the units of the font size of make, and it is drawn at
## the pixel size of the labels of the twin, so a badge of 52 stands beside their text of 26.
static func make_icon(icon: Texture2D, accent: Color, size: float) -> Sprite3D:
	var d := int(round(size * SCALE))
	var border := maxi(2, int(round(0.08 * d)))
	var style := StyleBoxFlat.new()
	style.bg_color = Color(1.0, 1.0, 1.0, 0.95)
	style.border_color = accent
	style.set_border_width_all(border)
	style.set_corner_radius_all(d)
	style.anti_aliasing = true
	var panel := Panel.new()
	panel.add_theme_stylebox_override("panel", style)
	panel.size = Vector2(d, d)
	var pic := TextureRect.new()
	pic.texture = icon
	pic.expand_mode = TextureRect.EXPAND_IGNORE_SIZE
	pic.stretch_mode = TextureRect.STRETCH_KEEP_ASPECT_CENTERED
	pic.modulate = _text_colour(accent)
	var inset := roundf(0.2 * d)
	pic.position = Vector2(inset, inset)
	pic.size = Vector2(d - 2 * inset, d - 2 * inset)
	panel.add_child(pic)
	var view := SubViewport.new()
	view.size = Vector2i(d, d)
	view.transparent_bg = true
	view.disable_3d = true
	view.render_target_update_mode = SubViewport.UPDATE_ONCE
	view.add_child(panel)
	var sprite := Sprite3D.new()
	sprite.add_child(view)
	sprite.texture = view.get_texture()
	sprite.billboard = BaseMaterial3D.BILLBOARD_ENABLED
	sprite.no_depth_test = true
	sprite.fixed_size = true
	sprite.pixel_size = 0.0011 / SCALE
	sprite.shaded = false
	sprite.double_sided = true
	sprite.texture_filter = BaseMaterial3D.TEXTURE_FILTER_LINEAR
	sprite.render_priority = 10
	sprite.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	return sprite


## The text a shade of the accent dark enough to read on the light panel.
static func _text_colour(c: Color) -> Color:
	var t := c
	while t.get_luminance() > 0.32:
		t = t.darkened(0.15)
	return t
