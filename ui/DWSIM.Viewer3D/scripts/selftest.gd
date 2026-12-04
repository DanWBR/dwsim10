## A self-test of the layout editing, run with "-- --selftest-item=<id> --selftest-out=<folder>":
## once DWSIM has sent the scene, it drags the item with the mouse, turns it, raises it twice and
## undoes the last step, with events fed to the window itself (Input.parse_input_event), so it
## touches neither the real mouse nor the keyboard. It saves a picture after each step; DWSIM's
## side checks the layout it ends with.
class_name SelfTest
extends Node

var main: Node3D
var item_id := ""
var out_dir := ""


func _init(owner_main: Node3D, id: String, folder: String) -> void:
	main = owner_main
	item_id = id
	out_dir = folder


func _ready() -> void:
	DirAccess.make_dir_recursive_absolute(out_dir)
	if item_id == "build":
		_run_build()
	elif item_id == "site":
		_run_site()
	elif item_id == "props":
		_run_props()
	elif item_id == "walk":
		_run_walk()
	elif item_id == "field":
		_run_field()
	elif item_id == "hazard":
		_run_hazard()
	elif item_id.begins_with("twin"):
		_run_twin(item_id)
	elif item_id == "capture":
		_run_capture()
	elif item_id == "cube":
		_run_cube()
	elif item_id == "people":
		_run_people()
	elif item_id == "vehicles":
		_run_vehicles()
	elif item_id == "mascot":
		_run_mascot()
	elif item_id == "panels":
		_run_panels()
	elif item_id.begins_with("audit"):
		_run_audit(item_id)
	elif item_id == "dock":
		_run_dock()
	elif item_id == "cloud":
		_run_cloud()
	elif item_id == "cloudmeasure":
		_run_cloud_measure()
	elif item_id == "cloudextract":
		_run_cloud_extract()
	elif item_id == "cloudbridge":
		_run_cloud_bridge()
	elif item_id == "cloudcheck":
		_run_cloud_check()
	elif item_id.begins_with("edit:"):
		_run_edit(item_id.substr(5))
	elif item_id.begins_with("ask:"):
		_run_ask(item_id.substr(4))
	elif item_id.begins_with("chat:"):
		_run_chat(item_id.substr(5))
	elif item_id.begins_with("chatlive:"):
		_run_chat_live(item_id.substr(9))
	elif item_id.begins_with("mode:"):
		_run_mode(item_id.substr(5))
	elif item_id.begins_with("size:"):
		_run_size(item_id.substr(5))
	elif item_id == "menus":
		_run_menus()
	elif item_id == "labels":
		_run_labels()
	elif item_id == "search":
		_run_search()
	elif item_id == "theme":
		_run_theme()
	elif item_id.begins_with("docs:"):
		_run_docs(item_id.substr(5))
	elif item_id.begins_with("review:"):
		_run_review(item_id.substr(7))
	else:
		_run()


## The view cube self-test ("--selftest-item=cube"): clicks a top corner of the cube (the
## isometric view from that corner), its top face (the plan) and the edge between the top and the
## front (halfway), then hides the panels with the button and shows them again. The views and the
## panels that showed go to selftest_cube.json, with a picture after each step.
func _run_cube() -> void:
	OS.low_processor_usage_mode = false
	for i in 600:
		if not main.entries.is_empty():
			break
		await _wait(0.1)
	await _wait(1.0)
	main.rig.animate_to(-45.0, 20.0, false)
	await _wait(0.3)
	await _grab("cube_0_start")
	var cube: ViewCube = main.view_cube
	var log := {}
	for step in [["corner", Vector3(0.8, 1.0, 0.8)], ["top", Vector3(0.0, 1.0, 0.0)], ["edge", Vector3(0.0, 1.0, 0.8)]]:
		await _click(cube.screen_point(step[1]))
		await _wait(0.8)
		log[step[0]] = [snappedf(main.rig.azimuth, 0.01), snappedf(main.rig.elevation, 0.01)]
		await _grab("cube_" + step[0])
	var count := func() -> int:
		var n := 0
		for c in main.hud.get_children():
			if c is Control and (c as Control).visible:
				n += 1
		return n
	log["panels_before"] = count.call()
	await _click(main.panels_button.global_position + main.panels_button.size / 2.0)
	await _wait(0.3)
	log["panels_hidden"] = count.call()
	log["button_hidden"] = main.panels_button.tooltip_text
	await _grab("cube_panels_hidden")
	await _click(main.panels_button.global_position + main.panels_button.size / 2.0)
	await _wait(0.3)
	log["panels_after"] = count.call()
	log["button_after"] = main.panels_button.tooltip_text
	var f := FileAccess.open(out_dir.path_join("selftest_cube.json"), FileAccess.WRITE)
	f.store_string(JSON.stringify(log))
	f.close()
	get_tree().quit()


## The panels self-test ("--selftest-item=panels"): pictures of the window at a few sizes and
## scales of the panels, and whether each panel stays inside the window and clear of the others,
## to selftest_panels.json.
func _run_panels() -> void:
	OS.low_processor_usage_mode = false
	for i in 600:
		if not main.entries.is_empty():
			break
		await _wait(0.1)
	await _wait(1.0)
	var log := []
	for case in [[Vector2i(1400, 900), 1.0], [Vector2i(1100, 700), 1.0], [Vector2i(1400, 900), 1.5], [Vector2i(900, 600), 1.25], [Vector2i(1920, 1080), 1.0]]:
		get_window().size = case[0]
		get_window().content_scale_factor = case[1]
		await _wait(0.6)
		var size: Vector2 = main._viewport_size()
		var boxes := {}
		for c in main.hud.get_children():
			if c is Control and (c as Control).visible and (c as Control).size.x > 40.0:
				var r := (c as Control).get_global_rect()
				boxes[str(c.name)] = r
		var out := []
		for k in boxes:
			var r: Rect2 = boxes[k]
			if r.position.x < -1 or r.position.y < -1 or r.end.x > size.x + 1 or r.end.y > size.y + 1:
				out.append(k)
		var over := []
		var keys := boxes.keys()
		for i in keys.size():
			for j in range(i + 1, keys.size()):
				if (boxes[keys[i]] as Rect2).grow(-1).intersects((boxes[keys[j]] as Rect2).grow(-1)):
					over.append("%s / %s" % [keys[i], keys[j]])
		var name := "panels_%dx%d_%d" % [case[0].x, case[0].y, int(case[1] * 100)]
		log.append({"case": name, "points": [size.x, size.y], "outside": out, "overlap": over})
		await _grab(name)
	var f := FileAccess.open(out_dir.path_join("selftest_panels.json"), FileAccess.WRITE)
	f.store_string(JSON.stringify(log, " "))
	f.close()
	get_tree().quit()


## The usability audit ("--selftest-item=audit:<name>"): once the scene is in, it presses the keys of
## "--audit-keys=V,L" (Godot key names), waits "--audit-wait=<s>" (8 by default), then, at 1400x900
## and at 1.0 and 1.5 of scale (and 1920x1080 at 1.0), measures what the user sees: the labels over
## the plant (their rectangles on the screen, the pairs that cover each other, the ones under a
## panel), the panels (outside the window, over each other, the share of the window they cover), the
## rows of controls whose vertical centres differ, and the texts set smaller than 12 points. It
## writes selftest_audit_<name>.json and a picture per case.
func _run_audit(item: String) -> void:
	var tag := item.substr(6) if item.length() > 6 else "scene"
	var keys := []
	var wait := 8.0
	for arg in OS.get_cmdline_user_args():
		if arg.begins_with("--audit-keys="):
			for k in arg.substr(13).split(",", false):
				keys.append(k.strip_edges())
		elif arg.begins_with("--audit-wait="):
			wait = float(arg.substr(13))
	OS.low_processor_usage_mode = false
	for i in 600:
		if not main.entries.is_empty():
			break
		await _wait(0.1)
	await _wait(1.0)
	for k in keys:
		var code := OS.find_keycode_from_string(k)
		if code != KEY_NONE:
			_key(code)
			await _wait(0.8)
	await _wait(wait)
	var log := {"scene": tag, "keys": keys, "cases": []}
	for case in [[Vector2i(1400, 900), 1.0], [Vector2i(1400, 900), 1.5], [Vector2i(1920, 1080), 1.0]]:
		get_window().size = case[0]
		get_window().content_scale_factor = case[1]
		await _wait(1.0)
		var name := "audit_%s_%dx%d_%d" % [tag, case[0].x, case[0].y, int(case[1] * 100)]
		var r := _audit_measure()
		r["case"] = name
		r["scale"] = case[1]
		log["cases"].append(r)
		await _grab(name)
	_save_json("audit_" + tag + ".json", log)
	get_tree().quit()


## One measurement of the window as it is now (see _run_audit).
func _audit_measure() -> Dictionary:
	var size: Vector2 = main._viewport_size()
	var scale: float = get_window().content_scale_factor
	# the panels: the visible top controls of every layer drawn over the plant (the HUD and the
	# layers of the studies, such as the legend of the flare), when they are more than a sliver
	var panels := {}
	var layers: Array = [main.hud]
	var walk: Array = [main]
	while not walk.is_empty():
		var w: Node = walk.pop_back()
		for k in w.get_children():
			if k is CanvasLayer and k != main.hud and (k as CanvasLayer).visible:
				layers.append(k)
			elif not (k is SubViewport):
				walk.append(k)
	for layer in layers:
		for c in layer.get_children():
			if c is Control and (c as Control).is_visible_in_tree() and (c as Control).size.x > 24.0 and (c as Control).size.y > 12.0:
				var cr := (c as Control).get_global_rect()
				if cr.size.x * cr.size.y > 400.0:
					var key := str(c.name) if layer == main.hud else str(layer.get_parent().name) + "/" + str(c.name)
					panels[key] = cr
	var outside := []
	var covered := 0.0
	var screen := Rect2(Vector2.ZERO, size)
	for k in panels:
		var pr: Rect2 = panels[k]
		if pr.position.x < -1 or pr.position.y < -1 or pr.end.x > size.x + 1 or pr.end.y > size.y + 1:
			outside.append(k)
		covered += pr.intersection(screen).get_area()
	var over := []
	var pk := panels.keys()
	for i in pk.size():
		for j in range(i + 1, pk.size()):
			var x := (panels[pk[i]] as Rect2).grow(-1).intersection((panels[pk[j]] as Rect2).grow(-1))
			if x.get_area() > 0.0:
				over.append({"a": pk[i], "b": pk[j], "area": roundf(x.get_area())})
	# the labels over the plant, as rectangles on the screen
	var labels := _audit_labels(size)
	var pairs := []
	var in_pair := {}
	for i in labels.size():
		for j in range(i + 1, labels.size()):
			var x: Rect2 = (labels[i]["rect"] as Rect2).intersection(labels[j]["rect"])
			if x.get_area() > 4.0:
				pairs.append([labels[i]["text"], labels[j]["text"], roundf(x.get_area())])
				in_pair[i] = true
				in_pair[j] = true
	var under := []
	for l in labels:
		for k in panels:
			if (l["rect"] as Rect2).intersects(panels[k]):
				under.append([l["text"], k])
				break
	var lab_out := []
	for l in labels:
		lab_out.append({"text": l["text"], "kind": l["kind"], "rect": [roundf(l["rect"].position.x), roundf(l["rect"].position.y), roundf(l["rect"].size.x), roundf(l["rect"].size.y)]})
	# the rows of controls and the small texts, everywhere in the HUD
	var rows := []
	var small := []
	for layer in layers:
		_audit_controls(layer, scale, rows, small)
	var pr_out := {}
	for k in panels:
		var pr: Rect2 = panels[k]
		pr_out[k] = [roundf(pr.position.x), roundf(pr.position.y), roundf(pr.size.x), roundf(pr.size.y)]
	return {
		"points": [size.x, size.y],
		"panels": pr_out,
		"panels_outside": outside,
		"panels_overlap": over,
		"hud_share": snappedf(covered / maxf(1.0, size.x * size.y), 0.001),
		"labels": labels.size(),
		"labels_faded": _audit_faded,
		"labels_overlapping": in_pair.size(),
		"label_pairs": pairs.size(),
		"label_pair_list": pairs.slice(0, 60),
		"labels_under_panels": under.size(),
		"labels_under_list": under.slice(0, 60),
		"misaligned_rows": rows,
		"small_texts": small.size(),
		"small_text_list": small.slice(0, 40),
		"label_rects": lab_out,
	}


## The labels the camera sees, with their rectangles in the HUD's points: Label3D and the light
## panels of LabelBox (Sprite3D billboards), at a fixed size on the screen or in the world.
## How many labels the declutter faded out at the last measure.
var _audit_faded := 0


func _audit_labels(size: Vector2) -> Array:
	var cam := main.get_viewport().get_camera_3d()
	var out := []
	if cam == null:
		return out
	var proj := cam.get_camera_projection()
	var ortho := cam.projection == Camera3D.PROJECTION_ORTHOGONAL
	_audit_faded = 0
	var stack: Array = [main]
	while not stack.is_empty():
		var n: Node = stack.pop_back()
		for c in n.get_children():
			stack.append(c)
		if not (n is Label3D or (n is Sprite3D and (n as Sprite3D).billboard != BaseMaterial3D.BILLBOARD_DISABLED and (n as Sprite3D).no_depth_test)):
			continue
		if n.get_viewport() != main.get_viewport():
			continue
		var g := n as GeometryInstance3D
		# a label the declutter faded out doesn't take room on the screen
		if not g.is_visible_in_tree():
			continue
		if g.transparency >= 0.99:
			_audit_faded += 1
			continue
		var pos: Vector3 = g.global_position
		if cam.is_position_behind(pos):
			continue
		# the size in the world (a billboard's AABB is grown to hold any turn, so it can't be used)
		var ext := Vector2.ZERO
		var centre_off := Vector2.ZERO
		if n is Sprite3D:
			var sp := n as Sprite3D
			if sp.texture == null:
				continue
			var px: Vector2 = sp.region_rect.size if sp.region_enabled else sp.texture.get_size()
			ext = px * sp.pixel_size
			var off := sp.offset
			if not sp.centered:
				off += px * 0.5
			centre_off = off * sp.pixel_size
		else:
			var lb := n as Label3D
			var lines := lb.text.count("\n") + 1
			# the width of the text: the box of a billboard grows with its offset
			var font: Font = lb.font if lb.font != null else ThemeDB.fallback_font
			var w := font.get_multiline_string_size(lb.text, HORIZONTAL_ALIGNMENT_CENTER, -1, lb.font_size).x + lb.outline_size
			ext = Vector2(w, lb.font_size * 1.25 * lines) * lb.pixel_size
			if lb.vertical_alignment == VERTICAL_ALIGNMENT_BOTTOM:
				centre_off.y = ext.y * 0.5
			elif lb.vertical_alignment == VERTICAL_ALIGNMENT_TOP:
				centre_off.y = -ext.y * 0.5
			# the declutter moves a label aside through its offset
			centre_off += lb.offset * lb.pixel_size
		var gs: Vector3 = g.global_basis.get_scale()
		ext *= Vector2(gs.x, gs.y)
		centre_off *= Vector2(gs.x, gs.y)
		var fixed: bool = bool(n.get("fixed_size"))
		# points per world unit at the label's place
		var ppu: float
		if ortho:
			ppu = size.y / maxf(cam.size, 0.0001)
			if fixed:
				ppu = size.y * 0.5
		else:
			var depth := -(cam.global_transform.affine_inverse() * pos).z
			ppu = size.y * proj.y.y / (2.0 * maxf(depth, 0.001))
			if fixed:
				ppu = size.y * proj.y.y * 0.5
		var c2 := cam.unproject_position(pos) + Vector2(centre_off.x, -centre_off.y) * ppu
		var wh := ext * ppu
		var r := Rect2(c2 - wh * 0.5, wh)
		if not Rect2(Vector2.ZERO, size).intersects(r) or wh.x < 2.0 or wh.y < 2.0:
			continue
		var text := ""
		if n is Label3D:
			text = (n as Label3D).text
		elif n.has_meta("text"):
			text = str(n.get_meta("text"))
		else:
			for v in n.get_children():
				if v is SubViewport:
					for p in v.get_children():
						for l in p.get_children():
							if l is Label:
								text = (l as Label).text
		out.append({"text": text.replace("\n", " | ").left(60), "kind": "label3d" if n is Label3D else "box", "rect": r})
	return out


## The rows of controls (the children of a box laid out in a row) whose vertical centres differ by
## more than a pixel (in pixels of the screen), and the texts set smaller than 12 points.
func _audit_controls(n: Node, scale: float, rows: Array, small: Array) -> void:
	for c in n.get_children():
		if not (c is Control) or not (c as Control).is_visible_in_tree():
			continue
		var ctl := c as Control
		if ctl is HBoxContainer or ctl is HFlowContainer:
			var by_line := {}
			for k in ctl.get_children():
				if k is Control and (k as Control).is_visible_in_tree() and (k as Control).size.y > 2.0:
					var kr := (k as Control).get_global_rect()
					var line := int(kr.position.y / 40.0) if ctl is HFlowContainer else 0
					if not by_line.has(line):
						by_line[line] = []
					by_line[line].append([str(k.name), kr.get_center().y * scale])
			for line in by_line:
				var items: Array = by_line[line]
				if items.size() < 2:
					continue
				var lo := 1e9
				var hi := -1e9
				for it in items:
					lo = minf(lo, it[1])
					hi = maxf(hi, it[1])
				if hi - lo > 1.0:
					rows.append({"row": str(ctl.name), "parent": str(ctl.get_parent().name), "spread_px": snappedf(hi - lo, 0.1), "items": items})
		if ctl is Label or ctl is Button or ctl is LineEdit or ctl is RichTextLabel:
			var fs := ctl.get_theme_font_size("font_size") if not (ctl is RichTextLabel) else ctl.get_theme_font_size("normal_font_size")
			var txt := ""
			if ctl is Label:
				txt = (ctl as Label).text
			elif ctl is Button:
				txt = (ctl as Button).text
			if fs < 12 and txt.strip_edges() != "":
				small.append([txt.left(40), fs])
		_audit_controls(ctl, scale, rows, small)


## The bars self-test ("--selftest-item=dock"), at 100 % and 150 %: opens each menu of the bars and
## takes its picture, checks that it stays in the window and that its rows have the text and the key
## on one middle; runs a switch (Layers > Grid), a command (View > Plan) and the edit lock; closes a
## menu with a second click on its icon, with Esc and with a click on the scene; hides and shows the
## bars with the corner button. The checks and the measures go to selftest_dock.json.
func _run_dock() -> void:
	OS.low_processor_usage_mode = false
	for i in 600:
		if not main.entries.is_empty():
			break
		await _wait(0.1)
	await _wait(1.0)
	var d = main.dock
	var win := get_window()
	var checks := {}
	var log := {}
	for case in [[1400, 900, 1.0], [1400, 900, 1.5]]:
		win.size = Vector2i(case[0], case[1])
		win.content_scale_factor = case[2]
		await _wait(0.8)
		var f: float = case[2]
		var tag := "%d" % int(round(f * 100.0))
		var size: Vector2 = main._viewport_size()
		var mid := func(c: Control) -> Vector2: return c.get_global_rect().get_center()
		var click := func(c: Control) -> void:
			await _click(mid.call(c) * f)
			await _wait(0.3)
		# the column's foot (the corner) and the row stand on one line
		var spread := 0.0
		for id in d.buttons.keys():
			var b: Button = d.buttons[id]
			if b.is_visible_in_tree() and b.get_parent() == d._bottom_box:
				spread = maxf(spread, absf(mid.call(b).y - mid.call(d.corner).y) * f)
		checks["%s: the corner and the bottom row share a middle" % tag] = spread <= 1.0
		log["corner_spread_" + tag] = spread
		for id in ["equipment", "site", "layers", "environment", "selection", "view", "help"]:
			await click.call(d.buttons[id])
			var menu: Control = main.card if id == "help" else d.flyout
			var r := menu.get_global_rect()
			var inside := Rect2(Vector2.ZERO, size).grow(0.5).encloses(r)
			var row_spread := 0.0
			for rb in d._rows:
				var key := (rb as Control).get_child(0) as Label
				# the middle of the key's text and the middle of the button (where its text stands)
				row_spread = maxf(row_spread, absf(mid.call(key).y - mid.call(rb).y) * f)
			var clear := not r.intersects(d.left_bar.get_global_rect().grow(-1.0)) and not r.intersects(d.bottom_bar.get_global_rect().grow(-1.0))
			checks["%s: %s opens inside the window, clear of the bars" % [tag, id]] = d.is_open(id) and menu.visible and inside and clear
			checks["%s: the rows of %s have their text and key on one middle" % [tag, id]] = row_spread <= 1.0
			log["%s_%s" % [id, tag]] = {"rect": [r.position.x, r.position.y, r.size.x, r.size.y], "rows": d._rows.size(), "row_spread": row_spread}
			await _grab("dock_%s_%s" % [id, tag])
			await click.call(d.buttons[id])
			checks["%s: a second click on the icon of %s closes it" % [tag, id]] = not d.is_open() and not menu.visible
		if f != 1.0:
			continue
		# a switch: Layers > Grid turns the grid, and the menu stays open
		await click.call(d.buttons["layers"])
		var grid_row: Button = null
		for rb in d._rows:
			if (rb as Button).text == "Grid":
				grid_row = rb
		var grid_before: bool = main.grid.visible
		await click.call(grid_row)
		checks["Layers > Grid turns the grid"] = main.grid.visible != grid_before and grid_row.button_pressed == main.grid.visible
		checks["a switch leaves its menu open"] = d.is_open("layers")
		await click.call(grid_row)
		# Esc closes the menu
		_key(KEY_ESCAPE)
		await _wait(0.3)
		checks["Esc closes the menu"] = not d.is_open()
		# a command: View > Plan looks from above and closes the menu
		await click.call(d.buttons["view"])
		for rb in d._rows:
			if (rb as Button).text == "Plan":
				await click.call(rb)
				break
		await _wait(1.2)
		log["plan_view"] = [snappedf(main.rig.azimuth, 0.01), snappedf(main.rig.elevation, 0.01)]
		checks["View > Plan looks from above and closes the menu"] = main.rig.elevation > 80.0 and not d.is_open()
		# the rows that change the layout wait for edit mode; the lock opens it
		await click.call(d.buttons["equipment"])
		checks["Equipment rows are locked in simulation mode"] = d._rows.all(func(rb): return (rb as Button).disabled)
		_key(KEY_ESCAPE)
		await _wait(0.2)
		await click.call(d.buttons["edit"])
		checks["the lock turns edit mode on"] = main.edit_mode and d.buttons["edit"].button_pressed
		await click.call(d.buttons["equipment"])
		checks["Equipment rows unlock in edit mode"] = d._rows.all(func(rb): return not (rb as Button).disabled)
		await _grab("dock_equipment_edit")
		# a click on the scene closes the menu
		await _click(Vector2(size.x * 0.6, size.y * 0.4) * f)
		await _wait(0.3)
		checks["a click on the scene closes the menu"] = not d.is_open()
		await click.call(d.buttons["edit"])
		checks["the lock turns edit mode off"] = not main.edit_mode
		# F1 opens and closes the help
		_key(KEY_F1)
		await _wait(0.3)
		var help_open: bool = d.is_open("help") and main.card.visible
		_key(KEY_F1)
		await _wait(0.3)
		checks["F1 opens and closes the help"] = help_open and not main.card.visible
		# the corner hides the bars and shows them again
		await click.call(d.corner)
		checks["the corner hides the bars"] = not d.bottom_bar.visible and not d.buttons["layers"].visible and d.corner.visible
		await _grab("dock_hidden")
		await click.call(d.corner)
		checks["the corner shows the bars"] = d.bottom_bar.visible and d.buttons["layers"].visible
	win.content_scale_factor = 1.0
	var failed := []
	for k in checks.keys():
		if not checks[k]:
			failed.append(k)
	_save_json("selftest_dock.json", {"checks": checks, "failed": failed, "log": log})
	get_tree().quit()


## The point cloud self-test ("--selftest-item=cloud", with a scene that names a cloud's cache):
## waits for the cloud, then looks at it from far and from near, in a parallel and in a
## perspective view, at each quality, in each colouring, cut by height and by a box, hidden and
## shown. For each step it writes what was drawn (points, nodes, the deepest level) and the checks
## to selftest_cloud.json, with a picture. It also measures, at 100% and at 150%, how far the
## centres of the controls of each cloud row of the panel are from one line.
func _cloud_settle(seconds := 60.0) -> bool:
	var pc = main.point_cloud
	var until := Time.get_ticks_msec() + int(seconds * 1000.0)
	for i in 4:
		await get_tree().process_frame
	while Time.get_ticks_msec() < until:
		if pc.settled():
			# a few frames more: the nodes that came may open others
			var still := true
			for i in 6:
				await get_tree().process_frame
				if not pc.settled():
					still = false
			if still:
				return true
		await get_tree().process_frame
	return false


func _cloud_state(name: String) -> Dictionary:
	var pc = main.point_cloud
	var deepest := 0
	var shown := 0
	for c in pc.clouds:
		for n in c.loaded.keys():
			if c.loaded[n][3]:
				shown += 1
				deepest = maxi(deepest, c.level(n))
	return {"step": name, "points": pc.drawn_points, "nodes": pc.drawn_nodes, "shown": shown, "deepest": deepest, "budget": pc._budget(), "waiting": pc.waiting}


## The part of the picture that is not what it was in another picture.
func _changed(a: Image, b: Image) -> float:
	if a == null or b == null or a.get_size() != b.get_size():
		return 1.0
	var n := 0
	var total := 0
	for y in range(0, a.get_height(), 3):
		for x in range(0, a.get_width(), 3):
			total += 1
			var p := a.get_pixel(x, y)
			var q := b.get_pixel(x, y)
			if absf(p.r - q.r) + absf(p.g - q.g) + absf(p.b - q.b) > 0.06:
				n += 1
	return float(n) / maxf(total, 1.0)


func _picture(name: String) -> Image:
	await RenderingServer.frame_post_draw
	var img := main.get_viewport().get_texture().get_image()
	if img != null:
		img.save_png(out_dir.path_join("selftest_" + name + ".png"))
	return img


func _run_cloud() -> void:
	OS.low_processor_usage_mode = false
	var pc = main.point_cloud
	for i in 600:
		if pc.has_clouds():
			break
		await _wait(0.1)
	var steps: Array = []
	var checks := {}
	main.hud.visible = false
	var win := main.get_window()
	win.mode = Window.MODE_WINDOWED
	win.size = Vector2i(1400, 900)
	await _wait(0.5)
	var rig = main.rig
	rig.set_view("IsoSE", false)
	rig.fit_points(pc.corners(), main._aspect())
	rig.apply()
	checks["the cloud came"] = pc.has_clouds() and pc.clouds[0].ok
	checks["the far view settles"] = await _cloud_settle()
	var far := _cloud_state("far")
	steps.append(far)
	var far_img := await _picture("cloud_far")
	checks["the far view is within the budget"] = far["points"] > 0 and far["points"] <= far["budget"]

	# hidden: nothing of the cloud is left in the picture
	var cloud = pc.clouds[0]
	cloud.hidden = true
	pc._dirty = true
	await _cloud_settle()
	steps.append(_cloud_state("hidden"))
	var hidden_img := await _picture("cloud_hidden")
	checks["a hidden cloud draws nothing"] = pc.drawn_points == 0
	checks["the cloud shows in the picture"] = _changed(far_img, hidden_img) > 0.01
	cloud.hidden = false
	pc._dirty = true
	await _cloud_settle()

	# near: the view goes down the tree, and the picture never loses the cloud while it loads
	var middle: Vector3 = cloud.box.get_center()
	rig.target = Vector3(middle.x, cloud.box.position.y + 2.0, middle.z)
	rig.view_size *= 0.12
	rig.apply()
	var least := 1 << 60
	for i in 20:
		await get_tree().process_frame
		least = mini(least, pc.drawn_points)
	checks["the near view settles"] = await _cloud_settle()
	var near := _cloud_state("near")
	steps.append(near)
	var near_img := await _picture("cloud_near")
	checks["the near view goes deeper"] = near["deepest"] > far["deepest"]
	checks["the cloud stays on show while the near view loads"] = least > 0
	checks["the near view is within the budget"] = near["points"] <= near["budget"]

	# each quality has its budget
	var quality: int = main.surroundings.quality
	rig.fit_points(pc.corners(), main._aspect())
	rig.view_size *= 0.5
	rig.apply()
	for q in 3:
		main.surroundings.set_quality(q)
		await _cloud_settle()
		var st := _cloud_state("quality %d" % q)
		steps.append(st)
		checks["quality %d keeps to %d points" % [q, pc.BUDGETS[q]]] = st["budget"] == pc.BUDGETS[q] and st["points"] > 0 and st["points"] <= pc.BUDGETS[q]
	main.surroundings.set_quality(quality)
	await _cloud_settle()

	# a perspective camera, as the walk through the plant has
	var eye := Camera3D.new()
	eye.fov = 70.0
	eye.near = 0.1
	eye.far = 2000.0
	main.add_child(eye)
	eye.global_position = Vector3(middle.x - 14.0, cloud.box.position.y + 1.8, middle.z + 9.0)
	eye.look_at(Vector3(middle.x, cloud.box.position.y + 3.0, middle.z))
	eye.make_current()
	checks["the perspective view settles"] = await _cloud_settle()
	var walk := _cloud_state("perspective")
	steps.append(walk)
	await _picture("cloud_perspective")
	checks["the perspective view is within the budget"] = walk["points"] > 0 and walk["points"] <= walk["budget"]
	checks["the perspective view goes deeper than the far one"] = walk["deepest"] > far["deepest"]
	rig.camera.make_current()
	eye.queue_free()
	rig.set_view("IsoSE", false)
	rig.target = Vector3(middle.x, cloud.box.position.y + 2.0, middle.z)
	rig.view_size = maxf(cloud.box.size.x, cloud.box.size.z) * 0.35
	rig.apply()
	await _cloud_settle()
	var base := _cloud_state("middle")
	steps.append(base)

	# the colourings
	var pictures := {}
	for m in pc.COLOR_NAMES.size():
		pc.set_color_mode(m)
		await _cloud_settle()
		pictures[m] = await _picture("cloud_" + str(pc.COLOR_NAMES[m]).to_lower())
	checks["the intensity colours the points another way"] = _changed(pictures[0], pictures[1]) > 0.01
	checks["the height colours the points another way"] = _changed(pictures[0], pictures[2]) > 0.01 and _changed(pictures[1], pictures[2]) > 0.01
	pc.set_color_mode(0)

	# the size of the points
	pc.set_point_size(1.0)
	await _cloud_settle()
	var thin := await _picture("cloud_size_1")
	pc.set_point_size(5.0)
	await _cloud_settle()
	var thick := await _picture("cloud_size_5")
	checks["larger points cover more of the picture"] = _changed(thick, hidden_img) > _changed(thin, hidden_img)
	pc.set_point_size(2.0)

	# the cuts
	pc.set_height_cut(true, 0.0, 0.25)
	await _cloud_settle()
	var low := _cloud_state("cut above a quarter of the height")
	steps.append(low)
	var low_img := await _picture("cloud_cut_height")
	checks["the cut by height leaves points out"] = low["points"] > 0 and _changed(low_img, pictures[0]) > 0.005
	pc.set_height_cut(false, 0.0, 1.0)
	var box: AABB = main.cloud_clip_box()
	pc.set_clip(true, box)
	await _cloud_settle()
	var clipped := _cloud_state("clip box")
	steps.append(clipped)
	var clip_img := await _picture("cloud_clip_box")
	checks["the clip box draws fewer points"] = clipped["points"] > 0 and clipped["points"] < base["points"]
	checks["the clip box changes the picture"] = _changed(clip_img, pictures[0]) > 0.005
	pc.set_clip(false, box)
	await _cloud_settle()

	# the rows of the panel: the centres of the controls of a row are on one line
	main.hud.visible = true
	for f in main._folds:
		if str(f["title"]) == "Settings":
			main._set_fold(f, true)
	var rows: Array = []
	var worst := 0.0
	for scale in [1.0, 1.5]:
		win.size = Vector2i(1600, 1300)
		win.content_scale_factor = scale
		await _wait(0.8)
		var labels := {}
		for r in pc._rows:
			if r is Label:
				labels[r.get_index()] = r
		for r in pc._rows:
			if not (r is HBoxContainer):
				continue
			var centres := []
			var label: Label = labels.get(r.get_index() - 1)
			if label != null:
				centres.append(label.get_global_rect().get_center().y)
			for c in r.get_children():
				if c is Control and (c as Control).visible:
					centres.append((c as Control).get_global_rect().get_center().y)
			var spread := 0.0
			for y in centres:
				spread = maxf(spread, absf(y - centres[0]))
			worst = maxf(worst, spread)
			rows.append({"scale": scale, "row": label.text if label != null else "?", "centres": centres, "spread": spread})
		await _grab("cloud_panel_%d" % int(scale * 100))
	checks["the centres of each row of the panel are within half a pixel"] = worst <= 0.5
	win.content_scale_factor = 1.0

	var all_ok := true
	for k in checks:
		all_ok = all_ok and bool(checks[k])
	var f := FileAccess.open(out_dir.path_join("selftest_cloud.json"), FileAccess.WRITE)
	f.store_string(JSON.stringify({"ok": all_ok, "driver": RenderingServer.get_current_rendering_driver_name(), "checks": checks, "steps": steps, "rows": rows}, " "))
	f.close()
	print("selftest cloud: ", "passed" if all_ok else "FAILED")
	get_tree().quit()


func _until(cond: Callable, seconds := 30.0) -> bool:
	var until := Time.get_ticks_msec() + int(seconds * 1000.0)
	while Time.get_ticks_msec() < until:
		if cond.call():
			return true
		await get_tree().process_frame
	return cond.call()


## The measuring self-test ("--selftest-item=cloudmeasure"), run from DWSIM with the synthetic yard
## of the tests as the cloud (a vessel 2 m across from 0.5 to 6.5 m on the origin of the file, a
## rack with an 8" line at north 3.9 m and height 2.6 m, a 6" line with two bends): it opens the
## measuring and clicks with the mouse on the vessel for a point, a height difference and an
## angle, fits the shell and makes a vessel of it in the flowsheet, measures the 8" line and
## follows the 6" line from above, fits the ground and moves the cloud. It writes the checks to
## selftest_cloudmeasure.json, with the centres of the controls of each row of the panel at 100%
## and at 150%. DWSIM's side checks the vessel the flowsheet ends with.
func _run_cloud_measure() -> void:
	OS.low_processor_usage_mode = false
	var pc = main.point_cloud
	var ct = main.cloud_tools
	for i in 900:
		if pc.has_clouds() and pc.clouds[0].ok and main.link != null and main.link.state == "connected":
			break
		await _wait(0.1)
	var checks := {}
	var notes := {}
	var win := main.get_window()
	win.mode = Window.MODE_WINDOWED
	win.size = Vector2i(1400, 900)
	await _wait(0.5)
	checks["the cloud came"] = pc.has_clouds() and pc.clouds[0].ok
	if not checks["the cloud came"]:
		_cloud_measure_end(checks, notes, [])
		return
	for f in main._folds:
		if str(f["title"]) == "Settings":
			main._set_fold(f, false)
	var cloud = pc.clouds[0]
	var off := Vector3(cloud.off[0], cloud.off[1], cloud.off[2])
	# a place of the yard (the frame of the file) in the window
	var yard := func(x: float, y: float, z: float) -> Vector3:
		return ct.to_window(Vector3(x, y, z) + off)
	var counts := {"pick": 0, "fit": 0, "made": 0}
	ct.picked_done.connect(func(): counts["pick"] += 1)
	ct.fitted_done.connect(func(): counts["fit"] += 1)
	ct.created_done.connect(func(): counts["made"] += 1)
	var rig = main.rig
	var cam: Camera3D = rig.camera
	rig.set_view("IsoSE", false)
	rig.fit_points(pc.corners(), main._aspect())
	rig.apply()
	await _cloud_settle()
	pc._measure_button.pressed.emit()
	await _wait(0.3)
	checks["the Measure button opens the measuring"] = ct.active and ct.panel.visible and not main.card.visible
	# one click, and the answer to it
	var click_at := func(at: Vector3) -> bool:
		var n: int = counts["pick"]
		await _click(cam.unproject_position(at))
		return await _until(func(): return counts["pick"] > n, 30.0)
	var fit_at := func(at: Vector3) -> bool:
		var n: int = counts["fit"]
		await _click(cam.unproject_position(at))
		return await _until(func(): return counts["fit"] > n, 90.0)

	# a point of the shell
	ct.set_tool("point")
	var got: bool = await click_at.call(yard.call(0.0, 0.0, 3.0))
	checks["a click gives a point"] = got and ct.points.size() == 1
	if ct.points.size() == 1:
		var p: Vector3 = ct.points[0] - off
		notes["point"] = [p.x, p.y, p.z]
		checks["the point is on the shell of the vessel"] = absf(Vector2(p.x, p.y).length() - 1.0) < 0.03
		checks["the panel tells its elevation"] = ct.last_text.contains("Elevation")
	await _grab("cloudmeasure_point")

	# two points, one above the other
	ct.set_tool("distance")
	await click_at.call(yard.call(0.0, 0.0, 1.5))
	await click_at.call(yard.call(0.0, 0.0, 5.5))
	checks["two clicks give two points"] = ct.points.size() == 2
	if ct.points.size() == 2:
		var d: Vector3 = ct.points[1] - ct.points[0]
		notes["distance"] = [d.x, d.y, d.z]
		checks["the height difference is 4 m"] = absf(d.z - 4.0) < 0.1 and ct.last_text.contains("Height difference")
	await _grab("cloudmeasure_distance")

	# three points
	ct.set_tool("angle")
	await click_at.call(yard.call(0.0, 0.0, 1.5))
	await click_at.call(yard.call(0.0, 0.0, 5.5))
	await click_at.call(yard.call(3.0, -5.0, 0.0))
	checks["three clicks give an angle"] = ct.points.size() == 3 and ct.last_text.contains("Angle")
	notes["angle"] = ct.last_text

	# the shell of the vessel, and a vessel of the flowsheet made from it
	ct.set_tool("cylinder")
	got = await fit_at.call(yard.call(0.0, 0.0, 3.0))
	checks["a click on the shell fits a cylinder"] = got and str(ct.fit.get("kind", "")) == "cylinder"
	if not ct.fit.is_empty():
		notes["shell"] = {"radius": ct.fit.get("radius"), "length": ct.fit.get("length"), "lean": ct.fit.get("lean"), "rms": ct.fit.get("rms")}
		checks["the shell is 2 m across and 6 m long"] = absf(float(ct.fit.get("radius", 0.0)) - 1.0) < 0.02 and absf(float(ct.fit.get("length", 0.0)) - 6.0) < 0.3
		checks["the panel offers to make an object"] = ct._make_row.visible and ct._assign.visible and not ct._ins_row.visible
	await _grab("cloudmeasure_shell")
	var before: int = main.entries.size()
	var made: int = counts["made"]
	for c in ct._make_row.get_children():
		if c is Button and not (c is OptionButton):
			(c as Button).pressed.emit()
	checks["DWSIM makes the vessel"] = await _until(func(): return counts["made"] > made, 30.0)
	checks["the vessel comes to the window"] = await _until(func(): return main.entries.size() > before, 30.0)
	await _wait(1.0)
	await _grab("cloudmeasure_vessel")

	# the 8" line of the rack, from above
	rig.set_view("Plan", false)
	rig.target = yard.call(1.0, 3.9, 0.0)
	rig.view_size = 5.0
	rig.apply()
	await _cloud_settle()
	got = await fit_at.call(yard.call(1.0, 3.9, 2.6))
	checks["a click on a line fits a cylinder"] = got and str(ct.fit.get("kind", "")) == "cylinder"
	var rows: Array = []
	if not ct.fit.is_empty():
		var nominal: Dictionary = ct.fit.get("nominal", {})
		notes["pipe"] = {"radius": ct.fit.get("radius"), "length": ct.fit.get("length"), "nominal": nominal.get("text")}
		checks["the line is an 8 inch pipe"] = str(nominal.get("name", "")) == "8\"" and ct.last_text.contains("Nominal size")
		checks["the panel asks for the insulation"] = ct._ins_row.visible
		ct._ins.value = 50.0
		await get_tree().process_frame
		notes["with 50 mm of insulation"] = ct._ins_text.text
		checks["the insulation gives the bare pipe"] = ct._ins_text.text.contains("4\"")
		ct._ins.value = 0.0
		await _grab("cloudmeasure_pipe")
		# the rows of the panel: the centres of the controls of a row are on one line
		var worst := 0.0
		for scale in [1.0, 1.5]:
			win.size = Vector2i(1600, 1300)
			win.content_scale_factor = scale
			await _wait(0.8)
			for r in ct.rows:
				if not (r as Control).is_visible_in_tree():
					continue
				var centres := []
				for c in r.get_children():
					if c is Control and (c as Control).visible:
						centres.append((c as Control).get_global_rect().get_center().y)
				var spread := 0.0
				for y in centres:
					spread = maxf(spread, absf(y - centres[0]))
				worst = maxf(worst, spread)
				rows.append({"scale": scale, "centres": centres, "spread": spread})
			await _grab("cloudmeasure_panel_%d" % int(scale * 100))
		checks["the centres of each row of the panel are within half a pixel"] = worst <= 0.5 and rows.size() >= 10
		win.content_scale_factor = 1.0
		win.size = Vector2i(1400, 900)
		await _wait(0.8)

	# the 6" line with two bends
	ct.set_tool("line")
	rig.target = yard.call(-2.2, -2.5, 0.0)
	rig.view_size = 5.0
	rig.apply()
	await _cloud_settle()
	got = await fit_at.call(yard.call(-2.2, -2.5, 3.0))
	checks["a click on the line follows it"] = got and str(ct.fit.get("kind", "")) == "line"
	if not ct.fit.is_empty():
		var path: Array = ct.fit.get("path", [])
		notes["line"] = {"path": path, "length": ct.fit.get("length"), "nominal": (ct.fit.get("nominal", {}) as Dictionary).get("text")}
		checks["the line has two bends and is a 6 inch pipe"] = path.size() == 4 and str((ct.fit.get("nominal", {}) as Dictionary).get("name", "")) == "6\""
	rig.set_view("IsoSE", false)
	rig.fit_points(pc.corners(), main._aspect())
	rig.apply()
	await _cloud_settle()
	await _grab("cloudmeasure_line")

	# the ground, and the cloud moved
	ct.set_tool("plane")
	got = await fit_at.call(yard.call(3.0, -5.0, 0.0))
	checks["a click on the ground fits a plane"] = got and str(ct.fit.get("kind", "")) == "plane" and float(ct.fit.get("tilt", 9.0)) < 0.5
	checks["the panel offers to put the ground at zero"] = ct._ground.visible
	var east: float = cloud.off[0]
	ct._east.value = east + 2.0
	ct.apply_place()
	checks["Apply moves the cloud"] = await _until(func(): return absf(float(pc.clouds[0].off[0]) - (east + 2.0)) < 1e-6, 20.0)
	main.link.send({"type": "undo"})
	checks["the undo moves it back"] = await _until(func(): return absf(float(pc.clouds[0].off[0]) - east) < 1e-6, 20.0)
	# Esc clears and then leaves
	var esc := InputEventKey.new()
	esc.keycode = KEY_ESCAPE
	esc.pressed = true
	Input.parse_input_event(esc)
	await _wait(0.2)
	esc = InputEventKey.new()
	esc.keycode = KEY_ESCAPE
	esc.pressed = true
	Input.parse_input_event(esc)
	await _wait(0.2)
	checks["Esc leaves the measuring"] = not ct.active and not ct.panel.visible
	_cloud_measure_end(checks, notes, rows)


func _cloud_measure_end(checks: Dictionary, notes: Dictionary, rows: Array) -> void:
	var all_ok := true
	for k in checks:
		all_ok = all_ok and bool(checks[k])
	var f := FileAccess.open(out_dir.path_join("selftest_cloudmeasure.json"), FileAccess.WRITE)
	f.store_string(JSON.stringify({"ok": all_ok, "driver": RenderingServer.get_current_rendering_driver_name(), "checks": checks, "notes": notes, "rows": rows}, " "))
	f.close()
	print("selftest cloudmeasure: ", "passed" if all_ok else "FAILED")
	get_tree().quit()


## The extraction self-test ("--selftest-item=cloudextract"), run from DWSIM with the synthetic yard
## of the tests as the cloud: it presses Find plant and cancels, presses it again and waits for the
## plant, and checks that the review opens on it with the vessel, the drum and the sphere, that the
## cloud is coloured by class (pipes green, shells blue, the ground brown under them) and that the
## undo takes the plant away. It writes the checks to selftest_cloudextract.json, with the centres
## of the controls of the row of the button at 100% and at 150%.
func _run_cloud_extract() -> void:
	OS.low_processor_usage_mode = false
	var pc = main.point_cloud
	for i in 900:
		if pc.has_clouds() and pc.clouds[0].ok and main.link != null and main.link.state == "connected":
			break
		await _wait(0.1)
	var checks := {}
	var notes := {}
	var rows: Array = []
	var win := main.get_window()
	win.mode = Window.MODE_WINDOWED
	win.size = Vector2i(1400, 900)
	await _wait(0.5)
	checks["the cloud came"] = pc.has_clouds() and pc.clouds[0].ok
	if not checks["the cloud came"]:
		_cloud_extract_end(checks, notes, rows)
		return
	var rig = main.rig
	var cam: Camera3D = rig.camera
	rig.set_view("IsoSE", false)
	rig.fit_points(pc.corners(), main._aspect())
	rig.apply()
	await _cloud_settle()
	checks["the cloud does not have classes yet"] = pc.clouds[0].classes == "0"

	# the button starts the extraction, and cancels it while it runs
	pc._extract_button.pressed.emit()
	checks["Find plant starts the extraction"] = await _until(func(): return pc.extracting, 20.0)
	checks["the button cancels while it runs"] = pc._extract_button.text == "Cancel"
	pc._extract_button.pressed.emit()
	checks["Cancel stops it"] = await _until(func(): return not pc.extracting, 60.0) and main.plant_model.info.is_empty()

	# the extraction, to the end
	pc._extract_button.pressed.emit()
	await _until(func(): return pc.extracting, 20.0)
	var seen := 0.0
	var until := Time.get_ticks_msec() + 240000
	while pc.extracting and Time.get_ticks_msec() < until:
		seen = maxf(seen, pc.progress)
		await _wait(0.05)
	notes["progress seen"] = seen
	checks["the status line tells how far it is"] = seen > 0.0
	checks["the plant came"] = await _until(func(): return str(main.plant_model.info.get("name", "")).ends_with(".dwcloud") and main.plant_model.has_model(), 60.0)
	checks["the review opens on it"] = await _until(func(): return main.model_review.active, 20.0)
	await _wait(1.5)
	notes["equipment"] = int(main.plant_model.info.get("equipment", 0))
	checks["the plant has the vessel, the drum and the sphere"] = int(main.plant_model.info.get("equipment", 0)) == 3
	await _grab("cloudextract_review")
	main.model_review.toggle()
	await _wait(0.5)

	# the cloud by class: the model is hidden, and the points are sampled where the things are
	checks["the cloud has its classes"] = await _until(func(): return pc.clouds[0].classes != "0", 20.0)
	pc.set_color_mode(3)
	main.plant_model._model_box.button_pressed = false
	await _cloud_settle()
	await _wait(0.5)
	var cloud = pc.clouds[0]
	var off := Vector3(cloud.off[0], cloud.off[1], cloud.off[2])
	var yard := func(x: float, y: float, z: float) -> Vector3:
		return main.cloud_tools.to_window(Vector3(x, y, z) + off)
	await RenderingServer.frame_post_draw
	var img: Image = main.get_viewport().get_texture().get_image()
	var scale_px := float(img.get_width()) / maxf(1.0, main.get_viewport().get_visible_rect().size.x)
	# the share of the pixels round a place that are nearer one class colour than any other
	var tones := {"ground": Color(0.55, 0.45, 0.33), "pipe": Color(0.18, 0.68, 0.36), "shell": Color(0.20, 0.47, 0.90), "sphere": Color(0.62, 0.36, 0.86), "none": Color(0.30, 0.31, 0.33)}
	# (a lambda keeps the picture it was made with, so the picture is handed to it)
	var share := func(shot: Image, at: Vector3, want: String) -> float:
		var c := cam.unproject_position(at) * scale_px
		var hit := 0
		var all := 0
		for dy in range(-4, 5):
			for dx in range(-4, 5):
				var x := int(c.x) + dx
				var y := int(c.y) + dy
				if x < 0 or y < 0 or x >= shot.get_width() or y >= shot.get_height():
					continue
				var px := shot.get_pixel(x, y)
				var best := ""
				var least := 9.0
				for k in tones:
					var t: Color = tones[k]
					var d := absf(px.r - t.r) + absf(px.g - t.g) + absf(px.b - t.b)
					if d < least:
						least = d
						best = k
				all += 1
				if best == want and least < 0.4:
					hit += 1
		return float(hit) / maxf(1.0, float(all))
	# the vessel stands on the origin of the yard (radius 1 m), the sphere at (-7, -3) with 2 m of radius
	var toward: Vector3 = (cam.global_position - yard.call(0.0, 0.0, 3.0)).normalized()
	notes["shell"] = share.call(img, yard.call(0.0, 0.0, 3.0) + toward * 1.0, "shell")
	toward = (cam.global_position - yard.call(-7.0, -3.0, 2.5)).normalized()
	notes["sphere"] = share.call(img, yard.call(-7.0, -3.0, 2.5) + toward * 2.0, "sphere")
	notes["ground"] = share.call(img, yard.call(3.0, 0.0, 0.0), "ground")
	checks["the shell of the vessel is blue"] = float(notes["shell"]) > 0.5
	checks["the sphere is violet"] = float(notes["sphere"]) > 0.5
	checks["the ground is brown"] = float(notes["ground"]) > 0.5
	await _grab("cloudextract_classes")
	# from above, the 16 inch line of the rack (north 4.7 m, 3.6 m up)
	rig.set_view("Plan", false)
	rig.target = yard.call(0.0, 4.7, 0.0)
	rig.view_size = 6.0
	rig.apply()
	await _cloud_settle()
	await _wait(0.5)
	await RenderingServer.frame_post_draw
	img = main.get_viewport().get_texture().get_image()
	notes["pipe"] = share.call(img, yard.call(0.0, 4.7, 3.8), "pipe")
	checks["the line of the rack is green"] = float(notes["pipe"]) > 0.5
	await _grab("cloudextract_classes_top")
	pc.set_color_mode(0)
	main.plant_model._model_box.button_pressed = true

	# the row of the button: the centres on one line, and the row inside the panel
	main.hud.visible = true
	for f in main._folds:
		if str(f["title"]) == "Settings":
			main._set_fold(f, true)
	var worst := 0.0
	var inside := true
	for scale in [1.0, 1.5]:
		win.size = Vector2i(1600, 1300)
		win.content_scale_factor = scale
		await _wait(0.8)
		var row: Control = pc._extract_button.get_parent()
		var grid: Control = row.get_parent()
		var centres := []
		var label := grid.get_child(row.get_index() - 1) as Label
		if label != null:
			centres.append(label.get_global_rect().get_center().y)
		for c in row.get_children():
			if c is Control and (c as Control).visible:
				centres.append((c as Control).get_global_rect().get_center().y)
		var spread := 0.0
		for y in centres:
			spread = maxf(spread, absf(y - centres[0]))
		worst = maxf(worst, spread)
		var edge: float = pc._extract_button.get_global_rect().end.x
		var limit: float = (grid.get_parent() as Control).get_global_rect().end.x
		inside = inside and edge <= limit + 0.5
		rows.append({"scale": scale, "centres": centres, "spread": spread, "right": edge, "panel": limit})
		await _grab("cloudextract_panel_%d" % int(scale * 100))
	win.content_scale_factor = 1.0
	checks["the centres of the row of the button are within half a pixel"] = worst <= 0.5
	checks["the row of the button fits in the panel"] = inside

	# the undo takes the extracted plant away
	main.link.send({"type": "undo"})
	checks["the undo takes the plant away"] = await _until(func(): return main.plant_model.info.is_empty(), 20.0)
	_cloud_extract_end(checks, notes, rows)


func _cloud_extract_end(checks: Dictionary, notes: Dictionary, rows: Array) -> void:
	var all_ok := true
	for k in checks:
		all_ok = all_ok and bool(checks[k])
	var f := FileAccess.open(out_dir.path_join("selftest_cloudextract.json"), FileAccess.WRITE)
	f.store_string(JSON.stringify({"ok": all_ok, "driver": RenderingServer.get_current_rendering_driver_name(), "checks": checks, "notes": notes, "rows": rows}, " "))
	f.close()
	print("selftest cloudextract: ", "passed" if all_ok else "FAILED")
	get_tree().quit()


## The people self-test ("--selftest-item=people", with "--style=realistic" or "--style=stylized"):
## sends out three rounds and two maintenance jobs at once and lets them walk to their units. It
## saves a picture of the plant and one close to each person who is out, and writes what each one
## is (realistic or not, the colour of the coverall, the animation it plays) to selftest_people.json.
func _run_people() -> void:
	OS.low_processor_usage_mode = false
	for i in 600:
		if not main.entries.is_empty():
			break
		await _wait(0.1)
	await _wait(1.0)
	for i in 3:
		main.crew._spawn()
	for i in 2:
		main.maintenance._start()
	# "--people-wait=<s>": how long they walk before the pictures (16 s: still walking; 45 s: at work)
	var wait := 16.0
	for arg in OS.get_cmdline_user_args():
		if arg.begins_with("--people-wait="):
			wait = float(arg.get_slice("=", 1))
	# "--people-reading": each round goes straight to where it stops at its first unit
	if OS.get_cmdline_user_args().has("--people-reading"):
		for p in main.crew._people:
			var steps: Array = p["steps"]
			for i in steps.size():
				if (steps[i] as Dictionary).has("look"):
					var stand: Vector3 = steps[i - 1]["walk"]
					(p["node"] as Node3D).position = stand
					p["i"] = i
					p["t"] = 0.0
					(steps[i] as Dictionary)["dur"] = 600.0
					break
		wait = minf(wait, 2.0)
	await _wait(wait)
	await _grab("people_0_plant")
	var people := []
	for p in main.crew._people:
		people.append(p["node"])
	for j in main.maintenance._jobs:
		for p in j["people"]:
			people.append(p["node"])
	var log := {"style": main.surroundings.style, "people": []}
	var cam := Camera3D.new()
	cam.fov = 35.0
	main.add_child(cam)
	var k := 1
	for n in people:
		if not is_instance_valid(n) or not (n as Node3D).visible:
			continue
		var person := n as Node3D
		var ap: AnimationPlayer = null
		for a in person.find_children("*", "AnimationPlayer", true, false):
			ap = a
		log["people"].append({"real": PlantPeople.is_real(person), "cloth": str(person.get_meta("cloth", "")),
			"anim": ap.current_animation if ap != null else "", "scale": snappedf(person.scale.x, 0.001),
			"at": [snappedf(person.global_position.x, 0.01), snappedf(person.global_position.y, 0.01), snappedf(person.global_position.z, 0.01)],
			"turn": [snappedf(person.rotation_degrees.x, 0.1), snappedf(person.rotation_degrees.y, 0.1), snappedf(person.rotation_degrees.z, 0.1)]})
		var front := person.global_basis.z.normalized()
		cam.global_position = person.global_position + front * 3.0 + front.cross(Vector3.UP) * 1.2 + Vector3(0, 1.4, 0)
		cam.look_at(person.global_position + Vector3(0, 0.95, 0))
		cam.make_current()
		await _wait(0.3)
		await _grab("people_%d" % k)
		# whoever stands at a unit faces it, so the unit hides them from the front: one from the
		# side as well, a little from above, with the unit in the picture
		if person.get_meta("reading", false):
			var gp := person.global_position
			log["people"].back()["clear"] = PlantCrew._clear(Vector2(gp.x, gp.z), main.crew._blocks(gp.y))
			var side := front.cross(Vector3.UP)
			cam.global_position = person.global_position + side * 2.6 - front * 0.6 + Vector3(0, 1.9, 0)
			cam.look_at(person.global_position + front * 0.4 + Vector3(0, 1.1, 0))
			await _wait(0.2)
			await _grab("people_%d_side" % k)
			cam.global_position = person.global_position - side * 2.6 - front * 0.6 + Vector3(0, 1.9, 0)
			cam.look_at(person.global_position + front * 0.4 + Vector3(0, 1.1, 0))
			await _wait(0.2)
			await _grab("people_%d_other" % k)
		k += 1
	main.rig.camera.make_current()
	var f := FileAccess.open(out_dir.path_join("selftest_people.json"), FileAccess.WRITE)
	f.store_string(JSON.stringify(log))
	f.close()
	get_tree().quit()


## The vehicles self-test ("--selftest-item=vehicles", with a style): saves a picture close to each
## vehicle and each kind of realistic tree of the site, in the site the window draws by itself and in the flowsheet's own site, then
## one of the whole site from high up and one of the edge of the woods, and writes the kinds and
## sizes of the vehicles to selftest_vehicles.json.
func _run_vehicles() -> void:
	OS.low_processor_usage_mode = false
	for i in 600:
		if not main.entries.is_empty():
			break
		await _wait(0.1)
	await _wait(1.5)
	var kinds := ["suv", "delivery", "truck", "firetruck", "loader", "pickup", "forklift", "tanker",
		"tree", "autumntree", "smalltree", "eucalyptus", "bush"]
	var found := []
	for n in main.props.get_children():
		if kinds.has(str(n.get_meta("site", ""))):
			found.append(n)
	for id in main.entries.keys():
		var e: Dictionary = main.entries[id]
		if kinds.has(str(e["data"].get("site", ""))):
			found.append(e["node"])
	var cam := Camera3D.new()
	cam.fov = 40.0
	main.add_child(cam)
	var log := {"style": main.surroundings.style, "vehicles": []}
	var k := 1
	var seen := {}
	for n in found:
		var node := n as Node3D
		var kind := str(node.get_meta("site", ""))
		if seen.has(kind):
			continue
		seen[kind] = true
		var b: AABB = SiteObjects._bounds_of(node)
		log["vehicles"].append({"kind": kind, "size": [snappedf(b.size.x, 0.01), snappedf(b.size.y, 0.01), snappedf(b.size.z, 0.01)]})
		var c := node.global_transform * b.get_center()
		var reach := maxf(b.size.length() * 1.1, 4.0)
		var dir := (node.global_basis * Vector3(0.8, 0.0, 1.0)).normalized()
		cam.global_position = c + dir * reach + Vector3(0, reach * 0.35, 0)
		cam.look_at(c)
		cam.make_current()
		await _wait(0.4)
		await _grab("vehicles_%d_%s" % [k, kind])
		k += 1
	var site_box := AABB()
	var first := true
	for n in main.props.get_children():
		if n is Node3D:
			var nb: AABB = (n as Node3D).global_transform * SiteObjects._bounds_of(n as Node3D)
			site_box = nb if first else site_box.merge(nb)
			first = false
	var mid := site_box.get_center()
	cam.global_position = mid + Vector3(0, site_box.size.length() * 0.45, site_box.size.length() * 0.55)
	cam.look_at(mid)
	await _wait(0.6)
	await _grab("vehicles_site")
	for n in main.props.get_children():
		if str(n.get_meta("site", "")) == "woods":
			var wb: AABB = (n as Node3D).global_transform * SiteObjects._bounds_of(n as Node3D)
			var edge := Vector3(wb.get_center().x, wb.position.y, wb.end.z)
			cam.global_position = edge + Vector3(6, 6, 30)
			cam.look_at(edge + Vector3(0, 10, 0))
			await _wait(0.6)
			await _grab("vehicles_woods")
			break
	main.rig.camera.make_current()
	var f := FileAccess.open(out_dir.path_join("selftest_vehicles.json"), FileAccess.WRITE)
	f.store_string(JSON.stringify(log))
	f.close()
	get_tree().quit()


## The mascot self-test ("--selftest-item=mascot --mascot=luna"): pictures of the dog at the door of
## its house, from the side and from the front, sitting, lying and galloping, then walking about,
## and its state in selftest_mascot.json.
func _run_mascot() -> void:
	OS.low_processor_usage_mode = false
	for i in 600:
		if not main.entries.is_empty():
			break
		await _wait(0.1)
	await _wait(1.5)
	var m: PlantMascot = main.mascot
	var log := {"pet": m.pet_id, "name": m.pet_name, "dog": m.dog != null, "house": m.house != null}
	if m.dog == null:
		var f0 := FileAccess.open(out_dir.path_join("selftest_mascot.json"), FileAccess.WRITE)
		f0.store_string(JSON.stringify(log))
		f0.close()
		get_tree().quit(1)
		return
	var cam := Camera3D.new()
	cam.fov = 30.0
	main.add_child(cam)
	cam.make_current()
	var shots := [["side", Vector3(1.6, 0.6, 0.0)], ["front", Vector3(0.0, 0.5, 1.6)], ["house", Vector3(2.2, 1.4, 2.6)]]
	for s in shots:
		var at: Vector3 = m.dog.global_position
		var off: Vector3 = m.dog.global_basis * (s[1] as Vector3)
		cam.global_position = at + off
		cam.look_at(at + Vector3(0, 0.15, 0))
		await _wait(0.5)
		await _grab("mascot_" + s[0])
	# the poses: sitting and lying at the door, from the side
	for pose in ["sit", "lie"]:
		m._state = "posing"
		m._pose = pose
		m._pose_w = 1.0
		await _wait(0.6)
		var at: Vector3 = m.dog.global_position
		cam.global_position = at + m.dog.global_basis * Vector3(1.6, 0.4, 0.0)
		cam.look_at(at + Vector3(0, 0.12, 0))
		await _wait(0.1)
		await _grab("mascot_" + pose)
		# and from ahead and aside, where the legs show
		cam.global_position = at + m.dog.global_basis * Vector3(1.0, 0.35, 1.2)
		cam.look_at(at + Vector3(0, 0.1, 0))
		await _wait(0.1)
		await _grab("mascot_" + pose + "_front")
	# "--mascot-sit=<drop>,<neck>,<head>,<back>,<bend>;...": other measures for sitting, a pair of
	# pictures each (mascot_sit_<n>, mascot_sit_<n>_front), to compare them
	for arg in OS.get_cmdline_user_args():
		if not arg.begins_with("--mascot-sit="):
			continue
		var variants := arg.trim_prefix("--mascot-sit=").split(";", false)
		for n in variants.size():
			var v := variants[n].split(",")
			m.set_pose("sit", {"drop": float(v[0]), "neck": float(v[1]), "head": float(v[2]), "back": float(v[3]), "bend": float(v[4]) if v.size() > 4 else 0.0})
			m._pose = "sit"
			m._pose_w = 1.0
			await _wait(0.4)
			var at_v: Vector3 = m.dog.global_position
			cam.global_position = at_v + m.dog.global_basis * Vector3(1.6, 0.4, 0.0)
			cam.look_at(at_v + Vector3(0, 0.12, 0))
			await _wait(0.05)
			await _grab("mascot_sit_%d" % n)
			cam.global_position = at_v + m.dog.global_basis * Vector3(1.0, 0.35, 1.2)
			cam.look_at(at_v + Vector3(0, 0.1, 0))
			await _wait(0.05)
			await _grab("mascot_sit_%d_front" % n)
			if n == 0:
				var dbg := {}
				for b in ["FrontShoulder.L", "FrontUpperLeg.L", "FrontLowerLeg.L", "BackLeg.L", "BackUpperLeg.L", "BackLowerLeg.L", "Torso", "Torso3", "Neck1", "Head"]:
					var bi: int = m._skel.find_bone(b)
					var gp: Vector3 = m._skel.get_bone_global_pose(bi).origin
					var gr: Vector3 = m._skel.get_bone_global_rest(bi).origin
					dbg[b] = [snappedf(gp.dot(m._fwd), 0.01), snappedf(gp.dot(m._up), 0.01), "rest", snappedf(gr.dot(m._fwd), 0.01), snappedf(gr.dot(m._up), 0.01)]
				dbg["tipF"] = [snappedf(m._tip("FrontLowerLeg.L").dot(m._fwd), 0.01), snappedf(m._tip("FrontLowerLeg.L").dot(m._up), 0.01)]
				dbg["tipB"] = [snappedf(m._tip("BackLowerLeg.L").dot(m._fwd), 0.01), snappedf(m._tip("BackLowerLeg.L").dot(m._up), 0.01)]
				dbg["turn"] = m._sit_turn
				dbg["ground"] = m._ground
				log["sit_dbg"] = dbg
		m.set_pose("sit", PlantMascot.POSES["sit"])
	m._pose = ""
	m._pose_w = 0.0
	m._play("run")
	await _wait(0.5)
	var at_run: Vector3 = m.dog.global_position
	cam.global_position = at_run + m.dog.global_basis * Vector3(1.6, 0.4, 0.0)
	cam.look_at(at_run + Vector3(0, 0.12, 0))
	await _wait(0.1)
	await _grab("mascot_run")
	# the gallop seen from ahead and aside, at two moments of the stride
	for k in 2:
		cam.global_position = at_run + m.dog.global_basis * Vector3(1.0, 0.45, 1.3)
		cam.look_at(at_run + Vector3(0, 0.12, 0))
		await _wait(0.17)
		await _grab("mascot_run_%d" % k)
	# the cat's hard hat falls off when it runs
	if m._kind == "cat":
		m._drop_hat()
		await _wait(1.2)
		cam.global_position = at_run + m.dog.global_basis * Vector3(0.9, 0.5, -0.9)
		cam.look_at(at_run + Vector3(0, 0.08, 0))
		await _wait(0.05)
		await _grab("mascot_hat")
	# walking on the spot, seen from ahead and from above, and how far the head turns aside of
	# the body (degrees about the vertical, against the rest pose)
	m._play("walk", 1.3)
	var yaws := []
	for k in 4:
		await _wait(0.21)
		var at_w: Vector3 = m.dog.global_position
		var hi: int = m._skel.find_bone(str(m._sk["head"]))
		var rel: Basis = m._skel.get_bone_global_pose(hi).basis.orthonormalized() * m._skel.get_bone_global_rest(hi).basis.orthonormalized().inverse()
		var f0: Vector3 = rel * m._fwd
		yaws.append(snappedf(rad_to_deg(atan2(f0.cross(m._fwd).dot(m._up), f0.dot(m._fwd))), 0.1))
		cam.global_position = at_w + m.dog.global_basis * Vector3(0.0, 0.3, 1.3)
		cam.look_at(at_w + Vector3(0, 0.12, 0))
		await _wait(0.02)
		await _grab("mascot_walk_ahead_%d" % k)
		cam.global_position = at_w + Vector3(0, 1.5, 0.01)
		cam.look_at(at_w)
		await _wait(0.02)
		await _grab("mascot_walk_above_%d" % k)
	log["walk_head_yaw"] = yaws
	# a walk round the house
	m._target = m._home + m._out.cross(Vector3.UP).normalized() * 3.0
	m._state = "wander"
	for k in 3:
		await _wait(0.9)
		var at: Vector3 = m.dog.global_position
		cam.global_position = at + Vector3(1.4, 0.6, 1.4)
		cam.look_at(at + Vector3(0, 0.15, 0))
		await _wait(0.05)
		await _grab("mascot_walk_%d" % k)
	log["state"] = m._state
	log["anim"] = m._ap.current_animation if m._ap != null else ""
	main.rig.camera.make_current()
	var f := FileAccess.open(out_dir.path_join("selftest_mascot.json"), FileAccess.WRITE)
	f.store_string(JSON.stringify(log))
	f.close()
	get_tree().quit()


## The review self-test ("review:<tag>"): in the review of the plant model, frames the group
## with that tag, clicks its largest island, then Alt+clicks it, as the user would, and writes what
## each click picked to review.txt, with a picture after each.
func _run_review(tag: String) -> void:
	OS.low_processor_usage_mode = false
	var review = main.model_review
	var gid := ""
	for i in 600:
		if not review.loading and not review.groups.is_empty():
			for k in review.groups.keys():
				if str(review.groups[k].get("tag", "")) == tag:
					gid = k
		if gid != "":
			break
		await _wait(0.1)
	var log := []
	if gid == "":
		log.append("no group tagged " + tag)
	else:
		if not review.active:
			review.enter()
		review.select([])
		review.frame(gid)
		await _wait(1.0)
		var best := -1
		var area := 0.0
		for i in review.groups[gid].get("islands", []):
			if review.nodes.has(int(i)):
				var b: AABB = review.nodes[int(i)].get_aabb()
				var a := b.size.x * b.size.y + b.size.y * b.size.z + b.size.x * b.size.z
				if a > area:
					area = a
					best = int(i)
		var mi: MeshInstance3D = review.nodes[best]
		var at: Vector2 = main.rig.camera.unproject_position((mi.global_transform * mi.get_aabb()).get_center())
		var under: int = review.pick(at)
		log.append("target %s island %d, the pick under its centre: island %d of group %s" % [gid, best, under, review.island_group.get(under, "-")])
		await _click(at)
		await _wait(0.5)
		log.append("click selects: %s" % str(review.selected_groups))
		await _shot("review_click", false)
		var e := InputEventMouseButton.new()
		e.button_index = MOUSE_BUTTON_LEFT
		e.alt_pressed = true
		e.position = at
		e.global_position = at
		e.pressed = true
		e.button_mask = MOUSE_BUTTON_MASK_LEFT
		Input.parse_input_event(e)
		await get_tree().process_frame
		var r := e.duplicate()
		r.pressed = false
		r.button_mask = 0
		Input.parse_input_event(r)
		await _wait(0.5)
		log.append("alt+click picks islands: %s of group %s" % [str(review.selected_islands), str(review.selected_groups)])
		await _shot("review_alt", false)
	var f := FileAccess.open(out_dir.path_join("review.txt"), FileAccess.WRITE)
	if f != null:
		f.store_string("\n".join(log) + "\n")
		f.close()
	get_tree().quit()


## The capture self-test ("--selftest-item=capture"): puts the camera somewhere of its own (another
## view, zoomed and panned) and the window at another size, takes a picture of the plan view the way
## the link does, and writes to capture.txt whether the camera, the window and the panels came back
## as they were.
func _run_capture() -> void:
	OS.low_processor_usage_mode = false
	for i in 300:
		if main.entries.size() > 0:
			break
		await _wait(0.1)
	await _wait(1.0)
	var rig = main.rig
	var win := main.get_window()
	win.mode = Window.MODE_WINDOWED
	win.size = Vector2i(1000, 700)
	rig.set_view("IsoNW", false)
	rig.view_size *= 0.5
	rig.target += Vector3(7.0, 0.0, -3.0)
	rig.apply()
	await _wait(0.3)
	var before := [rig.azimuth, rig.elevation, rig.target, rig.view_size, rig.distance, win.size, main.hud.visible]
	await _shot("capture_before", false)
	var png: PackedByteArray = await main.capture_keeping_view("Plan", 640, 400)
	await _wait(0.3)
	var after := [rig.azimuth, rig.elevation, rig.target, rig.view_size, rig.distance, win.size, main.hud.visible]
	await _shot("capture_after", false)
	var picture := Image.new()
	var loaded := picture.load_png_from_buffer(png) == OK
	if loaded:
		picture.save_png(out_dir.path_join("capture_plan.png"))
	var names := ["azimuth", "elevation", "target", "view_size", "distance", "window size", "panels shown"]
	var log: Array = []
	log.append("picture: %s, %s" % [str(loaded), str(picture.get_size()) if loaded else "-"])
	var same := true
	for k in names.size():
		var ok: bool = str(before[k]) == str(after[k])
		same = same and ok
		log.append("%s: before %s, after %s, %s" % [names[k], str(before[k]), str(after[k]), "same" if ok else "CHANGED"])
	log.append("the user's window came back as it was: %s" % str(same))
	var f := FileAccess.open(out_dir.path_join("capture.txt"), FileAccess.WRITE)
	if f != null:
		f.store_string("
".join(log) + "
")
		f.close()
	get_tree().quit()


## The flare self-test ("--selftest-item=hazard", with a scene whose hazard has a movable stack):
## presses on the middle of the stack, drags it 120 pixels to the right and releases it; the effect
## follows the cursor on the 1 m grid, and the window sends "hazard.move" with the new base. A click
## on the empty ground beside it leaves the stack where it is.
func _run_hazard() -> void:
	# the window opens in simulation mode; this test edits the layout
	main.set_edit_mode(true)
	OS.low_processor_usage_mode = false
	var hz = main.hazard
	for i in 300:
		if hz._movable_id != "":
			break
		await _wait(0.1)
	var log: Array = []
	if hz._movable_id == "":
		log.append("the scene does not have a movable stack")
	else:
		await _wait(1.0)
		await _shot("hazard_before", false)
		var mid: Vector3 = hz._movable_base + Vector3(0, 10.0, 0)
		var at: Vector2 = main.rig.camera.unproject_position(mid)
		log.append("stack %s at %s, on the screen at %s" % [hz._movable_id, str(hz._movable_base), str(at)])
		# a press beside the stack is not the stack's
		var beside := at + Vector2(400, 0)
		log.append("a press 400 px beside it hits the stack: %s" % str(hz._hits_stack(beside)))
		_mouse_move(at, 0)
		_mouse_button(at, true)
		await get_tree().process_frame
		log.append("the press on it starts a drag: %s" % str(hz._dragging))
		for k in range(1, 7):
			_mouse_move(at + Vector2(20.0 * k, 0))
			await get_tree().process_frame
		log.append("while dragging, the effect is offset by %s" % str(hz.position))
		await _shot("hazard_dragging", false)
		_mouse_button(at + Vector2(120, 0), false)
		await get_tree().process_frame
		log.append("released, the window sends %s" % JSON.stringify(hz.last_move))
		log.append("the drag ended: %s" % str(not hz._dragging))
	var f := FileAccess.open(out_dir.path_join("hazard.txt"), FileAccess.WRITE)
	if f != null:
		f.store_string("\n".join(log) + "\n")
		f.close()
	get_tree().quit()


## The digital twin self-test ("--selftest-item=twin", with the values of a twin in --dwsim-messages):
## the banner with the reconciliation and the optimum, the rings around the instruments, then a click on
## "Go to <suspect>" with mouse events; the view glides to the suspect and selects it. The banner's lines,
## the rings, the selection and the view before and after go to selftest_twin.json, with pictures.
func _run_twin(item: String) -> void:
	OS.low_processor_usage_mode = false
	var tw = main.twin3d
	var log := {}
	await _wait(1.0)
	# the banner folds its details under the arrow of its first line: open them
	log["details_folded"] = not tw._details.visible
	tw.set_details(true)
	await _wait(0.3)
	await _shot("twin_banner")
	log["banner_visible"] = tw.banner.visible
	log["title"] = tw._title.text
	log["clock"] = tw._clock.text
	log["status"] = tw._status.text
	log["recon"] = tw._recon.text if tw._recon_row.visible else ""
	log["opt"] = tw._opt.text if tw._opt.visible else ""
	log["goto"] = tw._goto.text if tw._goto.visible else ""
	var rings := {}
	for id in tw._rings.keys():
		rings[id] = {"color": tw._rings[id]["color"].to_html(false), "suspect": tw._rings[id]["suspect"]}
	log["rings"] = rings
	var labels := {}
	for id in main.live._twin_labels.keys():
		labels[id] = main.live._twin_labels[id]["text"]
	log["labels"] = labels
	log["view_before"] = [main.rig.target, main.rig.view_size]
	if tw._goto.visible:
		var r: Rect2 = tw._goto.get_global_rect()
		var at := r.get_center()
		log["goto_rect"] = [r.position, r.size]
		_mouse_move(at, 0)
		await get_tree().process_frame
		_mouse_button(at, true)
		await get_tree().process_frame
		_mouse_button(at, false)
		await _wait(1.8)
		log["view_after"] = [main.rig.target, main.rig.view_size]
		log["selected"] = main.selected
		log["goto_id"] = tw._goto_id
		await _shot("twin_goto", false)
	if item == "twinround":
		await _twin_round(tw, log)
	if item == "twintime":
		await _twin_time(tw, log)
	if item == "twinmaint":
		await _twin_maint(tw, log)
	if item == "twinalarm":
		await _twin_alarm(tw, log)
	_save_json("selftest_twin.json", log)
	get_tree().quit()


## The alarms of the twin: an H alarm, which the view doesn't follow, then an HH alarm on the level of D-101,
## which takes the view to its gauge and makes the banner flash.
func _twin_alarm(tw, log: Dictionary) -> void:
	var r := {}
	r["follow_default"] = tw._follow.button_pressed
	tw._follow.button_pressed = true
	var t: Dictionary = tw.twin.duplicate(true)
	t["alarms"] = [{"key": "a1", "id": "DG-31d80757-4b7f-40cf-9948-57168384216a", "obj": "MAT-d8539fe9-7b03-4854-96d5-01c92c88e9cf", "tag": "TI-103", "level": "H", "value": 46.1, "units": "C", "at": "07:40:02", "acked": false}]
	tw.apply(t)
	main.live.apply({"twin": t})
	await _wait(0.5)
	r["followed_after_h"] = tw.followed.duplicate()
	var t2: Dictionary = t.duplicate(true)
	t2["alarms"].append({"key": "a2", "id": "LG-ad8a5ec2-1e5b-4a42-8ebd-a920f9f1440c", "obj": "SEP-f8d73b89-4cc5-470b-af98-f14621a77350", "tag": "LIT-101", "level": "HH", "value": 1.92, "units": "m", "at": "07:41:10", "acked": false})
	tw.apply(t2)
	main.live.apply({"twin": t2})
	await _wait(0.5)
	r["followed"] = tw.followed.duplicate()
	r["selected"] = main.selected
	r["alarm_line"] = tw._alarm_line.text
	r["flash"] = tw._flash
	await _wait(1.2)
	r["view_after"] = [main.rig.target, main.rig.view_size]
	# the same alarm again doesn't move the view
	tw.apply(t2)
	r["followed_again"] = tw.followed.size()
	await _shot("twin_alarm", false)
	var row := []
	for c in [tw._slider, tw._time_label, tw._now_button, tw._follow]:
		row.append(c.get_global_rect().get_center().y)
	r["bar_centres"] = row
	log["alarm"] = r


## The maintenance notes of the twin: a twin.maint answer from the test, the work order on the exchanger,
## the panel opened from the banner and a click on a note, which takes the view to the equipment; the crew
## of maintenance picks the work order first.
func _twin_maint(tw, log: Dictionary) -> void:
	var r := {}
	var e101 := "RESF-e5544736-1b23-4aec-b545-d025a928f9eb"
	var pts := []
	for i in range(30):
		var h := 5.0 - i * (5.0 / 29.0)
		pts.append([h, 92.0 - (5.0 - h) * 2.0 + (0.4 if i % 3 == 0 else -0.3)])
	tw.on_reply({"type": "twin.maint", "cleanAt": 70.0, "historian": true, "items": [
		{"id": e101, "tag": "E-101", "name": "E-101 UA", "pct": 82.0, "limit": 70.0, "status": "soon", "rate": -48.0, "days": 0.25, "date": "2026-12-04 13:40", "when": "6 h", "hours": 5.0, "points": pts,
			"text": "E-101 E-101 UA at 82 % of nominal, falling 48 % a day: it reaches 70 % about 2026-12-04 13:40 (6 h)."},
		{"id": "SEP-f8d73b89-4cc5-470b-af98-f14621a77350", "tag": "D-101", "name": "D-101 level gain", "pct": 99.0, "limit": 70.0, "status": "steady", "hours": 5.0, "points": [],
			"text": "D-101 D-101 level gain at 99 % of nominal: it holds over the last 5 h."}]})
	main.rig.target = Vector3(-6, 2, -4)
	main.rig.view_size = 30.0
	await _wait(0.8)
	r["button"] = [tw._maint_button.visible, tw._maint_button.text]
	r["work_orders"] = tw._wo.keys()
	var have: Dictionary = tw._wo.get(e101, {})
	if not have.is_empty():
		r["wo_text"] = [have["title"].text, have["line1"].text, have["line2"].text]
		r["wo_visible"] = have["panel"].visible
		r["wo_rect"] = [have["panel"].position, have["panel"].size]
	r["urgent"] = tw.urgent().map(func(x): return x["id"])
	await _shot("twin_maint_wo", false)
	var at: Vector2 = tw._maint_button.get_global_rect().get_center()
	_mouse_move(at, 0)
	await get_tree().process_frame
	_mouse_button(at, true)
	await get_tree().process_frame
	_mouse_button(at, false)
	await _wait(0.4)
	r["panel_visible"] = tw.maint_panel.visible
	r["panel_rect"] = [tw.maint_panel.position, tw.maint_panel.size]
	r["notes"] = tw._maint_list.get_children().map(func(c): return c.text)
	var first: Button = tw._maint_list.get_child(0)
	at = first.get_global_rect().get_center()
	_mouse_move(at, 0)
	await get_tree().process_frame
	_mouse_button(at, true)
	await get_tree().process_frame
	_mouse_button(at, false)
	await _wait(1.6)
	r["selected"] = main.selected
	r["view_after"] = [main.rig.target, main.rig.view_size]
	var row := []
	for c in [tw._title, tw._clock, tw._maint_button]:
		row.append(c.get_global_rect().get_center().y)
	r["banner_row_centres"] = row
	await _shot("twin_maint_panel", false)
	log["maint"] = r


## The time bar of the twin: the answers of DWSIM come from the test (twin.span, then twin.at for the past,
## the forecast and the optimum), the slider and the buttons are moved with mouse events or set as a drag
## would, and the labels on the plant, the banner line and what the bar asked go to selftest_twin.json.
func _twin_time(tw, log: Dictionary) -> void:
	var r := {}
	var tt := "6c94cf34-266d-409e-89fa-ca0159c58321"
	var d101 := "SEP-f8d73b89-4cc5-470b-af98-f14621a77350"
	var e101 := "RESF-e5544736-1b23-4aec-b545-d025a928f9eb"
	tw.on_reply({"type": "twin.span", "past": 14.6, "ahead": 30.0, "whatif": false, "opt": true})
	r["bar_visible"] = tw.time_bar.visible
	r["range"] = [tw._slider.min_value, tw._slider.max_value]
	r["whatif_disabled"] = tw._whatif_button.disabled
	# a drag to ten minutes back
	tw._slider.value = -10.0
	await _wait(0.6)
	r["asked_past"] = tw.at_sent.back() if not tw.at_sent.is_empty() else {}
	tw.on_reply({"type": "twin.at", "min": -10.0, "kind": "history", "when": "07:24:39", "mirror": true, "tags": [
		{"id": "MAT-271fbd20-a1c0-42de-baf8-b2d63baff5fd", "inst": tt, "label": "TT-101.Value", "role": "Measurement", "units": "C", "q": "Good", "plant": 46.2, "model": 46.1, "rel": 0.2},
		{"id": d101, "label": "D-101.Temperature", "role": "Measurement", "units": "C", "q": "Good", "plant": 45.6, "model": 45.5, "rel": 0.2},
		{"id": e101, "label": "E-101.OutletT", "role": "Measurement", "units": "C", "q": "Good", "plant": 46.2, "model": 46.1, "rel": 0.2}]})
	await _wait(0.5)
	r["viewing_past"] = tw._viewing.text
	r["time_label_past"] = tw._time_label.text
	r["labels_past"] = _twin_label_texts()
	await _shot("twin_time_past", false)
	# ahead: the forecast
	tw._slider.value = 20.0
	await _wait(0.6)
	r["asked_ahead"] = tw.at_sent.back()
	tw.on_reply({"type": "twin.at", "min": 20.0, "kind": "forecast", "when": "07:54:39", "ghost": [
		{"id": d101, "label": "D-101.Temperature", "units": "C", "now": 44.4, "value": 47.1, "change": true},
		{"id": e101, "label": "E-101.OutletT", "units": "C", "now": 45.0, "value": 45.0, "change": false}]})
	await _wait(0.5)
	r["viewing_ahead"] = tw._viewing.text
	r["labels_ahead"] = _twin_label_texts()
	await _shot("twin_time_ahead", false)
	# the optimum, with a click on its button
	var at: Vector2 = tw._opt_button.get_global_rect().get_center()
	_mouse_move(at, 0)
	await get_tree().process_frame
	_mouse_button(at, true)
	await get_tree().process_frame
	_mouse_button(at, false)
	await _wait(0.3)
	r["asked_opt"] = tw.at_sent.back()
	tw.on_reply({"type": "twin.at", "min": 0.0, "kind": "opt", "ghost": [
		{"id": tt, "inst": "PID-bb71afe8-baff-4942-8fb7-7661b2336349", "label": "TIC-101.SP", "units": "C", "now": 45.0, "value": 48.9, "change": true},
		{"id": e101, "label": "Cooling duty", "units": "kW", "now": 475.3, "value": 451.4, "change": true},
		{"id": d101, "label": "D-101.Temperature", "units": "C", "now": 44.4, "value": 48.0, "change": true, "limit": true}]})
	await _wait(0.5)
	r["viewing_opt"] = tw._viewing.text
	r["labels_opt"] = _twin_label_texts()
	r["opt_pressed"] = tw._opt_button.button_pressed
	var row := []
	for c in [tw._slider, tw._time_label, tw._now_button, tw._whatif_button, tw._opt_button]:
		row.append(c.get_global_rect().get_center().y)
	r["bar_centres"] = row
	await _shot("twin_time_opt", false)
	# back to now
	at = tw._now_button.get_global_rect().get_center()
	_mouse_move(at, 0)
	await get_tree().process_frame
	_mouse_button(at, true)
	await get_tree().process_frame
	_mouse_button(at, false)
	await _wait(0.3)
	r["after_now"] = {"view": main.live.view_twin.size(), "ghost": main.live.ghost.size(), "label": tw._time_label.text, "slider": tw._slider.value, "viewing": tw._viewing.visible}
	log["time"] = r


func _twin_label_texts() -> Dictionary:
	var out := {}
	for id in main.live._twin_labels.keys():
		out[id] = [main.live._twin_labels[id]["text"], main.live._twin_labels[id]["color"].to_html(false)]
	return out


## The round of the twin: the panel, the beacon over the point, a click on "I'm going", a reading typed
## and sent, then the walk with the path on the ground to the point.
func _twin_round(tw, log: Dictionary) -> void:
	var r := {}
	# the round is a menu of the bottom row (the clipboard), tinted while it waits to be seen
	r["clipboard_shown"] = main.dock.buttons["round"].visible
	r["clipboard_tinted"] = main.dock._attention.has("round")
	await _click(main.dock.buttons["round"].get_global_rect().get_center())
	await _wait(0.4)
	r["panel_visible"] = tw.round_panel.visible
	r["title"] = tw._round_title.text
	r["what"] = tw._round_what.text
	r["state"] = tw._round_state.text
	r["beacon"] = tw._beacon != null and is_instance_valid(tw._beacon)
	r["beacon_for"] = tw._beacon_for
	if tw._round_start.visible:
		var at: Vector2 = tw._round_start.get_global_rect().get_center()
		_mouse_move(at, 0)
		await get_tree().process_frame
		_mouse_button(at, true)
		await get_tree().process_frame
		_mouse_button(at, false)
		await get_tree().process_frame
	tw._round_edit.text = "42.1"
	var send_at: Vector2 = tw._round_send.get_global_rect().get_center()
	_mouse_move(send_at, 0)
	await get_tree().process_frame
	_mouse_button(send_at, true)
	await get_tree().process_frame
	_mouse_button(send_at, false)
	await get_tree().process_frame
	r["sent"] = tw.round_sent
	# the centres of the reading row line up: the box, the units and the button
	var row := []
	for c in [tw._round_edit, tw._round_units, tw._round_send]:
		row.append(c.get_global_rect().get_center().y)
	r["read_row_centres"] = row
	var brow := []
	for c in [tw._round_go, tw._round_start, tw._round_cancel]:
		if c.visible:
			brow.append(c.get_global_rect().get_center().y)
	r["button_row_centres"] = brow
	await _shot("twin_round", false)
	main.field_mode.enter()
	await _wait(2.0)
	r["walk_where"] = tw._round_where.text
	r["path_dashes"] = tw._path.get_child_count() if tw._path != null and is_instance_valid(tw._path) else 0
	await _shot("twin_round_walk", false)
	log["round"] = r


## The assistant self-test ("ask:<tag>"): the ask button shows when DWSIM has the assistant; with
## the item of that tag selected, Shift+Enter asks about it, and with nothing selected the button
## asks about the plant. The button's text, its place under the mode button and the toast after
## each question go to selftest_ask.json; DWSIM's side checks the questions it got.
func _run_ask(tag: String) -> void:
	OS.low_processor_usage_mode = false
	var id := ""
	for i in 600:
		for k in main.entries.keys():
			if str(main.entries[k]["data"].get("tag", "")) == tag:
				id = k
		if id != "":
			break
		await _wait(0.1)
	var log := {"tag": tag, "found": id != ""}
	if id == "":
		_save_json("selftest_ask.json", log)
		get_tree().quit()
		return
	await _wait(1.0)
	var b: Button = main.ask_button
	log["available"] = main.assistant_available
	log["visible"] = b.visible
	log["text_plant"] = b.tooltip_text
	main._set_selection([id], true)
	await _wait(0.3)
	log["text_item"] = b.tooltip_text
	var mode: Button = main.mode_button
	log["mode_rect"] = [mode.global_position.x, mode.global_position.y, mode.size.x, mode.size.y]
	log["ask_rect"] = [b.global_position.x, b.global_position.y, b.size.x, b.size.y]
	for pressed in [true, false]:
		var e := InputEventKey.new()
		e.keycode = KEY_ENTER
		e.physical_keycode = KEY_ENTER
		e.shift_pressed = true
		e.pressed = pressed
		Input.parse_input_event(e)
	await _wait(1.5)
	log["toast_item"] = main.toast.text if main.toast.visible else ""
	get_viewport().get_texture().get_image().save_png(out_dir.path_join("selftest_ask_item.png"))
	main.toast.visible = false
	main._set_selection([], true)
	await _wait(0.3)
	await _click(b.get_global_rect().get_center())
	await _wait(1.5)
	log["toast_plant"] = main.toast.text if main.toast.visible else ""
	get_viewport().get_texture().get_image().save_png(out_dir.path_join("selftest_ask_plant.png"))
	_save_json("selftest_ask.json", log)
	get_tree().quit()


## The chat self-test ("chat:<tag>"), run from DWSIM with a stand-in for the assistant's server:
## Shift+Enter with the item of that tag selected opens the chat panel, which gets the address from
## DWSIM, connects and asks about the item; a second question gets a file-write confirmation, which
## the test saves with the panel's button. The panel's text, the centres of its rows at the scales
## 1 and 2, and F12 go to selftest_chat.json, with pictures of the panel.
func _run_chat(tag: String) -> void:
	OS.low_processor_usage_mode = false
	var id := ""
	for i in 600:
		for k in main.entries.keys():
			if str(main.entries[k]["data"].get("tag", "")) == tag:
				id = k
		if id != "":
			break
		await _wait(0.1)
	var log := {"tag": tag, "found": id != ""}
	if id == "":
		_save_json("selftest_chat.json", log)
		get_tree().quit()
		return
	await _wait(1.0)
	var ac = main.assistant_chat
	log["available"] = ac.available
	main._set_selection([id], true)
	await _wait(0.3)
	log["button"] = main.ask_button.text
	for pressed in [true, false]:
		var e := InputEventKey.new()
		e.keycode = KEY_ENTER
		e.physical_keycode = KEY_ENTER
		e.shift_pressed = true
		e.pressed = pressed
		Input.parse_input_event(e)
	for i in 200:
		await _wait(0.1)
		if ac.state == "ready" and ac.sent.size() == 1:
			break
	await _wait(0.5)
	log["open"] = ac.is_open()
	log["state_1"] = ac.state
	log["sent_1"] = ac.sent[0]["message"] if ac.sent.size() > 0 else ""
	log["transcript_1"] = ac.transcript()
	log["centres_1"] = _chat_centres(ac)
	await _shot("chat_1", false)
	# a second question, typed in the box: the assistant asks before it saves a file
	ac._edit.text = "Save a report of V-100"
	ac._edit.text_submitted.emit(ac._edit.text)
	for i in 100:
		await _wait(0.1)
		if ac._confirm_row.visible:
			break
	await _wait(0.3)
	log["confirm_shown"] = ac._confirm_row.visible
	log["confirm_text"] = ac._confirm_label.text
	log["centres_confirm"] = _chat_centres(ac, true)
	await _shot("chat_confirm", false)
	var yes: Button = ac.panel.find_child("confirm_yes", true, false)
	await _click(yes.get_global_rect().get_center())
	for i in 100:
		await _wait(0.1)
		if ac.state == "ready":
			break
	await _wait(0.5)
	log["state_2"] = ac.state
	log["transcript_2"] = ac.transcript()
	# the rows at the scale 2
	get_window().content_scale_factor = 2.0
	await _wait(0.8)
	log["centres_2x"] = _chat_centres(ac)
	var img := get_viewport().get_texture().get_image()
	img.save_png(out_dir.path_join("selftest_chat_2x.png"))
	get_window().content_scale_factor = 1.0
	await _wait(0.3)
	_key(KEY_F12)
	await _wait(0.3)
	log["open_after_f12"] = ac.is_open()
	_save_json("selftest_chat.json", log)
	get_tree().quit()


## The vertical centres of the controls of the chat panel's header, input and confirmation rows.
func _chat_centres(ac, confirm := false) -> Dictionary:
	var out := {}
	var rows := {"header": ac.panel.get_child(0).get_child(0), "input": ac._edit.get_parent()}
	if confirm:
		rows["confirm"] = ac._confirm_row
	for k in rows:
		var ys := []
		for c in rows[k].get_children():
			if c is Control and (c as Control).visible:
				var r := (c as Control).get_global_rect()
				ys.append([snappedf(r.get_center().y, 0.01), snappedf(r.position.y, 0.01), snappedf(r.size.y, 0.01)])
		out[k] = ys
	return out


## The live chat self-test ("chatlive:<tag>"), run from DWSIM with the real assistant: Shift+Enter
## asks about the item of that tag in the chat panel, and then the questions in
## DWSIM_VIEWER3D_SELFTEST_ASK (separated by "||") follow, each one after the answer before it. The
## panel's text goes to selftest_chatlive.json, with a picture after each answer.
func _run_chat_live(tag: String) -> void:
	OS.low_processor_usage_mode = false
	var id := ""
	for i in 600:
		for k in main.entries.keys():
			if str(main.entries[k]["data"].get("tag", "")) == tag:
				id = k
		if id != "":
			break
		await _wait(0.1)
	var log := {"tag": tag, "found": id != ""}
	var ac = main.assistant_chat
	log["available"] = ac.available
	if id == "" or not ac.available:
		_save_json("selftest_chatlive.json", log)
		get_tree().quit()
		return
	await _wait(1.0)
	main._set_selection([id], true)
	await _wait(0.3)
	for pressed in [true, false]:
		var e := InputEventKey.new()
		e.keycode = KEY_ENTER
		e.physical_keycode = KEY_ENTER
		e.shift_pressed = true
		e.pressed = pressed
		Input.parse_input_event(e)
	var turns := [await _chat_turn(ac, 1)]
	await _shot("chatlive_1", false)
	var n := 1
	for q in OS.get_environment("DWSIM_VIEWER3D_SELFTEST_ASK").split("||", false):
		n += 1
		ac.submit(q.strip_edges())
		turns.append(await _chat_turn(ac, n))
		await _shot("chatlive_%d" % n, false)
	log["turns"] = turns
	log["sent"] = ac.sent
	log["transcript"] = ac.transcript()
	_save_json("selftest_chatlive.json", log)
	get_tree().quit()


## Waits for the answer to the n-th question of the chat panel (up to 5 minutes); its time and the state.
func _chat_turn(ac, n: int) -> Dictionary:
	var t0 := Time.get_ticks_msec()
	for i in 3000:
		await _wait(0.1)
		if ac.sent.size() >= n and (ac.state == "ready" or ac.state == "off"):
			break
	return {"question": n, "seconds": (Time.get_ticks_msec() - t0) / 1000.0, "state": ac.state}


## The editor self-test ("edit:<tag>"): selects the item with that tag and asks DWSIM for its
## editor with a double click, as the user would.
func _run_edit(tag: String) -> void:
	OS.low_processor_usage_mode = false
	var id := ""
	for i in 600:
		for k in main.entries.keys():
			if str(main.entries[k]["data"].get("tag", "")) == tag:
				id = k
		if id != "":
			break
		await _wait(0.1)
	if id == "":
		push_error("selftest: no item tagged " + tag)
		return
	await _wait(1.0)
	_key(KEY_F1)
	await _wait(0.3)
	var node: Node3D = main.entries[id]["node"]
	var at: Vector2 = main.rig.camera.unproject_position(main._node_bounds(node).get_center())
	_mouse_move(at, 0)
	_mouse_button(at, true)
	_mouse_button(at, false)
	var e := InputEventMouseButton.new()
	e.button_index = MOUSE_BUTTON_LEFT
	e.pressed = true
	e.double_click = true
	e.position = at
	e.global_position = at
	Input.parse_input_event(e)
	await _wait(3.0)
	await _shot("edit_" + tag, false)


## The mode self-test ("mode:<tag>"), which also runs on a saved scene without DWSIM: the window
## opens in simulation mode, so a drag on the item moves the view, and T and Delete leave the item
## as it is. After F3 the same drag moves the item and P opens the palette (the Equipment menu); F3
## again locks the layout and closes it. What happened goes to selftest_mode.json, and the window quits.
func _run_mode(tag: String) -> void:
	OS.low_processor_usage_mode = false
	var id := ""
	for i in 600:
		for k in main.entries.keys():
			if main.entries[k]["kind"] == "item" and str(main.entries[k]["data"].get("tag", "")) == tag:
				id = k
		if id != "":
			break
		await _wait(0.1)
	var log := {"tag": tag, "found": id != ""}
	if id == "":
		_save_json("selftest_mode.json", log)
		get_tree().quit(3)
		return
	await _wait(1.0)
	var node: Node3D = main.entries[id]["node"]
	log["starts_in_simulation"] = not main.edit_mode
	log["palette_hidden"] = not main.dock.is_open("equipment")
	log["mode_button"] = main.mode_button.text
	_key(KEY_F1)
	await _wait(0.3)
	# select the item, then drag it 6 m along X: the view moves, the item does not
	var at: Vector2 = main.rig.camera.unproject_position(main._node_bounds(node).get_center())
	log["picked"] = main._pick(at) == id
	await _click(at)
	log["selected"] = main.selected.has(id)
	log["place_panel_hidden"] = not main.edit_panel.visible
	var p0 := node.position
	var t0: Vector3 = main.rig.target
	await _drag(at, main.rig.camera.unproject_position(main._node_bounds(node).get_center() + Vector3(6.0, 0, 0)))
	await _wait(0.5)
	log["sim_drag_item_moved_m"] = snappedf(node.position.distance_to(p0), 0.01)
	log["sim_drag_view_moved_m"] = snappedf((main.rig.target as Vector3).distance_to(t0), 0.01)
	var r0 := node.rotation
	_key(KEY_T)
	_key(KEY_DELETE)
	_key(KEY_PAGEUP)
	await _wait(0.5)
	log["sim_keys_item_changed"] = node.rotation.distance_to(r0) > 1e-4 or node.position.distance_to(p0) > 1e-4
	log["sim_keys_item_still_there"] = main.entries.has(id)
	log["sim_toast"] = main.toast.text if main.toast.visible else ""
	await _shot("mode_simulation", false)
	# edit mode: the same drag moves the item
	_key(KEY_F3)
	await _wait(0.5)
	log["edit_mode_on"] = main.edit_mode
	_key(KEY_P)
	await _wait(0.3)
	log["edit_palette_shown"] = main.dock.is_open("equipment")
	_key(KEY_P)
	await _wait(0.3)
	log["edit_place_panel_shown"] = main.edit_panel.visible
	log["edit_mode_button"] = main.mode_button.text
	p0 = node.position
	at = main.rig.camera.unproject_position(main._node_bounds(node).get_center())
	await _drag(at, main.rig.camera.unproject_position(main._node_bounds(node).get_center() + Vector3(6.0, 0, 0)))
	await _wait(0.5)
	log["edit_drag_item_moved_m"] = snappedf(node.position.distance_to(p0), 0.01)
	await _shot("mode_edit", false)
	_key(KEY_F3)
	await _wait(0.5)
	log["back_in_simulation"] = not main.edit_mode
	log["back_palette_hidden"] = not main.dock.is_open("equipment")
	log["back_place_panel_hidden"] = not main.edit_panel.visible
	_save_json("selftest_mode.json", log)
	get_tree().quit()


## The size self-test ("size:<tag>", offline on a saved scene whose item has a "size"): in edit
## mode, selects the item, reads the size rows of the Place panel, makes the first row 20 % larger
## and presses "Size from flowsheet", and writes the rows and the commands the window sent to
## selftest_size.json.
func _run_size(tag: String) -> void:
	OS.low_processor_usage_mode = false
	var id := ""
	for i in 600:
		for k in main.entries.keys():
			if main.entries[k]["kind"] == "item" and str(main.entries[k]["data"].get("tag", "")) == tag:
				id = k
		if id != "":
			break
		await _wait(0.1)
	var log := {"tag": tag, "found": id != ""}
	if id == "":
		_save_json("selftest_size.json", log)
		get_tree().quit(3)
		return
	await _wait(1.0)
	main.set_edit_mode(true)
	main._set_selection([id], true)
	await _wait(0.5)
	var ed: LayoutEditor = main.editor
	log["size_rows_shown"] = ed._size_box.visible
	log["note"] = ed._size_note.text
	var rows := []
	for i in 3:
		if (ed._size_labels[i] as Label).visible:
			rows.append([(ed._size_labels[i] as Label).text, (ed._size_spins[i] as SpinBox).value])
	log["rows"] = rows
	var first := ed._size_spins[0] as SpinBox
	first.value = snappedf(first.value * 1.2, 0.01)
	await _wait(0.3)
	log["sent_on_change"] = main.link.last_sent
	await _shot("size_panel", false)
	ed.size_from_flowsheet()
	log["sent_from_flowsheet"] = main.link.last_sent
	_save_json("selftest_size.json", log)
	get_tree().quit()


## The menus self-test ("menus", run from DWSIM so that the palette and the site catalog are there):
## in edit mode, at 100 % and at 150 %, opens every group of the Equipment menu and every category of
## the Site menu and checks that the panel of tiles stands beside its row, inside the window, clear of
## the menu and of the bars, with its tiles and without a cut column. At 100 % it also searches the
## palette and places the only match with Enter, picks a tile of each menu (the menu closes, the tool
## is in hand and the strip at the bottom says what to do), opens and closes the menus with P and U,
## and locks the layout with a menu open. The checks go to selftest_menus.json, with pictures.
func _run_menus() -> void:
	OS.low_processor_usage_mode = false
	for i in 600:
		if not main.entries.is_empty():
			break
		await _wait(0.1)
	await _wait(2.0)
	_key(KEY_ESCAPE)
	await _wait(0.2)
	main.set_edit_mode(true)
	var d = main.dock
	var tools: BuildTools = main.tools
	var sb: SiteBuilder = main.site_builder
	var win := get_window()
	var checks := {}
	var log := {"groups": tools.groups().map(func(g): return g[0]), "categories": sb.categories()}
	checks["the palette came from DWSIM"] = tools.has_catalog()
	checks["the site catalog came from DWSIM"] = sb.categories().size() > 2
	for case in [[1400, 900, 1.0], [1400, 900, 1.5]]:
		win.size = Vector2i(case[0], case[1])
		win.content_scale_factor = case[2]
		await _wait(0.8)
		var f: float = case[2]
		var tag := "%d" % int(round(f * 100.0))
		var size: Vector2 = main._viewport_size()
		for id in ["equipment", "site"]:
			d.open(id)
			d.refresh()
			await _wait(0.3)
			var names := []
			for rb in d._rows:
				if ((rb as Button).get_meta("row") as Dictionary).has("sub"):
					names.append((rb as Button).text)
			log["%s_rows_%s" % [id, tag]] = names
			var first := true
			for n in names:
				d.open_row(id, n)
				await _wait(0.4 if id == "equipment" else 1.2)
				var p := d.sub as TilePanel
				var row: Control = d._sub_from
				if p == null or row == null:
					checks["%s: %s > %s opens its tiles" % [tag, id, n]] = false
					continue
				var pr := p.get_global_rect()
				var mr: Rect2 = d.flyout.get_global_rect()
				var rr := row.get_global_rect()
				var inside := Rect2(Vector2.ZERO, size).grow(0.5).encloses(pr)
				var clear := not pr.intersects(d.left_bar.get_global_rect().grow(-1.0)) \
					and not pr.intersects(d.bottom_bar.get_global_rect().grow(-1.0)) and not pr.intersects(mr.grow(-1.0))
				var beside := pr.position.y <= rr.position.y + 0.5 and pr.end.y >= rr.end.y - 0.5 and pr.position.x >= mr.end.x - 0.5
				var tiles := p.grid.get_child_count()
				var cut := p.grid.get_global_rect().end.x > p.scroll.get_global_rect().end.x + 0.5
				checks["%s: %s > %s stands beside its row, inside, clear of the menu and the bars" % [tag, id, n]] = inside and clear and beside
				checks["%s: %s > %s shows its tiles without a cut column" % [tag, id, n]] = tiles > 0 and not cut
				log["%s_%s_%s" % [id, n, tag]] = {"rect": [pr.position.x, pr.position.y, pr.size.x, pr.size.y],
					"row": [rr.position.y, rr.end.y], "tiles": tiles, "columns": p.grid.columns, "scale": p.scale.x}
				if n == "Terrain":
					# the names of a row of tiles stand on one line, whatever the size of their icons
					var rows := {}
					for t in p.grid.get_children():
						var box := (t as Control).get_child(0) as Control
						if box == null or box.get_child_count() < 2:
							continue
						var lab := box.get_child(1) as Control
						var ty := roundf((t as Control).get_global_rect().position.y)
						if not rows.has(ty):
							rows[ty] = []
						rows[ty].append(lab.get_global_rect().get_center().y * f)
					var spread := 0.0
					for ty in rows.keys():
						spread = maxf(spread, (rows[ty] as Array).max() - (rows[ty] as Array).min())
					log["terrain_name_spread_" + tag] = spread
					checks["%s: the names of each row of Terrain tiles share a middle" % tag] = not rows.is_empty() and spread <= 1.0
				if first or n == names[-1]:
					await _grab("menus_%s_%s_%s" % [id, n.to_lower().replace(" ", "_"), tag])
				first = false
			d.close()
			await _wait(0.2)
		if f != 1.0:
			continue
		# the search: the tiles of every group that match, Enter places the only one
		d.open("equipment")
		await _wait(0.3)
		var s: LineEdit = d._search
		checks["the Equipment menu has its search box"] = s != null
		if s != null:
			for words in ["comp", "column", "heat exch"]:
				s.text = words
				s.text_changed.emit(words)
				await _wait(0.2)
				log["search_" + words.replace(" ", "_")] = tools.items_panel.grid.get_children().map(func(b): return (b as Control).get_meta("label", ""))
				if words == "comp":
					await _grab("menus_search")
			# a search that leaves one tile (the descriptions of the extensions hold many words)
			var one := ""
			for e in tools._entries.filter(func(x): return x["type"] != "External" and not str(x["type"]).begins_with("site:")):
				var words := str(e["name"]).to_lower()
				s.text = words
				s.text_changed.emit(words)
				await _wait(0.1)
				if tools.items_panel.grid.get_child_count() == 1:
					one = words
					break
			log["search_one"] = [one, tools.items_panel.grid.get_children().map(func(b): return (b as Control).name)]
			var expect := str(tools.items_panel.grid.get_child(0).name).trim_prefix("add_") if one != "" else "?"
			s.text_submitted.emit(one)
			await _wait(0.2)
			checks["Enter places the only match of the search"] = one != "" and tools.tool == BuildTools.Tool.PLACE and tools.place_type == expect and not d.is_open()
			tools.set_tool(BuildTools.Tool.SELECT)
		# a tile of the palette: the menu closes, the place tool is in hand and the strip says so
		d.open_row("equipment", "Exchangers")
		await _wait(0.4)
		var cooler := tools.items_panel.grid.get_node_or_null("add_Cooler") as Button
		if cooler != null:
			await _click(cooler.get_global_rect().get_center() * f)
			await _wait(0.3)
		checks["a tile of the palette closes the menu and takes the place tool"] = cooler != null and tools.tool == BuildTools.Tool.PLACE \
			and tools.place_type == "Cooler" and not d.is_open() and tools.hint_panel.visible
		await _grab("menus_place_hint")
		_key(KEY_ESCAPE)
		await _wait(0.3)
		checks["Esc puts the place tool down and the strip goes"] = tools.tool == BuildTools.Tool.SELECT and not tools.hint_panel.visible
		# a tile of the site
		d.open_row("site", "Nature")
		await _wait(2.0)
		var tree := sb._grid.get_node_or_null("site_tree") as Button
		if tree != null:
			await _click(tree.get_global_rect().get_center() * f)
			await _wait(0.3)
		checks["a tile of the site closes the menu and the strip says what to do"] = tree != null and sb.kind == "tree" \
			and not d.is_open() and sb.bar.visible and sb._hint.text != ""
		_mouse_move(size * Vector2(0.6, 0.75) * f, 0)
		await _wait(0.4)
		await _grab("menus_site_hint")
		_key(KEY_ESCAPE)
		await _wait(0.3)
		checks["Esc puts the site tool down and the strip goes"] = sb.kind == "" and not sb.bar.visible
		# the keys of the two menus
		_key(KEY_P)
		await _wait(0.3)
		checks["P opens the Equipment menu"] = d.is_open("equipment")
		_key(KEY_P)
		await _wait(0.3)
		checks["P again closes it"] = not d.is_open()
		_key(KEY_U)
		await _wait(0.3)
		checks["U opens the Site menu"] = d.is_open("site")
		_key(KEY_U)
		await _wait(0.3)
		checks["U again closes it"] = not d.is_open()
		# locking the layout closes the palette and its tiles
		d.open_row("equipment", "Columns")
		await _wait(0.3)
		main.set_edit_mode(false)
		await _wait(0.3)
		checks["locking the layout closes the palette and its tiles"] = not d.is_open() and not tools.items_panel.visible
		main.set_edit_mode(true)
	win.content_scale_factor = 1.0
	var failed := []
	for k in checks.keys():
		if not checks[k]:
			failed.append(k)
	_save_json("selftest_menus.json", {"checks": checks, "failed": failed, "log": log})
	get_tree().quit()


## The self-test of the labels ("--selftest-item=labels"): with all the labels and the values on, at
## 100 % and 150 %, the labels that show don't cover each other nor a panel, the counter at the
## bottom tells how many faded out and its menu lists them, a row of that menu shows its label, a
## zoom brings labels back, and while the operator walks the plant the labels hide behind the walls.
## With a twin, each halo carries its icon. It writes selftest_labels.json.
func _run_labels() -> void:
	OS.low_processor_usage_mode = false
	for i in 600:
		if not main.entries.is_empty():
			break
		await _wait(0.1)
	await _wait(2.0)
	_key(KEY_ESCAPE)
	await _wait(0.2)
	var d = main.dock
	var win := get_window()
	var checks := {}
	var log := {}
	if main.surroundings != null and not main.surroundings.all_labels:
		_key(KEY_L)
	if main.values_root != null and not main.values_root.visible and main.link != null and not main.link.is_view():
		_key(KEY_V)
	await _wait(0.6)
	for case in [[1400, 900, 1.0], [1400, 900, 1.5]]:
		win.size = Vector2i(case[0], case[1])
		win.content_scale_factor = case[2]
		await _wait(1.0)
		var tag := "%d" % int(round(float(case[2]) * 100.0))
		var size: Vector2 = main._viewport_size()
		# the twin's values change as they come: measure right after a look of the declutter
		main._declutter_clock = 0.0
		await get_tree().process_frame
		await get_tree().process_frame
		var labels := _audit_labels(size)
		var pairs := []
		for i in labels.size():
			for j in range(i + 1, labels.size()):
				if (labels[i]["rect"] as Rect2).intersection(labels[j]["rect"]).get_area() > 4.0:
					pairs.append([labels[i]["text"], labels[j]["text"], str(labels[i]["rect"]), str(labels[j]["rect"])])
		var under := []
		var hud: Array[Rect2] = main.hud_rects()
		for l in labels:
			for h in hud:
				if (l["rect"] as Rect2).grow(-1.0).intersects(h):
					under.append(l["text"])
					break
		var n: int = main.hidden_labels.size()
		var b: Button = d.buttons["hidden"]
		log["case_" + tag] = {"shown": labels.size(), "hidden": n, "pairs": pairs.slice(0, 20), "under": under.slice(0, 20)}
		checks["%s: the labels that show don't cover each other" % tag] = pairs.is_empty()
		checks["%s: the labels that show keep out from under the panels" % tag] = under.is_empty()
		checks["%s: the counter shows only when a label faded out" % tag] = b.visible == (n > 0)
		if n > 0:
			d.refresh()
			var badge := (b.get_node("badge") as Label).text
			var now: int = main.hidden_labels.size()
			checks["%s: the counter tells how many" % tag] = badge == (str(now) if now < 100 else "99+")
			d.open("hidden")
			d.refresh()
			await _wait(0.3)
			checks["%s: its menu lists them" % tag] = d._rows.size() == mini(n, 20) + (1 if n > 20 else 0)
			var fr: Rect2 = d.flyout.get_global_rect()
			var br: Rect2 = b.get_global_rect()
			log["menu_" + tag] = [fr.position.x, fr.position.y, fr.size.x, fr.size.y]
			checks["%s: the menu stands above the counter, inside the window" % tag] = d.flyout.visible and fr.end.y <= br.position.y and Rect2(Vector2.ZERO, size).grow(0.5).encloses(fr)
			d.close()
		_shot("labels_" + tag, false)
	win.content_scale_factor = 1.0
	await _wait(0.6)
	# a row of the menu shows its label
	var first := {}
	for h in main.hidden_labels:
		if str(h["id"]) != "":
			first = h
			break
	if not first.is_empty():
		d.open("hidden")
		d.refresh()
		await _wait(0.3)
		for rb in d._rows:
			if (rb as Button).text == str(first["text"]).left(36):
				(rb as Button).pressed.emit()
				break
		await _wait(0.8)
		var id := str(first["id"])
		var lab = main.entries[id].get("label") if main.entries.has(id) else null
		checks["a row of the menu selects its object"] = main.selected.has(id)
		log["row_shown"] = [id, lab != null and lab.visible and lab.transparency < 0.5]
		checks["a row of the menu shows its label"] = lab == null or (lab.visible and lab.transparency < 0.5)
		main._set_selection([], false)
		await _wait(0.4)
	# a zoom in brings labels back
	var before: int = main.hidden_labels.size()
	if before > 0:
		main._fit_all()
		await _wait(0.4)
		before = main.hidden_labels.size()
		main.rig.zoom_at(0.4, main._viewport_size() / 2.0, main._viewport_size())
		await _wait(0.8)
		log["zoom"] = [before, main.hidden_labels.size()]
		checks["a zoom in shows more labels"] = main.hidden_labels.size() < before
	# with a twin, each halo carries the icon of its colour
	if main.live != null:
		var halos := 0
		var icons := 0
		for id in main.live._twin_labels.keys():
			var halo = main.live._twin_labels[id].get("halo")
			if halo != null and is_instance_valid(halo):
				halos += 1
				if halo.get_node_or_null("halo_icon") != null:
					icons += 1
		log["halos"] = [halos, icons]
		checks["each halo of the twin carries its icon"] = icons == halos
	# the operator walking the plant sees the labels only where nothing stands between
	if main.field_mode != null and main.link != null and not main.link.is_view():
		_key(KEY_F2)
		await _wait(2.0)
		var through := 0
		var count := 0
		for l in get_tree().get_nodes_in_group(main.SCREEN_LABELS):
			count += 1
			if l.no_depth_test:
				through += 1
		log["field"] = [count, through, main.field_mode.active]
		checks["walking, the labels hide behind the walls"] = main.field_mode.active and count > 0 and through == 0
		_shot("labels_field", false)
		_key(KEY_F2)
		await _wait(1.0)
		var back := 0
		for l in get_tree().get_nodes_in_group(main.SCREEN_LABELS):
			if not l.no_depth_test:
				back += 1
		checks["back in the plan view, the labels show over the plant again"] = back == 0
	var failed := []
	for k in checks.keys():
		if not checks[k]:
			failed.append(k)
	_save_json("selftest_labels.json", {"checks": checks, "failed": failed, "log": log})
	get_tree().quit()


## The self-test of the command search ("--selftest-item=search"): Ctrl+K opens it; at 100 % and
## 150 % it stands inside the window, clear of the bars, with each row's text and menu on one line;
## a search finds a command (and Enter runs it), a tag of the plant (and selects it), a category of
## the Equipment menu (and opens it), an object of the palette (in hand); the arrows move the lit
## row; a command that edits says the layout is locked; Esc, a click outside and Ctrl+K close it.
## It writes selftest_search.json.
func _run_search() -> void:
	OS.low_processor_usage_mode = false
	for i in 600:
		if not main.entries.is_empty():
			break
		await _wait(0.1)
	await _wait(2.0)
	_key(KEY_ESCAPE)
	await _wait(0.2)
	main.set_edit_mode(false)
	var cs: CommandSearch = main.command_search
	var d = main.dock
	var win := get_window()
	var checks := {}
	var log := {}
	_key(KEY_K, true)
	await _wait(0.3)
	checks["Ctrl+K opens the search with the focus in its box"] = cs.is_open() and cs.field.has_focus()
	checks["an empty search lists the menus"] = cs.results.size() >= 3 and cs.results.all(func(e): return str(e["where"]).ends_with("menu"))
	_key(KEY_K, true)
	await _wait(0.3)
	checks["Ctrl+K again closes it"] = not cs.is_open()
	for case in [[1400, 900, 1.0], [1400, 900, 1.5], [900, 600, 1.25]]:
		win.size = Vector2i(case[0], case[1])
		win.content_scale_factor = case[2]
		await _wait(0.6)
		var tag := "%dx%d_%d" % [case[0], case[1], int(round(float(case[2]) * 100.0))]
		cs.open()
		_type(cs, "e")
		await _wait(0.4)
		var size: Vector2 = main._viewport_size()
		var r := cs.get_global_rect()
		var inside := Rect2(Vector2.ZERO, size).grow(0.5).encloses(r)
		var clear := not r.intersects(d.left_bar.get_global_rect().grow(-1.0)) and not r.intersects(d.bottom_bar.get_global_rect().grow(-1.0))
		checks["%s: the search stands inside the window, clear of the bars" % tag] = inside and clear
		var spread := 0.0
		for b in cs.list.get_children():
			var side := (b as Control).get_child(0) as Control
			spread = maxf(spread, absf((b as Control).get_global_rect().get_center().y - side.get_global_rect().get_center().y) * float(case[2]))
		checks["%s: the text and the menu of each row share a middle" % tag] = spread <= 1.0
		log[tag] = {"rect": [r.position.x, r.position.y, r.size.x, r.size.y], "rows": cs.list.get_child_count(), "spread": spread}
		cs.close()
	win.size = Vector2i(1400, 900)
	win.content_scale_factor = 1.0
	await _wait(0.6)
	# a command, and Enter runs it
	var values_before: bool = main.values_root.visible
	cs.open()
	_type(cs, "values")
	await _wait(0.2)
	log["values"] = cs.results.map(func(e): return e["text"])
	checks["'values' finds Values on the plant first"] = not cs.results.is_empty() and cs.results[0]["text"] == "Values on the plant"
	cs.field.text_submitted.emit(cs.field.text)
	await _wait(0.4)
	checks["Enter runs it and closes the search"] = main.values_root.visible != values_before and not cs.is_open()
	main.values_root.visible = values_before
	# the arrows move the lit row
	cs.open()
	_type(cs, "view")
	await _wait(0.2)
	var down := InputEventKey.new()
	down.keycode = KEY_DOWN
	down.pressed = true
	cs._field_key(down)
	checks["the down arrow lights the next row"] = cs.current == 1 or cs.results.size() < 2
	cs.close()
	# a tag of the plant
	var tag_id := ""
	var tag_name := ""
	for id in main.entries.keys():
		var t := str(main.entries[id]["data"].get("tag", ""))
		if t != "" and main.entries[id]["kind"] != "line" and not main.entries[id]["data"].has("site"):
			tag_id = id
			tag_name = t
			break
	if tag_id != "":
		cs.open()
		_type(cs, tag_name)
		await _wait(0.2)
		log["tag"] = [tag_name, cs.results.map(func(e): return e["text"]).slice(0, 5)]
		checks["a tag finds its object first"] = not cs.results.is_empty() and cs.results[0]["text"] == tag_name
		cs.run(0)
		await _wait(0.6)
		checks["running it selects the object"] = main.selected.has(tag_id)
		_key(KEY_ESCAPE)
		await _wait(0.3)
	# a command that edits, while the layout is locked
	cs.open()
	_type(cs, "turn the selection")
	await _wait(0.2)
	var at := -1
	for k in cs.results.size():
		if cs.results[k]["text"] == "Turn the selection":
			at = k
	checks["a command that edits is marked as such"] = at >= 0 and (cs.list.get_child(at).get_child(0) as Label).text.contains(tr("(edit mode)"))
	cs.run(at)
	await _wait(0.3)
	checks["while the layout is locked it only says so"] = main.toast.visible and str(main.toast.text).contains("locked")
	# a category of the Equipment menu, and an object of the palette, in edit mode
	main.set_edit_mode(true)
	await _wait(0.3)
	if main.tools.has_catalog():
		cs.open()
		_type(cs, "exchangers")
		await _wait(0.2)
		at = -1
		for k in cs.results.size():
			if cs.results[k]["text"] == "Exchangers":
				at = k
				break
		log["exchangers"] = cs.results.map(func(e): return [e["text"], e["where"]]).slice(0, 6)
		checks["'exchangers' finds the category of the Equipment menu"] = at >= 0
		cs.run(at)
		await _wait(0.6)
		checks["running it opens the category beside the Equipment menu"] = d.is_open("equipment") and d.sub != null and d.sub.visible
		await _shot_redrawn("search_category")
		d.close()
		cs.open()
		_type(cs, "cooler")
		await _wait(0.2)
		log["cooler"] = cs.results.map(func(e): return e["text"]).slice(0, 5)
		at = -1
		for k in cs.results.size():
			if cs.results[k]["text"] == tr("Place %s") % "Cooler":
				at = k
				break
		checks["'cooler' finds the Cooler of the palette"] = at >= 0
		cs.run(at)
		await _wait(0.4)
		checks["running it puts the Cooler in hand"] = main.tools.place_type == "Cooler"
		_key(KEY_ESCAPE)
		await _wait(0.3)
	main.set_edit_mode(false)
	# the picture of a search, and the ways to close it
	cs.open()
	_type(cs, "pump")
	await _wait(0.3)
	await _shot_redrawn("search_pump")
	_key(KEY_ESCAPE)
	await _wait(0.2)
	checks["Esc clears the search first"] = cs.is_open() and cs.field.text == ""
	cs.field.gui_input.emit(_esc())
	await _wait(0.2)
	checks["Esc again closes it"] = not cs.is_open()
	d._on_bar_button(d.buttons["search"])
	await _wait(0.2)
	checks["the magnifier of the bottom row opens it"] = cs.is_open()
	_click(Vector2(main._viewport_size().x * 0.5, main._viewport_size().y * 0.75))
	await _wait(0.3)
	checks["a click outside closes it"] = not cs.is_open()
	var failed := []
	for k in checks.keys():
		if not checks[k]:
			failed.append(k)
	_save_json("selftest_search.json", {"checks": checks, "failed": failed, "log": log})
	get_tree().quit()


func _type(cs: CommandSearch, text: String) -> void:
	cs.field.text = text
	cs.field.text_changed.emit(text)


func _esc() -> InputEventKey:
	var e := InputEventKey.new()
	e.keycode = KEY_ESCAPE
	e.pressed = true
	return e


## A picture of the window as it is: a window on a hidden desktop draws again only when its size
## changes, so the size steps aside and back first.
func _shot_redrawn(name: String) -> void:
	var win := get_window()
	var keep := win.size
	for i in 2:
		win.size = keep + Vector2i(1, 0)
		await _wait(0.2)
		win.size = keep
		await _wait(0.3)
	await _shot(name, false)


## The pictures of the user guide and of the tutorials ("--selftest-item=docs:<set>"), in the language
## of the run (--lang): "plant" on a flowsheet from DWSIM (the window in edit mode with a compressor
## selected, the Equipment and Site menus, the user's objects, the search, the hidden labels and the
## help of the keys), "twin" on the offline twin (the work order framed on its exchanger) and "field"
## on a scene with field information (the walk out of the control room, then the field test). It
## writes selftest_docs_<name>.png and selftest_docs.json.
func _run_docs(which: String) -> void:
	OS.low_processor_usage_mode = false
	for i in 600:
		if not main.entries.is_empty():
			break
		await _wait(0.1)
	await _wait(2.0)
	_key(KEY_ESCAPE)
	await _wait(0.3)
	var info := {"set": which, "locale": TranslationServer.get_locale()}
	if which == "plant":
		await _docs_plant(info)
	elif which == "twin":
		await _twin_maint(main.twin3d, info)
		main.twin3d.maint_panel.visible = false
		var e101: Dictionary = main.entries.get("RESF-e5544736-1b23-4aec-b545-d025a928f9eb", {})
		if not e101.is_empty():
			main._set_selection([], false)
			main.rig.target = (e101["node"] as Node3D).global_position + Vector3(0, 1.0, 0)
			main.rig.view_size = 22.0
		await _wait(1.5)
		await _shot("docs_twin_maint", false)
	elif which == "field":
		_key(KEY_F2)
		await _wait(1.5)
		# out of the door with the kit on, a few steps on the plant
		main.field_mode.ppe.go()
		_key_hold(KEY_W, true)
		await _wait(1.5)
		_key_hold(KEY_W, false)
		await _wait(1.0)
		await _grab("docs_field_walk")
		main.field_mode.leave()
		await _wait(1.0)
		_save_json("selftest_docs.json", info)
		await _run_field()
		return
	_save_json("selftest_docs.json", info)
	get_tree().quit()


func _docs_plant(info: Dictionary) -> void:
	var d = main.dock
	# the window in edit mode, with the compressor selected: its properties and the Place panel
	main.set_edit_mode(true)
	var comp := ""
	for id in main.entries.keys():
		var e: Dictionary = main.entries[id]
		if e["kind"] == "item" and str(e["data"].get("type", "")).contains("Compressor"):
			comp = id
			break
	info["compressor"] = comp
	if comp != "":
		main._set_selection([comp], false)
	await _wait(1.0)
	await _shot_redrawn("docs_window")
	main._set_selection([], false)
	# the Equipment menu on its exchangers
	d.open_row("equipment", "Exchangers")
	d.refresh()
	await _wait(0.8)
	await _shot_redrawn("docs_equipment")
	d.close()
	await _wait(0.3)
	# the Site menu on its buildings (the pictures of the tiles are made in the window, a few a frame)
	var sb: SiteBuilder = main.site_builder
	await _site_category("Buildings")
	await _wait(2.5)
	await _shot_redrawn("docs_site")
	d.close()
	await _wait(0.3)
	# an object of the user's own: a tree imported into the library, then the My objects tiles
	var tree := ProjectSettings.globalize_path("res://assets/models/kenney/nature/tree_default.glb")
	sb._send({"type": "prop.import", "path": tree})
	var have := false
	for i in 300:
		have = sb._catalog.any(func(x): return bool(x.get("user", false)) and not bool(x.get("missing", false)))
		if have:
			break
		await _wait(0.1)
	info["prop_imported"] = have
	await _wait(1.0)
	await _site_category("My objects")
	await _wait(2.5)
	# the import notice is DWSIM text: the picture shows the tile
	main.toast.visible = false
	await _shot_redrawn("docs_my_objects")
	d.close()
	main.set_edit_mode(false)
	await _wait(0.3)
	# the search
	main.command_search.open()
	main.command_search.field.text = "exch"
	main.command_search.field.text_changed.emit("exch")
	await _wait(0.4)
	await _shot_redrawn("docs_search")
	main.command_search.close()
	await _wait(0.3)
	# the values on the plant from far: the labels that do not find room, and their menu
	_key(KEY_V)
	main.rig.view_size = main.rig.view_size * 1.6
	await _wait(2.0)
	main.declutter_soon()
	await _wait(1.0)
	info["hidden_labels"] = main.hidden_label_rows().size()
	d.refresh()
	if d.is_open("hidden") == false and main.hidden_label_rows().size() > 0:
		d.open("hidden")
	await _wait(0.6)
	await _shot_redrawn("docs_hidden")
	d.close()
	_key(KEY_V)
	await _wait(0.3)
	# the help of the keys
	d.open("help")
	await _wait(0.5)
	await _shot_redrawn("docs_keys")
	d.close()


## The self-test of the theme and the language ("--selftest-item=theme"): it says which language the
## window speaks, opens the Place panel of two items in edit mode, and checks at 100 % and 150 % that
## every plain button of the panels whose text has an icon shows it, that the controls of each row of
## the Place panel share a middle, and that the panels stay inside the window. It takes pictures of
## the Place panel, the Equipment menu and the search. It writes selftest_theme.json.
func _run_theme() -> void:
	OS.low_processor_usage_mode = false
	for i in 600:
		if not main.entries.is_empty():
			break
		await _wait(0.1)
	await _wait(2.0)
	_key(KEY_ESCAPE)
	await _wait(0.2)
	var win := get_window()
	var checks := {}
	var info := {"locale": TranslationServer.get_locale(), "Equipment": tr("Equipment"), "messages": 0}
	for t in TranslationServer.get_loaded_locales():
		info["loaded_" + t] = true
	var items := []
	for id in main.entries.keys():
		if main.entries[id]["kind"] == "item" and not main.entries[id]["data"].has("site"):
			items.append(id)
		if items.size() == 2:
			break
	main.set_edit_mode(true)
	main._set_selection(items, false)
	await _wait(0.6)
	for case in [[1400, 900, 1.0], [1400, 900, 1.5]]:
		win.size = Vector2i(case[0], case[1])
		win.content_scale_factor = case[2]
		await _wait(0.8)
		var tag := "%d" % int(roundf(float(case[2]) * 100.0))
		var view: Vector2 = main._viewport_size()
		# the plain buttons of the panels that show, with the icon of their text
		var missing := []
		var with_icon := 0
		var stack: Array = [main.hud]
		var rows := []
		while not stack.is_empty():
			var n: Node = stack.pop_back()
			for c in n.get_children():
				stack.append(c)
			if n is Button and n.get_class() == "Button" and (n as Button).is_visible_in_tree() and (n as Button).theme_type_variation == &"":
				var b := n as Button
				if UiTheme.BUTTON_ICONS.has(b.text.strip_edges()):
					if b.icon == null:
						missing.append(b.text)
					else:
						with_icon += 1
			# a row of controls: their middles on one line
			if n is HBoxContainer and (n as Control).is_visible_in_tree() and n.get_child_count() > 1:
				var mids := []
				for c in n.get_children():
					if c is Control and (c as Control).visible and (c is Button or c is Label or c is LineEdit or c is SpinBox or c is OptionButton):
						mids.append((c as Control).get_global_rect().get_center().y)
				if mids.size() > 1:
					var spread: float = (mids.max() - mids.min()) * float(case[2])
					if spread > 1.0:
						rows.append([str(n.get_path()).get_slice("hud/", 1), snappedf(spread, 0.1)])
		checks["%s: the plain buttons with an icon in the theme show it" % tag] = missing.is_empty() and with_icon > 0
		checks["%s: the controls of each row share a middle" % tag] = rows.is_empty()
		var pr: Rect2 = main.editor.panel.get_global_rect()
		checks["%s: the Place panel stands inside the window" % tag] = Rect2(Vector2.ZERO, view).grow(0.5).encloses(pr)
		info["case_" + tag] = {"missing": missing, "with_icon": with_icon, "rows": rows.slice(0, 20), "place": [pr.position.x, pr.position.y, pr.size.x, pr.size.y]}
		await _shot_redrawn("theme_place_" + tag)
	win.content_scale_factor = 1.0
	await _wait(0.4)
	main._set_selection([], false)
	main.dock.open_row("equipment", "Exchangers")
	await _wait(0.6)
	await _shot_redrawn("theme_equipment")
	main.dock.close()
	# the pictures of the tiles of the Site menu keep their size (the theme holds only its own icons)
	await _site_category("Buildings")
	var tile_w := -1
	for t in main.site_builder._grid.get_children():
		if t is Button and (t as Button).icon != null:
			tile_w = (t as Button).get_theme_constant("icon_max_width")
			break
	info["tile_icon_max_width"] = tile_w
	checks["the pictures of the site tiles are not held to the size of a button icon"] = tile_w == 0
	main.dock.close()
	main.set_edit_mode(false)
	main.command_search.open()
	main.command_search.field.text = "val"
	main.command_search.field.text_changed.emit("val")
	await _wait(0.3)
	await _shot_redrawn("theme_search")
	main.command_search.close()
	main.dock.open("help")
	await _wait(0.4)
	await _shot_redrawn("theme_keys")
	main.dock.close()
	var failed := []
	for k in checks.keys():
		if not checks[k]:
			failed.append(k)
	_save_json("selftest_theme.json", {"checks": checks, "failed": failed, "info": info})
	get_tree().quit()


## Opens a category of the Site menu (its tiles beside the menu), as a user would with two clicks.
func _site_category(c: String) -> void:
	# a key the test pressed just before (Esc) goes through first, so that it does not close the menu
	await _wait(0.3)
	main.dock.open_row("site", c)
	main.dock.refresh()
	await _wait(0.5)


func _save_json(name: String, data) -> void:
	var f := FileAccess.open(out_dir.path_join(name), FileAccess.WRITE)
	f.store_string(JSON.stringify(data, " "))
	f.close()


## The building self-test ("--selftest-item=build"): add a cooler from the palette, give it a feed
## and a product from its nozzles, rename it, delete it and undo the delete.
func _run_build() -> void:
	# the window opens in simulation mode; this test edits the layout
	main.set_edit_mode(true)
	OS.low_processor_usage_mode = false
	for i in 300:
		if not main.entries.is_empty():
			break
		await _wait(0.1)
	await _wait(1.0)
	var before: Array = main.entries.keys()

	# the cooler's tile (Equipment > Exchangers), then the ground 8 m past the east end of the plant
	main.dock.open_row("equipment", "Exchangers")
	await _wait(0.3)
	var button: Button = main.tools.items_panel.grid.get_node_or_null("add_Cooler")
	if button == null:
		push_error("selftest: no Cooler in the palette")
		return
	await _click(button.get_global_rect().get_center())
	var box: AABB = main._bounds()
	# south of the plant, which the isometric view shows at the bottom, clear of the panels
	var spot := Vector3(box.get_center().x, 0.0, box.end.z + 8.0)
	var cam: Camera3D = main.rig.camera
	var at := cam.unproject_position(spot)
	_mouse_move(at, 0)
	await get_tree().process_frame
	await _click(at)
	await _wait(2.5)
	var cooler := ""
	for id in main.entries.keys():
		if not before.has(id) and str(main.entries[id]["data"].get("type", "")) == "Cooler":
			cooler = id
	if cooler == "":
		push_error("selftest: the cooler did not come")
		return
	await _shot("build_1_added", false)

	# the connect tool: outlet to the ground (a product), then inlet to the ground (a feed); the
	# selection and the card go away first, so their panels cover none of the nozzles
	_key(KEY_ESCAPE)
	_key(KEY_F1)
	_key(KEY_F)
	await _wait(0.5)
	cam = main.rig.camera
	_key(KEY_C)
	await _wait(0.5)
	for kind in ["out", "in"]:
		var port := _port(cooler, kind)
		if port == null:
			push_error("selftest: no free " + kind + " nozzle")
			return
		var p_at := cam.unproject_position(port.global_position)
		await _click(p_at)
		var away := port.global_position + Vector3(6.0 if kind == "out" else -6.0, 0, 0)
		away.y = 0.0
		var g_at := cam.unproject_position(away)
		_mouse_move(g_at, 0)
		await _click(g_at)
		await _wait(2.5)
	await _shot("build_2_connected", false)
	_key(KEY_ESCAPE)
	await _wait(0.3)

	# rename through the panel, delete with the Delete key, and undo the delete
	main._set_selection([cooler], true)
	await _wait(0.5)
	main.editor._tag.text = "E-901"
	main.editor._tag.text_submitted.emit("E-901")
	await _wait(2.0)
	main._set_selection([cooler], true)
	_key(KEY_DELETE)
	await _wait(2.0)
	_key(KEY_Z, true)
	await _wait(2.5)
	await _shot("build_3_final")
	main.link.send({"type": "select", "ids": [cooler]})


## The build bar self-test ("site"): opens the bar (the window's own site becomes objects), picks
## categories and objects with clicks, builds two trees (the second turned with R), a car and an
## administration building, checks that the ghost turns red over the equipment, deletes a tree with
## Delete and undoes it, draws a road, gravel, a parking lot and a fence, tries a road across the
## equipment, demolishes a car and the drums with the bulldozer, and writes what the site holds to
## selftest_site.json.
func _run_site() -> void:
	# the window opens in simulation mode; this test edits the layout
	main.set_edit_mode(true)
	OS.low_processor_usage_mode = false
	for i in 600:
		if not main.entries.is_empty():
			break
		await _wait(0.1)
	await _wait(1.0)
	_key(KEY_ESCAPE)
	_key(KEY_F1)
	await _shot("site_0_before")
	await _site_category("Nature")
	for i in 100:
		if main.site_adopted:
			break
		await _wait(0.1)
	await _wait(1.0)
	main.dock.close()
	await _shot("site_1_adopted")
	var cam: Camera3D = main.rig.camera
	var box: AABB = main._bounds()
	var y := box.position.y
	var c := box.get_center()
	var sb: SiteBuilder = main.site_builder

	await _site_category("Nature")
	await _wait(3.0)
	await _shot("site_2_nature", false)
	await _click((sb._grid.get_node("site_tree") as Button).get_global_rect().get_center())
	await _wait(0.3)
	var spot := Vector3(c.x - 8.0, y, box.end.z + 10.0)
	_mouse_move(cam.unproject_position(spot), 0)
	await _wait(0.5)
	await _shot("site_3_ghost", false)
	await _click(cam.unproject_position(spot))
	await _wait(1.5)
	_key(KEY_R)
	var spot2 := Vector3(c.x - 14.0, y, box.end.z + 10.0)
	_mouse_move(cam.unproject_position(spot2), 0)
	await _wait(0.3)
	await _click(cam.unproject_position(spot2))
	await _wait(1.5)
	# over the equipment the ghost turns red and the click builds nothing
	_mouse_move(cam.unproject_position(c), 0)
	await _wait(0.3)
	var red: bool = not sb._ok
	await _shot("site_4_red", false)
	await _click(cam.unproject_position(c))
	await _wait(1.0)
	_key(KEY_ESCAPE)

	await _site_category("Vehicles")
	await _wait(2.0)
	await _click((sb._grid.get_node("site_suv") as Button).get_global_rect().get_center())
	var spot3 := Vector3(c.x - 20.0, y, box.end.z + 10.0)
	_mouse_move(cam.unproject_position(spot3), 0)
	await _wait(0.3)
	await _click(cam.unproject_position(spot3))
	await _wait(1.5)
	_key(KEY_ESCAPE)
	await _site_category("Buildings")
	await _wait(3.0)
	await _shot("site_5_buildings", false)
	await _click((sb._grid.get_node("site_admin") as Button).get_global_rect().get_center())
	var spot4 := Vector3(box.end.x + 30.0, y, c.z)
	_mouse_move(cam.unproject_position(spot4), 0)
	await _wait(0.3)
	await _click(cam.unproject_position(spot4))
	_mouse_move(Vector2(700, 20), 0)
	# the building rises out of a cloud of dust
	for i in 40:
		if main.effects.events.any(func(e): return str(e).begins_with("built site:admin")):
			break
		await get_tree().process_frame
	await _close_up(spot4, 45.0, 0.25, "site_6a_dust")
	await _wait(1.5)
	_key(KEY_ESCAPE)
	await _wait(0.5)
	await _shot("site_6_built")

	# lines and areas: a road dragged in one run, a fence clicked point by point and finished with
	# Enter, gravel dragged as a rectangle, a parking lot clicked corner by corner and finished with a
	# double click, and a road across the equipment, which is refused
	await _site_category("Roads and paving")
	await _wait(3.0)
	await _click((sb._grid.get_node("site_road") as Button).get_global_rect().get_center())
	var r0 := Vector3(box.position.x - 25.0, y, box.end.z + 25.0)
	var r1 := Vector3(box.end.x + 25.0, y, box.end.z + 25.0)
	await _drag(cam.unproject_position(r0), cam.unproject_position(r1))
	await _wait(1.5)
	await _drag(cam.unproject_position(Vector3(box.position.x - 5.0, y, c.z)), cam.unproject_position(Vector3(box.end.x + 5.0, y, c.z)))
	await _wait(1.0)
	await _site_category("Roads and paving")
	await _wait(0.5)
	await _click((sb._grid.get_node("site_gravel") as Button).get_global_rect().get_center())
	await _drag(cam.unproject_position(Vector3(box.position.x - 30.0, y, c.z - 10.0)), cam.unproject_position(Vector3(box.position.x - 20.0, y, c.z + 5.0)))
	await _wait(1.5)
	await _site_category("Roads and paving")
	await _wait(0.5)
	await _click((sb._grid.get_node("site_parking") as Button).get_global_rect().get_center())
	var lot := [Vector3(c.x + 5.0, y, box.end.z + 30.0), Vector3(c.x + 25.0, y, box.end.z + 30.0),
		Vector3(c.x + 25.0, y, box.end.z + 40.0), Vector3(c.x + 5.0, y, box.end.z + 40.0)]
	for i in 3:
		_mouse_move(cam.unproject_position(lot[i]), 0)
		await _click(cam.unproject_position(lot[i]))
		await _wait(0.2)
	_mouse_move(cam.unproject_position(lot[3]), 0)
	await _wait(0.3)
	await _shot("site_8_drawing", false)
	_double_click(cam.unproject_position(lot[3]))
	await _wait(1.5)
	await _site_category("Fences and barriers")
	await _wait(3.0)
	await _click((sb._grid.get_node("site_fence") as Button).get_global_rect().get_center())
	for q in [Vector3(box.end.x + 25.0, y, c.z - 10.0), Vector3(box.end.x + 25.0, y, c.z + 10.0), Vector3(box.end.x + 35.0, y, c.z + 10.0)]:
		_mouse_move(cam.unproject_position(q), 0)
		await _click(cam.unproject_position(q))
		await _wait(0.2)
	_key(KEY_ENTER)
	await _wait(1.5)
	_key(KEY_ESCAPE)
	_key(KEY_ESCAPE)
	await _wait(0.3)
	await _shot("site_9_drawn")
	# the budget from its row of the Site menu (a switch: the menu stays open), then the menu closed
	main.dock.open_row("site", "Site budget")
	await _wait(0.5)
	main.dock.close()
	await _shot("site_9b_budget")
	main.dock.open_row("site", "Site budget")
	main.dock.close()

	# the bulldozer: a click on the car built above, and a rectangle over the drums of the storage corner
	main.dock.open_row("site", "Demolish")
	await _wait(0.3)
	await _click(cam.unproject_position(spot3 + Vector3(0, 0.8, 0)))
	for i in 40:
		if main.effects.events.any(func(e): return str(e).begins_with("demolished site:suv")):
			break
		await get_tree().process_frame
	await _close_up(spot3, 22.0, 0.35, "site_10a_rubble")
	await _wait(1.5)
	var drums := AABB()
	var first := true
	for id in main.entries.keys():
		if str(main.entries[id]["data"].get("site", "")) == "barrel":
			var at: Vector3 = (main.entries[id]["node"] as Node3D).position
			drums = AABB(at, Vector3.ZERO) if first else drums.expand(at)
			first = false
	drums = drums.grow(0.6)
	await _drag(cam.unproject_position(Vector3(drums.position.x, y, drums.position.z)), cam.unproject_position(Vector3(drums.end.x, y, drums.end.z)))
	await _wait(1.5)
	_key(KEY_ESCAPE)
	await _shot("site_10_demolished")
	var shapes := {}
	for id in main.entries.keys():
		var d: Dictionary = main.entries[id]["data"]
		var k := str(d.get("site", ""))
		if k in ["road", "fence", "gravel", "parking"]:
			if not shapes.has(k):
				shapes[k] = []
			shapes[k].append((d.get("points", []) as Array).size())

	# the terrain: a hill in the woods to the east with a tree on top, a pond in the woods to the
	# west, the hill smoothed, and a try at the middle of the plant, which stays flat
	await _site_category("Terrain")
	await _wait(0.5)
	await _click((sb._grid.get_node("size_large") as Button).get_global_rect().get_center())
	await _wait(0.3)
	await _click((sb._grid.get_node("terrain_raise") as Button).get_global_rect().get_center())
	var hill := Vector3(box.end.x + 40.0, y, c.z + 30.0)
	await _hold(cam.unproject_position(hill), 2.0)
	await _wait(1.5)
	await _site_category("Terrain")
	await _click((sb._grid.get_node("terrain_smooth") as Button).get_global_rect().get_center())
	await _hold(cam.unproject_position(hill + Vector3(0, main.terrain.height_at(hill.x, hill.z), 0)), 0.6)
	await _wait(1.0)
	await _site_category("Terrain")
	await _click((sb._grid.get_node("terrain_raise") as Button).get_global_rect().get_center())
	await _hold(cam.unproject_position(c), 0.8)
	await _wait(1.0)
	await _site_category("Terrain")
	await _click((sb._grid.get_node("terrain_pond") as Button).get_global_rect().get_center())
	var pond := Vector3(box.position.x - 40.0, y, c.z + 20.0)
	await _hold(cam.unproject_position(pond), 2.0)
	await _wait(1.5)
	_key(KEY_ESCAPE)
	await _site_category("Nature")
	await _wait(2.0)
	await _click((sb._grid.get_node("site_tree") as Button).get_global_rect().get_center())
	var top := hill + Vector3(0, main.terrain.height_at(hill.x, hill.z), 0)
	_mouse_move(cam.unproject_position(top), 0)
	await _wait(0.3)
	await _click(cam.unproject_position(top))
	await _wait(2.0)
	_key(KEY_ESCAPE)
	var tree_y := -1.0
	for id in main.entries.keys():
		var n: Node3D = main.entries[id]["node"]
		if str(main.entries[id]["data"].get("site", "")) == "tree" and Vector2(n.position.x, n.position.z).distance_to(Vector2(hill.x, hill.z)) < 3.0:
			tree_y = n.position.y - y
	var terrain_summary := {"hill": main.terrain.height_at(hill.x, hill.z), "middle": main.terrain.height_at(c.x, c.z),
		"pond_depth": 0.0, "tree_on_hill": tree_y}
	var t: SiteTerrain = main.terrain
	var pi := int((pond.x - t.x0) / t.CELL)
	var pj := int((-pond.z - t.y0) / t.CELL)
	if t.has_grid():
		terrain_summary["pond_depth"] = t.w[pj * t.nx + pi]
	sb.close()
	main.hud.visible = false
	var keep: float = main.rig.view_size
	main.rig.view_size *= 2.2
	main.rig.apply()
	await _wait(1.0)
	await _shot("site_12_terrain", false)
	main.rig.view_size = keep
	main.rig.apply()
	main.hud.visible = true
	sb.open()

	# Delete takes a tree away, Ctrl+Z brings it back
	var tree := ""
	for id in main.entries.keys():
		if str(main.entries[id]["data"].get("site", "")) == "tree":
			tree = id
	main._set_selection([tree], true)
	_key(KEY_DELETE)
	await _wait(2.0)
	var after_delete: bool = main.entries.has(tree)
	_key(KEY_Z, true)
	await _wait(2.0)
	var counts := {}
	for id in main.entries.keys():
		var k := str(main.entries[id]["data"].get("site", ""))
		if k != "":
			counts[k] = int(counts.get(k, 0)) + 1
	var rots := []
	for id in main.entries.keys():
		if str(main.entries[id]["data"].get("site", "")) == "tree":
			rots.append(int(main.entries[id]["data"].get("rot", 0)))
	# where the spots of the test fall on the screen, and the panels over them
	var spots := []
	for w in [spot, spot2, spot3, spot4]:
		var at: Vector2 = cam.unproject_position(w)
		var over := []
		for k in main.hud.get_children():
			if k is Control and (k as Control).is_visible_in_tree() and (k as Control).get_global_rect().has_point(at):
				over.append(str(k.name))
		spots.append([roundf(at.x), roundf(at.y), over])
	var f := FileAccess.open(out_dir.path_join("selftest_site.json"), FileAccess.WRITE)
	f.store_string(JSON.stringify({"adopted": main.site_adopted, "counts": counts, "red_over_equipment": red, "spots": spots,
		"deleted": not after_delete, "back_after_undo": main.entries.has(tree), "tree_rots": rots, "shapes": shapes,
		"cash": sb._cash.text, "budget_total": float(sb._budget.get("total", -1.0)), "terrain": terrain_summary,
		"effects": main.effects.events}))
	f.close()
	await _shot("site_7_done")
	# the whole site from further away, without the panels
	sb.close()
	main.hud.visible = false
	main.rig.view_size *= 2.0
	main.rig.apply()
	await _wait(1.0)
	await _shot("site_11_overview", false)
	main.hud.visible = true


## The props self-test ("--selftest-item=props"): in the Mine tab of the build bar, builds the first
## prop of the library twice (the second turned with R), opens its panel with a right click on its
## tile, renames it, sets its height and saves, and writes what it found to selftest_props.json.
func _run_props() -> void:
	# the window opens in simulation mode; this test edits the layout
	main.set_edit_mode(true)
	OS.low_processor_usage_mode = false
	for i in 600:
		if not main.entries.is_empty():
			break
		await _wait(0.1)
	await _wait(1.0)
	_key(KEY_ESCAPE)
	_key(KEY_F1)
	var sb: SiteBuilder = main.site_builder
	await _site_category("My objects")
	for i in 100:
		if main.site_adopted:
			break
		await _wait(0.1)
	await _wait(1.0)
	await _wait(3.0)
	var kind := ""
	for e in sb._catalog:
		if bool(e.get("user", false)) and not bool(e.get("missing", false)):
			kind = str(e["kind"])
			break
	var tile_name := "site_" + kind.replace(":", "_")
	var tile := sb._grid.get_node_or_null(tile_name) as Button
	var had_picture := tile != null and tile.icon != null
	await _shot("props_1_bar", false)
	await _click(tile.get_global_rect().get_center())
	await _wait(0.3)
	var tool_kept: bool = sb.kind == kind
	# two places on the screen where the ground is free for it, away from the panels
	var spots := _free_spots(sb, kind, 2)
	var built_at := []
	for k in spots.size():
		if k == 1:
			_key(KEY_R)
		_mouse_move(spots[k], 0)
		await _wait(0.5)
		built_at.append(sb._ok)
		await _click(spots[k])
		await _wait(1.5)
	_key(KEY_ESCAPE)
	await _wait(0.5)
	await _shot("props_2_built", false)

	# the panel of the prop: a right click on its tile, with the grid open again
	await _site_category("My objects")
	await _wait(1.0)
	tile = sb._grid.get_node_or_null(tile_name) as Button
	var at := tile.get_global_rect().get_center()
	for pressed in [true, false]:
		var r := InputEventMouseButton.new()
		r.button_index = MOUSE_BUTTON_RIGHT
		r.pressed = pressed
		r.position = at
		r.global_position = at
		Input.parse_input_event(r)
		await get_tree().process_frame
	await _wait(0.5)
	var panel_open: bool = sb._prop_panel != null and sb._prop_panel.visible
	await _shot("props_3_panel", false)
	var saved_by_click := false
	if panel_open:
		sb._prop_name.text = "Renamed tree"
		sb._prop_height.value = 5.0
		var save: Button = null
		for b in sb._prop_panel.find_children("*", "Button", true, false):
			if (b as Button).text == "Save":
				save = b
		await _click(save.get_global_rect().get_center() + Vector2(sb._prop_panel.position))
		for i in 60:
			if str(SiteObjects.entry(kind).get("name", "")) == "Renamed tree":
				saved_by_click = true
				break
			await _wait(0.1)
		if not saved_by_click:
			save.pressed.emit()
	for i in 100:
		if str(SiteObjects.entry(kind).get("name", "")) == "Renamed tree":
			break
		await _wait(0.1)
	await _wait(1.5)
	var count := 0
	var rots := []
	for id in main.entries.keys():
		if str(main.entries[id]["data"].get("site", "")) == kind:
			count += 1
			rots.append(int(main.entries[id]["data"].get("rot", 0)))
	var e2 := SiteObjects.entry(kind)
	var f := FileAccess.open(out_dir.path_join("selftest_props.json"), FileAccess.WRITE)
	f.store_string(JSON.stringify({"kind": kind, "picture": had_picture, "tool_kept": tool_kept, "green": built_at, "panel": panel_open, "saved_by_click": saved_by_click,
		"count": count, "rots": rots, "name": e2.get("name", ""), "h": e2.get("h", 0.0), "cash": sb._cash.text}))
	f.close()
	await _shot("props_4_after", false)


## Points of the screen where an object of a kind fits on the ground, clear of the panels and two
## footprints apart: a grid over the middle of the window, the first ones that fit.
func _free_spots(sb: SiteBuilder, kind: String, count: int) -> Array:
	var found := []
	var where := []
	var e := SiteObjects.entry(kind)
	var apart := 2.0 * maxf(float(e.get("w", 2.0)), float(e.get("d", 2.0))) + 1.0
	var size := main.get_viewport().get_visible_rect().size
	for yy in range(int(size.y * 0.12), int(size.y * 0.62), 30):
		for xx in range(int(size.x * 0.3), int(size.x * 0.75), 30):
			var pt := Vector2(xx, yy)
			var g = sb._ground(pt)
			if g == null or not sb.fits(kind, sb._snap(g), 0):
				continue
			if where.any(func(q): return (q as Vector3).distance_to(g) < apart):
				continue
			found.append(pt)
			where.append(g)
			if found.size() >= count:
				return found
	return found


## The field operator self-test ("--selftest-item=walk"): F2 enters the mode; W held 3 s walks;
## turned to the nearest equipment, W held 10 s stops at its side; turned back, Shift and W run;
## Esc leaves. What it found goes to selftest_walk.json, with pictures of the view.
func _run_walk() -> void:
	OS.low_processor_usage_mode = false
	for i in 600:
		if not main.entries.is_empty():
			break
		await _wait(0.1)
	await _wait(1.5)
	_key(KEY_F2)
	await _wait(0.5)
	var fm = main.field_mode
	var entered: bool = fm.active
	var kit_shown: bool = fm.ppe.is_open()
	fm.ppe.go()
	await _wait(0.2)
	var cam_reach: float = (fm.cam.global_position - (fm.position_now() + Vector3(0, 1.6, 0))).length()
	await _grab("walk_0_start")
	var p0: Vector3 = fm.position_now()
	var yaw0: float = fm.yaw
	_key_hold(KEY_W, true)
	await _wait(3.0)
	_key_hold(KEY_W, false)
	await _wait(0.3)
	var p1: Vector3 = fm.position_now()
	await _grab("walk_1_walked")

	# the nearest equipment in the operator's way
	var target := ""
	var best := INF
	for id in fm.obstacles.keys():
		var b: AABB = fm.obstacles[id]
		var d := Vector2(b.get_center().x - p1.x, b.get_center().z - p1.z).length()
		if d < best:
			best = d
			target = id
	var box: AABB = fm.obstacles.get(target, AABB())
	var c := box.get_center()
	fm.yaw = atan2(-(c.x - p1.x), -(c.z - p1.z))
	_key_hold(KEY_W, true)
	await _wait(10.0)
	_key_hold(KEY_W, false)
	await _wait(0.3)
	var p2: Vector3 = fm.position_now()
	await _grab("walk_2_blocked")
	# how far the operator stands from the box (0 inside it)
	var dx := maxf(0.0, maxf(box.position.x - p2.x, p2.x - box.end.x))
	var dz := maxf(0.0, maxf(box.position.z - p2.z, p2.z - box.end.z))
	var gap := Vector2(dx, dz).length()

	# back the way it came, where the way is clear
	fm.yaw = yaw0 + PI
	_key_hold(KEY_SHIFT, true)
	_key_hold(KEY_W, true)
	await _wait(2.0)
	_key_hold(KEY_W, false)
	_key_hold(KEY_SHIFT, false)
	await _wait(0.3)
	var p3: Vector3 = fm.position_now()

	# the nearest fence: the operator runs at it and stays on this side
	var wall: Node3D = null
	var wall_d := INF
	for c2 in fm._colliders.get_children():
		if c2.has_meta("wall"):
			var d2 := Vector2(c2.global_position.x - p3.x, c2.global_position.z - p3.z).length()
			if d2 < wall_d:
				wall_d = d2
				wall = c2
	var side0 := 0.0
	var side1 := 0.0
	if wall != null:
		var n: Vector3 = wall.global_transform.basis.z
		side0 = (p3 - wall.global_position).dot(n)
		var w := wall.global_position
		fm.yaw = atan2(-(w.x - p3.x), -(w.z - p3.z))
		_key_hold(KEY_SHIFT, true)
		_key_hold(KEY_W, true)
		await _wait(minf(wall_d / 3.6 + 3.0, 40.0))
		_key_hold(KEY_W, false)
		_key_hold(KEY_SHIFT, false)
		await _wait(0.3)
		side1 = (fm.position_now() - wall.global_position).dot(n)
		await _grab("walk_3_fence")

	# the longest low pipe across the way: the operator starts 2 m to one side of it, walks at it
	# square for 3 s and stays on that side
	var pipes := 0
	var pipe_start := 0.0
	var pipe_end := 0.0
	var pipe_box := AABB()
	for k in fm.obstacles.keys():
		if not str(k).begins_with("line:"):
			continue
		pipes += 1
		var pb: AABB = fm.obstacles[k]
		if maxf(pb.size.x, pb.size.z) > maxf(pipe_box.size.x, pipe_box.size.z):
			pipe_box = pb
	if pipes > 0:
		var along_x := pipe_box.size.x >= pipe_box.size.z
		var mid := pipe_box.get_center()
		var start := Vector3(mid.x, 0.0, pipe_box.position.z - 2.0) if along_x else Vector3(pipe_box.position.x - 2.0, 0.0, mid.z)
		start.y = SiteObjects.ground_at(start.x, start.z)
		fm.body.global_position = start
		fm.yaw = PI if along_x else -PI / 2.0
		await _wait(0.3)
		pipe_start = (start.z - mid.z) if along_x else (start.x - mid.x)
		_key_hold(KEY_W, true)
		await _wait(3.0)
		_key_hold(KEY_W, false)
		await _wait(0.3)
		var pe: Vector3 = fm.position_now()
		pipe_end = (pe.z - mid.z) if along_x else (pe.x - mid.x)
		await _grab("walk_4_pipe")
	_key(KEY_ESCAPE)
	await _wait(0.3)
	var f := FileAccess.open(out_dir.path_join("selftest_walk.json"), FileAccess.WRITE)
	f.store_string(JSON.stringify({"entered": entered, "walked": Vector2(p1.x - p0.x, p1.z - p0.z).length(),
		"target": target, "start_to_target": best, "gap": gap, "obstacles": fm.obstacles.size(), "walls": fm.walls,
		"camera_reach": cam_reach, "kit_shown": kit_shown, "touches": fm.touches.duplicate(), "fence_start": side0, "fence_end": side1,
		"ran": Vector2(p3.x - p2.x, p3.z - p2.z).length(), "left": not fm.active,
		"camera_back": main.get_viewport().get_camera_3d() == main.rig.camera,
		"pipes": pipes, "pipe_start": pipe_start, "pipe_end": pipe_end}))
	f.close()
	get_tree().quit()


## The valves and dials self-test ("--selftest-item=field", on a scene with a field valve XV-T and
## a field dial PI-T): E on the valve, W held 3 s, E lets go; E on the dial, the value typed and
## Enter. What it found goes to selftest_field.json, with pictures.
func _run_field() -> void:
	OS.low_processor_usage_mode = false
	for i in 600:
		if not main.entries.is_empty():
			break
		await _wait(0.1)
	await _wait(1.5)
	main.field_readings = {"gauges": {"PI-T": 6.3}}
	_key(KEY_F2)
	await _wait(1.0)
	var fm = main.field_mode
	var ops = fm.ops
	fm.ppe.go()
	var kinds := {}
	var by_id := {}
	for t in ops.targets:
		kinds[str(t["kind"])] = int(kinds.get(str(t["kind"]), 0)) + 1
		by_id[str(t["id"]) + ":" + str(t["kind"])] = t
	var result := {"targets": ops.targets.size(), "kinds": kinds}
	# a picture of the bypass beside a control valve
	for t in ops.targets:
		if str(t["kind"]) == "bypass":
			var bp: Vector3 = t["pos"]
			fm.body.global_position = Vector3(bp.x - 2.5, SiteObjects.ground_at(bp.x - 2.5, bp.z), bp.z + 1.0)
			fm.yaw = atan2(-(bp.x - fm.body.global_position.x), -(bp.z - fm.body.global_position.z))
			await _wait(0.6)
			result["bypass_at"] = [bp.x, bp.y, bp.z]
			await _grab("field_0_bypass")
	# a manual valve of the flowsheet, turned a little
	for t in ops.targets:
		if str(t["kind"]) == "valve":
			var mp: Vector3 = t["pos"]
			fm.body.global_position = Vector3(mp.x - 1.0, SiteObjects.ground_at(mp.x - 1.0, mp.z), mp.z + 0.5)
			await _wait(0.4)
			result["near_manual"] = str(ops.near.get("id", "")) == str(t["id"])
			_key(KEY_E)
			_key_hold(KEY_W, true)
			await _wait(1.5)
			_key_hold(KEY_W, false)
			await _wait(0.3)
			await _grab("field_0_manual")
			_key(KEY_E)
			await _wait(0.2)
			result["manual_sent"] = ops.sent.duplicate()
			ops.sent.clear()
			break
	# the field valve
	var xv: Dictionary = by_id.get("XV-T:field", {})
	if not xv.is_empty():
		var p: Vector3 = xv["pos"]
		fm.body.global_position = Vector3(p.x - 1.2, SiteObjects.ground_at(p.x - 1.2, p.z), p.z)
		await _wait(0.4)
		result["near_valve"] = str(ops.near.get("id", ""))
		_key(KEY_E)
		await _wait(0.2)
		result["turning"] = not ops.turning.is_empty()
		_key_hold(KEY_W, true)
		await _wait(3.0)
		_key_hold(KEY_W, false)
		await _wait(0.4)
		result["opening"] = ops.opening
		result["stroke"] = xv["stroke"]
		result["did_not_walk"] = Vector2(fm.position_now().x - (p.x - 1.2), fm.position_now().z - p.z).length() < 0.05
		await _grab("field_1_valve")
		_key(KEY_E)
		await _wait(0.2)
		result["let_go"] = ops.turning.is_empty()
		result["sent_valve"] = ops.sent.duplicate()
		result["wheel_turn"] = (xv["wheel"] as Node3D).rotation.y
	# the dial
	var pi: Dictionary = by_id.get("PI-T:gauge", {})
	if not pi.is_empty():
		var p: Vector3 = pi["pos"]
		fm.body.global_position = Vector3(p.x - 1.0, SiteObjects.ground_at(p.x - 1.0, p.z), p.z + 0.6)
		await _wait(0.4)
		result["near_dial"] = str(ops.near.get("id", ""))
		_key(KEY_E)
		await _wait(1.5)
		result["reading"] = not ops.reading.is_empty()
		result["camera_to_dial"] = fm.cam.global_position.distance_to(p)
		var needle: Node3D = pi["needle"]
		result["needle_deg"] = rad_to_deg(needle.rotation.z)
		result["needle_expected_deg"] = 135.0 - 270.0 * 0.63
		await _grab("field_2_dial")
		for ch in "6.3":
			for pressed in [true, false]:
				var e := InputEventKey.new()
				e.unicode = ch.unicode_at(0)
				e.keycode = KEY_PERIOD if ch == "." else (KEY_0 + int(ch)) as Key
				e.pressed = pressed
				Input.parse_input_event(e)
			await _wait(0.05)
		_key(KEY_ENTER)
		await _wait(0.3)
		result["closed"] = ops.reading.is_empty()
		result["round_log"] = ops.round_log.duplicate()
		result["sent_last"] = ops.sent.back() if not ops.sent.is_empty() else {}
		_key(KEY_E)
		await _wait(0.6)
		await _grab("field_3_log")
		_key(KEY_ESCAPE)
		await _wait(0.2)
	# the radio: T, a typed message and Enter; then the board answers
	_key(KEY_T)
	await _wait(0.3)
	result["radio_open"] = fm.radio.is_open()
	for ch in "Need a hand":
		for pressed in [true, false]:
			var e := InputEventKey.new()
			e.unicode = ch.unicode_at(0)
			e.keycode = KEY_SPACE if ch == " " else OS.find_keycode_from_string(ch.to_upper())
			e.pressed = pressed
			Input.parse_input_event(e)
		await _wait(0.03)
	_key(KEY_ENTER)
	await _wait(0.3)
	result["radio_closed"] = not fm.radio.is_open()
	result["radio_sent"] = fm.radio.sent.duplicate()
	main._on_message({"type": "field.radio", "text": "Open the bypass of FV-2", "who": "Board"})
	await _wait(0.5)
	result["radio_messages"] = fm.radio.messages.size()
	result["positions_sent"] = fm.positions_sent
	await _grab("field_4_radio")
	# safety: an H2S area without a detector, the kit changed at the door, a bump into equipment
	result["areas"] = fm.ppe.areas.size()
	if not fm.ppe.areas.is_empty():
		var c: Vector3 = fm.ppe.areas[0]["centre"]
		fm.body.global_position = Vector3(c.x + 0.5, SiteObjects.ground_at(c.x + 0.5, c.z), c.z)
		await _wait(0.5)
		result["area_warning"] = fm.ppe.warning_text
		await _grab("field_5_area")
		_key(KEY_P)
		await _wait(0.2)
		result["kit_away_from_door"] = fm.ppe.is_open()
		result["away_warning"] = fm.ppe.warning_text
		var door: Vector3 = fm._door
		fm.body.global_position = Vector3(door.x, SiteObjects.ground_at(door.x, door.z), door.z)
		await _wait(0.3)
		_key(KEY_P)
		await _wait(0.3)
		result["kit_at_door"] = fm.ppe.is_open()
		await _grab("field_6_kit")
		(fm.ppe._boxes["h2s"] as CheckBox).button_pressed = true
		fm.ppe.go()
		result["ppe_sent"] = fm.ppe.sent.back() if not fm.ppe.sent.is_empty() else {}
		fm.body.global_position = Vector3(c.x + 0.5, SiteObjects.ground_at(c.x + 0.5, c.z), c.z)
		await _wait(0.5)
		result["area_with_detector"] = fm.ppe.warning_text
	# a bump into a piece of the process
	var item := ""
	for k in fm.obstacles.keys():
		if not str(k).begins_with("site:") and not str(k).begins_with("model:") and not str(k).begins_with("line:"):
			item = str(k)
			break
	if item != "":
		var bx: AABB = fm.obstacles[item]
		var start := Vector3(bx.position.x - 1.0, 0.0, bx.get_center().z)
		fm.body.global_position = Vector3(start.x, SiteObjects.ground_at(start.x, start.z), start.z)
		fm.yaw = -PI / 2.0
		await _wait(0.3)
		_key_hold(KEY_W, true)
		await _wait(1.5)
		_key_hold(KEY_W, false)
		await _wait(0.3)
		result["bumped"] = item
		result["touches"] = fm.touches.duplicate()
	main._on_message({"type": "field.safety", "text": "V-100 is hot (85 C): keep your hands off without gloves", "level": "hot"})
	await _wait(0.2)
	result["hot_warning"] = fm.ppe.warning_text
	await _grab("field_7_hot")
	_key(KEY_ESCAPE)
	await _wait(0.3)
	result["left"] = not fm.active
	var f := FileAccess.open(out_dir.path_join("selftest_field.json"), FileAccess.WRITE)
	f.store_string(JSON.stringify(result, "  "))
	f.close()
	get_tree().quit()


## A key held down (pressed) or let go, as the keyboard would send it.
func _key_hold(code: Key, pressed: bool) -> void:
	var e := InputEventKey.new()
	e.keycode = code
	e.physical_keycode = code
	e.pressed = pressed
	Input.parse_input_event(e)


## A picture of what the window shows now, whatever the camera.
func _grab(name: String) -> void:
	await RenderingServer.frame_post_draw
	var img := main.get_viewport().get_texture().get_image()
	if img != null:
		img.save_png(out_dir.path_join("selftest_" + name + ".png"))


func _port(id: String, kind: String) -> Node3D:
	for mi in main.tools._ports_root.get_children():
		var p: Dictionary = mi.get_meta("port")
		if p["id"] == id and p["k"] == kind and not p["used"]:
			return mi
	return null


func _click(at: Vector2) -> void:
	_mouse_button(at, true)
	await get_tree().process_frame
	_mouse_button(at, false)
	await get_tree().process_frame


func _wait(seconds: float) -> void:
	await get_tree().create_timer(seconds).timeout


func _run() -> void:
	# the window opens in simulation mode; this test edits the layout
	main.set_edit_mode(true)
	OS.low_processor_usage_mode = false
	for i in 300:
		if main.entries.has(item_id):
			break
		await _wait(0.1)
	if not main.entries.has(item_id):
		push_error("selftest: the item never came")
		return
	await _wait(1.0)
	# the mouse over the item, no button: the item's limits and size show
	var hn: Node3D = main.entries[item_id]["node"]
	_mouse_move(main.rig.camera.unproject_position(hn.global_position + Vector3(0, 0.5, 0)), 0)
	await _wait(0.5)
	await _shot("0_hover", false)

	# drag the item 6 m along X on the ground (the pixels for 6 m come from the camera)
	var node: Node3D = main.entries[item_id]["node"]
	var cam: Camera3D = main.rig.camera
	var from := cam.unproject_position(node.global_position + Vector3(0, 0.5, 0))
	var to := cam.unproject_position(node.global_position + Vector3(6.0, 0.5, 0))
	_mouse_button(from, true)
	for k in range(1, 9):
		_mouse_move(from.lerp(to, k / 8.0))
		await get_tree().process_frame
	_mouse_button(to, false)
	await _wait(2.0)
	await _shot("1_dragged")

	_key(KEY_T)
	await _wait(1.5)
	_key(KEY_PAGEUP)
	await _wait(1.5)
	_key(KEY_PAGEUP)
	await _wait(1.5)
	await _shot("2_turned_raised")

	_key(KEY_Z, true)
	await _wait(2.0)
	await _shot("3_undone")
	main.link.send({"type": "select", "ids": [item_id]})


func _shot(name: String, fit := true) -> void:
	var png: PackedByteArray = await main._capture("", 1400, 900, fit)
	var f := FileAccess.open(out_dir.path_join("selftest_" + name + ".png"), FileAccess.WRITE)
	if f != null:
		f.store_buffer(png)
		f.close()


func _mouse_button(at: Vector2, pressed: bool) -> void:
	var e := InputEventMouseButton.new()
	e.button_index = MOUSE_BUTTON_LEFT
	e.pressed = pressed
	e.position = at
	e.global_position = at
	e.button_mask = MOUSE_BUTTON_MASK_LEFT if pressed else 0
	Input.parse_input_event(e)


func _mouse_move(at: Vector2, mask: int = MOUSE_BUTTON_MASK_LEFT) -> void:
	var e := InputEventMouseMotion.new()
	e.position = at
	e.global_position = at
	e.button_mask = mask
	Input.parse_input_event(e)


## A picture of a place from close by, without the panels, a moment after something happened there.
func _close_up(at: Vector3, size: float, after: float, name: String) -> void:
	var rig: CameraRig = main.rig
	var keep_target := rig.target
	var keep_size := rig.view_size
	main.hud.visible = false
	rig.target = at
	rig.view_size = size
	rig.apply()
	await _wait(after)
	await _shot(name, false)
	rig.target = keep_target
	rig.view_size = keep_size
	rig.apply()
	main.hud.visible = true


## Presses the left button at one place, moves with it held and lets go at another.
func _drag(from: Vector2, to: Vector2) -> void:
	_mouse_move(from, 0)
	await get_tree().process_frame
	_mouse_button(from, true)
	await get_tree().process_frame
	for i in range(1, 11):
		_mouse_move(from.lerp(to, i / 10.0))
		await get_tree().process_frame
	_mouse_button(to, false)
	await get_tree().process_frame


## Presses the left button at a place and holds it for a while (a brush of the terrain).
func _hold(at: Vector2, seconds: float) -> void:
	_mouse_move(at, 0)
	await get_tree().process_frame
	_mouse_button(at, true)
	await _wait(seconds)
	_mouse_button(at, false)
	await get_tree().process_frame


func _double_click(at: Vector2) -> void:
	var e := InputEventMouseButton.new()
	e.button_index = MOUSE_BUTTON_LEFT
	e.pressed = true
	e.double_click = true
	e.position = at
	e.global_position = at
	e.button_mask = MOUSE_BUTTON_MASK_LEFT
	Input.parse_input_event(e)
	_mouse_button(at, false)


func _key(code: Key, ctrl := false) -> void:
	for pressed in [true, false]:
		var e := InputEventKey.new()
		e.keycode = code
		e.physical_keycode = code
		e.ctrl_pressed = ctrl
		e.pressed = pressed
		Input.parse_input_event(e)

## The self-test of the bridge to the simulation ("--selftest-item=cloudbridge"), run from DWSIM
## with two drums joined by a Pipe Segment, the cloud of that plant, its extraction and the review
## that says which drum is which. It opens the comparison from the row of the point cloud, checks
## the line between the drums and the table of the equipment, changes the schedule, applies the
## profile, accepts a diameter and undoes both. It writes the checks to selftest_cloudbridge.json,
## with the centres of the controls of each row of the panel at 100% and at 150%.
func _run_cloud_bridge() -> void:
	OS.low_processor_usage_mode = false
	var pc = main.point_cloud
	var bridge = main.cloud_bridge
	for i in 900:
		if pc.has_clouds() and pc.clouds[0].ok and main.link != null and main.link.state == "connected":
			break
		await _wait(0.1)
	var checks := {}
	var notes := {}
	var rows: Array = []
	var win := main.get_window()
	win.mode = Window.MODE_WINDOWED
	win.size = Vector2i(1400, 900)
	await _wait(0.5)
	checks["the cloud came"] = pc.has_clouds() and pc.clouds[0].ok
	if not checks["the cloud came"]:
		_cloud_bridge_end(checks, notes, rows)
		return
	var rig = main.rig
	rig.set_view("IsoSE", false)
	rig.fit_points(pc.corners(), main._aspect())
	rig.apply()
	await _cloud_settle()
	var seen := {"listed": 0, "applied": 0}
	bridge.listed.connect(func(): seen["listed"] += 1)
	bridge.applied.connect(func(): seen["applied"] += 1)

	# the button of the row opens the comparison, and DWSIM answers with the lines and the equipment
	pc._bridge_button.pressed.emit()
	checks["the button opens the comparison"] = bridge.active and bridge.panel.visible
	checks["DWSIM lists the lines and the equipment"] = await _until(func(): return seen["listed"] >= 1, 30.0)
	await _wait(0.3)
	var l: Dictionary = bridge.line()
	notes["line"] = str(l.get("name", ""))
	notes["text"] = bridge.line_text()
	checks["the line between the drums comes first, for PIPE-1"] = str(l.get("targetTag", "")) == "PIPE-1" and str(l.get("targetKind", "")) == "pipe"
	checks["the panel says what it joins"] = bridge.line_text().contains("It joins V-1 and V-2")
	checks["the panel says what PIPE-1 has now"] = bridge.line_text().contains("PIPE-1 has now 30.00 m")
	var schedules := []
	for i in bridge._schedule.item_count:
		schedules.append(bridge._schedule.get_item_text(i))
	notes["schedules"] = schedules
	checks["the schedules of the pipe are there, with 40 chosen"] = schedules.has("40") and schedules.has("80") and bridge._schedule.get_item_text(bridge._schedule.selected) == "40"
	checks["the line is drawn over the cloud"] = bridge._mesh.get_surface_count() == 1
	var tags := []
	for u in bridge.equipment():
		tags.append(str(u.get("tag", "")))
	notes["equipment"] = tags
	checks["the table has the two drums"] = tags == ["V-1", "V-2"]
	checks["the table has four quantities beside their heads"] = bridge._grid.get_child_count() == 20
	checks["the diameter and the length can be taken, the elevation is only read"] = bridge._checks.has("diameter") and bridge._checks.has("length") and not bridge._checks.has("elevation")
	await _grab("cloudbridge_panel")

	# another schedule: DWSIM answers with the other wall
	var listed: int = seen["listed"]
	bridge._schedule.select(schedules.find("80"))
	bridge._schedule.item_selected.emit(schedules.find("80"))
	checks["a schedule asks DWSIM again"] = await _until(func(): return seen["listed"] > listed, 30.0)
	await _wait(0.2)
	checks["schedule 80 is the XS wall"] = bridge.line_text().contains("XS") and bridge._schedule.get_item_text(bridge._schedule.selected) == "80"
	notes["text 80"] = bridge.line_text()

	# the rows of the panel: the centres of the controls of a row are on one line, and the panel is inside the window
	main.hud.visible = true
	for f in main._folds:
		if str(f["title"]) == "Settings":
			main._set_fold(f, true)
	var worst := 0.0
	var inside := true
	for scale in [1.0, 1.5]:
		win.size = Vector2i(1600, 1300)
		win.content_scale_factor = scale
		await _wait(0.8)
		var groups := []
		for r in bridge.panel.get_child(0).get_children():
			if r is HBoxContainer and (r as Control).visible:
				groups.append((r as HBoxContainer).get_children())
		for i in range(0, bridge._grid.get_child_count(), 4):
			groups.append([bridge._grid.get_child(i), bridge._grid.get_child(i + 1), bridge._grid.get_child(i + 2), bridge._grid.get_child(i + 3)])
		var field_row: Control = pc._bridge_button.get_parent()
		groups.append([field_row.get_parent().get_child(field_row.get_index() - 1), pc._bridge_button])
		for g in groups:
			var centres := []
			for c in g:
				if c is Control and (c as Control).visible and (c as Control).size.y > 0.0 and not (c is Label and (c as Label).text == ""):
					centres.append((c as Control).get_global_rect().get_center().y)
			if centres.size() < 2:
				continue
			var spread := 0.0
			for y in centres:
				spread = maxf(spread, absf(y - centres[0]))
			worst = maxf(worst, spread)
			rows.append({"scale": scale, "centres": centres, "spread": spread})
		var box: Rect2 = bridge.panel.get_global_rect()
		var view: Vector2 = main.get_viewport().get_visible_rect().size
		inside = inside and box.position.x >= 0.0 and box.end.x <= view.x + 0.5 and box.end.y <= view.y + 0.5
		notes["panel at %d" % int(scale * 100)] = [box.position.x, box.position.y, box.end.x, box.end.y, view.x, view.y]
		await _grab("cloudbridge_panel_%d" % int(scale * 100))
	win.content_scale_factor = 1.0
	win.size = Vector2i(1400, 900)
	await _wait(0.5)
	notes["rows measured"] = rows.size()
	checks["the centres of each row of the panel are within half a pixel"] = worst <= 0.5 and rows.size() >= 20
	checks["the panel is inside the window"] = inside

	# Apply: the Pipe Segment takes the profile of the line
	var length := float(bridge.line().get("length", 0.0))
	listed = seen["listed"]
	bridge.apply_line()
	checks["Apply writes the profile"] = await _until(func(): return seen["applied"] >= 1 and seen["listed"] > listed, 30.0)
	notes["applied"] = bridge.last_text
	checks["DWSIM says what PIPE-1 took"] = bridge.last_text.begins_with("PIPE-1 took the profile") and bridge.last_text.contains("XS")
	var now = bridge.line().get("now")
	checks["PIPE-1 has the length of the line now"] = now is Dictionary and absf(float(now.get("length", 0.0)) - length) < 0.05
	await _wait(1.0)
	await _grab("cloudbridge_applied")

	# the table: the diameter of V-1 goes from the field to the simulation
	var u: Dictionary = bridge.unit()
	var field := 0.0
	for r in u.get("rows", []):
		if str(r.get("name", "")) == "diameter":
			field = float(r.get("field", 0.0))
	notes["field diameter"] = field
	(bridge._checks["diameter"] as CheckBox).button_pressed = true
	listed = seen["listed"]
	bridge.accept()
	checks["Write gives the object the diameter"] = await _until(func(): return seen["applied"] >= 2 and seen["listed"] > listed, 30.0)
	notes["accepted"] = bridge.last_text
	var same := false
	for r in bridge.unit().get("rows", []):
		if str(r.get("name", "")) == "diameter":
			same = r.get("simulation") != null and absf(float(r["simulation"]) - field) < 0.5 and not bool(r.get("differs", true))
	checks["the simulation has the field diameter now"] = same and field > 500.0

	# the undo takes both back
	main.link.send({"type": "undo"})
	main.link.send({"type": "undo"})
	await _wait(1.0)
	listed = seen["listed"]
	bridge.request()
	await _until(func(): return seen["listed"] > listed, 30.0)
	now = bridge.line().get("now")
	checks["the undo gives PIPE-1 its 30 m back"] = now is Dictionary and absf(float(now.get("length", 0.0)) - 30.0) < 0.01
	bridge.leave()
	checks["Close leaves the comparison"] = not bridge.panel.visible and bridge._mesh.get_surface_count() == 0
	_cloud_bridge_end(checks, notes, rows)


## An existing plant against its scan (cloud_check.gd), with DWSIM at the other end of the link:
## the flowsheet has a drum the scan did not see, put across a line of the cloud, and the file of
## the cloud says two places of the scanner.
func _run_cloud_check() -> void:
	OS.low_processor_usage_mode = false
	var pc = main.point_cloud
	var check = main.cloud_check
	for i in 900:
		if pc.has_clouds() and pc.clouds[0].ok and main.link != null and main.link.state == "connected":
			break
		await _wait(0.1)
	var checks := {}
	var notes := {}
	var rows: Array = []
	var win := main.get_window()
	win.mode = Window.MODE_WINDOWED
	win.size = Vector2i(1400, 900)
	await _wait(0.5)
	checks["the cloud came"] = pc.has_clouds() and pc.clouds[0].ok
	if not checks["the cloud came"]:
		_cloud_check_end(checks, notes, rows)
		return
	var cloud = pc.clouds[0]
	var rig = main.rig
	rig.set_view("IsoSE", false)
	rig.fit_points(pc.corners(), main._aspect())
	rig.apply()
	await _cloud_settle()
	var seen := {"clashed": 0}
	check.clashed.connect(func(): seen["clashed"] += 1)

	# the button of the row opens the panel
	pc._check_button.pressed.emit()
	checks["the button opens the checks"] = check.active and check.panel.visible
	await _wait(0.3)
	checks["a cloud without hidden volumes says so"] = check._hide_pick.get_item_text(0) == "None" and check._restore.disabled and check._hide_button.disabled
	checks["a cloud without a map says so"] = check._map_text.text.contains("does not have a deviation map") and check._clear.disabled
	checks["the plant model is not offered without one"] = check._against.is_item_disabled(1)

	# the places of the scanner
	notes["stations"] = cloud.stations
	checks["the file says two places of the scanner"] = cloud.stations.size() == 2 and check._station_pick.item_count == 2 and not check._go.disabled
	check.go(1)
	var station = check.station_at(1)
	checks["Go takes the view to the scanner"] = station != null and rig.target.distance_to(station) < 0.01 and check._mesh.get_surface_count() == 1
	await _wait(0.5)
	await _grab("cloudcheck_station")

	# the clash list: the new drum stands across a line of the scan
	check._tolerance.value = 30.0
	check._check.pressed.emit()
	checks["DWSIM answers the clash check"] = await _until(func(): return seen["clashed"] >= 1, 60.0)
	notes["clashes"] = check.clashes
	var items: Array = check.items()
	checks["the new drum is the clash"] = items.size() == 1 and str(items[0].get("tag", "")) == "V-9" and int(items[0].get("points", 0)) > 8
	checks["the list shows it"] = check._clash_list.visible and check._clash_list.item_count == 1 and check._clash_list.get_item_text(0).begins_with("V-9 (equipment)")
	checks["the panel says how many were tested"] = check._clash_text.text.begins_with("The object that was tested has points of the cloud inside it")
	var at := Vector3.ZERO
	if items.size() == 1:
		check._clash_list.select(0)
		check._clash_list.item_selected.emit(0)
		at = check.to_window(items[0]["at"])
		checks["a click on the clash takes the view there"] = rig.target.distance_to(at) < 0.01 and check._mesh.get_surface_count() == 1
	rig.view_size = 14.0
	rig.apply()
	await _cloud_settle()
	await _grab("cloudcheck_clash")

	# a hidden volume: the stretch of the line the drum takes the place of
	checks["without the clip box there is nothing to hide"] = not check.hide_clip()
	pc.set_clip(true, AABB(Vector3(at.x - 1.2, 0.0, at.z - 1.2), Vector3(2.4, 0.0, 2.4)))
	await _wait(0.3)
	checks["the clip box makes the button ready"] = not check._hide_button.disabled
	check._hide_button.pressed.emit()
	checks["DWSIM keeps the hidden volume"] = await _until(func(): return cloud.hides.size() == 1, 20.0)
	await _wait(0.3)
	notes["hides"] = cloud.hides
	checks["the clip box goes off"] = not pc.clip_on and not pc._clip_check.button_pressed
	checks["the list has the volume"] = check._hide_pick.item_count == 1 and check._hide_pick.get_item_text(0).begins_with("Volume 1 (2.4 x 2.4 x") and not check._restore.disabled
	var mat := cloud.materials[0] as ShaderMaterial
	checks["the shader leaves the volume out"] = int(mat.get_shader_parameter("hide_count")) == 1 and (mat.get_shader_parameter("hide_centre")[0] as Vector3).distance_to(Vector3(at.x, (mat.get_shader_parameter("hide_centre")[0] as Vector3).y, at.z)) < 0.01
	await _cloud_settle()
	await _grab("cloudcheck_hidden")
	var clashed: int = seen["clashed"]
	check.check()
	await _until(func(): return seen["clashed"] > clashed, 60.0)
	checks["with the line hidden the drum is clear"] = check.items().is_empty() and check._clash_text.text.contains("is clear of the point cloud") and not check._clash_list.visible
	check._restore.pressed.emit()
	checks["Restore shows the volume again"] = await _until(func(): return cloud.hides.is_empty(), 20.0)
	await _wait(0.3)
	checks["the shader draws it again"] = int(mat.get_shader_parameter("hide_count")) == 0
	main.link.send({"type": "undo"})
	checks["the undo hides it again"] = await _until(func(): return cloud.hides.size() == 1, 20.0)
	# a volume over the bare ground beside the plant, seen from above: the hole shows in the capture
	main.link.send({"type": "cloud.hide", "id": cloud.id, "box": [8.0, -14.0, -1.0, 14.0, -8.0, 1.0], "name": "Ground"})
	checks["a second volume is kept with its name"] = await _until(func(): return cloud.hides.size() == 2, 20.0) and str(cloud.hides[1].get("name", "")) == "Ground"
	rig.set_view("Top", false)
	rig.target = Vector3(11.0, 0.0, 11.0)
	rig.view_size = 24.0
	rig.apply()
	await _cloud_settle()
	await _grab("cloudcheck_hole")
	check.restore(-1)
	await _until(func(): return cloud.hides.is_empty(), 20.0)

	# the deviation map
	rig.set_view("IsoSE", false)
	rig.fit_points(pc.corners(), main._aspect())
	rig.view_size *= 0.5
	rig.apply()
	check._range.value = 50.0
	check._compare.pressed.emit()
	checks["DWSIM writes the deviation map"] = await _until(func(): return cloud.deviation != "0" and not pc.comparing, 120.0)
	await _wait(0.5)
	notes["deviation"] = [cloud.deviation, cloud.deviation_range, cloud.deviation_against, cloud.deviation_text]
	checks["the cloud is coloured by the map"] = pc.color_mode == pc.DEVIATION and pc._color_pick.selected == pc.DEVIATION and cloud.carries.ends_with(":" + cloud.deviation)
	checks["the panel says what the map found"] = check._map_text.text.contains("points within 50 mm of the equipment of the flowsheet") and not check._clear.disabled
	checks["the map goes over 50 mm"] = absf(cloud.deviation_range - 0.05) < 1.0e-6 and cloud.deviation_against == "flowsheet"
	await _cloud_settle()
	checks["the nodes were read again with the map"] = cloud.loaded.size() > 0 and int(mat.get_shader_parameter("mode")) == pc.DEVIATION and not bool(mat.get_shader_parameter("classes"))
	await _grab("cloudcheck_deviation")

	# the rows of the panel: the centres of the controls of a row are on one line, and the panel is inside the window
	main.hud.visible = true
	for f in main._folds:
		if str(f["title"]) == "Settings":
			main._set_fold(f, true)
	var worst := 0.0
	var inside := true
	for scale in [1.0, 1.5]:
		win.size = Vector2i(1600, 1300)
		win.content_scale_factor = scale
		await _wait(0.8)
		var groups := []
		for r in check.panel.get_child(0).get_children():
			if r is HBoxContainer and (r as Control).visible:
				groups.append((r as HBoxContainer).get_children())
		var field_row: Control = pc._check_button.get_parent()
		groups.append([field_row.get_parent().get_child(field_row.get_index() - 1), pc._bridge_button, pc._check_button])
		var clip_row: Control = pc._clip_check.get_parent()
		groups.append([clip_row.get_parent().get_child(clip_row.get_index() - 1)] + clip_row.get_children())
		for g in groups:
			var centres := []
			for c in g:
				if c is Control and (c as Control).visible and (c as Control).size.y > 0.0 and not (c is Label and (c as Label).text == ""):
					centres.append((c as Control).get_global_rect().get_center().y)
			if centres.size() < 2:
				continue
			var spread := 0.0
			for y in centres:
				spread = maxf(spread, absf(y - centres[0]))
			worst = maxf(worst, spread)
			rows.append({"scale": scale, "centres": centres, "spread": spread})
		var box: Rect2 = check.panel.get_global_rect()
		var view: Vector2 = main.get_viewport().get_visible_rect().size
		inside = inside and box.position.x >= 0.0 and box.end.x <= view.x + 0.5 and box.end.y <= view.y + 0.5
		notes["panel at %d" % int(scale * 100)] = [box.position.x, box.position.y, box.end.x, box.end.y, view.x, view.y]
		await _grab("cloudcheck_panel_%d" % int(scale * 100))
	win.content_scale_factor = 1.0
	win.size = Vector2i(1400, 900)
	await _wait(0.5)
	notes["rows measured"] = rows.size()
	checks["the centres of each row of the panel are within half a pixel"] = worst <= 0.5 and rows.size() >= 16
	checks["the panel is inside the window"] = inside

	check._clear.pressed.emit()
	checks["Clear takes the map away"] = await _until(func(): return cloud.deviation == "0", 20.0)
	checks["the cloud has its colours back"] = pc.color_mode == 0 and cloud.carries.ends_with(":0")

	# the field operator starts from the scanner
	var first = check.station_at(1)
	check._station_pick.select(1)
	check._walk.pressed.emit()
	await _wait(0.5)
	var fm = main.field_mode
	checks["Walk closes the panel and enters the field"] = not check.active and not check.panel.visible and fm.active and fm.body != null
	if fm.body != null and first != null:
		var feet: Vector3 = fm.body.global_position
		notes["operator"] = [feet.x, feet.y, feet.z, first.x, first.y, first.z]
		checks["the operator stands where the scanner stood"] = Vector2(feet.x - first.x, feet.z - first.z).length() < 0.05
	await _grab("cloudcheck_walk")
	fm.leave()
	_cloud_check_end(checks, notes, rows)


func _cloud_check_end(checks: Dictionary, notes: Dictionary, rows: Array) -> void:
	var all_ok := true
	for k in checks:
		all_ok = all_ok and bool(checks[k])
	var f := FileAccess.open(out_dir.path_join("selftest_cloudcheck.json"), FileAccess.WRITE)
	f.store_string(JSON.stringify({"ok": all_ok, "driver": RenderingServer.get_current_rendering_driver_name(), "checks": checks, "notes": notes, "rows": rows}, " "))
	f.close()
	print("selftest cloudcheck: ", "passed" if all_ok else "FAILED")
	get_tree().quit()


func _cloud_bridge_end(checks: Dictionary, notes: Dictionary, rows: Array) -> void:
	var all_ok := true
	for k in checks:
		all_ok = all_ok and bool(checks[k])
	var f := FileAccess.open(out_dir.path_join("selftest_cloudbridge.json"), FileAccess.WRITE)
	f.store_string(JSON.stringify({"ok": all_ok, "driver": RenderingServer.get_current_rendering_driver_name(), "checks": checks, "notes": notes, "rows": rows}, " "))
	f.close()
	print("selftest cloudbridge: ", "passed" if all_ok else "FAILED")
	get_tree().quit()
