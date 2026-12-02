## The mascot of the plant, if the user picked one in the environment panel: a dog that lives in a
## doghouse by the control room door, or a cat. By day it sits at the door of its house, later lies down for
## a nap, and now and then takes a few steps round it; when an operator or an engineer of the rounds
## walks by, it gets up, wags its tail and follows them for a while, galloping to catch up, then goes
## back. At night and in the rain it stays in its house. The choice belongs to the plant: DWSIM
## keeps it in the flowsheet's site (site.mascot). With the protective equipment on, it wears a small
## hard hat, a high-visibility vest and a collar with its badge (its name and "MASCOTE").
##
## The cat is another matter: it lives in a cat house on the other side of the door, but by day it
## roams the whole plant, now and then dashing off at a run, and when an operator or an engineer
## comes by it walks right in front of them; at night and in the rain it goes back to its house. It
## wears only the collar and the badge, and a hard hat that falls off the first time it runs and
## stays on the ground where it fell.
##
## The dog is the Shiba Inu of the Quaternius Ultimate Animated Animal Pack (tools/pet_gear.py), or a
## dog made with Meshy on its skeleton (tools/rig_animal.py), and plays that pack's animations: it
## walks, gallops when it hurries, sniffs the ground and looks about; sitting and lying are poses
## made here on top.
class_name PlantMascot
extends Node3D

const PETS_DIR := "res://assets/models/realistic/pets/"
## The pets to choose from: id, the label of the list, the model (<file>.glb and <file>.json in
## PETS_DIR), its skeleton and the default name. The Shiba Inu is the pack's own dog with its vest
## (tools/pet_gear.py). Luna, the Yorkshire rigged to it (luna.glb, tools/rig_animal.py), stays out
## of the list until her sitting pose is right.
## The cat is the cat of Blend Swap #86110 by JonasDichelle (CC-BY 3.0, tools/cat_export.py and
## tools/cat_gear.py), with its own skeleton and animations; "gear" scales its hat and collar.
const PETS := [
	{"id": "shiba", "label": "Shiba Inu", "file": "shiba-animations", "skeleton": "shiba", "name": "Luna"},
	{"id": "cat", "label": "Cat (calico)", "file": "cat", "skeleton": "cat", "name": "Bigode", "kind": "cat", "gear": 0.75},
]
## The skeletons the pets are rigged to: the file with their animations, where the animal faces,
## the bones the poses and the gear use (the hind legs from the hip down, the front legs from the
## shoulder down, and the bones that mark the tips of the paws), and the animations for each thing
## the pet does. A skeleton of its own ("own") plays the model's own animations as they are; one
## without "poses" does not sit or lie, and "stride" is the share of the walk's stride it keeps.
const SKELETONS := {
	"shiba": {"file": "shiba-animations.glb", "faces": "+z", "root": "Body", "hips": "Back", "trunk": "Torso", "spine": "Torso2", "neck": "Neck1", "head": "Head",
		"tail": ["Tail1", "Tail2", "Tail3"],
		"hind": [["BackLeg.L", "BackUpperLeg.L", "BackLowerLeg.L"], ["BackLeg.R", "BackUpperLeg.R", "BackLowerLeg.R"]],
		"front": [["FrontUpperLeg.L", "FrontLowerLeg.L", ""], ["FrontUpperLeg.R", "FrontLowerLeg.R", ""]],
		"hind_tip": ["FFB.L", "FFB.R"], "front_tip": ["FF.L", "FF.R"],
		"anims": {"idle": "Idle", "walk": "Walk", "run": "Gallop", "sniff": "Idle_2_HeadLow", "look": "Idle_2"}},
	"cat": {"own": true, "poses": false, "stride": 1.0, "faces": "+z", "root": "Hip", "hips": "Hip", "trunk": "Spine", "spine": "Spine.002", "neck": "Neck.001", "head": "Head",
		"tail": ["Tail.001", "Tail.002", "Tail.003"],
		"hind": [["Thigh_Back_L", "Calf_back_L", "Foot_Back_L"], ["Thigh_Back_R", "Calf_back_R", "Foot_Back_R"]],
		"front": [["Thigh_front_L", "Calf_Front_L", "Foot_front_L2"], ["Thigh_front_R", "Calf_Front_R", "Foot_front_L2.002"]],
		"anims": {"idle": "Idle", "walk": "Walk", "run": "run"}},
}
const WALK_SPEED := 0.9
## How high the pet gets up onto something from where it stands: a cat jumps onto a pump or an
## exchanger, a dog only steps over a kerb. And how tall its back is (it passes under what is higher).
const CAT_JUMP := 1.7
const DOG_STEP := 0.25
const CAT_HEIGHT := 0.35
const DOG_HEIGHT := 0.55
## How long a hop up or down takes, s, and how high its arc goes above the higher end, m.
const HOP_TIME := 0.35
const HOP_ARC := 0.25
## How far from its house the dog wanders, notices someone, and follows them.
const HOME_RANGE := 3.5
const NOTICE := 9.0
const FOLLOW_FOR := 14.0
## The poses made on top of the animations, worked out from the dog's own measures (_rest_pose):
## the hips go down by "drop" (a share of their height), the trunk rises (sitting) until the
## straight front legs reach the ground, the neck leans forward by "neck" times that and the head
## back by "head" times it, and each hind leg folds with its hock on the ground "back" (a share of
## the shin) behind the hip. Sitting, the front legs bend forward at the elbow by "bend" degrees;
## lying, they rest on the ground stretched forward.
const POSES := {
	"sit": {"drop": 0.5, "neck": 1.3, "head": 0.45, "back": 0.45, "bend": 20.0},
	"lie": {"drop": 0.55, "neck": -0.1, "head": 0.0, "back": 0.3},
}
## How much of the pack's stride the dog keeps (a small dog takes shorter steps).
const STRIDE := 0.8
## The poses in use (POSES, unless set_pose gave others).
var poses := POSES.duplicate(true)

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
## The skeleton of the pet (SKELETONS) and how its frame turns from the frame the gear is given in
## (tools/rig_animal.py works with the pet facing +x).
var _sk := {}
var _canon := Basis()
var _state := "rest"
var _target := Vector3.ZERO
var _t := 0.0
var _who: Node3D
var _wag := 0.0
## The pose the dog goes to ("" standing, "sit", "lie") and how far it is into it (0 to 1).
var _pose := ""
var _pose_w := 0.0
var _last_pose := "sit"
var _side := Vector3.FORWARD
var _up := Vector3.UP
var _hip_h := 1.0
var _fwd := Vector3.BACK
## What sitting needs, measured on the rest pose: the turn of the trunk, the height of the ground,
## the tips of the paws in the frames of the bones they hang on, and the lengths of the hind legs.
var _sit_turn := 0.0
var _ground := 0.0
var _tips := {}
var _thigh := 1.0
var _shin := 1.0
var _arm := 1.0
## The angle (radians, ahead of straight down) of each part of the front legs as the dog stands.
var _stand := {}
var _neutral := {}
## The kind of pet ("dog" or "cat"), the scale of its gear, its hard hat and whether it fell off,
## and the pace of the walk it is on.
var _kind := "dog"
var _gear := 1.0
var _hat: Node3D
var _hat_fell := false
var _pace := 1.0
var _clock := 0.0
var _rng := RandomNumberGenerator.new()
## What the pet walks round or gets up onto: the plan of each piece of equipment and of each piece of
## pipe, with its bottom and its top ([Rect2, bottom, top]), taken again when the scene changes.
var _surfaces: Array = []
var _surf_sig := ""
## The points of the trip under way (Godot frame), toward _trip_to.
var _path: Array = []
var _trip_to := Vector3.INF
var _stuck := 0.0
## The nearest the pet has come to the point it walks to, and how long since it came nearer: a pet
## that goes back and forth at an edge moves every frame but gets no nearer.
var _best := INF
var _since_best := 0.0
## The height the pet stands at (on the ground or on top of something), and the hop under way.
var _stand_y := 0.0
var _hop_from := 0.0
var _hop_t := -1.0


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
	_hat = null
	_hat_fell = false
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
		# the dog's house on one side of the door, the cat's on the other, at the first place
		# round the door that is clear of the site's objects and of the equipment
		var k := -1.0 if str(_spec(pet_id).get("kind", "dog")) == "cat" else 1.0
		var door: Vector3 = doors[0][0]
		_home = door + _out * 3.0 + side * 5.0 * k
		var done := false
		for s in [k, -k]:
			for across in [5.0, 3.5, 7.0, 9.0]:
				for out in [3.0, 4.5, 6.0]:
					var at: Vector3 = door + _out * out + side * across * s
					if not done and _clear(at, 0.8):
						_home = at
						done = true
		_home.y = y
	_kind = str(spec.get("kind", "dog"))
	_gear = float(spec.get("gear", 1.0))
	house = _cathouse() if _kind == "cat" else _doghouse()
	add_child(house)
	house.position = _home
	house.rotation.y = atan2(_out.x, _out.z)
	dog = _make_dog(spec)
	if dog == null:
		return
	add_child(dog)
	dog.position = _door()
	dog.rotation.y = atan2(_out.x, _out.z)
	_stand_y = _home.y
	_hop_t = -1.0
	_path.clear()
	_trip_to = Vector3.INF
	_surf_sig = ""
	_state = "rest"
	_t = 0.0


## Whether nothing of the site or the equipment stands within r of a place (in plan). Outlines that
## span the plant (the fence, the woods) are left out, as the house goes inside them.
func _clear(at: Vector3, r: float) -> bool:
	var spot := Rect2(Vector2(at.x - r, at.z - r), Vector2(2.0 * r, 2.0 * r))
	var nodes: Array = [main.props]
	for id in main.entries.keys():
		var n = main.entries[id]["node"]
		if is_instance_valid(n):
			nodes.append(n)
	for root in nodes:
		for m in (root as Node).find_children("*", "GeometryInstance3D", true, false):
			if not (m is MeshInstance3D or m is MultiMeshInstance3D) or not (m as Node3D).is_visible_in_tree():
				continue
			var b: AABB = (m as VisualInstance3D).global_transform * (m as VisualInstance3D).get_aabb()
			if b.size.x > 30.0 and b.size.z > 30.0:
				continue
			if b.end.y < at.y + 0.05:
				continue
			if spot.intersects(Rect2(Vector2(b.position.x, b.position.z), Vector2(b.size.x, b.size.z))):
				return false
	return true


static func _spec(id: String) -> Dictionary:
	for p in PETS:
		if p["id"] == id:
			return p
	return {}


## Where the pet stands at its door: in front of the door of its house.
func _door() -> Vector3:
	return _home + _out * (0.6 if _kind == "cat" else 0.9)


# --- the dog --------------------------------------------------------------------------------

func _make_dog(spec: Dictionary) -> Node3D:
	var file := str(spec.get("file", spec["id"]))
	var path := PETS_DIR + file + ".glb"
	if not ResourceLoader.exists(path):
		return null
	var n: Node3D = (load(path) as PackedScene).instantiate()
	dog_root = n
	var info_res := load(PETS_DIR + file + ".json") as JSON if ResourceLoader.exists(PETS_DIR + file + ".json") else null
	_info = info_res.data if info_res != null and info_res.data is Dictionary else {}
	var sc: Array = _info.get("scale", [0.065, 0.065, 0.065])
	n.scale = Vector3(sc[0], sc[1], sc[2])
	# the feet on the ground (a model whose feet are below its origin says how far, in its units)
	n.position.y = -float(_info.get("ground", 0.0)) * float(sc[1])
	# the pack's animals face +x: turn the model so the dog faces +z, as the other models do
	var body := Node3D.new()
	body.add_child(n)
	_sk = SKELETONS.get(str(spec.get("skeleton", "shiba")), {})
	var front := str(_sk.get("faces", "+x"))
	# the model faces +z in the window, as the other models do
	n.rotation.y = float({"+x": -PI / 2.0, "-x": PI / 2.0, "+z": 0.0, "-z": PI}.get(front, 0.0))
	_canon = Basis(Vector3.UP, -float({"+x": 0.0, "-x": PI, "+z": PI / 2.0, "-z": -PI / 2.0}.get(front, 0.0)))
	for s in n.find_children("*", "Skeleton3D", true, false):
		_skel = s
	# the animations of the pack, without the position tracks of the bones (the dog's bones have
	# its own lengths), but the root's, moved by as much as tools/rig_animal.py moved the root to
	# the dog's body
	var lib_path := PETS_DIR + str(_sk.get("file", ""))
	if _sk.get("own", false) and _skel != null:
		# a skeleton of its own plays the model's animations as they come, looping
		for x in n.find_children("*", "AnimationPlayer", true, false):
			_ap = x
		if _ap != null:
			for a in _ap.get_animation_list():
				_ap.get_animation(a).loop_mode = Animation.LOOP_LINEAR
			_ap.mixer_applied.connect(_after_animation)
	elif ResourceLoader.exists(lib_path) and _skel != null:
		var holder: Node = (load(lib_path) as PackedScene).instantiate()
		var src_list := holder.find_children("*", "AnimationPlayer", true, false)
		var root_name := str(_sk.get("root", ""))
		var shift := Vector3.ZERO
		for s in holder.find_children("*", "Skeleton3D", true, false):
			var from := (s as Skeleton3D).find_bone(root_name)
			var to := _skel.find_bone(root_name)
			if from >= 0 and to >= 0:
				shift = _skel.get_bone_rest(to).origin - (s as Skeleton3D).get_bone_rest(from).origin
		if not src_list.is_empty():
			var src := src_list[0] as AnimationPlayer
			var lib := AnimationLibrary.new()
			for a in src.get_animation_list():
				var an: Animation = src.get_animation(a).duplicate()
				for i in range(an.get_track_count() - 1, -1, -1):
					if an.track_get_type(i) != Animation.TYPE_POSITION_3D:
						continue
					if not str(an.track_get_path(i)).ends_with(":" + root_name):
						an.remove_track(i)
					else:
						for k in an.track_get_key_count(i):
							an.track_set_key_value(i, k, (an.track_get_key_value(i, k) as Vector3) + shift)
				# every bone gets a rotation track (its rest, if the animation leaves it alone), so
				# that the turns of the poses, made after the animation each frame, start afresh
				var keyed := {}
				var prefix := ""
				for i in an.get_track_count():
					if an.track_get_type(i) == Animation.TYPE_ROTATION_3D:
						var tp := str(an.track_get_path(i))
						keyed[tp.get_slice(":", 1)] = true
						prefix = tp.get_slice(":", 0)
				if prefix != "":
					for b in _skel.get_bone_count():
						var bn := _skel.get_bone_name(b)
						if not keyed.has(bn):
							var tr := an.add_track(Animation.TYPE_ROTATION_3D)
							an.track_set_path(tr, NodePath(prefix + ":" + bn))
							an.rotation_track_insert_key(tr, 0.0, _skel.get_bone_rest(b).basis.get_rotation_quaternion())
				an.loop_mode = Animation.LOOP_LINEAR
				lib.add_animation(str(a).get_slice("|", 1) if "|" in str(a) else str(a), an)
			_ap = AnimationPlayer.new()
			_skel.get_parent().get_parent().add_child(_ap)
			_ap.root_node = NodePath("..")
			_ap.add_animation_library("", lib)
			_ap.mixer_applied.connect(_after_animation)
		holder.free()
	if _skel != null:
		_frame_axes(n)
	# the vest comes with the model (tools/rig_animal.py), skinned so it bends with the dog
	for v in n.find_children("Vest", "MeshInstance3D", true, false):
		(v as MeshInstance3D).visible = ppe
	if ppe:
		_dress(n)
	_play("idle")
	return body


## Plays what the pet does ("idle", "walk", "run", "sniff", "look"), as its skeleton names it.
func _play(what: String, speed := 1.0) -> void:
	var anim: String = (_sk.get("anims", {}) as Dictionary).get(what, what)
	if _ap == null or not _ap.has_animation(anim):
		return
	if _ap.current_animation != anim:
		_ap.play(anim, 0.3)
	_ap.speed_scale = speed


## The dog's side and up axes in the skeleton's frame (the skeleton sits under an armature node
## that turns it), the height of its hips, and the legs as the Idle animation holds them.
func _frame_axes(n: Node3D) -> void:
	var to_root := Transform3D.IDENTITY
	var p: Node = _skel
	while p != null and p != n:
		if p is Node3D:
			to_root = (p as Node3D).transform * to_root
		p = p.get_parent()
	var inv := to_root.basis.inverse()
	_side = (inv * (_canon * Vector3(0, 0, 1))).normalized()
	_up = (inv * Vector3.UP).normalized()
	_fwd = _up.cross(_side).normalized()
	var hips := _skel.find_bone(str(_sk.get("hips", _sk.get("root", ""))))
	if hips >= 0:
		# the height of the hips in the skeleton's units (the armature node scales the skeleton)
		_hip_h = (to_root * _skel.get_bone_global_rest(hips)).origin.y * (inv * Vector3.UP).length()
	if _sk.get("poses", true):
		_measure_sit()
	var idle := str(_sk["anims"]["idle"])
	if _ap != null and _ap.has_animation(idle):
		_ap.play(idle)
		_ap.seek(0.0, true)
		for leg in _sk["hind"] + _sk["front"]:
			for b in leg:
				var i := _skel.find_bone(b)
				if i >= 0:
					_neutral[i] = _skel.get_bone_pose_rotation(i)


## The measures for sitting (see POSES): where the tips of the paws are on the lower legs, the
## ground under them, the lengths of the hind legs, and the turn of the trunk that brings the
## shoulders, with the hips gone down, to the height of the straight front legs.
func _measure_sit() -> void:
	var tips: Array = (_sk.get("front_tip", []) as Array) + (_sk.get("hind_tip", []) as Array)
	var legs: Array = (_sk["front"] as Array) + (_sk["hind"] as Array)
	_ground = INF
	for k in tips.size():
		var ti := _skel.find_bone(str(tips[k]))
		var leg: Array = legs[k]
		var lower := str(leg[1] if k < 2 else leg[2])
		var li := _skel.find_bone(lower)
		if ti < 0 or li < 0:
			continue
		var tip := _skel.get_bone_global_rest(ti).origin
		_tips[lower] = _skel.get_bone_global_rest(li).affine_inverse() * tip
		_ground = minf(_ground, tip.dot(_up))
	if _ground == INF:
		_ground = 0.0
	var hind: Array = _sk["hind"][0]
	var j: Array[Vector3] = []
	for b in hind:
		j.append(_skel.get_bone_global_rest(_skel.find_bone(str(b))).origin)
	_thigh = (j[1] - j[0]).length()
	_shin = (j[2] - j[1]).length()
	var front: Array = _sk["front"][0]
	for leg in _sk["front"]:
		var s0 := _skel.get_bone_global_rest(_skel.find_bone(str(leg[0]))).origin
		var e0 := _skel.get_bone_global_rest(_skel.find_bone(str(leg[1])))
		var p0: Vector3 = e0 * (_tips.get(str(leg[1]), Vector3.ZERO) as Vector3)
		_stand[str(leg[0])] = atan2((e0.origin - s0).dot(_fwd), -(e0.origin - s0).dot(_up))
		_stand[str(leg[1])] = atan2((p0 - e0.origin).dot(_fwd), -(p0 - e0.origin).dot(_up))
	_arm = (_skel.get_bone_global_rest(_skel.find_bone(str(front[1]))).origin - _skel.get_bone_global_rest(_skel.find_bone(str(front[0]))).origin).length()
	var ti := _skel.find_bone(str(_sk["trunk"]))
	var si := _skel.find_bone(str(_sk["front"][0][0]))
	if ti < 0 or si < 0:
		return
	var pivot := _skel.get_bone_global_rest(ti).origin - _up * float(poses["sit"]["drop"]) * _hip_h
	var arm := _skel.get_bone_global_rest(si).origin - _skel.get_bone_global_rest(ti).origin
	# the front legs bent (POSES "bend") stand lower than straight ones
	var bend := deg_to_rad(float(poses["sit"].get("bend", 0.0)))
	var reach := _ground + (_skel.get_bone_global_rest(si).origin.dot(_up) - _ground) * cos(bend)
	for deg in range(0, 81):
		_sit_turn = float(deg)
		if (pivot + Basis(_side, deg_to_rad(float(deg))) * arm).dot(_up) >= reach:
			break


## Uses other measures for a pose (as POSES has them), as the self-test does to compare them.
func set_pose(kind: String, p: Dictionary) -> void:
	poses[kind] = p
	if _skel != null and _sk.get("poses", true):
		_measure_sit()


## Where a joint is now, and the tip of the paw on a lower leg.
func _joint(bone: String) -> Vector3:
	return _skel.get_bone_global_pose(_skel.find_bone(bone)).origin


func _tip(lower: String) -> Vector3:
	return _skel.get_bone_global_pose(_skel.find_bone(lower)) * (_tips.get(lower, Vector3.ZERO) as Vector3)


## Turns a bone about the dog's side axis so that its far end (at "end" now) points along "dir",
## a share w of the way.
func _aim(bone: String, end: Vector3, dir: Vector3, w: float) -> void:
	var cur := end - _joint(bone)
	cur -= _side * cur.dot(_side)
	var want := dir - _side * dir.dot(_side)
	if cur.length() < 1e-6 or want.length() < 1e-6:
		return
	_turn(bone, rad_to_deg(cur.signed_angle_to(want, _side)) * w)


## Sitting or lying (POSES), a share w of the way: the hips down, the trunk up (sitting), the neck
## forward and the head back to level, the front legs straight down to the ground (sitting) or
## resting on it stretched forward (lying), and each hind leg folded so that its hock rests on the
## ground behind the hip (the knee forward) with the paw flat ahead of it.
func _rest_pose(kind: String, w: float) -> void:
	var p: Dictionary = poses[kind]
	var turn := _sit_turn if kind == "sit" else 0.0
	var root := _skel.find_bone(str(_sk["root"]))
	if root >= 0:
		_skel.set_bone_pose_position(root, _skel.get_bone_pose_position(root) - _up * float(p["drop"]) * _hip_h * w)
	_turn(str(_sk["trunk"]), turn * w)
	_turn(str(_sk["neck"]), -turn * float(p["neck"]) * w)
	_turn(str(_sk["head"]), turn * float(p["head"]) * w)
	for leg in _sk["front"]:
		if kind == "sit":
			# each part of the leg as the dog stands, then bent forward at the elbow: the upper
			# part a little ahead, the lower part back to the paw
			var b := deg_to_rad(float(p.get("bend", 0.0)))
			var au := float(_stand.get(str(leg[0]), 0.0)) + b
			var al := float(_stand.get(str(leg[1]), 0.0)) - b
			_aim(str(leg[0]), _joint(str(leg[1])), _fwd * sin(au) - _up * cos(au), w)
			_aim(str(leg[1]), _tip(str(leg[1])), _fwd * sin(al) - _up * cos(al), w)
		else:
			# the elbow down on the ground ahead of the shoulder, the forearm flat on it
			var drop := clampf(_joint(str(leg[0])).dot(_up) - _ground - 0.1 * _arm, 0.0, _arm)
			_aim(str(leg[0]), _joint(str(leg[1])), _fwd * sqrt(_arm * _arm - drop * drop) - _up * drop, w)
			_aim(str(leg[1]), _tip(str(leg[1])), _fwd - _up * 0.05, w)
	for leg in _sk["hind"]:
		var hip := _joint(str(leg[0]))
		var hock := hip - _up * ((hip.dot(_up) - _ground) - 0.06 * (_thigh + _shin)) - _fwd * float(p["back"]) * _shin
		var to := hock - hip
		to -= _side * to.dot(_side)
		var d := clampf(to.length(), absf(_thigh - _shin) + 1e-3, _thigh + _shin - 1e-3)
		var bend := acos(clampf((_thigh * _thigh + d * d - _shin * _shin) / (2.0 * _thigh * d), -1.0, 1.0))
		var k1 := Basis(_side, bend) * to.normalized()
		var k2 := Basis(_side, -bend) * to.normalized()
		var knee_dir := k1 if k1.dot(_fwd) > k2.dot(_fwd) else k2
		_aim(str(leg[0]), _joint(str(leg[1])), knee_dir, w)
		_aim(str(leg[1]), _joint(str(leg[2])), hock - _joint(str(leg[1])), w)
		_aim(str(leg[2]), _tip(str(leg[2])), _fwd - _up * 0.15, w)


## On top of the animation: a shorter stride, the pose (sitting or lying), and the tail that wags
## while the dog is glad to see someone.
func _after_animation() -> void:
	if _skel == null:
		return
	var stride := float(_sk.get("stride", STRIDE))
	if stride < 1.0 and _ap != null and _ap.current_animation == str(_sk["anims"]["walk"]):
		for i in _neutral:
			_skel.set_bone_pose_rotation(i, _neutral[i].slerp(_skel.get_bone_pose_rotation(i), stride))
	if _pose_w > 0.001 and _sk.get("poses", true):
		_rest_pose(_last_pose, smoothstep(0.0, 1.0, _pose_w))
	if _wag > 0.0:
		var a := sin(_clock * 18.0) * 0.5 * clampf(_wag, 0.0, 1.0)
		for b in _sk["tail"]:
			var i := _skel.find_bone(b)
			if i < 0:
				continue
			var up := (_skel.get_bone_global_pose(i).basis.inverse() * _up).normalized()
			_skel.set_bone_pose_rotation(i, _skel.get_bone_pose_rotation(i) * Quaternion(up, a))


## Turns a bone (and what hangs on it) about the dog's side axis, in degrees.
func _turn(bone: String, deg: float) -> void:
	if absf(deg) < 0.01 or bone == "":
		return
	var i := _skel.find_bone(bone)
	if i < 0:
		return
	var parent := _skel.get_bone_parent(i)
	var pb := _skel.get_bone_global_pose(parent).basis.orthonormalized() if parent >= 0 else Basis()
	var g := _skel.get_bone_global_pose(i).basis.orthonormalized()
	var local := pb.inverse() * Basis(_side, deg_to_rad(deg)) * g
	_skel.set_bone_pose_rotation(i, local.get_rotation_quaternion())


func _process(delta: float) -> void:
	if dog == null or not main.animate:
		return
	_clock += delta
	_wag = maxf(0.0, _wag - delta * 0.4)
	_t += delta
	# into the pose and out of it, in about a second
	if _pose != "":
		_last_pose = _pose
	_pose_w = move_toward(_pose_w, 1.0 if _pose != "" else 0.0, delta * 1.2)
	var env: PlantEnvironment = main.surroundings
	var hour: float = env.hour if env != null else 12.0
	var shelter := hour < 6.0 or hour > 19.0 or (env != null and (env.weather == PlantEnvironment.Weather.RAIN or env.weather == PlantEnvironment.Weather.STORM))
	if _kind == "cat":
		_process_cat(delta, shelter)
		return
	if shelter and _state != "inside":
		_state = "going in"
	match _state:
		"rest":
			_play("idle", 0.7)
			# at the door it sits a while, and later lies down for a nap
			if _t > 4.0 and _pose == "":
				_pose = "sit" if _t < 30.0 else ""
			if _t > 30.0 and _pose != "lie":
				_pose = "lie"
			var who := _someone_near()
			if who != null:
				_who = who
				_state = "greet"
				_pose = ""
				_t = 0.0
				_wag = 1.0
			elif _t > _rng.randf_range(40.0, 70.0):
				_pose = ""
				var ang := _rng.randf_range(0.0, TAU)
				_target = _home + Vector3(cos(ang), 0, sin(ang)) * _rng.randf_range(1.5, HOME_RANGE)
				_target.y = _home.y
				_state = "wander"
				_t = 0.0
		"wander":
			# it gets up first
			if _pose_w > 0.05:
				_play("idle")
			elif _go(_target, delta):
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
				var gap := dog.position.distance_to(_who.global_position)
				if gap > 1.4:
					# it gallops to catch up, then trots alongside
					_walk_to(Vector3(to.x, _home.y, to.z), delta, 2.4 if gap > 4.0 else 1.4)
				else:
					_play("idle")
					_face(_who.global_position)
		"back":
			if _go(_door(), delta):
				dog.rotation.y = atan2(_out.x, _out.z)
				_state = "rest"
				_t = 0.0
		"going in":
			if _go(_home + _out * 0.2, delta):
				dog.visible = false
				_state = "inside"
		"inside":
			if not shelter:
				dog.visible = true
				dog.position = _door()
				_stand_y = _home.y
				_state = "rest"
				_t = 0.0


## The cat: it rests a little where it is, then sets off to some place of the plant, now and then
## at a run; at night and in the rain it goes back into its house. When an operator or an engineer
## of the rounds comes by, it walks right in front of them for a while.
func _process_cat(delta: float, shelter: bool) -> void:
	if shelter and _state != "inside" and _state != "going in" and _state != "posing":
		_state = "going in"
	match _state:
		"going in":
			if _go(_home + _out * 0.15, delta, 1.2):
				dog.visible = false
				_state = "inside"
		"inside":
			if not shelter:
				dog.visible = true
				dog.position = _door()
				_stand_y = _home.y
				_state = "rest"
				_t = 0.0
		"rest":
			_play("idle")
			var who := _someone_near()
			if who != null and not shelter:
				_who = who
				_state = "greet"
				_t = 0.0
			elif not shelter and _t > _rng.randf_range(6.0, 16.0):
				var b: AABB = main._bounds()
				_target = Vector3(_rng.randf_range(b.position.x - 2.0, b.end.x + 2.0), _home.y, _rng.randf_range(b.position.z - 2.0, b.end.z + 2.0))
				if not ppe:
					# without protective equipment, some place round the area, out of it
					var a := _area()
					for k in 12:
						_target = Vector3(_rng.randf_range(a.position.x - 8.0, a.end.x + 8.0), _home.y, _rng.randf_range(a.position.y - 8.0, a.end.y + 8.0))
						if not a.has_point(Vector2(_target.x, _target.z)):
							break
				# now and then a perch: the top of something low enough to jump onto (in the area,
				# so only in protective equipment)
				var perch := _perch() if ppe else Vector3.INF
				if perch != Vector3.INF and _rng.randf() < 0.35:
					_target = perch
				_pace = 2.4 if _rng.randf() < 0.3 else 0.8
				_state = "wander"
				_t = 0.0
		"wander":
			if _go(_target, delta, _pace):
				_state = "rest"
				# up on something it stays longer, in the sun
				_t = -_rng.randf_range(15.0, 35.0) if _stand_y > _home.y + 0.3 else 0.0
		"greet":
			if not is_instance_valid(_who) or _t > FOLLOW_FOR:
				_who = null
				_state = "rest"
				_t = 0.0
			else:
				# right in front of them, in their way
				var ahead: Vector3 = _who.global_position + _who.global_basis.z.normalized() * 0.7
				ahead.y = _home.y
				var gap := dog.position.distance_to(ahead)
				if gap > 0.3:
					_walk_to(ahead, delta, 2.4 if gap > 3.0 else 1.2)
				else:
					_play("idle")
					_face(_who.global_position)
		_:
			# held where it is, as it was set (the self-test poses it)
			pass


## Takes the pet to a point by a way round what it can't get onto (PlantCrew.route on the ground
## plan), a stretch at a time; true once it is there. A trip that stays stuck gives up.
func _go(p: Vector3, delta: float, pace := 1.0) -> bool:
	_refresh_surfaces()
	if p.distance_to(_trip_to) > 0.05:
		_trip_to = p
		_stuck = 0.0
		_best = INF
		_since_best = 0.0
		var here := dog.global_position
		var b: AABB = main._bounds()
		var area := Rect2(b.position.x, b.position.z, b.size.x, b.size.z).grow(8.0)
		_path = []
		for q in PlantCrew.route(Vector2(here.x, here.z), Vector2(p.x, p.z), _walls(), area):
			_path.append(Vector3(q.x, p.y, q.y))
	if _path.is_empty():
		return true
	if _walk_to(_path[0], delta, pace):
		_path.pop_front()
		_stuck = 0.0
		_best = INF
		_since_best = 0.0
		return _path.is_empty()
	var gap := Vector2(dog.global_position.x - (_path[0] as Vector3).x, dog.global_position.z - (_path[0] as Vector3).z).length()
	if gap < _best - 0.1:
		_best = gap
		_since_best = 0.0
	else:
		_since_best += delta
	if _stuck > 2.5 or _since_best > 3.0:
		# a way that doesn't open: the pet gives this trip up
		_path.clear()
		_trip_to = Vector3.INF
		return true
	return false


## The process area (the equipment and 2.5 m round it): a pet in protective equipment goes in like
## the people of the rounds, one without it stays out.
func _area() -> Rect2:
	return main.crew._ring() if main.crew != null else Rect2()


## The plans of what the pet can neither pass under nor get onto from the ground, for the routes,
## and the whole area when the pet has no protective equipment on.
func _walls() -> Array:
	var out := []
	if not ppe and _area().has_area():
		out.append(_area())
	var reach := CAT_JUMP if _kind == "cat" else DOG_STEP
	var tall := CAT_HEIGHT if _kind == "cat" else DOG_HEIGHT
	for sf in _surfaces:
		if float(sf[1]) <= _home.y + tall and float(sf[2]) - _home.y > reach:
			out.append(sf[0])
	return out


## Walks the pet a step towards a point, round what is in its way, up onto what it can get onto and
## down again (the cat); true once it is there.
func _walk_to(p: Vector3, delta: float, pace := 1.0) -> bool:
	_refresh_surfaces()
	var here := dog.global_position
	var d := p - here
	d.y = 0.0
	var step := WALK_SPEED * pace * delta
	if d.length() <= step:
		var top := _surface_at(Vector2(p.x, p.z), _stand_y)
		dog.global_position = Vector3(p.x, here.y, p.z)
		if top < INF:
			_climb(top)
		_lift(delta)
		return true
	if pace >= 1.8:
		_play("run", 1.0)
		if _kind == "cat":
			_drop_hat()
	else:
		_play("walk", 1.3 * pace)
	# straight on, else turned a little more each try to either side, along what blocks the way
	var dir := d.normalized()
	var moved := false
	# without protective equipment the pet doesn't step into the area (it waits at its edge)
	var keep_out := not ppe and _area().has_area() and not _area().has_point(Vector2(here.x, here.z))
	for ang in [0.0, 30.0, -30.0, 60.0, -60.0, 90.0, -90.0, 120.0, -120.0]:
		var dd := dir.rotated(Vector3.UP, deg_to_rad(ang))
		var q := here + dd * maxf(step, 0.06)
		if keep_out and _area().has_point(Vector2(q.x, q.z)):
			continue
		var top := _surface_at(Vector2(q.x, q.z), _stand_y)
		if top == INF:
			continue
		dog.global_position = Vector3(here.x + dd.x * step, here.y, here.z + dd.z * step)
		_climb(top)
		_face(here + dd)
		moved = true
		break
	if moved:
		_stuck = 0.0
	else:
		_stuck += delta
		_play("idle")
	_lift(delta)
	return false


## Starts a hop when the height the pet stands at changes (onto a pump, down to the ground).
func _climb(top: float) -> void:
	if absf(top - _stand_y) < 0.04:
		return
	if absf(top - _stand_y) < 0.12:
		_stand_y = top
		return
	_hop_from = dog.global_position.y
	_stand_y = top
	_hop_t = 0.0


## The height of the pet this frame: where it stands, or on the arc of a hop.
func _lift(delta: float) -> void:
	var y := _stand_y
	if _hop_t >= 0.0:
		_hop_t += delta / HOP_TIME
		if _hop_t >= 1.0:
			_hop_t = -1.0
		else:
			y = lerpf(_hop_from, _stand_y, _hop_t) + sin(PI * _hop_t) * HOP_ARC
	dog.global_position.y = y


## The height the pet stands at on a point of the plan, coming from height y: the top of the highest
## thing there it is on or can get onto, or the ground; INF when something there is too tall to
## get onto and too low to pass under.
func _surface_at(at: Vector2, y: float) -> float:
	var reach := CAT_JUMP if _kind == "cat" else DOG_STEP
	var tall := CAT_HEIGHT if _kind == "cat" else DOG_HEIGHT
	var top := _home.y
	for sf in _surfaces:
		if not (sf[0] as Rect2).grow(0.15).has_point(at):
			continue
		if float(sf[1]) > y + tall:
			continue
		if float(sf[2]) - y > reach:
			return INF
		top = maxf(top, float(sf[2]))
	return top


## A place on top of a piece of equipment the cat can jump onto from the ground, if there is one.
func _perch() -> Vector3:
	_refresh_surfaces()
	var spots := []
	for sf in _surfaces:
		var r: Rect2 = sf[0]
		var h := float(sf[2]) - _home.y
		# a part that stands on the ground (one up on legs, the cat walks under)
		if bool(sf[3]) and float(sf[1]) - _home.y <= CAT_HEIGHT and h > 0.4 and h <= CAT_JUMP and minf(r.size.x, r.size.y) > 0.35 				and _surface_at(r.get_center(), _home.y) < INF:
			spots.append(Vector3(r.get_center().x, _home.y, r.get_center().y))
	if spots.is_empty():
		return Vector3.INF
	return spots[_rng.randi() % spots.size()]


## The plans of the equipment and of the pieces of pipe, with their bottoms and tops, again when the
## scene changes ([Rect2, bottom, top, whether it is a piece of equipment]).
func _refresh_surfaces() -> void:
	var sig := "%d:%d" % [main.entries.size(), main.scenes_loaded]
	if sig == _surf_sig:
		return
	_surf_sig = sig
	_surfaces.clear()
	for id in main.entries.keys():
		var e: Dictionary = main.entries[id]
		var node: Node3D = e.get("node")
		if node == null or not is_instance_valid(node) or not node.is_visible_in_tree():
			continue
		var d: Dictionary = e.get("data", {})
		var item: bool = e.get("kind", "") == "item"
		if item and (bool(d.get("badge", false)) or bool(d.get("inst", false))):
			continue
		if not item and e.get("kind", "") != "line":
			continue
		if d.has("site"):
			# the objects of the site that stand at a point (drums, crates, a parked loader): the dog
			# goes round them and the cat gets up on them; the fences and walls stay out
			var kind := str(d.get("site", ""))
			if str(d.get("shape", SiteObjects.shape_of(kind))) != "point" or kind == "gate":
				continue
			if str(d.get("cat", "")) == "Nature":
				# a tree: its trunk, which the pet goes round
				var tb: AABB = main._node_bounds(node)
				var c := tb.get_center()
				_surfaces.append([Rect2(c.x - 0.3, c.z - 0.3, 0.6, 0.6), tb.position.y, tb.end.y, false])
				continue
		# each part on its own (the skid, the motor, the casing of a compressor), so the cat goes up
		# a package a level at a time
		for m in node.find_children("*", "MeshInstance3D", true, false):
			var mi := m as MeshInstance3D
			if mi.mesh == null or not mi.is_visible_in_tree():
				continue
			var pb: AABB = mi.global_transform * mi.get_aabb()
			if pb.size.x < 0.03 and pb.size.z < 0.03:
				continue
			_surfaces.append([Rect2(pb.position.x, pb.position.z, pb.size.x, pb.size.z), pb.position.y, pb.end.y, item])


func _face(p: Vector3) -> void:
	var d := p - dog.position
	if Vector2(d.x, d.z).length() > 0.05:
		dog.rotation.y = lerp_angle(dog.rotation.y, atan2(d.x, d.z), 0.15)


## An operator or an engineer of the rounds near the house (near the cat, for the cat), if any.
func _someone_near() -> Node3D:
	if main.crew == null:
		return null
	for p in main.crew._people:
		var n = p["node"]
		var from := dog.position if _kind == "cat" else _home
		if is_instance_valid(n) and (n as Node3D).visible and (n as Node3D).global_position.distance_to(from) < NOTICE:
			return n
	return null


# --- the house ------------------------------------------------------------------------------

## The doghouse, facing +z: the wooden house made with Meshy (doghouse.glb, 0.9 m tall) with the
## dog's name on the bone over its door, or, without it, a simple one drawn here.
func _doghouse() -> Node3D:
	var m := _house_model("doghouse.glb", Vector3(0, 0.62, 0.468), 40)
	return m if m != null else _plain_doghouse()


## The cat house, facing +z: a wooden house on legs with a cat's ears on the roof and a cat's face
## for a door (cathouse.glb, made with Meshy, 0.6 m tall), the cat's name on the plate under the door.
func _cathouse() -> Node3D:
	var m := _house_model("cathouse.glb", Vector3(0, 0.17, 0.262), 26)
	return m if m != null else Node3D.new()


func _house_model(file: String, plate_at: Vector3, size: int) -> Node3D:
	if not ResourceLoader.exists(PETS_DIR + file):
		return null
	var m: Node3D = (load(PETS_DIR + file) as PackedScene).instantiate()
	var name_plate := Label3D.new()
	name_plate.text = pet_name
	name_plate.font_size = size
	name_plate.pixel_size = 0.0011
	name_plate.modulate = Color(0.22, 0.12, 0.05)
	name_plate.outline_size = 0
	name_plate.position = plate_at
	m.add_child(name_plate)
	return m


## A doghouse drawn here: white plank walls, a red pitched roof, an arched door, the name over it.
func _plain_doghouse() -> Node3D:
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

## A hard hat on the head and a collar with the badge (the vest is part of the model). The places
## come from tools/rig_animal.py (<pet>.json), in the units of the dog's skeleton.
func _dress(n: Node3D) -> void:
	if _skel == null or _info.is_empty():
		return
	var u: float = _gear / float((_info.get("scale", [0.065])[0]))
	var head_top: Array = _info.get("head_top", [2.1, 4.2, 0.0])
	var neck: Array = _info.get("neck", [1.5, 3.1, 0.0])
	# the hard hat: a dome and a brim, 7 cm across, between the ears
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
	_hang(str(_sk["head"]), cap, Vector3(head_top[0], head_top[1] - 0.012 * u, head_top[2]))
	_hat = cap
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
	var c := _part(collar, _box(Vector3(0.004, 0.05, 0.035) * u), Vector3(0.045 * u, -0.05 * u, 0), card)
	var head_band := _part(collar, _box(Vector3(0.0045, 0.012, 0.035) * u), Vector3(0.045 * u, -0.031 * u, 0), red)
	head_band.name = "badge_band"
	for line in [[pet_name.to_upper(), -0.045, 40], ["MASCOTE", -0.06, 28]]:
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
	_hang(str(_sk["neck"]), collar, Vector3(neck[0], neck[1], neck[2]))


## The cat's hard hat falls off: it leaves the head, tumbles to the ground behind the cat and stays
## there, upside up, until the mascot is made again.
func _drop_hat() -> void:
	if _hat == null or _hat_fell or not is_instance_valid(_hat):
		return
	_hat_fell = true
	var g := _hat.global_transform
	_hat.get_parent().remove_child(_hat)
	add_child(_hat)
	_hat.global_transform = g
	var back := -dog.global_basis.z.normalized() * 0.25
	var land := Vector3(g.origin.x + back.x, _home.y + 0.01, g.origin.z + back.z)
	var tw := create_tween()
	tw.set_parallel(true)
	tw.tween_property(_hat, "global_position", land, 0.7).set_trans(Tween.TRANS_BOUNCE).set_ease(Tween.EASE_OUT)
	tw.tween_property(_hat, "rotation", Vector3(0.0, _hat.rotation.y + 2.4, 0.12), 0.7)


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
	# the gear and its place are given with the pet facing +x: turn them to the skeleton's frame
	node.transform = _skel.get_bone_global_rest(i).affine_inverse() * to_root.affine_inverse() * Transform3D(_canon, _canon * at)
	att.add_child(node)
