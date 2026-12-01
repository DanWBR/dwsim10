## Grass on the lawn round the plant, in the realistic style: clumps of grass (a clump made with
## Meshy, drawn as three crossed cards by tools/tree_cards.py) scattered over the ground between the
## gravel band and some way out, each turned, sized and tinted a little differently. The clumps keep
## off what stands or lies on the ground: the equipment, the objects of the site, the roads and the
## paved areas; on the site's own grass and woods areas they grow as anywhere else. The field is cut
## into tiles that the window stops drawing far from the camera. It is made again a moment after the
## site or the plant changed, and drawn in the realistic style only.
class_name PlantGrass
extends Node3D

const CARD := "res://assets/models/realistic/plants/grass.glb"
## Metres between clumps (each moved about at random within its cell), how far out from the gravel
## band they grow, the side of a tile, and the distance from the camera beyond which a tile is not
## drawn (it fades out over the last tenth).
const SPACING := 1.1
const REACH := 70.0
const TILE := 24.0
const DRAW_TO := 95.0
## The resolution (m) of the map of where grass may not grow.
const CELL := 0.5

var main: Node3D
var _due := -1.0


func _init(owner_main: Node3D) -> void:
	main = owner_main
	name = "grass"


## Asks for the grass to be made again in a moment (the site or the plant changed).
func request() -> void:
	_due = 0.4


func _process(delta: float) -> void:
	if _due < 0.0:
		return
	_due -= delta
	if _due < 0.0:
		rebuild()


func rebuild() -> void:
	for c in get_children():
		c.queue_free()
	if not SiteObjects.realistic or main.entries.is_empty() or not ResourceLoader.exists(CARD):
		return
	var card := _card_mesh()
	if card == null:
		return
	var box: AABB = main._bounds()
	var y0 := box.position.y
	# the pad and the gravel band (PlantEnvironment) stay bare
	var inner := Rect2(box.position.x - 15.0, box.position.z - 15.0, box.size.x + 30.0, box.size.z + 30.0)
	var outer := inner.grow(REACH)
	var nx := int(ceil(outer.size.x / CELL))
	var nz := int(ceil(outer.size.y / CELL))
	var bare := PackedByteArray()
	bare.resize(nx * nz)
	_mark_taken(bare, nx, nz, outer)
	var rng := RandomNumberGenerator.new()
	rng.seed = 7
	var tiles := {}
	var x := outer.position.x
	while x < outer.end.x:
		var z := outer.position.y
		while z < outer.end.y:
			var p := Vector2(x + rng.randf() * SPACING, z + rng.randf() * SPACING)
			var yaw := rng.randf() * TAU
			var size := rng.randf_range(0.75, 1.35)
			var tint := rng.randf()
			z += SPACING
			if inner.has_point(p):
				continue
			var ix := int((p.x - outer.position.x) / CELL)
			var iz := int((p.y - outer.position.y) / CELL)
			if ix < 0 or iz < 0 or ix >= nx or iz >= nz or bare[iz * nx + ix] != 0:
				continue
			var key := Vector2i(int(floor(p.x / TILE)), int(floor(p.y / TILE)))
			if not tiles.has(key):
				tiles[key] = []
			var basis := Basis(Vector3.UP, yaw).scaled(Vector3(size, size * rng.randf_range(0.85, 1.15), size))
			var at := Vector3(p.x, y0 + SiteObjects.ground_at(p.x, p.y), p.y)
			(tiles[key] as Array).append([Transform3D(basis, at), tint])
		x += SPACING
	for key in tiles:
		_tile(card, tiles[key])


## The mesh of the cards (the node "Cards" of the clump's file), lit as foliage, without shadows.
func _card_mesh() -> Mesh:
	var scene: Node = (load(CARD) as PackedScene).instantiate()
	var mesh: Mesh = null
	for mi in scene.find_children("*", "MeshInstance3D", true, false):
		if str(mi.name).begins_with("Cards"):
			mesh = (mi as MeshInstance3D).mesh
	scene.free()
	return mesh


func _tile(card: Mesh, list: Array) -> void:
	var mm := MultiMesh.new()
	mm.transform_format = MultiMesh.TRANSFORM_3D
	mm.use_colors = true
	mm.mesh = card
	mm.instance_count = list.size()
	for i in list.size():
		mm.set_instance_transform(i, list[i][0])
		# from a fresh green to a drier, yellower one
		var t: float = list[i][1]
		mm.set_instance_color(i, Color(0.7, 0.8, 0.62).lerp(Color(0.86, 0.84, 0.62), t * t))
	var mi := MultiMeshInstance3D.new()
	mi.multimesh = mm
	mi.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	mi.visibility_range_end = DRAW_TO
	mi.visibility_range_end_margin = DRAW_TO * 0.1
	mi.visibility_range_fade_mode = GeometryInstance3D.VISIBILITY_RANGE_FADE_SELF
	var mat := card.surface_get_material(0)
	if mat is StandardMaterial3D:
		var m := (mat as StandardMaterial3D).duplicate() as StandardMaterial3D
		# the cards have backs of their own; in a field they would shade one another black
		m.vertex_color_use_as_albedo = true
		m.disable_receive_shadows = true
		mi.material_override = m
	add_child(mi)


## Marks the cells where grass may not grow: under what the equipment and the site draw (a little
## round it), but for what lies flat with the grass texture (the site's grass and woods areas), and
## for outlines that go round the whole plant (the fence, the woods), between whose parts it grows.
func _mark_taken(bare: PackedByteArray, nx: int, nz: int, outer: Rect2) -> void:
	var grass_tex: Texture2D = load("res://assets/textures/grass_albedo.jpg")
	var nodes: Array = []
	if main.props != null:
		nodes.append(main.props)
	for id in main.entries.keys():
		var n = main.entries[id]["node"]
		if is_instance_valid(n):
			nodes.append(n)
	for root in nodes:
		for g in (root as Node).find_children("*", "GeometryInstance3D", true, false):
			if not (g is MeshInstance3D or g is MultiMeshInstance3D) or not (g as Node3D).is_visible_in_tree():
				continue
			var vi := g as VisualInstance3D
			var b: AABB = vi.global_transform * vi.get_aabb()
			if b.size.x > 30.0 and b.size.z > 30.0:
				continue
			if b.size.y < 0.15 and g is MeshInstance3D:
				var mat := (g as MeshInstance3D).material_override
				if mat == null and (g as MeshInstance3D).mesh != null and (g as MeshInstance3D).mesh.get_surface_count() > 0:
					mat = (g as MeshInstance3D).mesh.surface_get_material(0)
				if mat is StandardMaterial3D and (mat as StandardMaterial3D).albedo_texture == grass_tex:
					continue
			var r := Rect2(b.position.x, b.position.z, b.size.x, b.size.z).grow(0.3)
			var x0 := clampi(int((r.position.x - outer.position.x) / CELL), 0, nx)
			var x1 := clampi(int(ceil((r.end.x - outer.position.x) / CELL)), 0, nx)
			var z0 := clampi(int((r.position.y - outer.position.y) / CELL), 0, nz)
			var z1 := clampi(int(ceil((r.end.y - outer.position.y) / CELL)), 0, nz)
			for iz in range(z0, z1):
				for ix in range(x0, x1):
					bare[iz * nx + ix] = 1
