extends SceneTree
## Draws the pictures for the cards of a plant (tools/tree_cards.py --pictures) from its full model,
## on the graphics card, so that a model of millions of triangles needs no simplifying: the model is
## brought to its height in metres, centred and standing on y = 0, and seen from the side at
## "views" angles over half a turn (0: from +z), then from above, each against a clear background,
## with a soft light from above. Run with a window (it renders):
##
##   godot --path . -s tools/bake_cards.gd -- <model.glb> <out prefix> <height m> [views 3] [px 1024]
##
## It writes <prefix>_<k>.png for the side views, <prefix>_top.png and <prefix>.json with the height
## and the half width of the model.

func _initialize() -> void:
	_bake.call_deferred()


func _bake() -> void:
	var args := OS.get_cmdline_user_args()
	var src := args[0]
	var prefix := args[1]
	var height := float(args[2])
	var views := int(args[3]) if args.size() > 3 else 3
	var px := int(args[4]) if args.size() > 4 else 1024
	var doc := GLTFDocument.new()
	var st := GLTFState.new()
	if doc.append_from_file(src, st) != OK:
		push_error("cannot read " + src)
		quit(1)
		return
	var model: Node3D = doc.generate_scene(st)
	print("read ", src)
	var holder := Node3D.new()
	holder.add_child(model)
	# its size, then brought to the height asked, centred, on y = 0
	var box := AABB()
	var first := true
	for mi in model.find_children("*", "MeshInstance3D", true, false):
		var b: AABB = (mi as MeshInstance3D).transform * (mi as MeshInstance3D).get_aabb()
		box = b if first else box.merge(b)
		first = false
	var s := height / box.size.y
	model.scale = Vector3.ONE * s
	var c := box.get_center()
	model.position = Vector3(-c.x * s, -box.position.y * s, -c.z * s)
	var half := 0.0
	for mi in model.find_children("*", "MeshInstance3D", true, false):
		var m := (mi as MeshInstance3D).mesh
		for k in m.get_surface_count():
			var a: Array = m.surface_get_arrays(k)
			var verts: PackedVector3Array = a[Mesh.ARRAY_VERTEX]
			# every few vertices are enough to find how far the model reaches
			for i in range(0, verts.size(), maxi(1, verts.size() / 200000)):
				var w: Vector3 = model.transform * ((mi as MeshInstance3D).transform * verts[i])
				half = maxf(half, Vector2(w.x, w.z).length())
	half *= 1.02
	print("height ", height, " half width ", half)
	var vp := SubViewport.new()
	vp.transparent_bg = true
	vp.own_world_3d = true
	vp.msaa_3d = Viewport.MSAA_4X
	vp.render_target_update_mode = SubViewport.UPDATE_ALWAYS
	root.add_child(vp)
	vp.add_child(holder)
	var env := WorldEnvironment.new()
	env.environment = Environment.new()
	env.environment.background_mode = Environment.BG_CLEAR_COLOR
	env.environment.ambient_light_source = Environment.AMBIENT_SOURCE_COLOR
	env.environment.ambient_light_color = Color(1, 1, 1)
	env.environment.ambient_light_energy = 0.55
	env.environment.tonemap_mode = Environment.TONE_MAPPER_LINEAR
	vp.add_child(env)
	var sun := DirectionalLight3D.new()
	sun.light_energy = 0.75
	vp.add_child(sun)
	sun.look_at_from_position(Vector3(0.3, 0.85, 0.45), Vector3.ZERO)
	var cam := Camera3D.new()
	cam.projection = Camera3D.PROJECTION_ORTHOGONAL
	cam.near = 0.01
	cam.far = 1000.0
	vp.add_child(cam)
	cam.make_current()
	var w_px := maxi(16, int(round(px * 2.0 * half / height)))
	for k in views:
		var ang := PI * k / views
		var dir := Vector3(sin(ang), 0, cos(ang))
		vp.size = Vector2i(w_px, px)
		cam.size = height
		cam.global_position = Vector3(0, height / 2.0, 0) + dir * (half * 4.0 + 10.0)
		cam.look_at(Vector3(0, height / 2.0, 0))
		await _frames(vp)
		vp.get_texture().get_image().save_png(prefix + "_%d.png" % k)
		print("view ", k)
	vp.size = Vector2i(w_px, w_px)
	cam.size = 2.0 * half
	cam.global_position = Vector3(0, height + 10.0, 0)
	cam.look_at(Vector3.ZERO, Vector3(0, 0, -1))
	await _frames(vp)
	vp.get_texture().get_image().save_png(prefix + "_top.png")
	var f := FileAccess.open(prefix + ".json", FileAccess.WRITE)
	f.store_string(JSON.stringify({"height": height, "half_width": half, "views": views}))
	f.close()
	quit(0)


func _frames(_vp: SubViewport) -> void:
	for i in 8:
		await process_frame
