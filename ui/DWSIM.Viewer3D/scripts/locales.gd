## The languages of the window. Each language is one gettext file in res://locales (pt_BR.po for
## Brazilian Portuguese), with the English text as its key, so a new language only needs a new file
## there: tools/make_pot.py writes locales/messages.pot with every text to translate. DWSIM passes
## its own language with --lang=pt-BR; without it, or when a text is missing from the file, the
## window shows the English text.
class_name Locales
extends RefCounted

const FOLDER := "res://locales"


## Loads every language of the folder and picks the one of the command line; returns the locale
## in use ("en" when the window stays in English).
static func setup() -> String:
	var dir := DirAccess.open(FOLDER)
	if dir != null:
		for f in dir.get_files():
			# an exported window lists its files with the extension of the copy it reads
			var file := f.trim_suffix(".remap")
			if file.get_extension() in ["po", "mo"]:
				var t = load(FOLDER.path_join(file))
				if t is Translation:
					TranslationServer.add_translation(t)
	var want := ""
	for arg in OS.get_cmdline_user_args():
		if arg.begins_with("--lang="):
			want = arg.get_slice("=", 1).strip_edges()
	return use(want)


## Switches the window to a language ("pt-BR", "pt_BR" or "pt"); English when it has no file.
static func use(lang: String) -> String:
	var code := lang.replace("-", "_")
	if code == "" or code.begins_with("en"):
		TranslationServer.set_locale("en")
		return "en"
	for loc in TranslationServer.get_loaded_locales():
		if loc == code or loc.get_slice("_", 0) == code.get_slice("_", 0):
			TranslationServer.set_locale(loc)
			return loc
	TranslationServer.set_locale("en")
	return "en"
