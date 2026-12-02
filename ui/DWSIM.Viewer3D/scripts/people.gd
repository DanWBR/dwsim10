## The people of the plant. In the stylized style they are the Kenney Mini Characters: the window
## loads them at a person's height, gives each one a skin tone, and puts a tool in the right hand.
## The tones go from very light to very dark and are dealt from a shuffled bag, so every group of
## seven people has one of each. In the realistic style they are characters made with Meshy on the
## skeleton of the Quaternius Universal Animation Library (tools/rig_person.py), which play that
## library's animations; when the style has no character for a role, another realistic character
## takes it.
class_name PlantPeople
extends RefCounted

const PEOPLE := "res://assets/models/kenney/people/"
const HEIGHT := 1.75
const TONES := [
	Color(0.98, 0.86, 0.76), Color(0.95, 0.77, 0.63), Color(0.86, 0.65, 0.49),
	Color(0.73, 0.52, 0.36), Color(0.59, 0.4, 0.26), Color(0.44, 0.29, 0.19), Color(0.31, 0.2, 0.13)]
## The skin swatches of the Kenney colormap, in pixels: four swatches of 64 px side by side.
const SKIN := Rect2i(0, 256, 256, 128)

const REAL := "res://assets/models/realistic/people/"
## The realistic characters: the roles each one plays, the protective equipment it already wears
## (the window adds only what a task needs on top of it) and the height of the person in metres.
## Next to each model, <model>.json holds what tools/rig_person.py measured of it: the mean colours
## of its clothing and of its skin (for the recolouring), the tip of its nose and the half width of
## its head (for the gear), in the character's units. <model>-hi is the same character with more
## triangles and larger textures, for the High quality.
const REAL_PEOPLE := [
	{"model": "operator-a", "roles": ["operator", "mechanic", "engineer"], "wears": ["hard hat", "glasses", "coverall"], "height": 1.78},
	{"model": "operator-b", "roles": ["operator", "mechanic", "engineer"], "wears": ["hard hat", "glasses", "gloves", "coverall"], "height": 1.66},
]
## The crown of the head is this far above the tip of the nose, in the character's units.
const NOSE_TO_CROWN := 0.11
## The skin tones of the realistic people, from very light to very dark (mean albedo of the skin).
const REAL_TONES := [
	Color(0.89, 0.72, 0.62), Color(0.82, 0.63, 0.52), Color(0.72, 0.53, 0.42), Color(0.6, 0.42, 0.31),
	Color(0.47, 0.32, 0.23), Color(0.35, 0.23, 0.16), Color(0.25, 0.16, 0.11)]
## The colours of the coveralls, and those each role wears ("" keeps the colour of the model).
const CLOTH := {
	"orange": Color(0, 0, 0, 0), "red": Color(0.6, 0.07, 0.06), "royal blue": Color(0.09, 0.24, 0.6),
	"navy": Color(0.07, 0.12, 0.28), "grey": Color(0.36, 0.38, 0.4), "green": Color(0.12, 0.29, 0.15),
	"khaki": Color(0.58, 0.5, 0.34)}
const ROLE_CLOTH := {
	"operator": ["orange", "red", "royal blue"],
	"mechanic": ["navy", "grey", "green"],
	"engineer": ["khaki", "grey", "royal blue"]}
## The Kenney animation names the scripts use, and the animation of the library that plays them.
const REAL_ANIM := {
	"idle": "Idle", "walk": "Walk", "run": "Jog_Fwd", "crouch": "Fixing_Kneeling",
	"holding-right": "Idle_Torch", "attack-melee-right": "Sword_Attack", "interact-right": "Interact"}
## How fast the library's own pace is, in metres per second of a person of HEIGHT, and the pace
## the scripts mean by a speed of 1 (the rounds walk at 1.3 m/s, the field operator at 1.4 m/s).
const REAL_WALK_PACE := 0.93
const REAL_RUN_PACE := 5.1
const KENNEY_WALK := 1.35
const KENNEY_RUN := 3.6

## Whether new people come out realistic (the style of the window, see PlantEnvironment).
static var realistic := false
## Whether the realistic people use their high resolution models (the High quality of the window).
static var high := false
static var _scenes := {}
static var _measures := {}
static var _materials := {}
static var _bag: Array = []
static var _real_bag: Array = []
static var _anims: AnimationLibrary
static var _shader: Shader


## A person for a role (operator, engineer or mechanic) in the style of the window. In the
## stylized style the model is the Kenney one the caller names.
static func make(model: String, rng: RandomNumberGenerator, role := "operator") -> Node3D:
	if realistic:
		var r := _make_real(role, rng)
		if r != null:
			return r
	return _make_kenney(model, rng)


## Whether the person is one of the realistic characters.
static func is_real(person: Node3D) -> bool:
	return person != null and bool(person.get_meta("real", false))


## A realistic character for the role, scaled to HEIGHT, with the library's animations. The
## characters of the role (or all of them, when the role has none) are dealt from a shuffled bag.
static func _make_real(role: String, rng: RandomNumberGenerator) -> Node3D:
	var pool := REAL_PEOPLE.filter(func(p): return (p["roles"] as Array).has(role))
	if pool.is_empty():
		pool = REAL_PEOPLE.duplicate()
	var bag := _real_bag.filter(func(p): return pool.has(p))
	if bag.is_empty():
		bag = pool.duplicate()
		for i in range(bag.size() - 1, 0, -1):
			var j := rng.randi_range(0, i)
			var t = bag[i]
			bag[i] = bag[j]
			bag[j] = t
		_real_bag.append_array(bag)
	var pick: Dictionary = bag[0]
	_real_bag.erase(pick)
	var name := real_name(str(pick["model"]), high)
	var path: String = REAL + name + ".glb"
	var m := _measured(name)
	if not _scenes.has(path):
		_scenes[path] = load(path) if ResourceLoader.exists(path) else null
	var ps: PackedScene = _scenes[path]
	var lib := _library()
	if ps == null or lib == null:
		return null
	var n: Node3D = ps.instantiate()
	var nose: Vector3 = m["nose"]
	var k: float = float(pick["height"]) / (nose.y + NOSE_TO_CROWN)
	n.scale = Vector3.ONE * k
	n.set_meta("k", k)
	n.set_meta("real", true)
	n.set_meta("wears", pick["wears"])
	n.set_meta("nose", nose)
	n.set_meta("head", m["head"])
	var palette: Array = ROLE_CLOTH.get(role, ROLE_CLOTH["operator"])
	var cloth: String = palette[rng.randi() % palette.size()]
	n.set_meta("cloth", cloth)
	_recolour(n, name, m, CLOTH[cloth], REAL_TONES[_next_tone(rng)])
	# white cotton gloves are part of everyone's protective equipment, over the hands of the model
	_glove(n)
	var ap := AnimationPlayer.new()
	ap.name = "AnimationPlayer"
	n.add_child(ap)
	ap.root_node = NodePath("..")
	ap.add_animation_library("", lib)
	return n


## The name of a realistic model in the quality asked: "<model>-hi" for the high resolution when it
## exists, else the model itself.
static func real_name(model: String, hi: bool) -> String:
	if hi and ResourceLoader.exists(REAL + model + "-hi.glb"):
		return model + "-hi"
	return model


## What tools/rig_person.py measured of a model (<model>.json), read once.
static func _measured(name: String) -> Dictionary:
	if _measures.has(name):
		return _measures[name]
	# loaded as a JSON resource, so an export carries the file
	var res := load(REAL + name + ".json") as JSON if ResourceLoader.exists(REAL + name + ".json") else null
	var d = res.data if res != null else null
	if not (d is Dictionary):
		d = {}
	var c: Array = d.get("cloth_mean", [0.885, 0.316, 0.047])
	var s: Array = d.get("skin_mean", [0.72, 0.56, 0.5])
	var n: Array = d.get("nose", [0.0, 1.76, 0.05])
	var m := {"cloth": Color(c[0], c[1], c[2]), "skin": Color(s[0], s[1], s[2]),
		"nose": Vector3(n[0], n[1], n[2]), "head": float(d.get("head_half_width", 0.095))}
	_measures[name] = m
	return m


## The next skin tone of the shuffled bag (shared by both styles).
static func _next_tone(rng: RandomNumberGenerator) -> int:
	if _bag.is_empty():
		for i in TONES.size():
			_bag.append(i)
		for i in range(_bag.size() - 1, 0, -1):
			var j := rng.randi_range(0, i)
			var t = _bag[i]
			_bag[i] = _bag[j]
			_bag[j] = t
	return _bag.pop_back()


## The bones of the hand, whose weights mark the vertices a glove covers.
const HAND_BONES := ["hand_", "index_", "middle_", "pinky_", "ring_", "thumb_"]
static var _gloved := {}


## Puts white cotton gloves on a realistic character: its mesh again with the hands marked in
## the vertex colour (the share of each vertex that the hand and finger bones move), made once per
## model, and the shader paints the skin there in the colour of the glove.
static func _glove(n: Node3D) -> void:
	for node in n.find_children("*", "MeshInstance3D", true, false):
		var mi := node as MeshInstance3D
		if mi.skin == null or mi.mesh == null:
			continue
		var key := mi.mesh.get_instance_id()
		if not _gloved.has(key):
			_gloved[key] = _hands_marked(mi)
		var gm: Mesh = _gloved[key]
		if gm == null:
			continue
		mi.mesh = gm
		var sm := mi.material_override as ShaderMaterial
		if sm != null:
			sm.set_shader_parameter("gloves", true)


static func _hands_marked(mi: MeshInstance3D) -> Mesh:
	var src := mi.mesh as ArrayMesh
	if src == null:
		return null
	var hand_bind := {}
	for b in mi.skin.get_bind_count():
		var bn := str(mi.skin.get_bind_name(b))
		for h in HAND_BONES:
			if bn.begins_with(h):
				hand_bind[b] = true
	var out := ArrayMesh.new()
	for s in src.get_surface_count():
		var arrays := src.surface_get_arrays(s)
		var bones: PackedInt32Array = arrays[Mesh.ARRAY_BONES]
		var weights: PackedFloat32Array = arrays[Mesh.ARRAY_WEIGHTS]
		var count: int = (arrays[Mesh.ARRAY_VERTEX] as PackedVector3Array).size()
		if bones.is_empty() or count == 0:
			return null
		var per := bones.size() / count
		var colors := PackedColorArray()
		colors.resize(count)
		for v in count:
			var w := 0.0
			for k in per:
				if hand_bind.has(bones[v * per + k]):
					w += weights[v * per + k]
			colors[v] = Color(w, 0.0, 0.0)
		arrays[Mesh.ARRAY_COLOR] = colors
		var flags := Mesh.ARRAY_FLAG_USE_8_BONE_WEIGHTS if per == 8 else 0
		out.add_surface_from_arrays(Mesh.PRIMITIVE_TRIANGLES, arrays, [], {}, flags)
		out.surface_set_material(s, src.surface_get_material(s))
	return out


## Gives the character's body the recolouring shader with its own textures and mask, its
## clothing in a colour (a transparent colour keeps the model's) and its skin in a tone.
static func _recolour(n: Node3D, name: String, m: Dictionary, cloth: Color, tone: Color) -> void:
	var mask_path: String = REAL + name + "_mask.png"
	if _shader == null:
		_shader = load("res://shaders/person.gdshader")
	if _shader == null or not ResourceLoader.exists(mask_path):
		return
	for node in n.find_children("*", "MeshInstance3D", true, false):
		var mi := node as MeshInstance3D
		var base := mi.get_active_material(0) as StandardMaterial3D
		if base == null:
			continue
		var sm := ShaderMaterial.new()
		sm.shader = _shader
		sm.set_shader_parameter("albedo_tex", base.albedo_texture)
		sm.set_shader_parameter("mask_tex", load(mask_path))
		sm.set_shader_parameter("has_mr", base.roughness_texture != null)
		sm.set_shader_parameter("mr_tex", base.roughness_texture)
		sm.set_shader_parameter("metallic_factor", base.metallic)
		sm.set_shader_parameter("roughness_factor", base.roughness)
		sm.set_shader_parameter("has_normal", base.normal_enabled and base.normal_texture != null)
		sm.set_shader_parameter("normal_tex", base.normal_texture)
		sm.set_shader_parameter("cloth_base", m["cloth"])
		sm.set_shader_parameter("cloth_to", m["cloth"] if cloth.a == 0.0 else cloth)
		sm.set_shader_parameter("skin_base", m["skin"])
		sm.set_shader_parameter("skin_to", tone)
		mi.material_override = sm


## The animations of the library (assets/models/realistic/people/animations.glb, made by
## tools/ual_animations.py), loaded once and shared by every realistic character.
static func _library() -> AnimationLibrary:
	if _anims != null:
		return _anims
	var path := REAL + "animations.glb"
	if not ResourceLoader.exists(path):
		return null
	var holder: Node = (load(path) as PackedScene).instantiate()
	var found := holder.find_children("*", "AnimationPlayer", true, false)
	if not found.is_empty():
		var src := found[0] as AnimationPlayer
		_anims = AnimationLibrary.new()
		for a in src.get_animation_list():
			_anims.add_animation(a, src.get_animation(a))
	holder.free()
	return _anims


static func _make_kenney(model: String, rng: RandomNumberGenerator) -> Node3D:
	var path := PEOPLE + model + ".glb"
	if not _scenes.has(path):
		_scenes[path] = load(path) if ResourceLoader.exists(path) else null
	var ps: PackedScene = _scenes[path]
	if ps == null:
		return null
	var n: Node3D = ps.instantiate()
	# the visible body is 0.67 tall in the model (its mesh bounds are larger)
	var h := 0.67
	var k := HEIGHT / h
	n.scale = Vector3.ONE * k
	n.set_meta("k", k)
	var tone := _next_tone(rng)
	for m in n.find_children("*", "MeshInstance3D", true, false):
		var mi := m as MeshInstance3D
		for s in mi.mesh.get_surface_count():
			var mat := mi.get_active_material(s) as StandardMaterial3D
			if mat != null and mat.albedo_texture != null:
				mi.set_surface_override_material(s, _toned(mat, tone))
	return n


## The material with the skin swatches of its colour map painted in a tone; the light and shade
## of each swatch stay as they were.
static func _toned(base: StandardMaterial3D, tone: int) -> StandardMaterial3D:
	var key := "%d:%d" % [base.get_instance_id(), tone]
	if _materials.has(key):
		return _materials[key]
	var src := base.albedo_texture.get_image()
	if src == null:
		return base
	var img := src.duplicate() as Image
	if img.is_compressed():
		img.decompress()
	img.clear_mipmaps()
	img.convert(Image.FORMAT_RGBA8)
	var f := img.get_width() / 512.0
	var area := Rect2i(Vector2i(Vector2(SKIN.position) * f), Vector2i(Vector2(SKIN.size) * f))
	var swatch := int(64 * f)
	var to: Color = TONES[tone]
	for sx in range(area.position.x, area.end.x, swatch):
		var ref := img.get_pixel(sx + 1, area.position.y + 1).get_luminance()
		for x in range(sx, mini(sx + swatch, area.end.x)):
			for y in range(area.position.y, area.end.y):
				var c := img.get_pixel(x, y)
				var shade := clampf(c.get_luminance() / maxf(ref, 0.01), 0.0, 1.3)
				img.set_pixel(x, y, Color(to.r * shade, to.g * shade, to.b * shade, c.a))
	img.generate_mipmaps()
	var mat := base.duplicate() as StandardMaterial3D
	mat.albedo_texture = ImageTexture.create_from_image(img)
	_materials[key] = mat
	return mat


## Hangs a tool (built in metres, its grip at its origin, pointing along +z) in the right hand of
## the person. A realistic character holds it in the left hand when the animation of the task
## raises that one (left: the animation for "holding-right" is the library's Idle_Torch, which
## holds the torch up in the left hand).
static func hold(person: Node3D, tool: Node3D, left := false) -> void:
	var sk: Skeleton3D = null
	for s in person.find_children("*", "Skeleton3D", true, false):
		sk = s
	if sk == null:
		return
	if is_real(person):
		# in the rest pose (a T-pose facing +z) the fist closes round a grip pointing forward
		if left:
			_hang(person, sk, "hand_l", tool, Vector3(0.8, 1.425, -0.04))
		else:
			_hang(person, sk, "hand_r", tool, Vector3(-0.8, 1.425, -0.04))
		return
	var at := BoneAttachment3D.new()
	at.bone_name = "arm-right"
	sk.add_child(at)
	# the hand is at the end of the arm, which points along -x in the model's rest pose
	tool.position = Vector3(-0.25, -0.02, 0.0)
	tool.scale = Vector3.ONE / float(person.get_meta("k", 1.0))
	at.add_child(tool)


## The personal protective equipment of a role, hung on the bones of the person, in the model's
## own units (the head bone is at the neck; the head is 0.34 wide, 0.33 tall and 0.33 deep, its
## face at +0.16; the eyes are 0.14 up). Everyone on the plant wears a hard hat, safety glasses,
## white cotton gloves and a high-visibility vest: the worker model has its own yellow hard hat, and engineers
## get a white one. The welder wears a welding mask over the hard hat, a leather apron and leather
## gloves; whoever grinds wears a face shield over the glasses; whoever grinds or hammers wears ear
## muffs. Roles: engineer, operator, welding, grinding, hammering, bolting, firewatch.
static func dress(person: Node3D, role: String) -> void:
	var sk: Skeleton3D = null
	for s in person.find_children("*", "Skeleton3D", true, false):
		sk = s
	if sk == null:
		return
	if is_real(person):
		_dress_real(person, sk, role)
		return
	var head := _bone(sk, "head")
	var torso := _bone(sk, "torso")
	if role == "engineer":
		var hat := _flat(Color(0.95, 0.95, 0.93), 0.2)
		var dome := SphereMesh.new()
		dome.is_hemisphere = true
		dome.radius = 0.215
		dome.height = 0.16
		var shell := MeshInstance3D.new()
		shell.mesh = dome
		shell.material_override = hat
		shell.position = Vector3(0, 0.3, -0.005)
		head.add_child(shell)
		var brim := CylinderMesh.new()
		brim.top_radius = 0.245
		brim.bottom_radius = 0.245
		brim.height = 0.02
		var rim := MeshInstance3D.new()
		rim.mesh = brim
		rim.material_override = hat
		rim.position = Vector3(0, 0.3, 0.03)
		head.add_child(rim)
	if role == "welding":
		var mask := _flat(Color(0.14, 0.15, 0.17), 0.2)
		_box(head, Vector3(0.36, 0.3, 0.04), Vector3(0, 0.15, 0.19), mask)
		_box(head, Vector3(0.2, 0.06, 0.012), Vector3(0, 0.18, 0.212), _flat(Color(0.1, 0.45, 0.2), 0.6))
	else:
		var lens := StandardMaterial3D.new()
		lens.albedo_color = Color(0.25, 0.3, 0.34, 0.7)
		lens.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA
		lens.metallic_specular = 0.9
		lens.roughness = 0.1
		_box(head, Vector3(0.35, 0.055, 0.02), Vector3(0, 0.14, 0.175), lens)
	if role == "grinding":
		var shield := StandardMaterial3D.new()
		shield.albedo_color = Color(0.75, 0.85, 0.9, 0.3)
		shield.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA
		shield.metallic_specular = 0.9
		shield.roughness = 0.05
		_box(head, Vector3(0.38, 0.27, 0.012), Vector3(0, 0.13, 0.215), shield)
	if role == "grinding" or role == "hammering":
		var muff := _flat(Color(0.8, 0.1, 0.08), 0.3)
		for sx in [-1.0, 1.0]:
			_box(head, Vector3(0.04, 0.09, 0.09), Vector3(sx * 0.185, 0.12, -0.01), muff)
	# the vest: a shell round the chest with two reflective bands
	var vest := _flat(Color(1.0, 0.45, 0.05) if role == "operator" else Color(0.85, 0.95, 0.1), 0.0)
	var band := _flat(Color(0.85, 0.87, 0.9), 0.8)
	_box(torso, Vector3(0.255, 0.15, 0.235), Vector3(0, 0.085, 0.0), vest)
	for y in [0.04, 0.1]:
		_box(torso, Vector3(0.26, 0.016, 0.24), Vector3(0, y, 0.0), band)
	if role == "welding":
		_box(torso, Vector3(0.2, 0.2, 0.015), Vector3(0, 0.03, 0.125), _flat(Color(0.45, 0.3, 0.18), 0.0))
	# white cotton gloves; the welder's are leather
	var glove := _flat(Color(0.55, 0.38, 0.22) if role == "welding" else Color(0.9, 0.9, 0.87), 0.0)
	for side in [["arm-right", -1.0], ["arm-left", 1.0]]:
		var arm := _bone(sk, side[0])
		_box(arm, Vector3(0.07, 0.125, 0.125), Vector3(float(side[1]) * 0.25, 0.0, 0.0), glove)


## What a task adds to a realistic character, which already wears its hard hat, glasses and
## coverall. The places are those of the rest pose (a T-pose facing +z, in the character's units),
## taken from the tip of its nose and the width of its head. The welder gets a welding mask,
## whoever grinds gets a face shield, and whoever grinds or hammers gets ear muffs.
static func _dress_real(person: Node3D, sk: Skeleton3D, role: String) -> void:
	var nose: Vector3 = person.get_meta("nose", Vector3(0, 1.76, 0.05))
	var half: float = person.get_meta("head", 0.095)
	if role == "welding":
		_gear(person, sk, "Head", Vector3(0.2, 0.24, 0.03), nose + Vector3(0, 0.0, 0.04), _flat(Color(0.14, 0.15, 0.17), 0.2))
		_gear(person, sk, "Head", Vector3(0.12, 0.04, 0.01), nose + Vector3(0, 0.03, 0.057), _flat(Color(0.1, 0.45, 0.2), 0.6))
	if role == "grinding":
		var sm := StandardMaterial3D.new()
		sm.albedo_color = Color(0.75, 0.85, 0.9, 0.3)
		sm.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA
		sm.metallic_specular = 0.9
		sm.roughness = 0.05
		_gear(person, sk, "Head", Vector3(0.24, 0.22, 0.01), nose + Vector3(0, -0.01, 0.06), sm)
	if role == "grinding" or role == "hammering":
		for sx in [-1.0, 1.0]:
			_gear(person, sk, "Head", Vector3(0.035, 0.08, 0.07), Vector3(sx * (half + 0.012), nose.y, nose.z - 0.11),
				_flat(Color(0.8, 0.1, 0.08), 0.3))


static func _gear(person: Node3D, sk: Skeleton3D, bone: String, size: Vector3, at: Vector3, mat: Material) -> void:
	var mi := MeshInstance3D.new()
	mi.mesh = _box_mesh(size)
	mi.material_override = mat
	_hang(person, sk, bone, mi, at, false)


## Hangs a node on a bone of a realistic character, at a place of the rest pose. A tool built in
## metres is scaled to the character's units (in_metres); gear made in the character's units is not.
static func _hang(person: Node3D, sk: Skeleton3D, bone: String, node: Node3D, at: Vector3, in_metres := true) -> void:
	var i := sk.find_bone(bone)
	if i < 0:
		return
	var att := BoneAttachment3D.new()
	att.bone_name = bone
	sk.add_child(att)
	var s := 1.0 / float(person.get_meta("k", 1.0)) if in_metres else 1.0
	node.transform = sk.get_bone_global_rest(i).affine_inverse() * Transform3D(Basis().scaled(Vector3.ONE * s), at)
	att.add_child(node)


static func _box_mesh(size: Vector3) -> BoxMesh:
	var b := BoxMesh.new()
	b.size = size
	return b


static func _bone(sk: Skeleton3D, name: String) -> BoneAttachment3D:
	var at := BoneAttachment3D.new()
	at.bone_name = name
	sk.add_child(at)
	# the attachment carries the bone's pose; the gear is placed from the bone's rest origin
	return at


static func _flat(c: Color, metal: float) -> StandardMaterial3D:
	var m := StandardMaterial3D.new()
	m.albedo_color = c
	m.metallic = metal
	m.roughness = 0.45
	return m


static func _box(parent: Node3D, size: Vector3, at: Vector3, mat: Material) -> void:
	var b := BoxMesh.new()
	b.size = size
	var mi := MeshInstance3D.new()
	mi.mesh = b
	mi.material_override = mat
	mi.position = at
	parent.add_child(mi)


## Plays an animation of the person in a loop (idle if the model doesn't have it). The names are
## the Kenney ones; a realistic character plays the library's animation for each (REAL_ANIM), and
## its walk keeps the pace the caller asks (a speed of 1.5 or more is a run).
static func play(person: Node3D, anim: String, speed := 1.0) -> void:
	if is_real(person):
		var real_name: String = REAL_ANIM.get(anim, "Idle")
		var pace := 1.0
		if anim == "walk":
			real_name = "Jog_Fwd" if speed >= 1.5 else "Walk"
			pace = KENNEY_RUN / REAL_RUN_PACE if speed >= 1.5 else speed * KENNEY_WALK / REAL_WALK_PACE
		for ap in person.find_children("*", "AnimationPlayer", true, false):
			var rp := ap as AnimationPlayer
			if rp.has_animation(real_name):
				rp.get_animation(real_name).loop_mode = Animation.LOOP_LINEAR
				rp.play(real_name, 0.25)
				rp.speed_scale = pace
		return
	for ap in person.find_children("*", "AnimationPlayer", true, false):
		var player := ap as AnimationPlayer
		var name := anim if player.has_animation(anim) else "idle"
		if player.has_animation(name):
			player.get_animation(name).loop_mode = Animation.LOOP_LINEAR
			player.play(name)
			player.speed_scale = speed


## Where the person's animation is, from 0 to 1 (for sounds in step with a swing).
static func phase(person: Node3D) -> float:
	for ap in person.find_children("*", "AnimationPlayer", true, false):
		var player := ap as AnimationPlayer
		if player.current_animation != "":
			return player.current_animation_position / maxf(player.current_animation_length, 0.001)
	return 0.0
