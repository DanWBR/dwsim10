## The languages of the window. Each language is one gettext file with the English text as its key:
## locales/<language>/viewer3d.po among the catalogs of DWSIM (DWSIMCore/locales), so that the
## same merge, check and glossary cover the window and DWSIM. tools/make_pot.py writes the template
## (locales/templates/viewer3d.pot). The builds of DWSIM copy the catalogs next to the program, and
## DWSIM passes that folder with --locales=<folder> and its own language with --lang=pt-BR. Without
## --locales the window reads the catalogs of the repository when it runs from the sources, and a
## file put in res://locales (pt_BR.po) is read too. Without --lang, or when a text is missing from
## the file, the window shows the English text.
class_name Locales
extends RefCounted

const FOLDER := "res://locales"
const DOMAIN := "viewer3d"


## Loads every language that the folders have and picks the one of the command line; returns the
## locale in use ("en" when the window stays in English).
static func setup() -> String:
	var want := ""
	var given := ""
	for arg in OS.get_cmdline_user_args():
		if arg.begins_with("--lang="):
			want = arg.get_slice("=", 1).strip_edges()
		elif arg.begins_with("--locales="):
			given = arg.substr(arg.find("=") + 1).strip_edges().trim_prefix("\"").trim_suffix("\"")
	_load_folder(FOLDER)
	var shared := given
	if shared == "" or not DirAccess.dir_exists_absolute(shared):
		# a run from the sources: the catalogs of the repository, two folders up from the project
		shared = ProjectSettings.globalize_path("res://").path_join("../../locales").simplify_path()
	_load_shared(shared)
	return use(want)


## The files of a folder of the project, one per language (pt_BR.po).
static func _load_folder(folder: String) -> void:
	var dir := DirAccess.open(folder)
	if dir == null:
		return
	for f in dir.get_files():
		# an exported window lists its files with the extension of the copy it reads
		var file := f.trim_suffix(".remap")
		if file.get_extension() in ["po", "mo"]:
			_add(folder.path_join(file))


## The catalogs of DWSIM: one folder per language, with the file of the window in each.
static func _load_shared(folder: String) -> void:
	if not DirAccess.dir_exists_absolute(folder):
		return
	for lang in DirAccess.get_directories_at(folder):
		var path := folder.path_join(lang).path_join(DOMAIN + ".po")
		if FileAccess.file_exists(path):
			_add(path)


static func _add(path: String) -> void:
	var t = load(path)
	if t is Translation:
		TranslationServer.add_translation(t)


## Switches the window to a language ("pt-BR", "pt_BR" or "pt"); English when it has no file.
static func use(lang: String) -> String:
	var code := lang.replace("-", "_")
	if code == "" or code.begins_with("en"):
		TranslationServer.set_locale("en")
		return "en"
	# the same code first, so that zh_TW doesn't take zh_CN only because both are Chinese
	var loaded := TranslationServer.get_loaded_locales()
	for loc in loaded:
		if loc == code:
			TranslationServer.set_locale(loc)
			return loc
	for loc in loaded:
		if loc.get_slice("_", 0) == code.get_slice("_", 0):
			TranslationServer.set_locale(loc)
			return loc
	TranslationServer.set_locale("en")
	return "en"
