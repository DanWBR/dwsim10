## The point clouds of the flowsheet (a laser scan of the plant), drawn as scenery to check the
## plant against. DWSIM indexes each file once into an octree in its cache (CloudOctree.cs) and the
## scene names the folder; the window reads it from there. A node of the tree holds a thinned copy
## of the points below it, and the leaves hold the cloud itself, so the window draws a cut through
## the tree: it goes down where the points of a node would show further apart than a pixel, until
## the points drawn reach the budget of the picture quality (2, 5 or 10 million). The nodes are
## read in a thread, and a node stands in for its children until they are here, so the cloud never
## shows a hole while it loads. A node goes to the video card as it is in the file (three floats
## and one RGBA value for each point), so reading it does not loop over its points.
##
## The panel rows import a cloud, take it away, show or hide it, choose what colours the points
## (the scan's colour, the intensity, the height or the class the extraction gave each point) and
## their size, ask DWSIM to find the plant in the cloud, and cut the cloud by height
## and by a box, so that one floor or one unit is seen alone.
extends Node3D

signal loaded

const SHADER := preload("res://shaders/point_cloud.gdshader")
const SETTINGS := "user://point_cloud.cfg"
## The points drawn at most, by the quality of the picture (Low, Medium, High).
const BUDGETS := [2000000, 5000000, 10000000]
const COLOR_NAMES := ["Colour", "Intensity", "Height", "Class", "Deviation"]
const DEVIATION := 4
const MOST_HIDES := 16
## The record of a node in hierarchy.bin, bytes, and the grid that thins an inner node.
const RECORD := 104
const GRID := 128.0
## A node is good enough when its points show closer together than this, pixels.
const FINE := 1.0
const UPLOADS_PER_FRAME := 16
const FILTERS := ["*.e57, *.las, *.pts, *.ptx, *.xyz, *.txt, *.asc, *.csv, *.ply ; Point clouds",
	"*.e57 ; E57", "*.las ; LAS", "*.pts, *.ptx ; Leica PTS and PTX", "*.xyz, *.txt, *.asc, *.csv ; Text", "*.ply ; PLY"]


## One cloud: its index, its nodes as hierarchy.bin has them, and the nodes on the video card.
class Cloud:
	var id := ""
	var name := ""
	var folder := ""
	var serial := 0
	var ok := false
	var alive := true
	var hidden := false
	var count := 0
	var nodes := 0
	var root := 0
	var depth := 0
	var side := 1.0
	var scale := 1.0
	## The move (metres, in the frame of the plant) and the turn (degrees) the scene gives the cloud.
	var off := [0.0, 0.0, 0.0]
	var rot := 0.0
	var origin := [0.0, 0.0, 0.0]
	var low := [0.0, 0.0, 0.0]
	var high := [0.0, 0.0, 0.0]
	var has_color := false
	var has_intensity := false
	## hierarchy.bin seen as 26 integers, 26 floats and 13 doubles for each node.
	var ints: PackedInt32Array
	var floats: PackedFloat32Array
	var doubles: PackedFloat64Array
	## From the origin of the cloud (the frame of the file, Z up) to the window.
	var xf := Transform3D()
	var box := AABB()
	## One material for each level: the spacing of its points sizes the squares.
	var materials: Array = []
	## node -> [mesh, instance, the pass that last used it, shown]
	var loaded := {}
	var failed := {}
	var loaded_points := 0
	## Opened and read by the loader thread only.
	var file: FileAccess
	## The stamp of classes.bin (the class of each point, written by an extraction), "0" without one.
	var classes := "0"
	## classes.bin and the stamp it was opened with: the loader thread's own.
	var class_file: FileAccess
	var class_stamp := "0"
	## The stamp of deviation.bin (the distance of each point to the equipment or to the plant model),
	## "0" without one; its range in metres, what it was made against and what DWSIM says of it.
	var deviation := "0"
	var deviation_range := 0.1
	var deviation_against := ""
	var deviation_text := ""
	## What the loaded nodes carry in their alpha: the stamp of the classes, and the stamp of the
	## deviation map when the cloud is coloured by it. The nodes are read again when it changes.
	var carries := "0:0"
	## The hidden volumes ({name, c, h, rot}, in the plant) and the places of the scanner ({name, at, points}).
	var hides: Array = []
	var stations: Array = []

	func level(n: int) -> int:
		return ints[n * 26]

	func points(n: int) -> int:
		return ints[n * 26 + 1]

	func child(n: int, c: int) -> int:
		return ints[n * 26 + 18 + c]

	func offset(n: int) -> int:
		return (ints[n * 26 + 3] << 32) | (ints[n * 26 + 2] & 0xFFFFFFFF)

	func centre(n: int) -> Vector3:
		return Vector3(doubles[n * 13 + 3], doubles[n * 13 + 4], doubles[n * 13 + 5])

	func local_box(n: int) -> AABB:
		var lo := Vector3(floats[n * 26 + 12], floats[n * 26 + 13], floats[n * 26 + 14])
		var hi := Vector3(floats[n * 26 + 15], floats[n * 26 + 16], floats[n * 26 + 17])
		return AABB(lo, hi - lo)

	func spacing(n: int) -> float:
		return side * scale / GRID / float(1 << level(n))

	func leaf(n: int) -> bool:
		for c in 8:
			if ints[n * 26 + 18 + c] >= 0:
				return false
		return true

	## Reads index.json and hierarchy.bin; false when the folder does not hold a cache this window reads.
	func open() -> bool:
		var text := FileAccess.get_file_as_string(folder.path_join("index.json"))
		var index = JSON.parse_string(text) if text != "" else null
		if not (index is Dictionary) or int(index.get("v", 0)) != 1:
			return false
		var h := FileAccess.get_file_as_bytes(folder.path_join("hierarchy.bin"))
		nodes = int(index.get("nodes", 0))
		if nodes <= 0 or h.size() != nodes * RECORD or not FileAccess.file_exists(folder.path_join("points.bin")):
			return false
		ints = h.to_int32_array()
		floats = h.to_float32_array()
		doubles = h.to_float64_array()
		root = int(index.get("root", 0))
		depth = int(index.get("depth", 0))
		side = float(index.get("side", 1.0))
		count = int(index.get("count", 0))
		has_color = bool(index.get("color", false))
		has_intensity = bool(index.get("intensity", false))
		for k in 3:
			origin[k] = float(index["origin"][k])
			low[k] = float(index["min"][k])
			high[k] = float(index["max"][k])
		ok = root >= 0 and root < nodes
		return ok

	## The placement the scene gives (scale, the turn about the vertical in degrees, the move in
	## metres, in the frame of the plant): the plant's (x, y, z) is the window's (x, z, -y). The
	## origin of the cloud is placed with doubles, because site coordinates are large numbers.
	func place(s: float, turn: float, move: Array) -> void:
		scale = s
		rot = turn
		off = [float(move[0]), float(move[1]), float(move[2])]
		var a := deg_to_rad(rot)
		var c := cos(a)
		var sn := sin(a)
		var px: float = c * origin[0] * s - sn * origin[1] * s + float(off[0])
		var py: float = sn * origin[0] * s + c * origin[1] * s + float(off[1])
		var pz: float = origin[2] * s + float(off[2])
		var basis := Basis(Vector3(s * c, 0.0, -s * sn), Vector3(-s * sn, 0.0, -s * c), Vector3(0.0, s, 0.0))
		xf = Transform3D(basis, Vector3(px, pz, -py))
		var lo := Vector3(low[0] - origin[0], low[1] - origin[1], low[2] - origin[2])
		var hi := Vector3(high[0] - origin[0], high[1] - origin[1], high[2] - origin[2])
		box = xf * AABB(lo, hi - lo)
		for n in loaded.keys():
			RenderingServer.instance_set_transform(loaded[n][1], Transform3D(xf.basis, xf * centre(n)))
		for l in materials.size():
			(materials[l] as ShaderMaterial).set_shader_parameter("spacing", side * scale / GRID / float(1 << l))

	func release(n: int) -> void:
		var e: Array = loaded[n]
		RenderingServer.free_rid(e[1])
		RenderingServer.free_rid(e[0])
		loaded_points -= points(n)
		loaded.erase(n)

	func release_all() -> void:
		for n in loaded.keys():
			release(n)
		alive = false


var main: Node
var clouds: Array = []
var status := ""
var progress := -1.0
## What colours the points (COLOR_NAMES) and the size of a point, pixels.
var color_mode := 0
var point_size := 2.0
var height_cut := false
## The cut by height, as parts of the height of the clouds (0 the lowest point, 1 the highest).
var cut_low := 0.0
var cut_high := 1.0
var clip_on := false
## The box that cuts the clouds on the ground (the window's X and Z); its height is not used.
var clip_box := AABB(Vector3(-10, 0, -10), Vector3(20, 0, 20))
## What the last pass drew, for the status line and the checks.
var drawn_points := 0
var drawn_nodes := 0
var waiting := 0

var _serial := 0
var _pass := 0
var _dirty := true
var _view_sig := ""
var _next_look := 0
var _thread: Thread
var _mutex := Mutex.new()
var _sem := Semaphore.new()
var _quit := false
var _requests: Array = []
var _results: Array = []
var _taken := {}
# the queue of the pass: the nodes to look at, the one with the widest spacing on the screen first
var _he := PackedFloat32Array()
var _hc := PackedInt32Array()
var _hn := PackedInt32Array()

var _rows: Array = []
var _pick: OptionButton
var _show_box: CheckBox
var _remove_button: Button
var _measure_button: Button
var _extract_button: Button
var _bridge_button: Button
var _check_button: Button
var _clip_check: CheckBox
## True while DWSIM writes a deviation map.
var comparing := false
var _replace_dialog: ConfirmationDialog
## True while DWSIM looks for the plant in a cloud.
var extracting := false
var _review_due := false
var _color_pick: OptionButton
var _low_label: Label
var _high_label: Label
var _dialog: FileDialog


func _ready() -> void:
	_load_settings()
	_thread = Thread.new()
	_thread.start(_work)


func _exit_tree() -> void:
	_mutex.lock()
	_quit = true
	_mutex.unlock()
	_sem.post()
	if _thread != null:
		_thread.wait_to_finish()
	for c in clouds:
		(c as Cloud).release_all()
	clouds.clear()


func has_clouds() -> bool:
	return not clouds.is_empty()


## True when every node the view asks for is drawn (nothing is being read).
func settled() -> bool:
	return not _dirty and waiting == 0


## The clouds the scene names (an array, or null): opens the new ones, takes away those that are
## gone, and moves or hides the ones whose placement or choice changed.
func set_info(list) -> void:
	var wanted: Array = list if list is Array else []
	var keep := {}
	for w in wanted:
		if not (w is Dictionary):
			continue
		var id := str(w.get("id", ""))
		var f = w.get("folder")
		var folder: String = str(f) if f != null else ""
		var cloud: Cloud = null
		for c in clouds:
			if (c as Cloud).id == id:
				cloud = c
		if cloud != null and cloud.folder != folder:
			cloud.release_all()
			clouds.erase(cloud)
			cloud = null
		if cloud == null:
			cloud = Cloud.new()
			cloud.id = id
			cloud.folder = folder
			_serial += 1
			cloud.serial = _serial
			if folder != "" and cloud.open():
				for l in cloud.depth + 2:
					var m := ShaderMaterial.new()
					m.shader = SHADER
					cloud.materials.append(m)
			clouds.append(cloud)
		cloud.name = str(w.get("name", ""))
		cloud.hidden = bool(w.get("hidden", false))
		cloud.classes = str(int(w.get("classes", 0)))
		cloud.deviation = str(int(w.get("deviation", 0)))
		cloud.deviation_range = maxf(float(w.get("deviationRange", 0.1)), 0.001)
		cloud.deviation_against = str(w.get("deviationAgainst", "")) if w.get("deviationAgainst") != null else ""
		cloud.deviation_text = str(w.get("deviationText", "")) if w.get("deviationText") != null else ""
		var hides = w.get("hides")
		cloud.hides = hides if hides is Array else []
		var stations = w.get("stations")
		cloud.stations = stations if stations is Array else []
		_restamp(cloud)
		if cloud.count == 0:
			cloud.count = int(w.get("count", 0))
		if cloud.ok:
			var off = w.get("off")
			cloud.place(float(w.get("scale", 1.0)), float(w.get("rot", 0.0)), off if off is Array and off.size() == 3 else [0.0, 0.0, 0.0])
		keep[id] = true
	for c in clouds.duplicate():
		if not keep.has((c as Cloud).id):
			(c as Cloud).release_all()
			clouds.erase(c)
	_apply_uniforms()
	_refresh_rows()
	_dirty = true
	if main != null and main.get("cloud_tools") != null and main.cloud_tools != null:
		main.cloud_tools.sync_place()
	loaded.emit()


## The corners of the boxes of the clouds on show, for the view to take them in.
func corners() -> PackedVector3Array:
	var pts := PackedVector3Array()
	for c in clouds:
		var cloud := c as Cloud
		if cloud.ok and not cloud.hidden:
			for i in 8:
				pts.append(cloud.box.get_endpoint(i))
	return pts


## The lowest and the highest point of the clouds on show (the window's Y).
func heights() -> Vector2:
	var lo := INF
	var hi := -INF
	for c in clouds:
		var cloud := c as Cloud
		if cloud.ok and not cloud.hidden:
			lo = minf(lo, cloud.box.position.y)
			hi = maxf(hi, cloud.box.end.y)
	return Vector2(0.0, 10.0) if lo > hi else Vector2(lo, hi)


func _budget() -> int:
	var q := 1
	if main != null and main.get("surroundings") != null and main.surroundings != null:
		q = clampi(int(main.surroundings.quality), 0, BUDGETS.size() - 1)
	return BUDGETS[q]


## What cuts the clouds now: the box on the ground and the heights, as two corners.
func _clip() -> Array:
	var lo := Vector3(-1.0e9, -1.0e9, -1.0e9)
	var hi := Vector3(1.0e9, 1.0e9, 1.0e9)
	if clip_on:
		lo.x = clip_box.position.x
		lo.z = clip_box.position.z
		hi.x = clip_box.end.x
		hi.z = clip_box.end.z
	if height_cut:
		var h := heights()
		lo.y = lerpf(h.x, h.y, minf(cut_low, cut_high)) - 0.001
		hi.y = lerpf(h.x, h.y, maxf(cut_low, cut_high)) + 0.001
	return [lo, hi]


## What the nodes of a cloud have to carry now; the loaded ones are let go when it changed, and
## the loader reads them again with the class or the deviation of each point.
func _restamp(cloud: Cloud) -> void:
	var want := cloud.classes + ":" + (cloud.deviation if color_mode == DEVIATION else "0")
	if want == cloud.carries:
		return
	_mutex.lock()
	cloud.carries = want
	_mutex.unlock()
	for n in cloud.loaded.keys():
		cloud.release(n)
	_dirty = true


func _apply_uniforms() -> void:
	var h := heights()
	var clip := _clip()
	for c in clouds:
		var centres := PackedVector3Array()
		var halves := PackedVector3Array()
		var turns := PackedVector2Array()
		for hide in (c as Cloud).hides:
			if not (hide is Dictionary) or centres.size() >= MOST_HIDES:
				continue
			var hc = hide.get("c")
			var hh = hide.get("h")
			if not (hc is Array and hh is Array and hc.size() == 3 and hh.size() == 3):
				continue
			# the plant's (x, y, z) is the window's (x, z, -y)
			centres.append(Vector3(float(hc[0]), float(hc[2]), -float(hc[1])))
			halves.append(Vector3(float(hh[0]), float(hh[2]), float(hh[1])))
			var a := deg_to_rad(float(hide.get("rot", 0.0)))
			turns.append(Vector2(cos(a), sin(a)))
		var shown := centres.size()
		centres.resize(MOST_HIDES)
		halves.resize(MOST_HIDES)
		turns.resize(MOST_HIDES)
		for m in (c as Cloud).materials:
			var mat := m as ShaderMaterial
			mat.set_shader_parameter("hide_count", shown)
			mat.set_shader_parameter("hide_centre", centres)
			mat.set_shader_parameter("hide_half", halves)
			mat.set_shader_parameter("hide_turn", turns)
			mat.set_shader_parameter("point_size", point_size)
			mat.set_shader_parameter("mode", color_mode)
			mat.set_shader_parameter("classes", (c as Cloud).classes != "0" and color_mode != DEVIATION)
			mat.set_shader_parameter("height_low", h.x)
			mat.set_shader_parameter("height_high", h.y)
			mat.set_shader_parameter("clip_low", clip[0])
			mat.set_shader_parameter("clip_high", clip[1])
	_dirty = true


# --- the cut through the trees -----------------------------------------------------------------

func _process(_delta: float) -> void:
	_take_results()
	if _review_due:
		_open_review()
	if clouds.is_empty():
		return
	var cam := get_viewport().get_camera_3d()
	if cam == null:
		return
	var size := get_viewport().get_visible_rect().size
	var sig := "%s|%s|%d|%.4f|%.3f|%d" % [str(cam.global_transform), str(size), cam.projection, cam.size, cam.fov, _budget()]
	if sig != _view_sig:
		_view_sig = sig
		_dirty = true
	var now := Time.get_ticks_msec()
	if _dirty and now >= _next_look:
		_next_look = now + 50
		_dirty = false
		_look(cam, size)


func _push(err: float, c: int, n: int) -> void:
	var i := _he.size()
	_he.append(err)
	_hc.append(c)
	_hn.append(n)
	while i > 0:
		var p := (i - 1) >> 1
		if _he[p] >= _he[i]:
			break
		_swap(p, i)
		i = p


func _swap(a: int, b: int) -> void:
	var e := _he[a]
	_he[a] = _he[b]
	_he[b] = e
	var c := _hc[a]
	_hc[a] = _hc[b]
	_hc[b] = c
	var n := _hn[a]
	_hn[a] = _hn[b]
	_hn[b] = n


## Takes the widest node off the queue into _top.
var _top_err := 0.0
var _top_cloud := 0
var _top_node := 0


func _pop() -> void:
	_top_err = _he[0]
	_top_cloud = _hc[0]
	_top_node = _hn[0]
	var last := _he.size() - 1
	_swap(0, last)
	_he.resize(last)
	_hc.resize(last)
	_hn.resize(last)
	var i := 0
	while true:
		var l := 2 * i + 1
		var r := l + 1
		var big := i
		if l < last and _he[l] > _he[big]:
			big = l
		if r < last and _he[r] > _he[big]:
			big = r
		if big == i:
			break
		_swap(i, big)
		i = big


## Whether a box may show: inside the camera's planes and inside the cut.
func _shows(box: AABB, planes: Array, clip: Array) -> bool:
	var lo: Vector3 = clip[0]
	var hi: Vector3 = clip[1]
	if box.end.x < lo.x or box.end.y < lo.y or box.end.z < lo.z or box.position.x > hi.x or box.position.y > hi.y or box.position.z > hi.z:
		return false
	for p in planes:
		var plane: Plane = p
		if plane.is_point_over(box.get_support(-plane.normal)):
			return false
	return true


## How far apart the points of a node show, pixels.
func _spread(cloud: Cloud, n: int, box: AABB, eye: Vector3, parallel: bool, pixels: float) -> float:
	if parallel:
		return cloud.spacing(n) * pixels
	var near := eye.clamp(box.position, box.end)
	return cloud.spacing(n) * pixels / maxf(near.distance_to(eye), 0.5)


## Chooses the nodes to draw for this view and asks the thread for the ones that are missing.
func _look(cam: Camera3D, size: Vector2) -> void:
	_pass += 1
	var planes := cam.get_frustum()
	var clip := _clip()
	var parallel := cam.projection == Camera3D.PROJECTION_ORTHOGONAL
	var pixels: float = size.y / maxf(cam.size, 0.001) if parallel else size.y / (2.0 * tan(deg_to_rad(cam.fov) * 0.5))
	var eye := cam.global_position
	var budget := _budget()
	var total := 0
	var want: Array = []
	_he.resize(0)
	_hc.resize(0)
	_hn.resize(0)
	for ci in clouds.size():
		var cloud := clouds[ci] as Cloud
		if not cloud.ok or cloud.hidden:
			continue
		var box := cloud.xf * cloud.local_box(cloud.root)
		if not _shows(box, planes, clip):
			continue
		_push(_spread(cloud, cloud.root, box, eye, parallel, pixels), ci, cloud.root)
		total += cloud.points(cloud.root)
	drawn_points = 0
	drawn_nodes = 0
	while _he.size() > 0:
		_pop()
		var cloud := clouds[_top_cloud] as Cloud
		var n := _top_node
		var here := cloud.points(n)
		var open := false
		if _top_err > FINE and not cloud.leaf(n):
			# the children that show; the node opens when all of them are here and fit the budget
			var kids: Array = []
			var sum := 0
			var ready := true
			for c in 8:
				var k := cloud.child(n, c)
				if k < 0:
					continue
				var kb := cloud.xf * cloud.local_box(k)
				if not _shows(kb, planes, clip):
					continue
				kids.append([k, kb])
				sum += cloud.points(k)
				if not cloud.loaded.has(k):
					ready = false
			if total - here + sum <= budget:
				if ready:
					open = true
					total += sum - here
					for kid in kids:
						_push(_spread(cloud, kid[0], kid[1], eye, parallel, pixels), _top_cloud, kid[0])
					# a node above the ones drawn stays, so that it stands in for them at once when the view moves
					if cloud.loaded.has(n):
						cloud.loaded[n][2] = _pass
				else:
					for kid in kids:
						if not cloud.loaded.has(kid[0]) and not cloud.failed.has(kid[0]):
							want.append([_top_err, cloud, kid[0]])
		if open:
			continue
		if cloud.loaded.has(n):
			var e: Array = cloud.loaded[n]
			e[2] = _pass
			_drawn_now[(cloud.serial << 32) | n] = true
			if not e[3]:
				e[3] = true
				RenderingServer.instance_set_visible(e[1], true)
			drawn_points += here
			drawn_nodes += 1
		elif not cloud.failed.has(n):
			want.append([_top_err + 1.0e6, cloud, n])
	# the nodes that are not in the cut are hidden, and the oldest of them make room
	var held := 0
	for c in clouds:
		var cloud := c as Cloud
		held += cloud.loaded_points
		for n in cloud.loaded.keys():
			var e: Array = cloud.loaded[n]
			if e[3] and not _drawn_now.has((cloud.serial << 32) | n):
				e[3] = false
				RenderingServer.instance_set_visible(e[1], false)
	_drawn_now.clear()
	if held > budget * 2:
		var old: Array = []
		for c in clouds:
			var cloud := c as Cloud
			for n in cloud.loaded.keys():
				if cloud.loaded[n][2] != _pass:
					old.append([cloud.loaded[n][2], cloud, n])
		old.sort_custom(func(a, b): return a[0] < b[0])
		for o in old:
			if held <= budget * 2:
				break
			held -= (o[1] as Cloud).points(o[2])
			(o[1] as Cloud).release(o[2])
	want.sort_custom(func(a, b): return a[0] > b[0])
	_mutex.lock()
	_requests.clear()
	for w in want:
		var key: int = ((w[1] as Cloud).serial << 32) | int(w[2])
		if not _taken.has(key):
			_requests.append([w[1], w[2], key])
	waiting = _requests.size() + _taken.size()
	_mutex.unlock()
	if not want.is_empty():
		_sem.post()


## The nodes drawn in this pass (a node that opened is kept on the video card but not shown).
var _drawn_now := {}


# --- reading the nodes ---------------------------------------------------------------------------

## The loader thread: reads the nodes asked for, the most wanted first, and hands them over.
func _work() -> void:
	while true:
		_sem.wait()
		while true:
			_mutex.lock()
			if _quit:
				_mutex.unlock()
				return
			var r = null
			var carries := "0:0"
			if not _requests.is_empty():
				r = _requests.pop_front()
				_taken[r[2]] = true
				carries = (r[0] as Cloud).carries
			_mutex.unlock()
			if r == null:
				break
			var cloud: Cloud = r[0]
			var n: int = r[1]
			var count := cloud.points(n)
			var xyz := PackedByteArray()
			var rgba := PackedByteArray()
			if cloud.file == null:
				cloud.file = FileAccess.open(cloud.folder.path_join("points.bin"), FileAccess.READ)
			if cloud.file != null and count > 0:
				cloud.file.seek(cloud.offset(n))
				xyz = cloud.file.get_buffer(count * 12)
				rgba = cloud.file.get_buffer(count * 4)
			var stamp := carries.get_slice(":", 0)
			var dev := carries.get_slice(":", 1)
			if stamp != cloud.class_stamp:
				cloud.class_stamp = stamp
				cloud.class_file = FileAccess.open(cloud.folder.path_join("classes.bin"), FileAccess.READ) if stamp != "0" else null
			if dev != "0" and rgba.size() == count * 4:
				# coloured by the deviation: it takes the whole alpha, and 255 says the point is far from the reference.
				# The file is opened for this node only, so that DWSIM can write the map again or take it away.
				var far := PackedByteArray()
				var dev_file := FileAccess.open(cloud.folder.path_join("deviation.bin"), FileAccess.READ)
				if dev_file != null:
					dev_file.seek(cloud.offset(n) / 16)
					far = dev_file.get_buffer(count)
					dev_file.close()
				var measured := far.size() == count
				for i in count:
					rgba[i * 4 + 3] = far[i] if measured else 255
			elif stamp != "0" and rgba.size() == count * 4:
				# the class goes in the three low bits of the alpha, and the intensity keeps the other five
				var kinds := PackedByteArray()
				if cloud.class_file != null:
					cloud.class_file.seek(cloud.offset(n) / 16)
					kinds = cloud.class_file.get_buffer(count)
				var known := kinds.size() == count
				for i in count:
					rgba[i * 4 + 3] = (rgba[i * 4 + 3] & 0xF8) | ((kinds[i] & 7) if known else 0)
			_mutex.lock()
			_results.append([cloud, n, xyz, rgba, r[2], carries])
			_mutex.unlock()


## Puts the nodes the thread read on the video card, a few in each frame.
func _take_results() -> void:
	for i in UPLOADS_PER_FRAME:
		_mutex.lock()
		var r = _results.pop_front() if not _results.is_empty() else null
		if r != null:
			_taken.erase(r[4])
		_mutex.unlock()
		if r == null:
			return
		_dirty = true
		var cloud: Cloud = r[0]
		var n: int = r[1]
		if not cloud.alive or cloud.loaded.has(n) or r[5] != cloud.carries:
			continue
		var count := cloud.points(n)
		var xyz: PackedByteArray = r[2]
		var rgba: PackedByteArray = r[3]
		if count <= 0 or xyz.size() != count * 12 or rgba.size() != count * 4:
			cloud.failed[n] = true
			continue
		var mesh := RenderingServer.mesh_create()
		RenderingServer.mesh_add_surface(mesh, {
			"primitive": RenderingServer.PRIMITIVE_POINTS,
			"format": RenderingServer.ARRAY_FORMAT_VERTEX | RenderingServer.ARRAY_FORMAT_COLOR | RenderingServer.ARRAY_FLAG_FORMAT_CURRENT_VERSION,
			"vertex_data": xyz, "attribute_data": rgba, "vertex_count": count,
			"aabb": AABB(cloud.local_box(n).position - cloud.centre(n), cloud.local_box(n).size)})
		var level := mini(cloud.level(n), cloud.materials.size() - 1)
		RenderingServer.mesh_surface_set_material(mesh, 0, (cloud.materials[level] as ShaderMaterial).get_rid())
		var inst := RenderingServer.instance_create2(mesh, get_world_3d().scenario)
		RenderingServer.instance_set_transform(inst, Transform3D(cloud.xf.basis, cloud.xf * cloud.centre(n)))
		RenderingServer.instance_geometry_set_cast_shadows_setting(inst, RenderingServer.SHADOW_CASTING_SETTING_OFF)
		RenderingServer.instance_set_visible(inst, false)
		cloud.loaded[n] = [mesh, inst, _pass, false]
		cloud.loaded_points += count


# --- the settings and the rows in the environment panel ------------------------------------------

func _load_settings() -> void:
	var cfg := ConfigFile.new()
	if cfg.load(SETTINGS) != OK:
		return
	color_mode = clampi(int(cfg.get_value("cloud", "color", color_mode)), 0, COLOR_NAMES.size() - 1)
	point_size = clampf(float(cfg.get_value("cloud", "point_size", point_size)), 1.0, 6.0)


func _save_settings() -> void:
	var cfg := ConfigFile.new()
	cfg.set_value("cloud", "color", color_mode)
	cfg.set_value("cloud", "point_size", point_size)
	cfg.save(SETTINGS)


func set_color_mode(m: int) -> void:
	color_mode = clampi(m, 0, COLOR_NAMES.size() - 1)
	if _color_pick != null:
		_color_pick.select(color_mode)
	for c in clouds:
		_restamp(c)
	_apply_uniforms()


func set_point_size(s: float) -> void:
	point_size = clampf(s, 1.0, 6.0)
	_apply_uniforms()


## Cuts the clouds by height: low and high as parts of their height (0 to 1).
func set_height_cut(on: bool, low: float, high: float) -> void:
	height_cut = on
	cut_low = clampf(low, 0.0, 1.0)
	cut_high = clampf(high, 0.0, 1.0)
	_apply_uniforms()
	_refresh_rows()


## Cuts the clouds on the ground by a box (its X and Z in the window).
func set_clip(on: bool, box: AABB) -> void:
	clip_on = on
	clip_box = box
	if _clip_check != null:
		_clip_check.set_pressed_no_signal(on)
	_apply_uniforms()


## The clip box as a box of the plant (its two corners, six lengths, Z up), for DWSIM to hide what
## is in it: the box on the ground, between the heights of the cut or over the whole height of
## the clouds. Empty when the clip box is off.
func clip_in_plant() -> Array:
	if not clip_on or clip_box.size.x <= 0.0 or clip_box.size.z <= 0.0:
		return []
	var h := heights()
	var low := h.x - 0.5
	var high := h.y + 0.5
	if height_cut:
		low = lerpf(h.x, h.y, minf(cut_low, cut_high))
		high = lerpf(h.x, h.y, maxf(cut_low, cut_high))
	return [clip_box.position.x, -clip_box.end.z, low, clip_box.end.x, -clip_box.position.z, high]


## The cloud the rows act on: the one picked in the list.
func picked() -> Cloud:
	if clouds.is_empty():
		return null
	var i := _pick.selected if _pick != null else 0
	return clouds[clampi(i, 0, clouds.size() - 1)]


func add_rows(g: GridContainer, owner_main: Node) -> void:
	main = owner_main
	_label(g, "Point cloud", false)
	var row := _row(g, false)
	var imp := Button.new()
	imp.text = "Import..."
	imp.focus_mode = Control.FOCUS_NONE
	imp.tooltip_text = "Adds a point cloud of the plant (a laser scan in E57, LAS, PTS, PTX, XYZ or PLY) to check the plant against. DWSIM indexes the file once; the cloud stays in its own file and the flowsheet keeps a reference to it."
	imp.pressed.connect(_ask_file)
	row.add_child(imp)
	_remove_button = Button.new()
	_remove_button.text = "Remove"
	_remove_button.focus_mode = Control.FOCUS_NONE
	_remove_button.tooltip_text = "The flowsheet stops using the point cloud picked below (Ctrl+Z brings it back). Its file stays where it is."
	_remove_button.pressed.connect(func():
		var c := picked()
		if c != null and main.link != null:
			main.link.send({"type": "cloud.remove", "id": c.id}))
	row.add_child(_remove_button)
	_measure_button = Button.new()
	_measure_button.text = "Measure"
	_measure_button.focus_mode = Control.FOCUS_NONE
	_measure_button.tooltip_text = "Opens the measuring on the cloud: points, distances and angles, the diameter of a pipe or of a shell from a click, a line followed through its bends, and a unit operation made from what was measured."
	_measure_button.pressed.connect(func(): main.cloud_tools.toggle())
	row.add_child(_measure_button)
	_extract_button = Button.new()
	_extract_button.text = "Find plant"
	_extract_button.focus_mode = Control.FOCUS_NONE
	_extract_button.tooltip_text = "DWSIM looks for the plant in the cloud picked below: the ground, walls and platforms, the pipes joined into lines, vessels, columns and spheres. What it finds opens in the review of the plant model, where you accept what each piece of equipment stands for; the simulation is not changed. While it runs, this button cancels it."
	_extract_button.pressed.connect(_ask_extract)
	row.add_child(_extract_button)

	_label(g, "Field data")
	row = _row(g)
	_bridge_button = Button.new()
	_bridge_button.text = "To the simulation..."
	_bridge_button.focus_mode = Control.FOCUS_NONE
	_bridge_button.tooltip_text = "Opens what Find plant found beside what the flowsheet has: a line of the field gives the hydraulic profile of a Pipe Segment (you choose the schedule), and a piece of equipment gives its diameter, length, orientation and elevation. DWSIM writes to an object only what you accept."
	_bridge_button.pressed.connect(func(): main.cloud_bridge.toggle())
	row.add_child(_bridge_button)
	_check_button = Button.new()
	_check_button.text = "Existing plant..."
	_check_button.focus_mode = Control.FOCUS_NONE
	_check_button.tooltip_text = "Opens the checks of an existing plant against its scan: volumes of the cloud to hide (what was demolished), the deviation map (each point coloured by its distance to the equipment or to the plant model), the new equipment and lines that have points of the cloud inside them, and the places where the scanner stood."
	_check_button.pressed.connect(func(): main.cloud_check.toggle())
	row.add_child(_check_button)

	_label(g, "Cloud")
	row = _row(g)
	_pick = OptionButton.new()
	_pick.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	_pick.focus_mode = Control.FOCUS_NONE
	_pick.clip_text = true
	_pick.custom_minimum_size = Vector2(90, 0)
	_pick.tooltip_text = "The point cloud that Remove and the show box act on."
	_pick.item_selected.connect(func(_i):
		_refresh_rows()
		main.cloud_tools.sync_place())
	row.add_child(_pick)
	_show_box = _check("show", true, "Shows the point cloud. The flowsheet keeps the choice.", func(on):
		var c := picked()
		if c == null or c.hidden == not on:
			return
		c.hidden = not on
		_dirty = true
		if main.link != null:
			main.link.send({"type": "cloud.show", "id": c.id, "hidden": not on}))
	row.add_child(_show_box)

	_label(g, "Cloud colour")
	row = _row(g)
	_color_pick = OptionButton.new()
	_color_pick.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	_color_pick.focus_mode = Control.FOCUS_NONE
	for n in COLOR_NAMES:
		_color_pick.add_item(n)
	_color_pick.select(color_mode)
	_color_pick.tooltip_text = "What colours the points: the colour the scanner took, the intensity of the return (grey), the height (blue at the bottom, red at the top), or the class Find plant gave each point (ground brown, walls and platforms grey, pipes green, shells blue, spheres violet, bodies orange, fittings yellow; dark grey for what it left), or the deviation map made under Existing plant (blue on the equipment, red at the range of the map, grey beyond it)."
	_color_pick.item_selected.connect(func(i):
		set_color_mode(i)
		_save_settings())
	row.add_child(_color_pick)

	_label(g, "Point size")
	row = _row(g)
	var size_label := _value_label("%.1f px" % point_size)
	row.add_child(_slider(1.0, 6.0, 0.5, point_size, "The size of a point on the screen. The points grow up to four times this size where the view is close, so that surfaces close up.", func(v):
		set_point_size(v)
		size_label.text = "%.1f px" % v
		_save_settings()))
	row.add_child(size_label)

	_label(g, "Cut below")
	row = _row(g)
	_low_label = _value_label("")
	row.add_child(_slider(0.0, 1.0, 0.01, cut_low, "Leaves out the points below this height, so that a floor or the ground is seen without what is under it.", func(v):
		set_height_cut(v > 0.0 or cut_high < 1.0, v, cut_high)))
	row.add_child(_low_label)
	_label(g, "Cut above")
	row = _row(g)
	_high_label = _value_label("")
	row.add_child(_slider(0.0, 1.0, 0.01, cut_high, "Leaves out the points above this height, so that what is under a pipe rack or a roof is seen.", func(v):
		set_height_cut(cut_low > 0.0 or v < 1.0, cut_low, v)))
	row.add_child(_high_label)

	_label(g, "Clip box")
	row = _row(g)
	_clip_check = _check("on", clip_on, "Shows only the points inside a box on the ground.", func(on):
		set_clip(on, clip_box))
	row.add_child(_clip_check)
	var around := Button.new()
	around.text = "Around selection"
	around.focus_mode = Control.FOCUS_NONE
	around.tooltip_text = "Puts the clip box round the selected items, with 2 m to spare; with nothing selected, round the middle of the view."
	around.pressed.connect(func():
		set_clip(true, main.cloud_clip_box()))
	row.add_child(around)
	_refresh_rows()


## A row of the panel; the rows that only matter with a cloud are hidden without one.
func _row(g: GridContainer, with_cloud := true) -> HBoxContainer:
	var row := HBoxContainer.new()
	row.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	g.add_child(row)
	if with_cloud:
		_rows.append(row)
	return row


func _label(parent: Control, text: String, with_cloud := true) -> void:
	var l := Label.new()
	l.text = text
	l.add_theme_color_override("font_color", Color(0.27, 0.32, 0.38))
	parent.add_child(l)
	if with_cloud:
		_rows.append(l)


func _value_label(text: String) -> Label:
	var l := Label.new()
	l.text = text
	l.add_theme_color_override("font_color", Color(0.11, 0.15, 0.2))
	l.custom_minimum_size = Vector2(52, 0)
	return l


func _slider(low: float, high: float, step: float, value: float, tip: String, changed: Callable) -> HSlider:
	var s := HSlider.new()
	s.min_value = low
	s.max_value = high
	s.step = step
	s.value = value
	s.custom_minimum_size = Vector2(90, 0)
	s.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	s.size_flags_vertical = Control.SIZE_SHRINK_CENTER
	s.focus_mode = Control.FOCUS_NONE
	s.tooltip_text = tip
	s.value_changed.connect(changed)
	return s


func _check(text: String, on: bool, tip: String, toggled: Callable) -> CheckBox:
	var c := CheckBox.new()
	c.text = text
	c.button_pressed = on
	c.focus_mode = Control.FOCUS_NONE
	c.tooltip_text = tip
	c.add_theme_color_override("font_color", Color(0.11, 0.15, 0.2))
	c.toggled.connect(toggled)
	return c


func _refresh_rows() -> void:
	if _pick == null:
		return
	var any := not clouds.is_empty()
	for r in _rows:
		(r as Control).visible = any
	_remove_button.disabled = not any
	_measure_button.disabled = not any
	_extract_button.disabled = not any
	_bridge_button.disabled = not any
	_check_button.disabled = not any
	_extract_button.text = "Cancel" if extracting else "Find plant"
	var was := _pick.selected
	_pick.clear()
	for c in clouds:
		_pick.add_item((c as Cloud).name)
	if any:
		_pick.select(clampi(was, 0, clouds.size() - 1))
		_show_box.set_pressed_no_signal(not picked().hidden)
	var h := heights()
	_low_label.text = "%.1f m" % (snappedf(lerpf(h.x, h.y, cut_low), 0.1) + 0.0)
	_high_label.text = "%.1f m" % (snappedf(lerpf(h.x, h.y, cut_high), 0.1) + 0.0)


func _ask_file() -> void:
	if main.link == null or main.link.state != "connected":
		main._show_toast("Open the 3D window from DWSIM to import a point cloud.")
		return
	if _dialog == null:
		_dialog = FileDialog.new()
		_dialog.use_native_dialog = true
		_dialog.access = FileDialog.ACCESS_FILESYSTEM
		_dialog.file_mode = FileDialog.FILE_MODE_OPEN_FILE
		_dialog.title = "Import a point cloud of the plant"
		_dialog.filters = PackedStringArray(FILTERS)
		_dialog.file_selected.connect(func(path: String):
			main.link.send({"type": "cloud.import", "path": path}))
		add_child(_dialog)
	_dialog.popup_centered(Vector2i(900, 600))


## What the status line says of the clouds: "point cloud site.e57 (12.4 M points)".
func summary() -> String:
	if clouds.is_empty():
		return ""
	var parts: Array = []
	for c in clouds:
		var cloud := c as Cloud
		var t := tr("%s (%s points)")
		if not cloud.ok:
			t = tr("%s (%s points, being prepared)") if cloud.folder == "" else tr("%s (%s points, not on this computer)")
		elif cloud.hidden:
			t = tr("%s (%s points, hidden)")
		parts.append(t % [cloud.name, _millions(cloud.count)])
	return (tr("point cloud %s") if clouds.size() == 1 else tr("point clouds %s")) % ", ".join(parts)


static func _millions(n: int) -> String:
	if n >= 1000000:
		return "%.1f M" % (n / 1.0e6)
	if n >= 1000:
		return "%.0f k" % (n / 1.0e3)
	return str(n)


## Asks DWSIM to find the plant in the picked cloud, or to stop looking when it is at it. A plant
## model that did not come from a cloud is replaced only after the user says so.
func _ask_extract() -> void:
	if main.link == null or main.link.state != "connected":
		main._show_toast("Open the 3D window from DWSIM to find the plant in a point cloud.")
		return
	if extracting:
		main.link.send({"type": "cloud.extract", "cancel": true})
		return
	var c := picked()
	if c == null:
		return
	var model := str(main.plant_model.info.get("name", "")) if main.get("plant_model") != null and main.plant_model != null else ""
	if model == "" or model.to_lower().ends_with(".dwcloud"):
		main.link.send({"type": "cloud.extract", "id": c.id})
		return
	if _replace_dialog == null:
		_replace_dialog = ConfirmationDialog.new()
		_replace_dialog.title = "Find the plant in the point cloud"
		_replace_dialog.ok_button_text = "Replace"
		_replace_dialog.confirmed.connect(func():
			var cloud := picked()
			if cloud != null:
				main.link.send({"type": "cloud.extract", "id": cloud.id, "replace": true}))
		add_child(_replace_dialog)
	_replace_dialog.dialog_text = tr("The flowsheet has the plant model %s.\nWhat DWSIM finds in the cloud takes its place (Ctrl+Z brings it back).") % model
	_replace_dialog.popup_centered()


## A message of DWSIM about the indexing of a cloud or about the extraction: the status line says
## how it goes, and the review opens on what an extraction found.
func on_status(m: Dictionary) -> void:
	var state := str(m.get("state", ""))
	status = str(m.get("message", ""))
	progress = float(m.get("progress", -1.0)) if state == "importing" or state == "extracting" or state == "comparing" else -1.0
	if progress >= 0.0:
		status += " %d%%" % roundi(progress * 100.0)
	if state == "failed" or state == "cancelled" or state == "extracted" or state == "compared":
		main._show_toast(status)
	if state == "comparing":
		comparing = true
	elif comparing and (state == "compared" or state == "failed"):
		comparing = false
		if state == "compared":
			# the map is what the user asked for: the cloud is coloured by it
			set_color_mode(DEVIATION)
			_save_settings()
	if main.get("cloud_check") != null and main.cloud_check != null:
		main.cloud_check.on_status(state, status)
	var was := extracting
	if state == "extracting":
		extracting = true
	elif state == "extracted" or state == "cancelled" or (state == "failed" and was):
		extracting = false
		_review_due = state == "extracted"
	if was != extracting:
		_refresh_rows()
	main._update_title()


## Opens the review once the scene with the extracted plant is in.
func _open_review() -> void:
	var pm = main.get("plant_model")
	var review = main.get("model_review")
	if pm == null or review == null or not str(pm.info.get("name", "")).to_lower().ends_with(".dwcloud"):
		return
	_review_due = false
	if not review.active:
		review.toggle()
