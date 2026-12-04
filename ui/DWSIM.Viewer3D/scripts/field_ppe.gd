## The field operator's safety (field_mode.gd): the protective equipment taken at the control room
## door, the PPE areas of the plant drawn on the ground with their signs, and the warnings. When the
## operator walks out for the first time, the kit opens; P changes it again at the door. When the
## operator walks into an area without what it asks for, or touches hot equipment, a warning shows
## and DWSIM tells the training session.
extends Node3D

const ITEMS := [["helmet", "Helmet"], ["glasses", "Safety glasses"], ["vest", "High-visibility vest"],
	["gloves", "Cotton gloves"], ["h2s", "H2S gas detector"], ["ears", "Ear protection"]]
const BASIC := ["helmet", "glasses", "vest", "gloves"]
## How near the control room door the kit can be changed, m.
const DOOR_RANGE := 6.0

var main: Node
var fm: Node
## What the operator wears now (ids of ITEMS).
var worn: Array = []
## The areas of the scene: {id, name, kind, centre, radius, ppe}.
var areas: Array = []
## What the window sent (for the self-test).
var sent: Array = []
var warning_text := ""
var _inside := {}
var _panel: PanelContainer
var _boxes := {}
var _warning: Label
var _warning_time := 0.0
var _built_for := ""
var _check := 0.0


func _init(owner_main: Node, owner_mode: Node) -> void:
	main = owner_main
	fm = owner_mode


func build_ui(parent: Node) -> void:
	_panel = PanelContainer.new()
	_panel.add_theme_stylebox_override("panel", main._panel_style())
	_panel.theme = main._light_theme()
	_panel.visible = false
	var box := VBoxContainer.new()
	box.add_theme_constant_override("separation", 6)
	_panel.add_child(box)
	var title := Label.new()
	title.text = "Protective equipment for the field"
	title.add_theme_color_override("font_color", Color(0.1, 0.1, 0.1))
	box.add_child(title)
	for it in ITEMS:
		var c := CheckBox.new()
		c.text = it[1]
		c.button_pressed = it[0] in BASIC
		c.focus_mode = Control.FOCUS_NONE
		box.add_child(c)
		_boxes[it[0]] = c
	var go_out := Button.new()
	go_out.text = "Go out"
	go_out.focus_mode = Control.FOCUS_NONE
	go_out.pressed.connect(go)
	box.add_child(go_out)
	parent.add_child(_panel)

	_warning = Label.new()
	_warning.add_theme_font_size_override("font_size", 20)
	_warning.add_theme_color_override("font_outline_color", Color(0, 0, 0, 0.9))
	_warning.add_theme_constant_override("outline_size", 6)
	main.as_hint(_warning)
	_warning.visible = false
	parent.add_child(_warning)


func is_open() -> bool:
	return _panel != null and _panel.visible


## The kit at the control room door.
func open_kit() -> void:
	for id in _boxes.keys():
		(_boxes[id] as CheckBox).button_pressed = id in worn if not worn.is_empty() else id in BASIC
	_panel.visible = true


## Takes the ticked equipment and goes out.
func go() -> void:
	worn = []
	for it in ITEMS:
		if (_boxes[it[0]] as CheckBox).button_pressed:
			worn.append(it[0])
	_panel.visible = false
	var m := {"type": "field.ppe", "items": worn.duplicate()}
	sent.append(m)
	if main.link != null:
		main.link.send(m)


## P: the kit again, at the door only.
func change_at_door(here: Vector3, door: Vector3) -> void:
	if door != Vector3.INF and Vector2(here.x - door.x, here.z - door.z).length() <= DOOR_RANGE:
		open_kit()
	else:
		warn("The protective equipment is changed at the control room door", "info")


func warn(text: String, level: String) -> void:
	warning_text = text
	_warning.text = text
	var colors := {"danger": Color(1, 0.35, 0.3), "hot": Color(1, 0.55, 0.2), "info": Color(1, 1, 1)}
	_warning.add_theme_color_override("font_color", colors.get(level, Color(1, 1, 1)))
	_warning.visible = true
	_warning_time = 6.0


## A safety warning from DWSIM (a hot surface).
func receive_safety(m: Dictionary) -> void:
	warn(str(m.get("text", "")), str(m.get("level", "hot")))


static func label_of(id: String) -> String:
	for it in ITEMS:
		if it[0] == id:
			var name := str(it[1])
			var shown := String(TranslationServer.translate(name))
			# in a sentence: the first letter in lower case ("H2S" stays as it is)
			return shown if shown.begins_with("H2S") else shown.left(1).to_lower() + shown.substr(1)
	return id


# --- the areas ---------------------------------------------------------------------------------
func _signature() -> String:
	return "%d:%d:%d" % [main.entries.size(), main.scenes_loaded, str(main.field_info.get("areas", [])).hash()]


func rebuild() -> void:
	for c in get_children():
		c.free()
	areas.clear()
	_inside.clear()
	var info: Dictionary = main.field_info if main.field_info is Dictionary else {}
	for a in info.get("areas", []):
		if not (a is Dictionary):
			continue
		var centre := Vector3.INF
		if a.get("place") is Array and (a["place"] as Array).size() >= 2:
			centre = SceneBuilder.vec(a["place"])
		else:
			var b: AABB = fm.ops._item_box(str(a.get("at", "")))
			if b.size != Vector3.ZERO:
				centre = b.get_center()
		if centre == Vector3.INF:
			continue
		centre.y = SiteObjects.ground_at(centre.x, centre.z)
		var r := maxf(1.0, float(a.get("radius", 5.0)))
		var kind := str(a.get("kind", "other"))
		var color := {"h2s": Color(0.6, 0.25, 0.85, 0.28), "noise": Color(1.0, 0.55, 0.1, 0.28)}.get(kind, Color(1.0, 0.9, 0.1, 0.28)) as Color
		var disc := MeshInstance3D.new()
		var cyl := CylinderMesh.new()
		cyl.top_radius = r
		cyl.bottom_radius = r
		cyl.height = 0.02
		cyl.radial_segments = 48
		disc.mesh = cyl
		var mat := StandardMaterial3D.new()
		mat.albedo_color = color
		mat.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA
		mat.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
		disc.material_override = mat
		disc.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
		add_child(disc)
		disc.global_position = centre + Vector3(0, 0.03, 0)
		var needs: Array = a.get("ppe", [])
		var sign := Label3D.new()
		var what := {"h2s": tr("H2S AREA"), "noise": tr("NOISE AREA")}.get(kind, tr("PPE AREA")) as String
		var list := PackedStringArray()
		for n in needs:
			list.append(label_of(str(n)))
		sign.text = "%s\n%s" % [what, ", ".join(list)] if not list.is_empty() else what
		sign.billboard = BaseMaterial3D.BILLBOARD_ENABLED
		sign.pixel_size = 0.0025
		sign.font_size = 48
		sign.outline_size = 12
		sign.modulate = Color(color.r, color.g, color.b, 1.0)
		add_child(sign)
		sign.global_position = centre + Vector3(0, 2.6, 0)
		areas.append({"id": str(a.get("id", "")), "name": str(a.get("name", "")), "kind": kind, "centre": centre, "radius": r, "ppe": needs})
	_built_for = _signature()


func _process(delta: float) -> void:
	if _warning != null and _warning.visible:
		_warning_time -= delta
		var size: Vector2 = main.get_viewport().get_visible_rect().size
		_warning.reset_size()
		_warning.position = Vector2((size.x - _warning.size.x) / 2.0, 60.0)
		if _warning_time <= 0.0:
			_warning.visible = false
	if _panel != null and _panel.visible:
		var s: Vector2 = main.get_viewport().get_visible_rect().size
		_panel.position = Vector2((s.x - _panel.size.x) / 2.0, (s.y - _panel.size.y) / 2.0)
	if not fm.active:
		return
	_check -= delta
	if _check <= 0.0:
		_check = 1.0
		if _signature() != _built_for:
			rebuild()
	var here: Vector3 = fm.position_now()
	for a in areas:
		var c: Vector3 = a["centre"]
		var inside := Vector2(here.x - c.x, here.z - c.z).length() <= float(a["radius"])
		var was := bool(_inside.get(a["id"], false))
		if inside and not was:
			var missing := PackedStringArray()
			for n in a["ppe"]:
				if not (str(n) in worn):
					missing.append(label_of(str(n)))
			var what := {"h2s": tr("H2S area"), "noise": tr("Noise area")}.get(a["kind"], tr("PPE area")) as String
			if missing.is_empty():
				warn(tr("%s: you have what it asks for") % what, "info")
			else:
				warn(tr("%s. Missing: %s") % [what, ", ".join(missing)], "danger")
		_inside[a["id"]] = inside
