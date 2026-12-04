## The digital twin in the 3D window, apart from the labels on the plant (live.gd): a banner at the top
## with where the twin follows the plant from, the plant's clock, how far the model is from the plant and
## whether the plant is steady; the latest reconciliation with a button to the suspect instrument, and the
## latest optimum. A ring around each instrument the reconciliation checked tells how far its reading is
## from the reconciled value (green within 2 sigmas, amber to 3, red beyond 3 and on the suspect). The
## banner shows only while the flowsheet has a twin.
extends Node3D

const INK := Color(0.11, 0.15, 0.2)
const SOFT := Color(0.27, 0.32, 0.38)
const OK_COLOR := Color(0.18, 0.62, 0.3)
const WARN_COLOR := Color(0.92, 0.6, 0.08)
const BAD_COLOR := Color(0.85, 0.15, 0.12)
const BANNER_W := 560.0
const GHOST := Color(0.52, 0.27, 0.78)

var main
## the last "twin" of the values, {} without a twin
var twin := {}
var banner: PanelContainer
var _title: Label
var _clock: Label
var _status: Label
var _recon_row: HBoxContainer
var _recon: Label
var _goto: Button
var _goto_id := ""
var _opt: Label
var _viewing: Label
var _maint_button: Button
var _alarm_line: Label
## The lines under the banner's first one (the state, the reconciliation, the optimum), folded
## until the user opens them with the arrow of the first line.
var _details: VBoxContainer
var _more: Button
var _banner_style: StyleBoxFlat
var _banner_border := []
## instrument or object id -> {ring, color}
var _rings := {}
var _ring_root: Node3D
var _pulse := 0.0


func _init(owner_main) -> void:
	main = owner_main


func _ready() -> void:
	_ring_root = Node3D.new()
	add_child(_ring_root)
	_build_banner()
	_build_round_panel()
	_build_time_bar()
	_build_maint_panel()


func _label(size: int, color: Color) -> Label:
	var l := Label.new()
	l.add_theme_font_size_override("font_size", size)
	l.add_theme_color_override("font_color", color)
	return l


func _build_banner() -> void:
	banner = PanelContainer.new()
	banner.name = "twin_banner"
	_banner_style = main._panel_style()
	_banner_border = [_banner_style.border_width_left, _banner_style.border_width_top, _banner_style.border_width_right, _banner_style.border_width_bottom, _banner_style.border_color]
	banner.add_theme_stylebox_override("panel", _banner_style)
	main._glass(banner, BANNER_W)
	banner.visible = false
	var vb := VBoxContainer.new()
	vb.add_theme_constant_override("separation", 2)
	banner.add_child(vb)
	var row := HBoxContainer.new()
	row.alignment = BoxContainer.ALIGNMENT_BEGIN
	vb.add_child(row)
	_title = _label(13, INK)
	_title.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	_title.text_overrun_behavior = TextServer.OVERRUN_TRIM_ELLIPSIS
	_title.vertical_alignment = VERTICAL_ALIGNMENT_CENTER
	row.add_child(_title)
	_clock = _label(12, SOFT)
	_clock.vertical_alignment = VERTICAL_ALIGNMENT_CENTER
	row.add_child(_clock)
	_maint_button = Button.new()
	_maint_button.name = "twin_maint_button"
	_maint_button.focus_mode = Control.FOCUS_NONE
	_maint_button.size_flags_vertical = Control.SIZE_SHRINK_CENTER
	_maint_button.tooltip_text = "The maintenance notes of the twin: when each piece of equipment reaches its cleaning limit."
	_maint_button.visible = false
	_maint_button.pressed.connect(func(): maint_panel.visible = not maint_panel.visible)
	row.add_child(_maint_button)
	_more = Button.new()
	_more.name = "twin_details_button"
	_more.flat = true
	_more.focus_mode = Control.FOCUS_NONE
	_more.size_flags_vertical = Control.SIZE_SHRINK_CENTER
	_more.add_theme_constant_override("icon_max_width", 16)
	_more.pressed.connect(func(): set_details(not _details.visible))
	row.add_child(_more)
	_viewing = _label(12, GHOST)
	_viewing.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	_viewing.custom_minimum_size = Vector2(BANNER_W - 20.0, 0)
	_viewing.visible = false
	vb.add_child(_viewing)
	_alarm_line = _label(12, BAD_COLOR)
	_alarm_line.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	_alarm_line.custom_minimum_size = Vector2(BANNER_W - 20.0, 0)
	_alarm_line.visible = false
	vb.add_child(_alarm_line)
	_details = VBoxContainer.new()
	_details.name = "twin_details"
	_details.add_theme_constant_override("separation", 2)
	_details.visible = false
	vb.add_child(_details)
	_status = _label(12, SOFT)
	_status.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	_status.custom_minimum_size = Vector2(BANNER_W - 20.0, 0)
	_details.add_child(_status)
	_recon_row = HBoxContainer.new()
	_recon_row.add_theme_constant_override("separation", 8)
	_details.add_child(_recon_row)
	_recon = _label(12, INK)
	_recon.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	_recon.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	_recon.vertical_alignment = VERTICAL_ALIGNMENT_CENTER
	_recon_row.add_child(_recon)
	_goto = Button.new()
	_goto.name = "twin_goto_suspect"
	_goto.focus_mode = Control.FOCUS_NONE
	_goto.size_flags_vertical = Control.SIZE_SHRINK_CENTER
	_goto.pressed.connect(go_to_suspect)
	_recon_row.add_child(_goto)
	_opt = _label(12, INK)
	_opt.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	_opt.custom_minimum_size = Vector2(BANNER_W - 20.0, 0)
	_details.add_child(_opt)
	# the dock gives the banner its width (dock.gd, the "top" region)
	banner.set_meta("dock_fit", fit_banner)
	main.hud.add_child(banner)
	set_details(false)


## Opens or folds the lines under the banner's first one.
func set_details(open: bool) -> void:
	_details.visible = open
	_more.icon = main.dock.icon("chevron-up" if open else "chevron-down") if main.dock != null else null
	_more.tooltip_text = "Fold the details of the twin" if open else "The state of the twin, the latest reconciliation and the latest optimum"
	banner.size = Vector2(banner.custom_minimum_size.x, 0.0)
	_tint_more()


## The arrow of the details turns red while the reconciliation suspects a transmitter, so that the
## folded banner still says so.
func _tint_more() -> void:
	if _more == null:
		return
	var r = twin.get("recon", null)
	var bad: bool = r is Dictionary and r.has("passed") and not bool(r["passed"])
	var c := BAD_COLOR if bad and not _details.visible else INK
	for k in ["icon_normal_color", "icon_hover_color", "icon_pressed_color", "icon_hover_pressed_color"]:
		_more.add_theme_color_override(k, c)


## The twin part of a values message (null or {} when the flowsheet has no twin).
func apply(t) -> void:
	twin = t if t is Dictionary else {}
	_update_banner()
	_update_rings()
	_update_round()
	_update_time_bar()
	_update_alarms()


func _update_banner() -> void:
	if twin.is_empty():
		banner.visible = false
		return
	var mirror := bool(twin.get("mirror", false))
	var src := str(twin.get("source", ""))
	_title.text = (tr("Digital twin following %s") if mirror else tr("Digital twin connected to %s")) % (src if src != "" else tr("the plant"))
	var bits := []
	if twin.has("plantTime"):
		bits.append(tr("plant %s") % str(twin["plantTime"]).substr(11))
	if twin.has("rms") and mirror:
		bits.append(tr("model %.1f %% off") % float(twin["rms"]))
	_clock.text = "   ".join(bits)
	if twin.has("rms") and mirror:
		var rms := float(twin["rms"])
		_clock.add_theme_color_override("font_color", BAD_COLOR if rms >= 5.0 else (WARN_COLOR if rms >= 2.0 else SOFT))
	var lines := []
	var st := str(twin.get("status", ""))
	if st != "":
		lines.append(st)
	var steady := str(twin.get("steady", ""))
	if steady != "":
		lines.append(steady)
	var flare := str(twin.get("flare", ""))
	if flare != "":
		lines.append(flare)
	_status.text = "\n".join(lines)
	_status.visible = not lines.is_empty()
	_update_recon()
	_update_opt()
	_tint_more()
	banner.visible = true


static func num(v, digits := 1) -> String:
	if v == null:
		return "-"
	var x := float(v)
	if absf(x) >= 1000.0:
		return "%.0f" % x
	return ("%." + str(digits) + "f") % x


## The latest reconciliation in one line: the global test and the suspect, and the button to it.
func _update_recon() -> void:
	var r = twin.get("recon", null)
	if not (r is Dictionary):
		_recon_row.visible = false
		_goto_id = ""
		return
	_recon_row.visible = true
	var text := tr("Reconciliation %s:") % str(r.get("time", "")) + " "
	if not r.has("passed"):
		text += tr("no global test (too few measured tags for the inputs it adjusts)")
		_recon.add_theme_color_override("font_color", SOFT)
	elif bool(r["passed"]):
		text += tr("the plant data agrees with the model (%s within %s, %d degrees of freedom)") % [num(r.get("objective")), num(r.get("limit")), int(r.get("dof", 0))]
		_recon.add_theme_color_override("font_color", OK_COLOR.darkened(0.25))
	else:
		text += tr("the plant data disagrees with the model (%s over %s)") % [num(r.get("objective")), num(r.get("limit"))]
		if r.has("suspect"):
			text += ". " + tr("Check %s: it reads %s %s, the reconciled value is %s (%s sigmas)") % [str(r["suspect"]), num(r.get("suspectMeasured"), 2), str(r.get("suspectUnits", "")), num(r.get("suspectReconciled"), 2), num(r.get("suspectNorm"))]
		_recon.add_theme_color_override("font_color", BAD_COLOR.darkened(0.2))
	_recon.text = text
	_goto_id = ""
	if r.has("suspectId") or r.has("suspectInst"):
		var gid: String = main.live.instrument_of({"inst": r.get("suspectInst", ""), "id": r.get("suspectId", "")})
		if main.entries.has(gid):
			_goto_id = gid
	_goto.visible = _goto_id != ""
	if _goto_id != "":
		# the instrument's tag ("TT-101"), not the item's ("TI TT-101")
		_goto.text = tr("Go to %s") % str(r.get("suspect", "")).get_slice(".", 0)


## The latest optimum in one line: the objective before and after, and whether it went to the Write-back tab.
func _update_opt() -> void:
	var o = twin.get("opt", null)
	if not (o is Dictionary):
		_opt.visible = false
		return
	_opt.visible = true
	var what := str(o.get("objective", tr("objective")))
	var u := str(o.get("units", ""))
	var text := tr("Optimum %s: %s %s to %s %s (%s %% better)") % [str(o.get("time", "")), what, num(o.get("initial")), num(o.get("optimum")), u, num(o.get("gain"), 2)]
	var moves := []
	for v in o.get("vars", []):
		if v is Dictionary and bool(v.get("changes", false)):
			moves.append(tr("%s %s to %s %s") % [str(v.get("tag", "")), num(v.get("now")), num(v.get("rec")), str(v.get("units", ""))])
	if not moves.is_empty():
		text += "; " + ", ".join(moves)
	var limits := []
	for c in o.get("active", []):
		if c is Dictionary:
			limits.append(str(c.get("target", "")))
	if not limits.is_empty():
		text += "; " + tr("held by %s") % ", ".join(limits)
	text += ". " + (tr("Waiting on the Write-back tab.") if bool(o.get("worth", false)) else tr("Not worth recommending."))
	_opt.text = text


## Glides to the instrument the reconciliation suspects and selects it.
func go_to_suspect() -> void:
	if _goto_id == "" or not main.entries.has(_goto_id):
		return
	main._set_selection([_goto_id], true)
	main.fly_to(_goto_id)


# --- rings -------------------------------------------------------------------------------------

## The ring colour of a normalized residual.
static func norm_color(n: float, suspect: bool) -> Color:
	if suspect or absf(n) > 3.0:
		return BAD_COLOR
	if absf(n) >= 2.0:
		return WARN_COLOR
	return OK_COLOR


## One ring per instrument (or measured object) the latest reconciliation checked, in the colour of its
## worst tag; the suspect's ring pulses.
func _update_rings() -> void:
	var wanted := {}
	var suspect := str(twin.get("recon", {}).get("suspect", "")) if twin.get("recon", null) is Dictionary else ""
	for t in twin.get("tags", []):
		if not (t is Dictionary) or not t.has("norm"):
			continue
		var id: String = main.live.instrument_of(t) if main.live != null else str(t.get("id", ""))
		if not main.entries.has(id) or main.entries[id]["kind"] == "line":
			continue
		var is_s := str(t.get("label", "")) == suspect
		var c := norm_color(float(t["norm"]), is_s)
		var rank := 2 if c == BAD_COLOR else (1 if c == WARN_COLOR else 0)
		if not wanted.has(id) or rank > int(wanted[id]["rank"]):
			wanted[id] = {"color": c, "rank": rank, "suspect": is_s or bool(wanted.get(id, {}).get("suspect", false))}
		elif is_s:
			wanted[id]["suspect"] = true
	for id in _rings.keys():
		if not wanted.has(id) or not main.entries.has(id):
			_drop_ring(id)
	for id in wanted.keys():
		var w: Dictionary = wanted[id]
		var have: Dictionary = _rings.get(id, {})
		if have.is_empty() or have["color"] != w["color"] or not is_instance_valid(have["ring"]):
			_drop_ring(id)
			have = {"color": w["color"], "ring": _ring(id, w["color"]), "suspect": w["suspect"]}
			_rings[id] = have
		have["suspect"] = w["suspect"]


func _ring(id: String, c: Color) -> MeshInstance3D:
	var box: AABB = main.entry_bounds(id)
	var r := maxf(0.45, maxf(box.size.x, box.size.z) * 0.5 + 0.35)
	var mesh := TorusMesh.new()
	mesh.inner_radius = r
	mesh.outer_radius = r + 0.12
	mesh.rings = 48
	var mi := MeshInstance3D.new()
	mi.mesh = mesh
	var m := StandardMaterial3D.new()
	m.albedo_color = c
	m.emission_enabled = true
	m.emission = c
	m.emission_energy_multiplier = 1.4
	mi.material_override = m
	mi.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	mi.position = Vector3(box.get_center().x, box.position.y + box.size.y * 0.5, box.get_center().z)
	mi.set_meta("twin_ring", id)
	_ring_root.add_child(mi)
	return mi


func _drop_ring(id) -> void:
	var have: Dictionary = _rings.get(id, {})
	if not have.is_empty() and is_instance_valid(have["ring"]):
		have["ring"].queue_free()
	_rings.erase(id)


## The scene was built again: the rings and the beacon go with the old items.
func refresh() -> void:
	for id in _rings.keys():
		_drop_ring(id)
	_update_rings()
	_update_recon()
	_beacon_for = ""
	if _beacon != null and is_instance_valid(_beacon):
		_beacon.queue_free()
	_beacon = null
	_update_round()


func _process(delta: float) -> void:
	_pulse += delta
	var k := 1.0 + 0.12 * sin(_pulse * 5.0)
	for have in _rings.values():
		if bool(have.get("suspect", false)) and is_instance_valid(have["ring"]):
			have["ring"].scale = Vector3(k, 1.0, k)
	if _beacon != null and is_instance_valid(_beacon):
		_beacon.scale = Vector3(k, 1.0, k)
	_update_path(delta)
	_time_tick(delta)
	_maint_tick(delta)
	_flash_tick(delta)


## The banner as wide as the room the dock gives it, up to BANNER_W.
func fit_banner(room: float) -> void:
	var w := clampf(room, 320.0, BANNER_W)
	if absf(banner.custom_minimum_size.x - w) > 0.5:
		banner.custom_minimum_size.x = w
		for l in [_status, _opt, _viewing, _alarm_line]:
			l.custom_minimum_size.x = w - 20.0
	# the wrapped labels ask for less height once they have their width: the panel shrinks to them
	banner.size = Vector2(w, 0.0)


## An answer to a twin.* request.
func on_reply(m: Dictionary) -> void:
	match str(m.get("type", "")):
		"twin.read":
			main._show_toast(str(m.get("message", tr("The reading went to the twin."))))
		"twin.round":
			if m.get("field", null) is Dictionary:
				twin["field"] = m["field"]
				_update_round()
		"twin.span":
			_on_span(m)
		"twin.at":
			_on_at(m)
		"twin.maint":
			_on_maint(m)


## A twin.* request that failed: say why.
func on_error(m: Dictionary) -> void:
	if str(m.get("for", "")) == "twin.at":
		_waiting_at = false
		if _ghost_kind != "":
			_set_ghost_buttons("")
	main._show_toast(tr("Digital twin: %s") % str(m.get("message", "")))


# --- the round -----------------------------------------------------------------------------------

## The round the twin proposes, from values.twin.field.round: {id, tag, units, at, object, inst, gauge,
## gaugeTag, what, why, state, who, since, verdict?, reading?}; {} without one.
var round := {}
var round_panel: PanelContainer
var _round_title: Label
var _round_what: Label
var _round_why: Label
var _round_state: Label
var _round_where: Label
var _round_buttons: HBoxContainer
var _round_go: Button
var _round_start: Button
var _round_cancel: Button
var _round_read_row: HBoxContainer
var _round_edit: LineEdit
var _round_units: Label
var _round_send: Button
var _beacon: Node3D
var _beacon_for := ""
var _path: Node3D
var _path_clock := 0.0
## what the round panel sent, for the self-tests
var round_sent: Array = []


func _build_round_panel() -> void:
	round_panel = PanelContainer.new()
	round_panel.name = "twin_round"
	round_panel.add_theme_stylebox_override("panel", main._panel_style())
	main._glass(round_panel)
	round_panel.visible = false
	var vb := VBoxContainer.new()
	vb.add_theme_constant_override("separation", 4)
	round_panel.add_child(vb)
	_round_title = _label(13, INK)
	_round_title.text = "Round from the twin"
	vb.add_child(_round_title)
	_round_what = _label(12, INK)
	_round_what.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	_round_what.custom_minimum_size = Vector2(main.PANEL_W - 20.0, 0)
	vb.add_child(_round_what)
	_round_why = _label(12, SOFT)
	_round_why.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	_round_why.custom_minimum_size = Vector2(main.PANEL_W - 20.0, 0)
	vb.add_child(_round_why)
	_round_where = _label(12, SOFT)
	vb.add_child(_round_where)
	_round_state = _label(12, INK)
	_round_state.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	_round_state.custom_minimum_size = Vector2(main.PANEL_W - 20.0, 0)
	vb.add_child(_round_state)
	_round_buttons = HBoxContainer.new()
	vb.add_child(_round_buttons)
	_round_go = _button("Show me", "Glides the view to the point to read.", func(): _go_round())
	_round_start = _button("I'm going", "Tells the twin that you take the round.", func(): _send_round("start"))
	_round_cancel = _button("Cancel", "Drops the round.", func(): _send_round("cancel"))
	for b in [_round_go, _round_start, _round_cancel]:
		_round_buttons.add_child(b)
	_round_read_row = HBoxContainer.new()
	vb.add_child(_round_read_row)
	_round_edit = LineEdit.new()
	_round_edit.name = "twin_round_value"
	_round_edit.placeholder_text = "reading"
	_round_edit.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	_round_edit.text_submitted.connect(func(_t): _send_reading())
	_round_read_row.add_child(_round_edit)
	_round_units = _label(12, SOFT)
	_round_units.vertical_alignment = VERTICAL_ALIGNMENT_CENTER
	_round_read_row.add_child(_round_units)
	_round_send = _button("Send", "Sends the reading to the twin: the next reconciliation uses it.", func(): _send_reading())
	_round_read_row.add_child(_round_send)
	main.hud.add_child(round_panel)


func _button(text: String, tip: String, action: Callable) -> Button:
	var b := Button.new()
	b.text = text
	b.tooltip_text = tip
	b.focus_mode = Control.FOCUS_NONE
	b.pressed.connect(action)
	return b


## What the round was the last time it changed, so that a new round or a new verdict calls the
## user to the clipboard of the bottom row.
var _round_key := ""


func _update_round() -> void:
	var f = twin.get("field", null)
	var r = f.get("round", null) if f is Dictionary else null
	round = r if r is Dictionary else {}
	if round.is_empty():
		# the round's menu closes with it
		if main.dock != null and main.dock.is_open("round"):
			main.dock.close()
		_round_key = ""
		_set_beacon("")
		return
	var state := str(round.get("state", ""))
	var open := state == "proposed" or state == "started"
	var units := str(round.get("units", ""))
	_round_title.text = tr("Round from the twin: %s") % str(round.get("tag", "")).get_slice(".", 0)
	_round_what.text = str(round.get("what", ""))
	_round_why.text = str(round.get("why", ""))
	_round_what.visible = open
	_round_why.visible = open
	var text := ""
	match state:
		"proposed":
			text = tr("Proposed at %s and not taken yet.") % str(round.get("since", ""))
		"started":
			text = tr("%s took it at %s.") % [str(round.get("who", tr("Someone"))), str(round.get("since", ""))]
		"done":
			text = tr("Read %s %s by %s.") % [num(round.get("reading", null), 2), units, str(round.get("who", ""))]
			if round.has("verdict"):
				text += " " + str(round["verdict"])
			else:
				text += " " + tr("Waiting for the reconciliation.")
		"cancelled":
			text = str(round.get("verdict", tr("Cancelled.")))
	_round_state.text = text
	var can_act: bool = main.link == null or not main.link.is_view()
	_round_start.visible = state == "proposed" and can_act
	_round_cancel.visible = open and can_act
	_round_read_row.visible = open and can_act
	_round_units.text = units
	# the round shows in its menu (the clipboard of the bottom row); a new round or a new verdict
	# tints the clipboard and says so
	var key := "%s|%s|%s" % [str(round.get("tag", "")), str(round.get("since", "")), state]
	if key != _round_key:
		_round_key = key
		if main.dock != null and (state == "proposed" or state == "done"):
			main.dock.call_attention("round", (tr("%s: a field reading (the clipboard at the bottom)") if state == "proposed" \
				else tr("%s: the verdict (the clipboard at the bottom)")) % _round_title.text)
	_set_beacon(str(round.get("at", "")) if open else "")


## Glides the view to the point of the round (outside the walk; walking, the path on the ground shows the way).
func _go_round() -> void:
	var id := _round_target()
	if id == "":
		return
	if main.field_mode != null and main.field_mode.active:
		main._show_toast(tr("Follow the path on the ground to %s.") % str(round.get("tag", "")).get_slice(".", 0))
		return
	main._set_selection([id], true)
	main.fly_to(id)


func _round_target() -> String:
	var id := str(round.get("at", ""))
	if id == "":
		return ""
	var found: String = main.live.instrument_of({"inst": id, "id": id}) if main.live != null else id
	return found if main.entries.has(found) else ""


func _send_round(action: String) -> void:
	if round.is_empty():
		return
	var m := {"type": "twin.round", "action": action, "id": str(round.get("id", ""))}
	round_sent.append(m)
	if main.link != null:
		main.link.send(m)


func _send_reading() -> void:
	var t := _round_edit.text.strip_edges().replace(",", ".")
	if not t.is_valid_float():
		main._show_toast("Type the reading as a number.")
		return
	_send_value(t.to_float(), str(round.get("gaugeTag", "")))
	_round_edit.text = ""
	_round_edit.release_focus()


func _send_value(value: float, gauge: String) -> void:
	if round.is_empty():
		return
	var m := {"type": "twin.read", "tag": str(round.get("tag", "")), "value": value, "gauge": gauge}
	round_sent.append(m)
	if main.link != null:
		main.link.send(m)


## A dial read in the walk (field_ops): when it is the round's gauge, the reading goes to the twin too.
func field_read(gauge_id: String, value: float) -> void:
	if checks_gauge(gauge_id):
		_send_value(value, str(round.get("gaugeTag", "")))


## Whether a gauge is the one the open round reads (its needle doesn't show the model's value).
func checks_gauge(gauge_id: String) -> bool:
	if round.is_empty() or gauge_id == "":
		return false
	var state := str(round.get("state", ""))
	return (state == "proposed" or state == "started") and str(round.get("gauge", "")) == gauge_id


## A light column over the point of the round, seen from anywhere in the plant.
func _set_beacon(id: String) -> void:
	var target := _round_target() if id != "" else ""
	if target == _beacon_for and (target == "" or is_instance_valid(_beacon)):
		return
	if _beacon != null and is_instance_valid(_beacon):
		_beacon.queue_free()
	_beacon = null
	_beacon_for = target
	if target == "":
		return
	var box: AABB = main.entry_bounds(target)
	_beacon = Node3D.new()
	_beacon.name = "twin_beacon"
	var col := MeshInstance3D.new()
	var cyl := CylinderMesh.new()
	cyl.top_radius = 0.18
	cyl.bottom_radius = 0.18
	cyl.height = 14.0
	col.mesh = cyl
	var m := StandardMaterial3D.new()
	m.albedo_color = Color(1.0, 0.72, 0.1, 0.45)
	m.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA
	m.emission_enabled = true
	m.emission = Color(1.0, 0.65, 0.05)
	m.emission_energy_multiplier = 2.0
	m.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	col.material_override = m
	col.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	col.position = Vector3(0, 7.0, 0)
	_beacon.add_child(col)
	var ring := MeshInstance3D.new()
	var tor := TorusMesh.new()
	tor.inner_radius = 1.1
	tor.outer_radius = 1.3
	ring.mesh = tor
	ring.material_override = m
	ring.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	ring.position = Vector3(0, 0.05, 0)
	_beacon.add_child(ring)
	add_child(_beacon)
	_beacon.global_position = Vector3(box.get_center().x, box.end.y + 0.3, box.get_center().z)
	# the ring on the ground under the point, the column above it
	ring.global_position = Vector3(box.get_center().x, 0.05, box.get_center().z)


## In the walk: a dashed path on the ground from the operator to the point, and how far it is.
func _update_path(delta: float) -> void:
	_path_clock -= delta
	if _path_clock > 0.0:
		return
	_path_clock = 0.4
	var fm = main.field_mode
	var walking: bool = fm != null and fm.active and fm.body != null and _beacon != null and is_instance_valid(_beacon)
	if not walking:
		if _path != null and is_instance_valid(_path):
			_path.queue_free()
		_path = null
		_round_where.visible = false
		return
	var from: Vector3 = fm.body.global_position
	var to: Vector3 = _beacon.global_position
	var flat := Vector2(to.x - from.x, to.z - from.z)
	var dist := flat.length()
	_round_where.visible = true
	_round_where.text = tr("%.0f m from you") % dist if dist > 2.0 else tr("You are there: read the gauge.")
	if _path != null and is_instance_valid(_path):
		_path.queue_free()
	_path = Node3D.new()
	add_child(_path)
	if dist < 2.0:
		return
	var dir := flat / dist
	var m := StandardMaterial3D.new()
	m.albedo_color = Color(1.0, 0.72, 0.1)
	m.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	var mesh := BoxMesh.new()
	mesh.size = Vector3(0.18, 0.02, 0.6)
	var steps := int(min(dist - 1.0, 80.0))
	for i in range(1, steps, 1):
		var dash := MeshInstance3D.new()
		dash.mesh = mesh
		dash.material_override = m
		dash.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
		_path.add_child(dash)
		dash.global_position = Vector3(from.x + dir.x * i, 0.04, from.z + dir.y * i)
		dash.rotation.y = atan2(dir.x, dir.y)


# --- the time bar ----------------------------------------------------------------------------------

## At the bottom: drag back to see the plant as the twin recorded it, ahead to see the forecast; "Now"
## comes back to the live twin. "What-if" and "Optimum" lay that state over the live plant (the ghost).
var time_bar: PanelContainer
var _slider: HSlider
var _time_label: Label
var _now_button: Button
var _whatif_button: Button
var _opt_button: Button
var span := {}
var _span_clock := 0.0
var _at_clock := -1.0
var _waiting_at := false
var _ghost_kind := ""
var _setting_slider := false
## what the bar asked, for the self-tests
var at_sent: Array = []


func _build_time_bar() -> void:
	time_bar = PanelContainer.new()
	time_bar.name = "twin_time"
	time_bar.add_theme_stylebox_override("panel", main._panel_style())
	main._glass(time_bar, 0.0)
	time_bar.visible = false
	var row := HBoxContainer.new()
	row.add_theme_constant_override("separation", 8)
	time_bar.add_child(row)
	var cap := _label(12, INK)
	cap.text = "Time"
	cap.vertical_alignment = VERTICAL_ALIGNMENT_CENTER
	row.add_child(cap)
	_slider = HSlider.new()
	_slider.name = "twin_time_slider"
	_slider.custom_minimum_size = Vector2(300, 0)
	_slider.size_flags_vertical = Control.SIZE_SHRINK_CENTER
	_slider.step = 0.5
	_slider.min_value = 0.0
	_slider.max_value = 0.0
	_slider.focus_mode = Control.FOCUS_NONE
	_slider.tooltip_text = "Drag back to see the plant as the twin recorded it, ahead to see the forecast."
	_slider.value_changed.connect(_on_slide)
	row.add_child(_slider)
	_time_label = _label(12, INK)
	_time_label.custom_minimum_size = Vector2(120, 0)
	_time_label.vertical_alignment = VERTICAL_ALIGNMENT_CENTER
	_time_label.text = "Now"
	row.add_child(_time_label)
	_now_button = _button("Now", "Back to the live twin.", func(): go_live())
	_whatif_button = _button("What-if", "Lays the latest what-if over the plant: where it ends, in purple.", func(): _toggle_ghost("whatif"))
	_opt_button = _button("Optimum", "Lays the latest optimum over the plant, in purple.", func(): _toggle_ghost("opt"))
	for b in [_now_button, _whatif_button, _opt_button]:
		b.size_flags_vertical = Control.SIZE_SHRINK_CENTER
		row.add_child(b)
	for b in [_whatif_button, _opt_button]:
		b.toggle_mode = true
	_follow = CheckBox.new()
	_follow.name = "twin_follow_alarms"
	_follow.text = "Follow HH/LL alarms"
	_follow.focus_mode = Control.FOCUS_NONE
	_follow.size_flags_vertical = Control.SIZE_SHRINK_CENTER
	_follow.tooltip_text = "When a very high or very low alarm comes in, the view goes to the instrument and the banner flashes."
	# on by default on the screens of a control room, off in the window of the flowsheet
	_follow.button_pressed = main.link != null and main.link.is_view()
	row.add_child(_follow)
	time_bar.set_meta("dock_need", time_bar_need)
	time_bar.set_meta("dock_fit", fit_time)
	main.hud.add_child(time_bar)


## The width the icons of the three buttons of the time bar take (icon and gap, all three).
const TIME_ICONS_W := 3.0 * (UiTheme.BUTTON_ICON + 6.0)


## The narrowest the time bar gets (its slider at its shortest, its buttons without their icons).
func time_bar_need() -> float:
	if time_bar == null:
		return 0.0
	return time_bar.get_combined_minimum_size().x - _slider.custom_minimum_size.x + 120.0 \
		- (TIME_ICONS_W if _time_icons_on() else 0.0)


## The time bar in a room the dock gives it: the slider gives up width when the room is short, and
## when the slider is at its shortest, the buttons give up their icons.
func fit_time(room: float) -> void:
	var others := time_bar.get_combined_minimum_size().x - _slider.custom_minimum_size.x
	if _time_icons_on():
		others -= TIME_ICONS_W
	var icons := room - others - TIME_ICONS_W >= 120.0
	if icons != _time_icons_on():
		_time_icons(icons)
	if icons:
		others += TIME_ICONS_W
	var sw := clampf(room - others, 120.0, 300.0)
	if absf(_slider.custom_minimum_size.x - sw) > 0.5:
		_slider.custom_minimum_size.x = sw
	time_bar.size = Vector2.ZERO


func _time_icons_on() -> bool:
	return _now_button.icon != null


## Puts the icons of the buttons of the time bar on or takes them off. The "auto_icon" meta stays,
## so UiTheme.decorate does not put an icon back that the bar took off.
func _time_icons(on: bool) -> void:
	for b in [_now_button, _whatif_button, _opt_button]:
		var icon_name: String = UiTheme.BUTTON_ICONS.get(str(b.text), "")
		b.set_meta("auto_icon", icon_name)
		b.icon = UiTheme.icon(icon_name) if on and icon_name != "" else null
		b.add_theme_constant_override("icon_max_width", UiTheme.BUTTON_ICON)


func _update_time_bar() -> void:
	var on := not twin.is_empty() and bool(twin.get("mirror", false))
	if time_bar.visible != on:
		time_bar.visible = on
		if on:
			_span_clock = 0.0
		else:
			go_live()


func _time_tick(delta: float) -> void:
	if time_bar == null or not time_bar.visible:
		return
	_span_clock -= delta
	if _span_clock <= 0.0:
		_span_clock = 30.0
		_send({"type": "twin.span"})
	if _at_clock > 0.0:
		_at_clock -= delta
		if _at_clock <= 0.0:
			_ask_at()


func _send(m: Dictionary) -> void:
	if m.get("type", "") == "twin.at":
		at_sent.append(m)
	if main.link != null:
		main.link.send(m)


func _on_span(m: Dictionary) -> void:
	span = m
	var past := float(m.get("past", 0.0))
	var ahead := float(m.get("ahead", 0.0))
	_setting_slider = true
	_slider.min_value = -floorf(past * 2.0) / 2.0
	_slider.max_value = floorf(ahead * 2.0) / 2.0
	_setting_slider = false
	_whatif_button.disabled = not bool(m.get("whatif", false))
	_opt_button.disabled = not bool(m.get("opt", false))
	var tips := []
	if past > 0.0:
		tips.append(tr("%s back") % _span_text(past))
	if ahead > 0.0:
		tips.append(tr("forecast %s ahead") % _span_text(ahead))
	_slider.tooltip_text = tr("Drag back to see the plant as the twin recorded it, ahead to see the forecast (%s).") % ", ".join(tips) if not tips.is_empty() \
		else tr("Drag back to see the plant as the twin recorded it, ahead to see the forecast.")


static func _span_text(minutes: float) -> String:
	if minutes >= 120.0:
		return "%.0f h" % (minutes / 60.0)
	return "%.0f min" % minutes


func _on_slide(v: float) -> void:
	if _setting_slider:
		return
	if _ghost_kind != "":
		_set_ghost_buttons("")
	if absf(v) < 0.25:
		go_live()
		return
	_time_label.text = ("%+.1f min" % v)
	_at_clock = 0.3


func _ask_at() -> void:
	var v := _slider.value
	if absf(v) < 0.25 and _ghost_kind == "":
		return
	_waiting_at = true
	_send({"type": "twin.at", "min": v, "ghost": _ghost_kind})


func _toggle_ghost(kind: String) -> void:
	if _ghost_kind == kind:
		go_live()
		return
	_set_ghost_buttons(kind)
	_setting_slider = true
	_slider.value = 0.0
	_setting_slider = false
	_ask_at()


func _set_ghost_buttons(kind: String) -> void:
	_ghost_kind = kind
	_whatif_button.set_pressed_no_signal(kind == "whatif")
	_opt_button.set_pressed_no_signal(kind == "opt")


## Back to the live twin: the slider at zero, without a ghost.
func go_live() -> void:
	_at_clock = -1.0
	_waiting_at = false
	_set_ghost_buttons("")
	_setting_slider = true
	if _slider != null:
		_slider.value = 0.0
	_setting_slider = false
	if _time_label != null:
		_time_label.text = "Now"
	if _viewing != null:
		_viewing.visible = false
	if main.live != null and (not main.live.view_twin.is_empty() or not main.live.ghost.is_empty()):
		main.live.view_twin = {}
		main.live.ghost = []
		main.live._draw_twin()


## The answer to twin.at: the recorded plant in place of the live one, or the ghost over it.
func _on_at(m: Dictionary) -> void:
	_waiting_at = false
	var kind := str(m.get("kind", ""))
	var when := str(m.get("when", ""))
	var live = main.live
	if live == null:
		return
	if kind == "history":
		live.view_twin = {"mirror": true, "tags": m.get("tags", [])}
		live.ghost = []
		_viewing.text = tr("Viewing %s (history): the plant and the model as the twin recorded them. Now goes back to the live twin.") % when
		_time_label.text = tr("%s  history") % when
	else:
		live.view_twin = {}
		live.ghost = m.get("ghost", [])
		var n := 0
		for g in live.ghost:
			if g is Dictionary and bool(g.get("change", false)):
				n += 1
		match kind:
			"forecast":
				_viewing.text = tr("Forecast for %s, in purple over the plant: %s.") % [when, _moves(n)]
				_time_label.text = tr("%s  forecast") % when
			"whatif":
				_viewing.text = tr("What-if at %s, in purple over the plant: %s.") % [when, _moves(n)]
				_time_label.text = tr("What-if %s") % when
			"opt":
				_viewing.text = tr("The latest optimum, in purple over the plant: %s.") % _moves(n)
				_time_label.text = "Optimum"
	_viewing.visible = true
	live._draw_twin()


static func _moves(n: int) -> String:
	if n == 0:
		return TranslationServer.translate("the values stay where they are")
	return TranslationServer.translate("1 value moves") if n == 1 else TranslationServer.translate("%d values move") % n


# --- maintenance notes ---------------------------------------------------------------------------

## twin.maint: per tracked parameter, its health trend and when it reaches the cleaning limit. A work
## order hangs on the equipment that heads for its limit (red past it, amber within the soon days,
## blue later), with the curve and the date; the panel lists every note, the most urgent first.
var maint := {}
var maint_panel: PanelContainer
var _maint_head: Label
var _maint_list: VBoxContainer
var _maint_clock := 3.0
var _wo := {}


class Spark extends Control:
	var pts: Array = []
	var limit := 70.0
	var color := Color(0.15, 0.38, 0.62)

	func _draw() -> void:
		if pts.size() < 2:
			return
		var span := maxf(float(pts[0][0]), 1e-6)
		var lo := limit
		var hi := limit
		for p in pts:
			lo = minf(lo, float(p[1]))
			hi = maxf(hi, float(p[1]))
		var pad := maxf((hi - lo) * 0.1, 0.5)
		lo -= pad
		hi += pad
		var w := size.x
		var h := size.y
		var f := func(p) -> Vector2:
			return Vector2(w * (1.0 - float(p[0]) / span), h * (1.0 - (float(p[1]) - lo) / (hi - lo)))
		var ly := h * (1.0 - (limit - lo) / (hi - lo))
		var x := 0.0
		while x < w:
			draw_line(Vector2(x, ly), Vector2(minf(x + 4.0, w), ly), Color(0.85, 0.15, 0.12), 1.0)
			x += 7.0
		var line := PackedVector2Array()
		for p in pts:
			line.append(f.call(p))
		draw_polyline(line, color, 1.5, true)
		draw_circle(line[line.size() - 1], 2.5, color)


func _build_maint_panel() -> void:
	maint_panel = PanelContainer.new()
	maint_panel.name = "twin_maint"
	maint_panel.set_meta("dock_match", true)
	maint_panel.add_theme_stylebox_override("panel", main._panel_style())
	main._glass(maint_panel)
	maint_panel.visible = false
	var vb := VBoxContainer.new()
	vb.add_theme_constant_override("separation", 4)
	maint_panel.add_child(vb)
	_maint_head = _label(13, INK)
	_maint_head.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	_maint_head.custom_minimum_size = Vector2(main.PANEL_W - 20.0, 0)
	vb.add_child(_maint_head)
	_maint_list = VBoxContainer.new()
	_maint_list.add_theme_constant_override("separation", 2)
	vb.add_child(_maint_list)
	main.hud.add_child(maint_panel)


func _maint_tick(delta: float) -> void:
	if banner == null or not banner.visible:
		return
	_maint_clock -= delta
	if _maint_clock <= 0.0:
		_maint_clock = 60.0
		_send({"type": "twin.maint"})
	_place_work_orders()


static func status_color(st: String) -> Color:
	match st:
		"due":
			return BAD_COLOR
		"soon":
			return WARN_COLOR
		"ok":
			return Color(0.15, 0.38, 0.62)
	return SOFT


## The notes that ask for a job, the most urgent first: past the limit, then the nearest date.
func urgent() -> Array:
	var out := []
	for it in maint.get("items", []):
		if it is Dictionary and ["due", "soon", "ok"].has(str(it.get("status", ""))):
			out.append(it)
	return out


func _on_maint(m: Dictionary) -> void:
	maint = m
	var items: Array = m.get("items", [])
	var jobs := urgent()
	_maint_button.text = tr("Work orders (%d)") % jobs.size() if not jobs.is_empty() else "Maintenance notes"
	_maint_button.visible = not items.is_empty()
	_maint_button.add_theme_color_override("font_color", status_color(str(jobs[0].get("status", ""))) if not jobs.is_empty() else INK)
	_maint_head.text = tr("Maintenance notes from the twin: each tracked parameter's health in the historian and when it reaches %.0f %% of nominal.") % float(m.get("cleanAt", 70.0))
	for c in _maint_list.get_children():
		c.queue_free()
	for it in items:
		if not (it is Dictionary):
			continue
		var b := Button.new()
		b.text = str(it.get("text", ""))
		b.alignment = HORIZONTAL_ALIGNMENT_LEFT
		b.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
		b.custom_minimum_size = Vector2(main.PANEL_W - 20.0, 0)
		b.flat = true
		b.focus_mode = Control.FOCUS_NONE
		b.add_theme_font_size_override("font_size", 12)
		var sc := status_color(str(it.get("status", "")))
		for k in ["font_color", "font_hover_color", "font_pressed_color", "font_focus_color", "font_hover_pressed_color"]:
			b.add_theme_color_override(k, sc)
		b.tooltip_text = "Shows the equipment."
		var id := str(it.get("id", ""))
		b.pressed.connect(func(): _show_equipment(id))
		_maint_list.add_child(b)
	var keep := {}
	for it in jobs:
		var id := str(it.get("id", ""))
		if not main.entries.has(id):
			continue
		keep[id] = true
		_work_order(id, it)
	for id in _wo.keys():
		if not keep.has(id):
			if is_instance_valid(_wo[id]["panel"]):
				_wo[id]["panel"].queue_free()
			_wo.erase(id)


func _show_equipment(id: String) -> void:
	if not main.entries.has(id):
		return
	main._set_selection([id], true)
	main.fly_to(id)


## A tag on the equipment: the work order, the curve of the health with the limit, and the date.
func _work_order(id: String, it: Dictionary) -> void:
	var have: Dictionary = _wo.get(id, {})
	if have.is_empty() or not is_instance_valid(have["panel"]):
		var p := PanelContainer.new()
		p.name = "twin_wo"
		p.mouse_filter = Control.MOUSE_FILTER_IGNORE
		var vb := VBoxContainer.new()
		vb.add_theme_constant_override("separation", 1)
		vb.mouse_filter = Control.MOUSE_FILTER_IGNORE
		p.add_child(vb)
		var title := _label(12, INK)
		vb.add_child(title)
		var line1 := _label(12, INK)
		vb.add_child(line1)
		var line2 := _label(12, INK)
		vb.add_child(line2)
		var spark := Spark.new()
		spark.custom_minimum_size = Vector2(170, 34)
		spark.mouse_filter = Control.MOUSE_FILTER_IGNORE
		vb.add_child(spark)
		main.hud.add_child(p)
		main.hud.move_child(p, 0)
		have = {"panel": p, "title": title, "line1": line1, "line2": line2, "spark": spark}
		_wo[id] = have
	var st := str(it.get("status", ""))
	var c := status_color(st)
	var sb := StyleBoxFlat.new()
	sb.bg_color = Color(1, 1, 1, 0.9)
	sb.border_color = c
	sb.border_width_left = 4
	sb.set_corner_radius_all(4)
	sb.content_margin_left = 8
	sb.content_margin_right = 6
	sb.content_margin_top = 4
	sb.content_margin_bottom = 4
	have["panel"].add_theme_stylebox_override("panel", sb)
	have["title"].text = tr("Work order  %s") % str(it.get("tag", id))
	have["title"].add_theme_color_override("font_color", c)
	if it.has("rate"):
		have["line1"].text = (tr("%s at %.0f %% of nominal, falling %.1f %% a day") if float(it["rate"]) < 0.0 \
			else tr("%s at %.0f %% of nominal, rising %.1f %% a day")) % [str(it.get("name", "")), float(it.get("pct", 0.0)), absf(float(it["rate"]))]
	else:
		have["line1"].text = tr("%s at %.0f %% of nominal") % [str(it.get("name", "")), float(it.get("pct", 0.0))]
	if st == "due":
		have["line2"].text = tr("Past the limit of %.0f %%: clean or repair it") % float(it.get("limit", 70.0))
	else:
		have["line2"].text = tr("Reaches %.0f %% about %s (%s)") % [float(it.get("limit", 70.0)), str(it.get("date", "")).substr(5), str(it.get("when", ""))]
	var spark: Spark = have["spark"]
	spark.pts = it.get("points", [])
	spark.limit = float(it.get("limit", 70.0))
	spark.color = c
	spark.queue_redraw()
	have["item"] = it


## Each work order beside the top of its equipment, on the screen; hidden behind the camera.
func _place_work_orders() -> void:
	if _wo.is_empty():
		return
	var cam := get_viewport().get_camera_3d()
	var shown: bool = main.live == null or main.live.shown
	for id in _wo.keys():
		var have: Dictionary = _wo[id]
		var p: PanelContainer = have["panel"]
		if not is_instance_valid(p) or not main.entries.has(id) or cam == null:
			continue
		var box: AABB = main.entry_bounds(id)
		var at := Vector3(box.end.x, box.end.y, box.get_center().z)
		if cam.is_position_behind(at) or not shown:
			p.visible = false
			continue
		var s := cam.unproject_position(at)
		p.visible = true
		p.size = Vector2(0, 0)
		p.position = Vector2(roundf(s.x + 10.0), roundf(s.y - p.size.y * 0.5))


# --- alarms ----------------------------------------------------------------------------------------

## values.twin.alarms: the mirror's active alarms. A new very high or very low one takes the view to its
## instrument (when "Follow HH/LL alarms" is on) and the banner flashes; the newest one stays in the banner.
var _follow: CheckBox
var _seen_alarms := {}
var _alarms_started := false
var _flash := 0.0
## the alarms the view went to, for the self-tests
var followed: Array = []


func _update_alarms() -> void:
	var list = twin.get("alarms", [])
	if not (list is Array):
		list = []
	var worst = null
	var fresh := []
	var keys := {}
	for a in list:
		if not (a is Dictionary):
			continue
		var level := str(a.get("level", ""))
		var key := str(a.get("key", "")) + level
		keys[key] = true
		if level == "HH" or level == "LL":
			worst = a
			if _alarms_started and not _seen_alarms.has(key):
				fresh.append(a)
	# what was already on when the window opened isn't news
	_seen_alarms = keys
	_alarms_started = true
	if worst != null:
		_alarm_line.text = tr("%s alarm on %s: %s %s since %s") % [str(worst.get("level", "")), str(worst.get("tag", "")), num(worst.get("value", null), 2), str(worst.get("units", "")), str(worst.get("at", ""))]
		_alarm_line.visible = true
	else:
		_alarm_line.visible = false
	if fresh.is_empty():
		return
	_flash = 8.0
	var a: Dictionary = fresh[fresh.size() - 1]
	if _follow != null and _follow.button_pressed:
		var target: String = main.live.instrument_of({"inst": str(a.get("id", "")), "id": str(a.get("obj", a.get("id", "")))}) if main.live != null else str(a.get("id", ""))
		if main.entries.has(target):
			followed.append(target)
			main._set_selection([target], false)
			main.fly_to(target)


func _flash_tick(delta: float) -> void:
	if _banner_style == null:
		return
	if _flash > 0.0:
		_flash -= delta
		var on := _flash > 0.0 and fmod(_flash, 0.8) > 0.4
		var w := 3 if on else 0
		_banner_style.border_width_left = w
		_banner_style.border_width_top = w
		_banner_style.border_width_right = w
		_banner_style.border_width_bottom = w
		_banner_style.border_color = BAD_COLOR
		if _flash <= 0.0:
			_banner_style.border_width_left = _banner_border[0]
			_banner_style.border_width_top = _banner_border[1]
			_banner_style.border_width_right = _banner_border[2]
			_banner_style.border_width_bottom = _banner_border[3]
			_banner_style.border_color = _banner_border[4]
