## Simplifies the mesh of a model (a glb straight from Meshy has 2 to 4 million triangles) with the
## LOD generator of Godot (meshoptimizer), and writes the level nearest a number of triangles as raw
## arrays for tools/pack_model.py: the vertex and index counts, then the positions, normals and UVs
## (float32) and the indices (int32), little-endian.
##
##   godot --headless --path . -s tools/simplify.gd -- <in.glb> <out.bin> [triangles, 20000]
extends SceneTree


func _init() -> void:
	var a := OS.get_cmdline_user_args()
	if a.size() < 2:
		printerr("usage: -s tools/simplify.gd -- <in.glb> <out.bin> [triangles]")
		quit(1)
		return
	var target := (int(a[2]) if a.size() > 2 else 20000) * 3
	var doc := GLTFDocument.new()
	var state := GLTFState.new()
	if doc.append_from_file(a[0], state) != OK or state.get_meshes().is_empty():
		printerr("cannot read ", a[0])
		quit(1)
		return
	var mesh: ImporterMesh = (state.get_meshes()[0] as GLTFMesh).mesh
	var arrays := mesh.get_surface_arrays(0)
	var best: PackedInt32Array = arrays[Mesh.ARRAY_INDEX]
	print("triangles: ", best.size() / 3)
	mesh.generate_lods(25.0, 60.0, [])
	for i in mesh.get_surface_lod_count(0):
		var idx := mesh.get_surface_lod_indices(0, i)
		if absi(idx.size() - target) < absi(best.size() - target):
			best = idx
	# only the vertices the level uses
	var pos: PackedVector3Array = arrays[Mesh.ARRAY_VERTEX]
	var nor: PackedVector3Array = arrays[Mesh.ARRAY_NORMAL]
	var uv: PackedVector2Array = arrays[Mesh.ARRAY_TEX_UV]
	var remap := PackedInt32Array()
	remap.resize(pos.size())
	remap.fill(-1)
	var p2 := PackedVector3Array()
	var n2 := PackedVector3Array()
	var u2 := PackedVector2Array()
	var i2 := PackedInt32Array()
	i2.resize(best.size())
	for k in best.size():
		var v := best[k]
		if remap[v] < 0:
			remap[v] = p2.size()
			p2.append(pos[v])
			n2.append(nor[v] if nor.size() > v else Vector3.UP)
			u2.append(uv[v] if uv.size() > v else Vector2.ZERO)
		i2[k] = remap[v]
	var f := FileAccess.open(a[1], FileAccess.WRITE)
	f.store_32(p2.size())
	f.store_32(i2.size())
	f.store_buffer(p2.to_byte_array())
	f.store_buffer(n2.to_byte_array())
	f.store_buffer(u2.to_byte_array())
	f.store_buffer(i2.to_byte_array())
	f.close()
	print("kept: ", p2.size(), " vertices, ", i2.size() / 3, " triangles")
	quit(0)
