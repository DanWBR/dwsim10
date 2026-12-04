## The second level of a menu of the bars, as in a city builder: a panel beside the menu with the
## objects of a category as tiles (a picture and the name under it). The equipment palette and the
## build tools of the site fill one each; the bars place it beside the row that opened it and fit it
## to the room there (dock.gd).
class_name TilePanel
extends PanelContainer

const SEP := 6
const MAX_COLUMNS := 5
const DARK := Color(0.16, 0.2, 0.26)

var title: Label
var scroll: ScrollContainer
var grid: GridContainer
## The width of a tile, for the number of columns that fit.
var tile_w := 118.0
var _box: VBoxContainer


func _init(style: StyleBox, tile_width: float) -> void:
	tile_w = tile_width
	add_theme_stylebox_override("panel", style)
	_box = VBoxContainer.new()
	_box.add_theme_constant_override("separation", 6)
	add_child(_box)
	title = Label.new()
	title.add_theme_font_size_override("font_size", 13)
	title.add_theme_color_override("font_color", DARK)
	_box.add_child(title)
	scroll = ScrollContainer.new()
	scroll.horizontal_scroll_mode = ScrollContainer.SCROLL_MODE_DISABLED
	_box.add_child(scroll)
	grid = GridContainer.new()
	grid.columns = MAX_COLUMNS
	grid.add_theme_constant_override("h_separation", SEP)
	grid.add_theme_constant_override("v_separation", SEP)
	scroll.add_child(grid)
	visible = false


## Takes the tiles out at once, so the new ones keep their names.
func clear() -> void:
	for ch in grid.get_children():
		grid.remove_child(ch)
		ch.queue_free()


## Fits the panel in a room: as many columns as fit (at most five, and no more than the tiles), and
## as tall as the tiles, or as the room with a scroll bar when they do not fit.
func fit(room: Vector2) -> void:
	scale = Vector2.ONE
	var st := get_theme_stylebox("panel")
	var pad := st.get_minimum_size() if st != null else Vector2.ZERO
	var n := 0
	for ch in grid.get_children():
		if (ch as Control).visible:
			n += 1
	var bar_w := 14.0
	var cols := clampi(int((room.x - pad.x - bar_w + SEP) / (tile_w + SEP)), 1, clampi(n, 1, MAX_COLUMNS))
	grid.columns = cols
	var head := title.get_combined_minimum_size().y + float(_box.get_theme_constant("separation"))
	var want := grid.get_combined_minimum_size().y
	var room_h := maxf(room.y - pad.y - head, 60.0)
	var tall := minf(want, room_h)
	var w := grid.get_combined_minimum_size().x + (bar_w if want > room_h else 0.0)
	scroll.custom_minimum_size = Vector2(w, tall)
	size = Vector2.ZERO
