## The files a field station needs from the DWSIM of another computer (the view and the islands of
## the plant model, the models of the props): asked by the path the scene names, kept in the
## window's data folder by their hash, so a file comes over the network once.
extends Node

const DIR := "user://field_files"

var main: Node
## The path on DWSIM's computer -> the copy here ("" when DWSIM could not give it).
var _local := {}
## The path -> what to call when the copy is here.
var _waiting := {}
## The path -> where its copy goes, while its parts come.
var _target := {}
## The path -> the parts that came, by number.
var _parts := {}


func _ready() -> void:
	DirAccess.make_dir_recursive_absolute(DIR)


## The copy of a file here, or "" until it came.
func cached(path: String) -> String:
	return str(_local.get(path, ""))


## Calls done with the copy of a file here, once it is here (at once when it already is).
func fetch(path: String, done: Callable) -> void:
	if _local.has(path):
		done.call(_local[path])
		return
	if _waiting.has(path):
		_waiting[path].append(done)
		return
	_waiting[path] = [done]
	main.link.send({"type": "file.info", "path": path})


func on_info(m: Dictionary) -> void:
	var path := str(m.get("path", ""))
	if not _waiting.has(path):
		return
	var ext := path.get_extension()
	var local := ProjectSettings.globalize_path(DIR.path_join(str(m.get("sha", "x")) + ("." + ext if ext != "" else "")))
	if FileAccess.file_exists(local):
		_finish(path, local)
		return
	_target[path] = local
	_parts[path] = {}
	main.link.send({"type": "file.get", "path": path})


func on_part(m: Dictionary) -> void:
	var path := str(m.get("path", ""))
	if not _target.has(path):
		return
	var got: Dictionary = _parts[path]
	got[int(m.get("i", 0))] = Marshalls.base64_to_raw(str(m.get("data", "")))
	var n := int(m.get("n", 1))
	if got.size() < n:
		return
	var f := FileAccess.open(_target[path], FileAccess.WRITE)
	if f == null:
		_finish(path, "")
		return
	for i in n:
		f.store_buffer(got[i])
	f.close()
	var local: String = _target[path]
	_target.erase(path)
	_parts.erase(path)
	_finish(path, local)


## DWSIM could not give a file: whoever waits for it gets "" and draws a stand-in.
func on_error(m: Dictionary) -> void:
	var path := str(m.get("path", ""))
	if _waiting.has(path):
		_target.erase(path)
		_parts.erase(path)
		_finish(path, "")


func _finish(path: String, local: String) -> void:
	_local[path] = local
	var calls: Array = _waiting.get(path, [])
	_waiting.erase(path)
	for c in calls:
		(c as Callable).call(local)
