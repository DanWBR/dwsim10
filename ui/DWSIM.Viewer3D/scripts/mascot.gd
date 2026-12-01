## The mascot of the plant, if the user picked one in the environment panel: a dog that lives in a
## doghouse by the control room door. By day it rests at the door of its house and now and then
## takes a few steps round it; when an operator or an engineer of the rounds walks by, it gets up,
## wags its tail and follows them for a while, then goes back. At night and in the rain it stays in
## its house. With the protective equipment on, it wears a small hard hat, a high-visibility vest
## and a collar with its badge (its name and "MASCOTE").
##
## The dogs are models made with Meshy on the skeleton of the dog of the Quaternius Animal Pack
## Vol.2 (tools/rig_animal.py), which plays that pack's Idle and Walking.
class_name PlantMascot
extends Node3D

const PETS_DIR := "res://assets/models/realistic/pets/"
## The pets to choose from: id, the label of the list, the kind (its skeleton) and the default name.
const PETS := [
	{"id": "luna", "label": "Luna (Yorkshire)", "kind": "dog", "name": "Luna"},
]
const WALK_SPEED := 0.9
## How far from its house the dog wanders, notices someone, and follows them.
const HOME_RANGE := 3.5
const NOTICE := 9.0
const FOLLOW_FOR := 14.0
const TAIL := ["Bone_004", "Bone_005", "Bone_006"]

var main: Node3D
var pet_id := ""
var pet_name := ""
var ppe := true
var dog: Node3D
## The imported model under the dog (its root frame is the frame of tools/rig_animal.py).
var dog_root: Node3D
var house: Node3D
var _home := Vector3.ZERO
var _out := Vector3.FORWARD
var _ap: AnimationPlayer
var _skel: Skeleton3D
var _info := {}
var _state := "rest"
var _target := Vector3.ZERO
var _t := 0.0
var _who: Node3D
var _wag := 0.0
var _clock := 0.0
var _rng := RandomNumberGenerator.new()


func _init(owner_main: Node3D) -> void:
	main = owner_main
	name = "mascot"
	_rng.seed = 11


## The house and the dog, again, as the environment panel has them (PlantEnvironment.mascot_*):
## the scene, the doors or the choice changed.
func rebuild() -> void:
	var env: PlantEnvironment = main.surroundings
	if env != null:
		pet_id = env.mascot_id
		ppe = env.mascot_ppe
		pet_name = env.mascot_name
		if pet_name == "":
			pet_name = str(_spec(pet_id).get("name", ""))
	for c in get_children():
		c.queue_free()
	dog = null
	house = null
	_who = null
	if pet_id == "" or main.props == null:
		return
	var spec := _spec(pet_id)
	if spec.is_empty():
		return
	# the house: beside the door of the first control room, a few metres out
	var doors: Array = main.props.doors
	var y: float = main._bounds().position.y
	if doors.is_empty():
		var b: AABB = main._bounds()
		_out = Vector3(0, 0, 1)
		_home = Vector3(b.end.x + 6.0, y, b.end.z + 6.0)
	else:
		_out = (doors[0][1] as Vector3)
		_out.y = 0.0
		_out = _out.normalized()
		var side := _out.cross(Vector3.UP).normalized()
		_home = (doors[0][0] as Vector3) + _out * 3.0 + side * 5.0
		_home.y = y
	house = _doghouse()
	add_child(house)
	house.position = _home
	house.rotation.y = atan2(_out.x, _out.z)
	dog = _make_dog(spec)
	if dog == null:
		return
	add_child(dog)
	dog.position = _door()
	dog.rotation.y = atan2(_out.x, _out.z)
	_state = "rest"
	_t = 0.0


static func _spec(id: String) -> Dictionary:
	for p in PETS:
		if p["id"] == id:
			return p
	return {}


## Where the dog lies by day: in front of the door of its house.
func _door() -> Vector3:
	return _home + _out * 0.9


# --- the dog --------------------------------------------------------------------------------

func _make_dog(spec: Dictionary) -> Node3D:
	var path := PETS_DIR + str(spec["id"]) + ".glb"
	if not ResourceLoader.exists(path):
		return null
	var n: Node3D = (load(path) as PackedScene).instantiate()
	dog_root = n
	var info_res := load(PETS_DIR + str(spec["id"]) + ".json") as JSON if ResourceLoader.exists(PETS_DIR + str(spec["id"]) + ".json") else null
	_info = info_res.data if info_res != null and info_res.data is Dictionary else {}
	var sc: Array = _info.get("scale", [0.065, 0.065, 0.065])
	n.scale = Vector3(sc[0], sc[1], sc[2])
	# the pack's animals face +x: turn the model so the dog faces +z, as the other models do
	var body := Node3D.new()
	body.add_child(n)
	n.rotation.y = -PI / 2.0
	for s in n.find_children("*", "Skeleton3D", true, false):
		_skel = s
	# the animations of the pack, without the position tracks of the bones (the dog's bones have
	# its own lengths), but the root's
	var lib_path := PETS_DIR + str(spec["kind"]) + "-animations.glb"
	if ResourceLoader.exists(lib_path) and _skel != null:
		var holder: Node = (load(lib_path) as PackedScene).instantiate()
		var src_list := holder.find_children("*", "AnimationPlayer", true, false)
		if not src_list.is_empty():
			var src := src_list[0] as AnimationPlayer
			var lib := AnimationLibrary.new()
			for a in src.get_animation_list():
				var an: Animation = src.get_animation(a).duplicate()
				for i in range(an.get_track_count() - 1, -1, -1):
					if an.track_get_type(i) == Animation.TYPE_POSITION_3D and not str(an.track_get_path(i)).ends_with(":Bone"):
						an.remove_track(i)
				an.loop_mode = Animation.LOOP_LINEAR
				lib.add_animation(str(a).get_slice("|", 1) if "|" in str(a) else str(a), an)
			_ap = AnimationPlayer.new()
			_skel.get_parent().get_parent().add_child(_ap)
			_ap.root_node = NodePath("..")
			_ap.add_animation_library("", lib)
			_ap.mixer_applied.connect(_after_animation)
		holder.free()
	if ppe:
		_dress(n)
	_play("Idle")
	return body


func _play(anim: String, speed := 1.0) -> void:
	if _ap == null or not _ap.has_animation(anim):
		return
	if _ap.current_animation != anim:
		_ap.play(anim, 0.3)
	_ap.speed_scale = speed


## The tail wags on top of the animation while the dog is glad to see someone.
func _after_animation() -> void:
	if _skel == null or _wag <= 0.0:
		return
	var a := sin(_clock * 18.0) * 0.5 * clampf(_wag, 0.0, 1.0)
	for b in TAIL:
		var i := _skel.find_bone(b)
		if i < 0:
			continue
		var up := (_skel.get_bone_global_pose(i).basis.inverse() * Vector3.UP).normalized()
		_skel.set_bone_pose_rotation(i, _skel.get_bone_pose_rotation(i) * Quaternion(up, a))


func _process(delta: float) -> void:
	if dog == null or not main.animate:
		return
	_clock += delta
	_wag = maxf(0.0, _wag - delta * 0.4)
	_t += delta
	var env: PlantEnvironment = main.surroundings
	var hour: float = env.hour if env != null else 12.0
	var shelter := hour < 6.0 or hour > 19.0 or (env != null and (env.weather == PlantEnvironment.Weather.RAIN or env.weather == PlantEnvironment.Weather.STORM))
	if shelter and _state != "inside":
		_state = "going in"
	match _state:
		"rest":
			_play("Idle", 0.7)
			var who := _someone_near()
			if who != null:
				_who = who
				_state = "greet"
				_t = 0.0
				_wag = 1.0
			elif _t > _rng.randf_range(12.0, 25.0):
				var ang := _rng.randf_range(0.0, TAU)
				_target = _home + Vector3(cos(ang), 0, sin(ang)) * _rng.randf_range(1.5, HOME_RANGE)
				_target.y = _home.y
				_state = "wander"
				_t = 0.0
		"wander":
			if _walk_to(_target, delta):
				_target = _door()
				_state = "back"
		"greet":
			if not is_instance_valid(_who) or _t > FOLLOW_FOR or _who.global_position.distance_to(_home) > NOTICE * 2.0:
				_who = null
				_target = _door()
				_state = "back"
			else:
				_wag = 1.0
				var to := _who.global_position - (_who.global_position - dog.position).normalized() * 1.2
				if dog.position.distance_to(_who.global_position) > 1.4:
					_walk_to(Vector3(to.x, _home.y, to.z), delta, 1.4)
				else:
					_play("Idle")
					_face(_who.global_position)
		"back":
			if _walk_to(_door(), delta):
				dog.rotation.y = atan2(_out.x, _out.z)
				_state = "rest"
				_t = 0.0
		"going in":
			if _walk_to(_home + _out * 0.2, delta):
				dog.visible = false
				_state = "inside"
		"inside":
			if not shelter:
				dog.visible = true
				dog.position = _door()
				_state = "rest"
				_t = 0.0


## Walks the dog towards a point; true once it is there.
func _walk_to(p: Vector3, delta: float, pace := 1.0) -> bool:
	var d := p - dog.position
	d.y = 0.0
	var step := WALK_SPEED * pace * delta
	if d.length() <= step:
		dog.position = Vector3(p.x, dog.position.y, p.z)
		return true
	_play("Walking", 1.3 * pace)
	dog.position += d.normalized() * step
	_face(p)
	return false


func _face(p: Vector3) -> void:
	var d := p - dog.position
	if Vector2(d.x, d.z).length() > 0.05:
		dog.rotation.y = lerp_angle(dog.rotation.y, atan2(d.x, d.z), 0.15)


## An operator or an engineer of the rounds near the house, if any.
func _someone_near() -> Node3D:
	if main.crew == null:
		return null
	for p in main.crew._people:
		var n = p["node"]
		if is_instance_valid(n) and (n as Node3D).visible and (n as Node3D).global_position.distance_to(_home) < NOTICE:
			return n
	return null


# --- the house ------------------------------------------------------------------------------

## A doghouse facing +z: white plank walls, a red pitched roof, an arched door, the dog's name over it.
func _doghouse() -> Node3D:
	var h := Node3D.new()
	var wall := StandardMaterial3D.new()
	wall.albedo_color = Color(0.93, 0.92, 0.88)
	wall.roughness = 0.8
	var roof := StandardMaterial3D.new()
	roof.albedo_color = Color(0.62, 0.16, 0.12)
	roof.roughness = 0.7
	var dark := StandardMaterial3D.new()
	dark.albedo_color = Color(0.08, 0.07, 0.06)
	_part(h, _box(Vector3(0.7, 0.55, 0.8)), Vector3(0, 0.275, 0), wall)
	for sx in [-1.0, 1.0]:
		var r := MeshInstance3D.new()
		r.mesh = _box(Vector3(0.48, 0.04, 0.92))
		r.material_override = roof
		r.position = Vector3(sx * 0.19, 0.68, 0)
		r.rotation.z = -sx * deg_to_rad(38.0)
		h.add_child(r)
	# the gable over the door and the dark opening
	var gable := MeshInstance3D.new()
	var pm := PrismMesh.new()
	pm.size = Vector3(0.7, 0.28, 0.78)
	gable.mesh = pm
	gable.material_override = wall
	gable.position = Vector3(0, 0.69, 0)
	h.add_child(gable)
	_part(h, _box(Vector3(0.3, 0.36, 0.02)), Vector3(0, 0.2, 0.405), dark)
	var plate := Label3D.new()
	plate.text = pet_name
	plate.font_size = 48
	plate.pixel_size = 0.0016
	plate.modulate = Color(0.25, 0.15, 0.08)
	plate.outline_size = 0
	plate.position = Vector3(0, 0.47, 0.412)
	h.add_child(plate)
	return h


static func _box(s: Vector3) -> BoxMesh:
	var b := BoxMesh.new()
	b.size = s
	return b


static func _part(parent: Node3D, mesh: Mesh, at: Vector3, mat: Material) -> MeshInstance3D:
	var m := MeshInstance3D.new()
	m.mesh = mesh
	m.material_override = mat
	m.position = at
	parent.add_child(m)
	return m


# --- the protective equipment ---------------------------------------------------------------

## A hard hat on the head, a high-visibility vest round the trunk, a collar with the badge. The
## places come from tools/rig_animal.py (<pet>.json), in the units of the dog's skeleton.
func _dress(n: Node3D) -> void:
	if _skel == null or _info.is_empty():
		return
	var u: float = 1.0 / float((_info.get("scale", [0.065])[0]))
	var head_top: Array = _info.get("head_top", [2.1, 4.2, 0.0])
	var neck: Array = _info.get("neck", [1.5, 3.1, 0.0])
	var mid: Array = _info.get("trunk_mid", [0.4, 1.9, 0.0])
	var half: Array = _info.get("trunk_half", [1.3, 1.3, 1.2])
	# the hard hat: a dome and a brim, 7 cm across, between the ears (the top of the head is the tip
	# of the ears)
	var hat := StandardMaterial3D.new()
	hat.albedo_color = Color(0.98, 0.78, 0.08)
	hat.roughness = 0.35
	var dome := SphereMesh.new()
	dome.is_hemisphere = true
	dome.radius = 0.034 * u
	dome.height = 0.027 * u
	var brim := CylinderMesh.new()
	brim.top_radius = 0.042 * u
	brim.bottom_radius = 0.042 * u
	brim.height = 0.004 * u
	var cap := Node3D.new()
	_part(cap, dome, Vector3.ZERO, hat)
	_part(cap, brim, Vector3(0.008 * u, 0, 0), hat)
	_hang("Bone_003", cap, Vector3(head_top[0], head_top[1] - 0.05 * u, head_top[2]))
	# the vest: an orange band round the trunk with two silver stripes
	var vest := StandardMaterial3D.new()
	vest.albedo_color = Color(1.0, 0.45, 0.05)
	var band := StandardMaterial3D.new()
	band.albedo_color = Color(0.85, 0.87, 0.9)
	band.metallic = 0.7
	band.roughness = 0.3
	# round the trunk (tools/rig_animal.py "vest": middle x, y, z, half height, half width, length)
	var v: Array = _info.get("vest", [float(mid[0]), float(mid[1]), float(mid[2]), float(half[1]) * 0.6, float(half[2]) * 0.6, float(half[0])])
	var ry := float(v[3]) * 1.08
	var rz := float(v[4]) * 1.08
	var shell := Node3D.new()
	var tube := CylinderMesh.new()
	tube.top_radius = ry
	tube.bottom_radius = ry
	tube.height = float(v[5])
	var t1 := _part(shell, tube, Vector3.ZERO, vest)
	t1.rotation.z = PI / 2.0
	t1.scale = Vector3(1.0, 1.0, rz / ry)
	for dx in [-0.28, 0.28]:
		var stripe := CylinderMesh.new()
		stripe.top_radius = ry * 1.02
		stripe.bottom_radius = ry * 1.02
		stripe.height = float(v[5]) * 0.09
		var s := _part(shell, stripe, Vector3(dx * float(v[5]), 0, 0), band)
		s.rotation.z = PI / 2.0
		s.scale = Vector3(1.0, 1.0, rz / ry)
	_hang("Bone_001", shell, Vector3(v[0], v[1], v[2]))
	# the collar and the badge hanging from it
	var red := StandardMaterial3D.new()
	red.albedo_color = Color(0.7, 0.08, 0.08)
	var ring := TorusMesh.new()
	ring.inner_radius = 0.032 * u
	ring.outer_radius = 0.04 * u
	var collar := Node3D.new()
	var rm := _part(collar, ring, Vector3.ZERO, red)
	rm.rotation.z = PI / 2.0
	var card := StandardMaterial3D.new()
	card.albedo_color = Color(0.96, 0.96, 0.94)
	var c := _part(collar, _box(Vector3(0.004, 0.05, 0.035) * u), Vector3(0.045 * u, -0.035 * u, 0), card)
	var head_band := _part(collar, _box(Vector3(0.0045, 0.012, 0.035) * u), Vector3(0.045 * u, -0.016 * u, 0), red)
	head_band.name = "badge_band"
	for line in [[pet_name.to_upper(), -0.03, 40], ["MASCOTE", -0.045, 28]]:
		var l := Label3D.new()
		l.text = line[0]
		l.font_size = line[2]
		l.pixel_size = 0.00045 * u
		l.modulate = Color(0.1, 0.12, 0.16)
		l.outline_size = 0
		l.position = Vector3(0.0475 * u, float(line[1]) * u, 0)
		l.rotation.y = PI / 2.0
		collar.add_child(l)
	c.name = "badge"
	_hang("Bone_002", collar, Vector3(neck[0], neck[1], neck[2]))


## Hangs a node on a bone at a place of the rest pose. The place and the node are in the frame of
## the model's root (the units of tools/rig_animal.py); the skeleton sits under an armature node
## that turns and scales it, which the transform here takes back.
func _hang(bone: String, node: Node3D, at: Vector3) -> void:
	var i := _skel.find_bone(bone)
	if i < 0:
		return
	var to_root := Transform3D.IDENTITY
	var p: Node = _skel
	while p != null and p != dog_root:
		if p is Node3D:
			to_root = (p as Node3D).transform * to_root
		p = p.get_parent()
	var att := BoneAttachment3D.new()
	att.bone_name = bone
	_skel.add_child(att)
	node.transform = _skel.get_bone_global_rest(i).affine_inverse() * to_root.affine_inverse() * Transform3D(Basis(), at)
	att.add_child(node)
