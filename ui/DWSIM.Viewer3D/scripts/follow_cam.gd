## Follows a person of the plant (an operator on rounds, an engineer, a mechanic on a job) with a
## perspective camera of its own. In third person the camera rides behind and above the shoulder and
## trails the walk lazily, so it swings round the corners after the person does; in first person it
## looks from the eyes. J follows the next person, Shift+J changes between third and first person, the
## wheel brings the camera in or out, and Esc gives the plant view back.
class_name PersonFollow
extends Node

## How far behind and above the person the camera rides in third person, in metres.
const BEHIND := 3.6
const ABOVE := 1.9
## How fast the camera catches up with the person's heading (third person, first person), per second.
const TURN_LAG := 1.6
const EYE_LAG := 6.0
## The render layer of the followed person's meshes, which the camera leaves out in first person.
const BODY_LAYER := 1 << 19

var main: Node
var cam: Camera3D
var person: Node3D
var first := false
var active := false
var _yaw := 0.0
var _pos := Vector3.ZERO
var _dist := BEHIND


func _init(owner_main: Node) -> void:
	main = owner_main


func _ready() -> void:
	cam = Camera3D.new()
	cam.fov = 55.0
	cam.near = 0.05
	cam.far = 4000.0
	add_child(cam)


## The people out on the plant now: those of the rounds and those of the maintenance jobs.
func people() -> Array:
	var out := []
	for holder in [main.crew, main.maintenance]:
		if holder == null:
			continue
		for c in (holder as Node).get_children():
			if c is Node3D and c.has_meta("k") and (c as Node3D).is_visible_in_tree():
				out.append(c)
	return out


## The name the rounds or the maintenance log give the person.
func _name_of(n: Node3D) -> String:
	if main.crew != null:
		for p in main.crew._people:
			if p["node"] == n:
				return str(p["name"])
	if main.maintenance != null:
		for j in main.maintenance._jobs:
			for p in j["people"]:
				if p["node"] == n:
					return str(j["name"])
	return tr("a person")


func follow_next() -> void:
	var all := people()
	if all.is_empty():
		main._show_toast("Nobody is out on the plant now. The rounds and the maintenance jobs (K) bring people out.")
		return
	var i := all.find(person)
	person = all[(i + 1) % all.size()]
	if not active:
		active = true
		# the hover and the picking of the plant view don't apply to this camera
		main._mouse = Vector2(-1, -1)
		main._mouse_dirty = true
	cam.make_current()
	_snap()
	main._show_toast((tr("Following %s (J: next, Shift+J: third person, Esc: back)") if first \
		else tr("Following %s (J: next, Shift+J: first person, Esc: back)")) % _name_of(person))


func stop() -> void:
	if not active:
		return
	active = false
	person = null
	if main.field_mode == null or not main.field_mode.active:
		main.rig.camera.make_current()


## Puts the camera at once where it belongs, without the lag (a new person, a new mode).
func _snap() -> void:
	for m in person.find_children("*", "VisualInstance3D", true, false):
		(m as VisualInstance3D).layers |= BODY_LAYER
	var f := _facing()
	_yaw = atan2(f.x, f.z)
	_pos = _third_person_spot()
	_place(0.0)


func handle(event: InputEvent) -> bool:
	if event is InputEventKey and event.pressed and not event.echo:
		var k := event as InputEventKey
		if k.keycode == KEY_J and not k.ctrl_pressed:
			if k.shift_pressed:
				if active:
					first = not first
					_snap()
					main._show_toast("First person" if first else "Third person")
			else:
				follow_next()
			return true
		if active and k.keycode == KEY_ESCAPE:
			stop()
			return true
		if active and k.keycode == KEY_F2:
			# the field operator takes the camera
			stop()
			return false
	if not active:
		return false
	if event is InputEventMouseButton:
		var mb := event as InputEventMouseButton
		if mb.pressed and mb.button_index == MOUSE_BUTTON_WHEEL_UP:
			_dist = clampf(_dist * 0.85, 1.6, 12.0)
		elif mb.pressed and mb.button_index == MOUSE_BUTTON_WHEEL_DOWN:
			_dist = clampf(_dist / 0.85, 1.6, 12.0)
		return true
	if event is InputEventMouseMotion:
		return true
	return false


func _process(delta: float) -> void:
	if not active:
		return
	if person == null or not is_instance_valid(person) or not person.is_visible_in_tree():
		# the person went back inside: the next one, or the plant view when nobody is out
		var all := people()
		if all.is_empty():
			stop()
			main._show_toast("The person went back inside, and nobody else is out on the plant.")
			return
		person = all[0]
		_snap()
	_place(delta)


func _facing() -> Vector3:
	var f := person.global_transform.basis.z
	f.y = 0.0
	return f.normalized() if f.length() > 1e-4 else Vector3.FORWARD


## The eyes of the person: the head bone of a realistic character, else a height over the feet.
func _eye() -> Vector3:
	for s in person.find_children("*", "Skeleton3D", true, false):
		var sk := s as Skeleton3D
		var i := sk.find_bone("Head")
		if i >= 0:
			return sk.global_transform * sk.get_bone_global_pose(i).origin + Vector3(0, 0.07, 0)
	return person.global_position + Vector3(0, PlantPeople.HEIGHT - 0.12, 0)


func _third_person_spot() -> Vector3:
	var fwd := Vector3(sin(_yaw), 0.0, cos(_yaw))
	var side := fwd.cross(Vector3.UP)
	# a little to the right of the shoulder, so the person doesn't hide the way ahead
	return person.global_position - fwd * _dist - side * 0.45 + Vector3(0, ABOVE, 0)


func _place(delta: float) -> void:
	var f := _facing()
	var lag := EYE_LAG if first else TURN_LAG
	_yaw = lerp_angle(_yaw, atan2(f.x, f.z), 1.0 - exp(-delta * lag)) if delta > 0.0 else atan2(f.x, f.z)
	var fwd := Vector3(sin(_yaw), 0.0, cos(_yaw))
	if first:
		var eye := _eye()
		# a little in front of the eyes, so the camera doesn't see the inside of the head
		cam.global_position = eye + fwd * 0.18
		cam.look_at(eye + fwd * 8.0 - Vector3(0, 1.0, 0), Vector3.UP)
		cam.cull_mask = 0xFFFFF & ~BODY_LAYER
		return
	cam.cull_mask = 0xFFFFF
	var want := _third_person_spot()
	_pos = _pos.lerp(want, 1.0 - exp(-delta * 2.5)) if delta > 0.0 else want
	cam.global_position = _pos
	cam.look_at(person.global_position + Vector3(0, 1.35, 0) + fwd * 1.5, Vector3.UP)
