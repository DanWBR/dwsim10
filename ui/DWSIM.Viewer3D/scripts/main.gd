## DWSIM 3D: shows the plant model of a DWSIM flowsheet and keeps it in step with DWSIM.
##
## Started by DWSIM with "-- --dwsim-port=N --dwsim-token=T", it connects back and draws the scene
## DWSIM sends. Started with "-- --dwsim-scene=file.json" it draws a saved scene on its own, and
## with "--capture-dir=folder --views=IsoSE,Plan" it saves those views as PNG files and quits.
##
## Mouse: left click selects (Ctrl adds), double click frames the item, right drag turns the view,
## middle drag (or Shift + right drag) moves it, the wheel zooms. Keys: see SHORTCUTS.
extends Node3D

const _ModelConvert = preload("res://scripts/model_convert.gd")
const _PlantModel = preload("res://scripts/plant_model.gd")
const _PointCloud = preload("res://scripts/point_cloud.gd")
const _CloudTools = preload("res://scripts/cloud_tools.gd")
const _CloudBridge = preload("res://scripts/cloud_bridge.gd")
const _CloudCheck = preload("res://scripts/cloud_check.gd")
const _FieldFiles = preload("res://scripts/field_files.gd")
const _FieldStation = preload("res://scripts/field_station.gd")
const _FieldConnect = preload("res://scripts/field_connect.gd")
const _Hazard = preload("res://scripts/hazard.gd")
const _FieldMode = preload("res://scripts/field_mode.gd")
const _AssistantChat = preload("res://scripts/assistant_chat.gd")
const _ModelReview = preload("res://scripts/model_review.gd")
const _LabelBox = preload("res://scripts/label_box.gd")
const _LiveView = preload("res://scripts/live.gd")
const _Twin3D = preload("res://scripts/twin3d.gd")
const _Dock = preload("res://scripts/dock.gd")
## The border of the equipment tags: a slate grey, so the study labels keep their colours.
const TAG_ACCENT := Color(0.36, 0.43, 0.52)

## The width of the panels at the sides; the Rounds panel at the bottom is wider.
const PANEL_W := 280.0
const FONT_SIZE := 12

## The keys and the mouse, in groups, for the help of the bottom bar (F1): two columns of groups.
const SHORTCUTS := [
	["View", [
		["1-4", "Isometric views"],
		["5", "Plan"],
		["6 / 7", "Front / right side"],
		["Q / E", "Turn 90 degrees"],
		["F", "Fit the plant"],
		["Shift+F", "Frame the selection"],
		["Drag the ground", "Move the view (Shift or Alt: turn it)"],
		["← → / ↑ ↓", "Move the plant / zoom, when the selection stays put (Shift: turn and tilt, Ctrl+↑↓: up and down)"],
	]],
	["Selection", [
		["Double click", "Open the editor (Enter too)"],
		["Shift+Enter", "Ask the DWSIM Assistant about the selection (or the plant)"],
		["F12", "Chat with the DWSIM Assistant in this window"],
		["Esc", "Clear the selection"],
		["Ctrl+K", "Search the commands, the equipment and the tags"],
	]],
	["Edit mode (F3)", [
		["F3", "Edit mode on / off"],
		["P", "Equipment menu (the palette)"],
		["U", "Site menu (build the site)"],
		["C", "Connect nozzles"],
		["Del", "Delete the selection"],
		["Drag", "Move on a 0.5 m grid (Alt: free)"],
		["Arrows", "Nudge the selection 0.5 m (Shift: 0.1 m)"],
		["PgUp / PgDn", "Raise / lower 0.5 m"],
		["T / Shift+T", "Turn the selection"],
		["Ctrl+Z / Y", "Undo / redo"],
	]],
	["Modes", [
		["F2", "Walk the plant (field operator)"],
		["B", "Flyby of the plant (Esc stops)"],
		["J / Shift+J", "Follow a person / first or third person (Esc: back)"],
		["K", "Rounds and maintenance log"],
	]],
	["Layers", [
		["L", "All labels (else the selected ones)"],
		["V", "Values on the plant"],
		["H", "Live gauges, twin labels and trends"],
		["I", "Insulation"],
		["R", "Pipe rack"],
		["G", "Grid"],
		["O", "The site around the plant"],
		["A", "Animation on / off"],
	]],
	["Surroundings", [
		["N", "Noon / night"],
		["W", "Next weather"],
		["M", "Sound on / off"],
		["F1", "This help"],
	]],
]
const KEY_VIEWS := {KEY_1: "IsoSE", KEY_2: "IsoSW", KEY_3: "IsoNW", KEY_4: "IsoNE", KEY_5: "Plan", KEY_6: "Front", KEY_7: "Right"}

var link: DwsimLink
var rig: CameraRig
var builder := SceneBuilder.new()
var editor: LayoutEditor
var tools: BuildTools
var site_builder: SiteBuilder
## The look and sound of building and demolishing (effects.gd).
var effects: SiteEffects
## Whether the site is made of objects the user can change (DWSIM's scene says it).
var site_adopted := false
var site_root: Node3D
## The relief of the ground (terrain.gd).
var terrain: SiteTerrain
## The heights the window last sent to DWSIM, so their echo in the scene is not loaded again.
var _terrain_sent := ""
var title_panel: PanelContainer
var _pending_select := ""
var animate := true
## The window opens in simulation mode, where the layout is locked: a drag on an item moves the view,
## and the keys that move, build or delete do nothing. Edit mode (F3, or the mode button under the
## title) unlocks them, so that the equipment does not move by accident.
var edit_mode := false
var mode_button: Button
## The button that asks the DWSIM Assistant about the selection; it shows when DWSIM has the
## assistant (the welcome says so) and the window is the one DWSIM opened.
var ask_button: Button
var assistant_available := false
var surroundings: PlantEnvironment
var life: PlantLife
## the gauges, machines and twin labels that follow the running plant (live.gd)
var live
## the digital twin's banner, rings, time bar, round and notes (twin3d.gd)
var twin3d
## "--focus=<id or tag>": the object the view goes to once the scene is in
var _focus_arg := ""
## The physical effect of a release a process safety study shows (hazard.gd).
var hazard: Node3D
var alarms := {}
var errors := {}
var _alarm_mat: StandardMaterial3D
var _error_mat: StandardMaterial3D
var values_root: Node3D
var flyby: Flyby
var props: PlantProps
var crew: PlantCrew
var maintenance: PlantMaintenance
## The camera that follows a person of the plant (J), in third or first person.
var follow: PersonFollow
## The mascot of the plant, if one is chosen (mascot.gd).
var mascot: PlantMascot
var grass: PlantGrass
var flyby_record := false
## Seconds per unit given on the command line (a recording); 0 takes the panel's setting.
var flyby_hold := 0.0
var _flyby_asked := false
var _hud_before := {}
var world_env: Environment

var world: Node3D
## The 3D model of the plant DWSIM imported, drawn under the equipment (plant_model.gd).
var plant_model: Node3D
var point_cloud: Node3D
## The measuring on the point clouds (cloud_tools.gd).
var cloud_tools: Node3D
## What a point cloud says to the simulation: the lines and the sizes of the field (cloud_bridge.gd).
var cloud_bridge: Node3D
## An existing plant against its scan: hidden volumes, deviation map, clashes and scanner places (cloud_check.gd).
var cloud_check: Node3D
## The files a field station fetches from DWSIM's computer (field_files.gd).
var files: Node
## The row of the environment panel that starts the field station (field_station.gd).
var field_station: Node
## The connect panel of a field station (field_connect.gd), or null.
var field_connect: PanelContainer
## The readings of the field from DWSIM: valves, bypass, fieldValves and gauges.
var field_readings := {}
## What the scene says of the field: valves, fieldValves and gauges, with their scales.
var field_info := {}
## The field operator walking the plant (field_mode.gd).
var field_mode: Node3D
## The chat with the DWSIM Assistant inside the window (assistant_chat.gd).
var assistant_chat: Node
## The panel of the layout editor (select, connect, delete), hidden in a field station.
var edit_panel: PanelContainer
var _field_on_scene := false
## The review of the plant model's groups (model_review.gd).
var model_review: Node3D
var _model_fitted := ""
var items_root: Node3D
var lines_root: Node3D
var insulation_root: Node3D
var rack_root: Node3D
var labels_root: Node3D
var ground: MeshInstance3D
var grid: MeshInstance3D
var sun: DirectionalLight3D

## id -> {node, data, kind ("item" or "line"), label}
var entries := {}
var scene_name := ""
## The file of the simulation DWSIM has open (empty when it has not been saved, or offline).
var scene_file := ""
## How many full scenes the window has drawn (a flowsheet of streams alone has no items, but has a scene).
var scenes_loaded := 0
var warnings: Array = []
var selected: Array = []

var hud: CanvasLayer
var title_label: Label
var status_label: Label
## The second line of the title strip, while a plant model or a point cloud reports something.
var title_note: Label
var info_panel: PanelContainer
var info_text: RichTextLabel
var card: PanelContainer
var toast: Label
## The view cube and the button that folds and opens the panels, in the bottom right corner.
var view_cube: ViewCube
var panels_button: Button
## The bars of icons on the left and at the bottom, with their menus (dock.gd).
var dock
## The search of the commands and of the plant (Ctrl+K).
var command_search: CommandSearch
var _dock_clock := 0.0
## The panels that fold under their title (_foldable): {panel, body, head, title, open}.
var _folds: Array = []
var _close_dialog: ConfirmationDialog
var _toast_time := 0.0

var _highlight: StandardMaterial3D
var _hover_mat: StandardMaterial3D
## The objects DWSIM marks in a colour of their own (a HAZOP node), and that colour's overlay.
var highlighted := {}
var _highlight_mat: StandardMaterial3D
var _hover_id := ""
var _hover_box: MeshInstance3D
var _hover_tip: Label
var _mouse := Vector2(-1, -1)
var _mouse_dirty := false
var _drag_button := MOUSE_BUTTON_NONE
var _drag_from := Vector2.ZERO
var _press_at := Vector2.ZERO
var _fitted := false


## The font of the labels in the 3D scene (tags, signs, bubbles, the view cube): the default font
## drawn from a signed distance field, so that it stays sharp at any distance and angle. The panels
## keep the default font rasterised with hinting at their size, which reads sharper there.
var _label_font: FontFile


func _enter_tree() -> void:
	var base := ThemeDB.fallback_font as FontFile
	if base != null:
		_label_font = base.duplicate() as FontFile
		_label_font.multichannel_signed_distance_field = true
	# every 3D label, whichever script makes it, takes that font unless it has one of its own
	get_tree().node_added.connect(func(n: Node):
		if n is Label3D and (n as Label3D).font == null and _label_font != null:
			(n as Label3D).font = _label_font)


## The scale of the panels, cards and labels: the screen's DPI over 96 on Windows and Linux X11, the
## scale the system gives on macOS and Wayland, in steps of 0.25 between 1 and 4, so that they read at
## the size the other programs have. --ui-scale=<x> sets it by hand. The 3D view keeps the full
## resolution of the screen. Offline pictures and the self-tests keep the scale 1, so they come out the same everywhere.
func _apply_ui_scale() -> void:
	var f := 0.0
	for arg in OS.get_cmdline_user_args():
		if arg.begins_with("--ui-scale="):
			f = float(arg.get_slice("=", 1))
		elif arg.begins_with("--capture-dir=") or arg.begins_with("--selftest-item="):
			# offline pictures and the self-tests, which click at panel positions, keep the scale 1
			return
	if OS.get_environment("DWSIM_VIEWER3D_SELFTEST") != "":
		# the self-tests DWSIM starts (they come in the environment) keep the scale 1 too
		return
	if f <= 0.0:
		var screen := get_window().current_screen
		f = DisplayServer.screen_get_scale(screen)
		if f <= 1.0:
			f = float(DisplayServer.screen_get_dpi(screen)) / 96.0
		f = roundf(f * 4.0) / 4.0
	get_window().content_scale_factor = clampf(f, 1.0, 4.0)


func _ready() -> void:
	var convert: PackedStringArray = _ModelConvert.requested()
	if convert.size() == 2:
		# started by the model import of DWSIM only to convert a file: nothing else is built
		set_process(false)
		set_physics_process(false)
		set_process_input(false)
		set_process_unhandled_input(false)
		get_tree().quit(_ModelConvert.run(convert[0], convert[1]))
		return
	get_window().title = "DWSIM 3D Designer/Viewer"
	# closing the window asks first (_ask_close)
	get_tree().auto_accept_quit = false
	_build_world()
	terrain = SiteTerrain.new(self)
	world.add_child(terrain)
	SiteObjects.terrain = terrain
	_build_hud()
	editor = LayoutEditor.new(self)
	add_child(editor)
	edit_panel = editor.build_panel(_panel_style())
	_glass(edit_panel)
	hud.add_child(edit_panel)
	flyby = Flyby.new(self)
	add_child(flyby)
	flyby.build_card(hud)
	flyby.finished.connect(_on_flyby_finished)
	for arg in OS.get_cmdline_user_args():
		if arg == "--flyby-record":
			flyby_record = true
		elif arg.begins_with("--flyby-hold="):
			flyby_hold = float(arg.get_slice("=", 1))
	if flyby_record:
		get_window().title = "DWSIM 3D Designer/Viewer - recording a flyby"
	else:
		# the project starts at 1920 x 1080, the size of the flyby videos (Movie Maker records at the
		# size the window starts with); the window people work in opens smaller, in points of the screen
		_apply_ui_scale()
		var f := get_window().content_scale_factor
		var screen := DisplayServer.screen_get_usable_rect(get_window().current_screen)
		var size := Vector2i(mini(int(1400 * f), screen.size.x - 80), mini(int(900 * f), screen.size.y - 80))
		get_window().size = size
		get_window().position = screen.position + (screen.size - size) / 2
		get_window().dpi_changed.connect(_apply_ui_scale)
	surroundings = PlantEnvironment.new(self, world_env, sun)
	add_child(surroundings)
	var env_panel := surroundings.build_panel(_panel_style())
	_glass(env_panel)
	env_panel.name = "environment_panel"
	env_panel.set_meta("dock_match", true)
	plant_model.add_rows(env_panel.get_child(0) as GridContainer, self)
	point_cloud.add_rows(env_panel.get_child(0) as GridContainer, self)
	field_station = _FieldStation.new()
	field_station.name = "field_station"
	add_child(field_station)
	field_station.add_rows(env_panel.get_child(0) as GridContainer, self)
	_foldable(env_panel, "Settings", false)
	hud.add_child(env_panel)
	var review_panel: PanelContainer = model_review.build_panel(_panel_style())
	_glass(review_panel, 0.0)
	review_panel.name = "review_panel"
	hud.add_child(review_panel)
	var measure_panel: PanelContainer = cloud_tools.build_panel(_panel_style())
	_glass(measure_panel, 0.0)
	measure_panel.name = "measure_panel"
	hud.add_child(measure_panel)
	var bridge_panel: PanelContainer = cloud_bridge.build_panel(_panel_style())
	_glass(bridge_panel, 0.0)
	bridge_panel.name = "bridge_panel"
	hud.add_child(bridge_panel)
	var check_panel: PanelContainer = cloud_check.build_panel(_panel_style())
	_glass(check_panel, 0.0)
	check_panel.name = "check_panel"
	hud.add_child(check_panel)
	crew = PlantCrew.new(self)
	add_child(crew)
	maintenance = PlantMaintenance.new(self)
	add_child(maintenance)
	follow = PersonFollow.new(self)
	follow.name = "follow"
	add_child(follow)
	mascot = PlantMascot.new(self)
	add_child(mascot)
	grass = PlantGrass.new(self)
	add_child(grass)
	var rounds := crew.build_panel(_panel_style())
	_glass(rounds, PANEL_W * 1.6)
	hud.add_child(rounds)
	tools = BuildTools.new(self)
	add_child(tools)
	tools.build_panels(_panel_style())
	_glass(tools.items_panel, 0.0)
	hud.add_child(tools.items_panel)
	_glass(tools.hint_panel, 0.0)
	hud.add_child(tools.hint_panel)
	site_builder = SiteBuilder.new(self)
	add_child(site_builder)
	effects = SiteEffects.new(self)
	add_child(effects)
	var site_bar := site_builder.build_bar(_panel_style())
	_glass(site_bar, 0.0)
	hud.add_child(site_bar)
	_glass(site_builder.flyout, 0.0)
	hud.add_child(site_builder.flyout)
	_glass(site_builder.budget_panel)
	hud.add_child(site_builder.budget_panel)
	rig = CameraRig.new()
	add_child(rig)
	field_mode = _FieldMode.new(self)
	field_mode.name = "field_mode"
	world.add_child(field_mode)
	field_mode.build_hint(hud)
	assistant_chat = _AssistantChat.new(self)
	assistant_chat.name = "assistant_chat_link"
	add_child(assistant_chat)
	assistant_chat.build_ui(hud)
	link = DwsimLink.new()
	add_child(link)
	link.message_received.connect(_on_message)
	link.state_changed.connect(_on_state)
	files = _FieldFiles.new()
	files.main = self
	files.name = "field_files"
	add_child(files)
	# the window opens in simulation mode: the palette and the Place panel wait for edit mode
	set_edit_mode(false)
	SiteObjects.resolve = _resolve_prop
	# a field station: the panel to connect to DWSIM's computer, when the command line does not do it
	if OS.get_cmdline_user_args().has("--field") or OS.get_cmdline_user_args().has("--view") or link.port > 0 and link.token == "" or link.host != "127.0.0.1" and link.token == "":
		field_connect = _FieldConnect.new()
		field_connect.build(self, _panel_style())
		hud.add_child(field_connect)
		field_connect.set_anchors_and_offsets_preset(Control.PRESET_CENTER)
		field_connect.visible = true
	_highlight = StandardMaterial3D.new()
	_highlight.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	_highlight.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA
	_highlight.albedo_color = Color(0.24, 0.5, 0.84, 0.38)
	_highlight.no_depth_test = false
	_hover_mat = StandardMaterial3D.new()
	_hover_mat.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	_hover_mat.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA
	_hover_mat.albedo_color = Color(1.0, 0.78, 0.25, 0.22)
	_alarm_mat = StandardMaterial3D.new()
	_alarm_mat.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA
	_alarm_mat.albedo_color = Color(1.0, 0.12, 0.08, 0.55)
	# an alarm shines, and blooms
	_alarm_mat.emission_enabled = true
	_alarm_mat.emission = Color(1.0, 0.1, 0.06)
	_alarm_mat.emission_energy_multiplier = 3.0
	_error_mat = StandardMaterial3D.new()
	_error_mat.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	_error_mat.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA
	_error_mat.albedo_color = Color(1.0, 0.55, 0.05, 0.3)
	life = PlantLife.new(self)
	add_child(life)
	live = _LiveView.new(self)
	add_child(live)
	twin3d = _Twin3D.new(self)
	add_child(twin3d)
	for arg in OS.get_cmdline_user_args():
		if arg.begins_with("--focus="):
			_focus_arg = arg.substr(8)
	hazard = _Hazard.new(self)
	add_child(hazard)
	props = PlantProps.new(self)
	add_child(props)
	_hover_box = MeshInstance3D.new()
	var box_mat := StandardMaterial3D.new()
	box_mat.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	box_mat.no_depth_test = true
	box_mat.albedo_color = Color(0.95, 0.62, 0.1)
	box_mat.render_priority = 5
	_hover_box.material_override = box_mat
	_hover_box.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	_hover_box.visible = false
	add_child(_hover_box)
	_run_offline()
	var test_item := ""
	var test_out := ""
	for arg in OS.get_cmdline_user_args():
		if arg.begins_with("--selftest-item="):
			test_item = arg.get_slice("=", 1)
		elif arg.begins_with("--selftest-out="):
			test_out = arg.get_slice("=", 1)
	# the same, asked through the environment, for a window that DWSIM starts itself
	if test_item == "":
		test_item = OS.get_environment("DWSIM_VIEWER3D_SELFTEST")
		test_out = OS.get_environment("DWSIM_VIEWER3D_SELFTEST_OUT")
	if test_item != "" and test_out != "":
		add_child(SelfTest.new(self, test_item, test_out))
	# "--bake-site": the 3D view of a sample, made once and saved with it (see SiteBake)
	if "--bake-site" in OS.get_cmdline_user_args():
		var bake_out := ""
		for arg in OS.get_cmdline_user_args():
			if arg.begins_with("--bake-out="):
				bake_out = arg.get_slice("=", 1)
		add_child(SiteBake.new(self, bake_out))


# --- world -----------------------------------------------------------------------------------

func _build_world() -> void:
	var env := Environment.new()
	var sky_mat := ProceduralSkyMaterial.new()
	sky_mat.sky_top_color = Color(0.36, 0.55, 0.80)
	sky_mat.sky_horizon_color = Color(0.74, 0.80, 0.86)
	sky_mat.ground_horizon_color = Color(0.74, 0.80, 0.86)
	sky_mat.ground_bottom_color = Color(0.45, 0.47, 0.48)
	var sky := Sky.new()
	sky.sky_material = sky_mat
	env.background_mode = Environment.BG_SKY
	env.sky = sky
	env.ambient_light_source = Environment.AMBIENT_SOURCE_SKY
	env.ambient_light_energy = 0.8
	env.reflected_light_source = Environment.REFLECTION_SOURCE_SKY
	env.tonemap_mode = Environment.TONE_MAPPER_ACES
	env.ssao_enabled = true
	env.ssao_radius = 1.5
	env.ssao_intensity = 1.6
	# bloom: only what is brighter than the lit scene (lamps, flames, the arc, alarms) glows; the
	# scene is drawn in HDR and the glow takes the light above the threshold before tone mapping
	env.glow_enabled = true
	env.glow_intensity = 0.9
	env.glow_strength = 1.0
	env.glow_bloom = 0.0
	env.glow_blend_mode = Environment.GLOW_BLEND_MODE_SCREEN
	env.glow_hdr_threshold = 1.3
	env.glow_hdr_scale = 2.0
	env.glow_hdr_luminance_cap = 16.0
	for lv in 7:
		env.set_glow_level(lv, [0.0, 1.0, 1.0, 0.9, 0.7, 0.4, 0.0][lv])
	var we := WorldEnvironment.new()
	we.environment = env
	world_env = env
	add_child(we)

	sun = DirectionalLight3D.new()
	sun.light_energy = 1.25
	sun.shadow_enabled = true
	sun.directional_shadow_mode = DirectionalLight3D.SHADOW_PARALLEL_4_SPLITS
	sun.directional_shadow_max_distance = 600.0
	sun.rotation_degrees = Vector3(-50.0, -35.0, 0.0)
	add_child(sun)

	world = Node3D.new()
	add_child(world)
	for n in ["items", "site", "lines", "insulation", "rack", "labels", "values"]:
		var node := Node3D.new()
		node.name = n
		world.add_child(node)
	items_root = world.get_node("items")
	site_root = world.get_node("site")
	lines_root = world.get_node("lines")
	insulation_root = world.get_node("insulation")
	rack_root = world.get_node("rack")
	labels_root = world.get_node("labels")
	values_root = world.get_node("values")
	values_root.visible = false
	plant_model = _PlantModel.new()
	plant_model.name = "plant_model"
	world.add_child(plant_model)
	plant_model.loaded.connect(_on_model_loaded)
	point_cloud = _PointCloud.new()
	point_cloud.name = "point_cloud"
	point_cloud.main = self
	world.add_child(point_cloud)
	point_cloud.loaded.connect(_on_cloud_loaded)
	cloud_tools = _CloudTools.new()
	cloud_tools.name = "cloud_tools"
	cloud_tools.main = self
	world.add_child(cloud_tools)
	cloud_bridge = _CloudBridge.new()
	cloud_bridge.name = "cloud_bridge"
	cloud_bridge.main = self
	world.add_child(cloud_bridge)
	cloud_check = _CloudCheck.new()
	cloud_check.name = "cloud_check"
	cloud_check.main = self
	world.add_child(cloud_check)
	model_review = _ModelReview.new()
	model_review.name = "model_review"
	model_review.main = self
	world.add_child(model_review)
	model_review.loaded.connect(_on_model_loaded)

	ground = MeshInstance3D.new()
	ground.mesh = PlaneMesh.new()
	var gm := StandardMaterial3D.new()
	gm.albedo_color = Color(0.62, 0.63, 0.62)
	gm.roughness = 0.95
	ground.material_override = gm
	add_child(ground)

	grid = MeshInstance3D.new()
	var lm := StandardMaterial3D.new()
	lm.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	lm.albedo_color = Color(0.45, 0.47, 0.5, 0.55)
	lm.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA
	grid.material_override = lm
	grid.visible = false
	add_child(grid)


## The ground and the grid under the plant, and the shadow reach, from the plant's bounds.
func _fit_ground() -> void:
	var box := _bounds()
	var c := box.get_center()
	var size: float = max(box.size.x, box.size.z) + 40.0
	var plane := ground.mesh as PlaneMesh
	plane.size = Vector2(4000.0, 4000.0)
	ground.position = Vector3(c.x, box.position.y - 0.005, c.z)
	var step := 5.0
	var half := ceilf(size / 2.0 / step) * step
	var im := ImmediateMesh.new()
	im.surface_begin(Mesh.PRIMITIVE_LINES)
	var k := -half
	while k <= half + 0.001:
		im.surface_add_vertex(Vector3(c.x + k, 0, c.z - half))
		im.surface_add_vertex(Vector3(c.x + k, 0, c.z + half))
		im.surface_add_vertex(Vector3(c.x - half, 0, c.z + k))
		im.surface_add_vertex(Vector3(c.x + half, 0, c.z + k))
		k += step
	im.surface_end()
	grid.mesh = im
	grid.position = Vector3(0, box.position.y + 0.002, 0)
	sun.directional_shadow_max_distance = rig.distance + box.size.length() * 1.5
	if surroundings != null:
		surroundings.fit(box)


## The corners of every solid of the plant, for a tight fit of the view.
func _corners() -> PackedVector3Array:
	var pts := PackedVector3Array()
	# the effect of a release on show belongs in the view too
	if hazard != null:
		pts.append_array(hazard.bounds())
	for root in _drawn_roots():
		for mi in root.find_children("*", "MeshInstance3D", true, false):
			var b: AABB = mi.global_transform * mi.get_aabb()
			for i in 8:
				pts.append(b.get_endpoint(i))
	if point_cloud != null:
		pts.append_array(point_cloud.corners())
	if pts.is_empty():
		var b := _bounds()
		for i in 8:
			pts.append(b.get_endpoint(i))
	return pts


## The roots whose solids make the plant's bounds: the equipment, the lines and the rack when
## they are shown, and the imported plant model when there is one and it is shown.
func _drawn_roots() -> Array:
	var roots := []
	if items_root.visible:
		roots.append_array([items_root, lines_root, rack_root])
	if plant_model != null and plant_model.has_model() and plant_model.visible:
		roots.append(plant_model)
	if model_review != null and model_review.has_view():
		roots.append(model_review)
	if roots.is_empty():
		roots = [items_root, lines_root, rack_root]
	return roots


func _bounds() -> AABB:
	var box := AABB()
	var first := true
	for root in _drawn_roots():
		for mi in root.find_children("*", "MeshInstance3D", true, false):
			var b: AABB = mi.global_transform * mi.get_aabb()
			if first:
				box = b
				first = false
			else:
				box = box.merge(b)
	if point_cloud != null:
		for p in point_cloud.corners():
			if first:
				box = AABB(p, Vector3.ZERO)
				first = false
			else:
				box = box.expand(p)
	if first:
		box = AABB(Vector3(-10, 0, -10), Vector3(20, 5, 20))
	return box


## The box that cuts the point clouds on the ground: round the selected items with 2 m to spare,
## or round the middle of the view (half of what it shows) when nothing is selected.
func cloud_clip_box() -> AABB:
	var box := AABB()
	var first := true
	for id in selected:
		if not entries.has(id):
			continue
		var b := _node_bounds(entries[id]["node"])
		if b.size == Vector3.ZERO:
			continue
		box = b if first else box.merge(b)
		first = false
	if first:
		var half := rig.view_size * 0.25
		return AABB(rig.target - Vector3(half, 0, half), Vector3(half * 2.0, 0, half * 2.0))
	return box.grow(2.0)


# --- scene from DWSIM ------------------------------------------------------------------------

func _on_message(m: Dictionary) -> void:
	match str(m.get("type", "")):
		"welcome":
			link.role = str(m.get("role", "window"))
			field_station.set_role(link.role)
			if field_connect != null and (link.is_field() or link.is_view()):
				field_connect.visible = false
			if link.is_field() or link.is_view():
				# the field operator walks; building and editing are the board's
				if edit_panel != null:
					edit_panel.visible = false
				set_edit_mode(false)
				_field_on_scene = true
			if link.role == "window":
				# the station and the screens may be running already (DWSIM keeps them when the window closes)
				link.send({"type": "station.status"})
				link.send({"type": "view.status"})
			assistant_available = bool(m.get("assistant", false)) and link.role == "window"
			assistant_chat.available = bool(m.get("assistant_chat", false)) and link.role == "window"
			_update_ask_button()
			scene_name = str(m.get("name", ""))
			scene_file = str(m.get("file", ""))
			tools.set_palette(m.get("palette", []))
			site_builder.set_catalog(m.get("site", []))
			_update_title()
		"scene.full":
			_load_scene(m.get("scene", {}))
			_retint_highlight()
			if _focus_arg != "":
				var fid := find_entry(_focus_arg)
				_focus_arg = ""
				if fid != "":
					_set_selection([fid], true)
					fly_to(fid, 0.05)
			if _field_on_scene:
				_field_on_scene = false
				field_mode.call_deferred("enter")
		"scene.delta":
			_apply_delta(m)
			_retint_highlight()
		"highlight":
			_set_highlight(m.get("ids", []), str(m.get("color", "#e8590c")))
		"markers":
			_set_markers(m.get("items", []))
		"hazard":
			hazard.show_effect(m)
			if not hazard.bounds().is_empty():
				rig.fit_points(_corners(), _aspect())
		"select":
			_set_selection(m.get("ids", []), false)
		"flyby.plan":
			_start_flyby(m.get("ids", []))
		"values":
			_apply_values(m)
			if live != null:
				live.apply(m)
			if twin3d != null:
				twin3d.apply(m.get("twin", null))
			if m.has("field"):
				field_readings = m["field"]
		"trend":
			if live != null:
				live.on_trend(m)
		"capture":
			_capture_for_link(m)
		"twin.at", "twin.span", "twin.read", "twin.round", "twin.maint":
			twin3d.on_reply(m)
		"camera":
			_camera_from_link(m)
		"env":
			_env_from_link(m)
		"assistant.endpoint":
			assistant_chat.on_endpoint(m)
		"ack":
			if str(m.get("for", "")) == "ask":
				_show_toast("The DWSIM Assistant opened in the DWSIM window with your question.")
		"added":
			# what the build bar builds is not selected: the tool stays for the next one
			if str(m.get("for", "")) != "site.add":
				_pending_select = str(m.get("id", ""))
		"error":
			var about := str(m.get("for", ""))
			if about.begins_with("twin.") and twin3d != null:
				twin3d.on_error(m)
				return
			if about == "file.info" or about == "file.get":
				files.on_error(m)
				return
			if about == "hello" and field_connect != null:
				field_connect.fail(str(m.get("message", "")))
				return
			_show_toast("DWSIM: " + str(m.get("message", "")))
		"file.info":
			files.on_info(m)
		"file.part":
			files.on_part(m)
		"station.status":
			field_station.on_status(m)
		"view.status":
			field_station.on_view_status(m)
		"field.readings":
			field_readings = m.get("field", {})
		"field.radio":
			if field_mode != null:
				field_mode.radio.receive(m)
		"field.safety":
			if field_mode != null:
				field_mode.ppe.receive_safety(m)
		"model.status":
			plant_model.on_status(m)
		"cloud.status":
			point_cloud.on_status(m)
		"cloud.picked":
			cloud_tools.on_picked(m)
		"cloud.fitted":
			cloud_tools.on_fitted(m)
		"cloud.created":
			cloud_tools.on_created(m)
		"cloud.bridged":
			cloud_bridge.on_bridged(m)
		"cloud.applied":
			cloud_bridge.on_applied(m)
		"cloud.clashes":
			cloud_check.on_clashes(m)
		"site.catalog":
			site_builder.set_catalog(m.get("site", []))
			_rebuild_user_props()
		"prop.status":
			_show_toast(str(m.get("message", "")))
		"model.groups":
			model_review.on_groups(m)
		"site.adopt.ask":
			# DWSIM (the assistant, say) is about to change the site: the site the window drew by itself
			# becomes objects first, as when the user opens the build bar
			if not site_adopted and not site_builder._adopt_sent and link != null:
				site_builder._adopt_sent = true
				link.send({"type": "site.adopt", "items": props.auto_items()})
		"site.bar":
			# window-only, from a messages file of the offline mode: the Site menu open on a category
			set_edit_mode(true)
			dock.open_row("site", str(m.get("category", "Buildings")))
			dock.refresh()
		"review.open":
			# window-only, from a messages file of the offline mode: open the review on some groups
			model_review.enter()
			if m.has("select"):
				model_review.select(m["select"])
		"bye":
			get_tree().quit()


func _on_state(state: String) -> void:
	_update_title()
	if field_connect != null and (state == "closed" or state == "failed"):
		# a field station stays open and asks again
		field_connect.fail("The connection to DWSIM closed. Check the computer, the port and the password, and that the field station runs there.")
		return
	if state == "closed":
		# DWSIM went away: nothing left to show
		get_tree().quit()


## Calls done with the path of a file the scene names, as this computer can open it: the path
## itself in the window of DWSIM's computer, a copy fetched over the network in a field station.
func local_file(path: String, done: Callable) -> void:
	if link != null and link.is_field() and path != "":
		files.fetch(path, done)
	else:
		done.call(path)


## The model of a prop for SiteObjects: its copy here, or "" while it comes (the props are drawn
## again when it is here).
func _resolve_prop(path: String) -> String:
	if link == null or not link.is_field() or path == "":
		return path
	var have: String = files.cached(path)
	if have != "":
		return have
	files.fetch(path, func(_local): _rebuild_user_props())
	return ""


var _declutter_clock := 0.0
## How many times a label may step aside (its own height each step) before it fades out.
const LABEL_STEPS := 3
## The labels drawn at a fixed size on the screen join this group: the tags, the values, the
## twin's labels, the labels of the studies and the bubbles of the people. Meta "owner_id" names
## the object a label belongs to, "declutter_rank" puts it before (0) or after (3) the others, and
## "declutter_fixed" keeps a marker on its place (it shows there or fades).
const SCREEN_LABELS := "screen_label"
## The layers of controls drawn over the plant (the HUD and the legends of the studies) join this
## group, so that the labels keep out from under their panels.
const HUD_LAYERS := "hud_layer"
## The labels the declutter faded out at its last look, as [{"text", "id", "at"}], for the counter
## at the bottom.
var hidden_labels: Array = []
## The labels that had their place at the last look: they keep it before the others of their rank,
## so two labels of the same rank don't swap places at every look.
var _placed_before := {}


## Asks the declutter to look again on the next frame: new labels came (they wait faded out).
func declutter_soon() -> void:
	_declutter_clock = 0.0


## The rectangles of the panels over the plant, in the points of the view: the visible controls at
## the top of each layer, when they are more than a sliver and less than the whole view.
func hud_rects() -> Array[Rect2]:
	var out: Array[Rect2] = []
	var view := _viewport_size()
	for layer in get_tree().get_nodes_in_group(HUD_LAYERS):
		if not (layer as CanvasLayer).visible:
			continue
		for c in layer.get_children():
			var ctl := c as Control
			if ctl == null or not ctl.is_visible_in_tree() or ctl.size.x <= 24.0 or ctl.size.y <= 12.0:
				continue
			var r := ctl.get_global_rect()
			if r.get_area() > 400.0 and r.get_area() < 0.6 * view.x * view.y:
				out.append(r)
	return out


## Pixels of the view per unit of a label of fixed size: half the height of the view with the
## orthographic camera, and the height over twice the tangent of half the field of view with the
## camera in perspective (the operator walking the plant).
func _label_scale(cam: Camera3D) -> float:
	var h := _viewport_size().y
	if cam.projection == Camera3D.PROJECTION_ORTHOGONAL:
		return h / 2.0
	return h * cam.get_camera_projection().y.y / 2.0


## Labels that would cover each other or a panel on the screen step aside: the tags upward and
## the values downward, by their own height, up to a few times; one that still finds no room fades
## out (its transparency, so the choice of which labels show stays as the user set it), and the
## counter at the bottom lists it. The selection's labels claim their place first, then the
## equipment's, then the rest, so a crowd of objects keeps the tags that matter readable. While the
## operator walks the plant the labels hide behind the walls. Looked at a few times a second.
func _declutter_labels(delta: float) -> void:
	_declutter_clock -= delta
	if _declutter_clock > 0.0:
		return
	_declutter_clock = 0.2
	var cam: Camera3D = get_viewport().get_camera_3d()
	if cam == null:
		return
	var per_unit := _label_scale(cam)
	var walls: bool = field_mode != null and field_mode.active
	var all := []
	for l in get_tree().get_nodes_in_group(SCREEN_LABELS):
		var g := l as GeometryInstance3D
		if g == null or g.is_queued_for_deletion() or g.get_viewport() != get_viewport():
			continue
		if l.no_depth_test == walls:
			l.no_depth_test = not walls
		if g.is_visible_in_tree():
			all.append(l)
	var rank := func(l: Node3D) -> int:
		var r := 2
		if l.has_meta("declutter_rank"):
			r = int(l.get_meta("declutter_rank"))
		else:
			var id := str(l.get_meta("owner_id", ""))
			if id != "" and entries.has(id) and not entries[id]["data"].has("site"):
				r = 1
		if selected.has(str(l.get_meta("owner_id", ""))):
			r = 0
		return r * 2 + (0 if _placed_before.has(l.get_instance_id()) else 1)
	var keyed := []
	for l in all:
		keyed.append([rank.call(l), l.get_instance_id(), l])
	keyed.sort_custom(func(a, b): return a[0] < b[0] or (a[0] == b[0] and a[1] < b[1]))
	var screen := Rect2(Vector2.ZERO, _viewport_size())
	var taken: Array[Rect2] = hud_rects()
	var hud_count := taken.size()
	var placed_now := {}
	hidden_labels = []
	for k3 in keyed:
		# untyped, for the offset and the transparency that Label3D and Sprite3D both have
		var lab = k3[2]
		var l: Node3D = lab
		if not l.has_meta("base_offset"):
			l.set_meta("base_offset", lab.offset)
		var base: Vector2 = l.get_meta("base_offset")
		if cam.is_position_behind(l.global_position):
			continue
		var gs := l.global_basis.get_scale()
		var px: float
		var size: Vector2
		var centred := true
		var down := false
		var text := ""
		if l is Label3D:
			var l3 := l as Label3D
			px = l3.pixel_size * per_unit * gs.y
			# the width of its text (the box of a billboard grows with its offset, so it can't be
			# used), and a line and a quarter of the font size for each line
			var font: Font = l3.font if l3.font != null else ThemeDB.fallback_font
			var lines := l3.text.count("\n") + 1
			var w := font.get_multiline_string_size(l3.text, HORIZONTAL_ALIGNMENT_CENTER, -1, l3.font_size).x + l3.outline_size
			size = Vector2(w, l3.font_size * 1.25 * lines) * px
			centred = l3.vertical_alignment == VERTICAL_ALIGNMENT_CENTER
			down = l3.vertical_alignment == VERTICAL_ALIGNMENT_TOP
			text = l3.text
		else:
			# a label on a panel: the picture of the panel, at its pixel size
			var spr := l as Sprite3D
			px = spr.pixel_size * per_unit * gs.y
			size = (spr.texture.get_size() if spr.texture != null else Vector2.ZERO) * px
			text = str(spr.get_meta("text", ""))
		var at := cam.unproject_position(l.global_position) + Vector2(base.x, -base.y) * px
		var top := at.y - size.y / 2.0 if centred else at.y
		if not screen.intersects(Rect2(at.x - size.x / 2.0, top, size.x, size.y)):
			# out of the view: nothing to make room for
			lab.offset = base
			lab.transparency = 0.0
			continue
		var placed := false
		for k in (1 if l.has_meta("declutter_fixed") else LABEL_STEPS + 1):
			var shift := size.y * k * (1.0 if down else -1.0)
			var r := Rect2(at.x - size.x / 2.0, top + shift, size.x, size.y)
			var rg := r.grow(3.0)
			var free := true
			for i in taken.size():
				# a panel only has to be cleared by the label itself, two labels keep a margin
				if (taken[i].intersects(r) if i < hud_count else taken[i].intersects(rg)):
					free = false
					break
			if not free:
				continue
			taken.append(rg)
			lab.offset = base + Vector2(0.0, -shift / maxf(px, 1e-6))
			lab.transparency = 0.0
			placed = true
			break
		if placed:
			placed_now[l.get_instance_id()] = true
		else:
			lab.offset = base
			lab.transparency = 1.0
			hidden_labels.append({"text": text.get_slice("\n", 0).strip_edges(), "id": str(l.get_meta("owner_id", "")), "at": l.global_position})
	_placed_before = placed_now


## The rows of the menu of the hidden labels: each one shows its label (the object is selected and
## framed, or the view zooms in where the label is).
func hidden_label_rows() -> Array:
	var rows := []
	for h in hidden_labels.slice(0, 20):
		var t: String = h["text"] if h["text"] != "" else "(label)"
		rows.append({"icon": "tag", "text": t.left(36), "action": show_hidden_label.bind(h)})
	if hidden_labels.size() > 20:
		rows.append({"icon": "dots", "text": "%d more: zoom in to see them" % (hidden_labels.size() - 20),
			"action": func(): rig.zoom_at(0.5, _viewport_size() / 2.0, _viewport_size())})
	return rows


func show_hidden_label(h: Dictionary) -> void:
	var id: String = h["id"]
	if id != "" and entries.has(id):
		_set_selection([id], true)
		_focus(id)
		return
	var cam: Camera3D = get_viewport().get_camera_3d()
	if cam != null and not cam.is_position_behind(h["at"]):
		rig.zoom_at(0.5, cam.unproject_position(h["at"]), _viewport_size())


const IMPOSTOR_PIXELS := 48.0
var _impostor_clock := 0.0


## The user's props small on the screen show as their pictures, the larger ones as their models;
## looked at a few times a second.
func _prop_impostors(delta: float) -> void:
	_impostor_clock -= delta
	if _impostor_clock > 0.0:
		return
	_impostor_clock = 0.25
	var cam: Camera3D = rig.camera if rig != null else null
	if cam == null:
		return
	var per_m := float(get_viewport().get_visible_rect().size.y) / maxf(cam.size, 0.01)
	for node in get_tree().get_nodes_in_group("user_props"):
		var body := node as Node3D
		# the stage of the bar's pictures is a world of its own
		if not body.is_inside_tree() or body.get_viewport() != get_viewport():
			continue
		var model := body.get_node_or_null("prop_model") as Node3D
		var sprite := body.get_node_or_null("prop_impostor") as Sprite3D
		if model == null or sprite == null:
			continue
		var h := float(body.get_meta("prop_height", 1.0)) * body.global_transform.basis.get_scale().y
		var small := h * per_m < IMPOSTOR_PIXELS
		if small and sprite.texture == null:
			var k := str(body.get_meta("prop_kind", ""))
			var tex = site_builder.picture(k)
			if tex == null or not site_builder.picture_frames.has(k):
				continue
			var frame: Array = site_builder.picture_frames[k]
			sprite.texture = tex
			sprite.pixel_size = float(frame[0]) / float(tex.get_height())
			sprite.position = frame[1]
		model.visible = not small
		sprite.visible = small


## The user's props of the site drawn again, after the catalog changed (a prop brought in, resized
## or taken out of the library).
func _rebuild_user_props() -> void:
	for id in entries.keys():
		var e: Dictionary = entries[id]
		var data: Dictionary = e.get("data", {})
		if e.get("kind", "") == "item" and str(data.get("site", "")).begins_with("user:"):
			_remove_entry(id)
			entries.erase(id)
			_add_item(data)


func _load_scene(scene: Dictionary) -> void:
	for id in entries.keys():
		_remove_entry(id)
	entries.clear()
	scenes_loaded += 1
	scene_name = str(scene.get("name", scene_name))
	scene_file = str(scene.get("file", scene_file))
	_read_site(scene.get("site"))
	# the relief first, so the objects of the site sit on it
	terrain.load_from(scene.get("terrain"), false)
	for it in scene.get("items", []):
		if it is Dictionary:
			_add_item(it)
	_set_lines(scene.get("lines", []))
	_set_rack(scene.get("rack", null))
	plant_model.set_info(scene.get("model"))
	point_cloud.set_info(scene.get("clouds"))
	field_info = scene.get("field") if scene.get("field") is Dictionary else {}
	warnings = scene.get("warnings", [])
	terrain.rebuild_all()
	_after_change()
	if not _fitted:
		_fitted = true
		rig.fit_points(_corners(), _aspect())
		_fit_ground()
	if flyby_record and not _flyby_asked:
		_flyby_asked = true
		_ask_flyby()


func _apply_delta(m: Dictionary) -> void:
	var removed: Array = m.get("remove", [])
	var fresh := []
	for it in m.get("upsert", []):
		if it is Dictionary and not entries.has(str(it.get("id", ""))):
			fresh.append(str(it.get("id", "")))
	# a few objects built or taken away play their effects; a change of many passes quietly
	var loud := effects != null and not SiteEffects.quiet(fresh.size() + removed.size())
	for id in removed:
		var key := str(id)
		if loud and entries.has(key) and _shows_effects(entries[key]):
			var node: Node3D = entries[key]["node"]
			entries[key]["node"] = null
			effects.demolished(key, node)
		_remove_entry(key)
		entries.erase(key)
	for it in m.get("upsert", []):
		if it is Dictionary:
			var id := str(it.get("id", ""))
			_remove_entry(id)
			_add_item(it)
	if m.has("lines"):
		_set_lines(m["lines"])
	if m.has("rack"):
		_set_rack(m["rack"])
	if m.has("model"):
		plant_model.set_info(m["model"])
	if m.has("clouds"):
		point_cloud.set_info(m["clouds"])
	if m.has("name"):
		scene_name = str(m["name"])
	if m.has("file"):
		scene_file = str(m["file"])
	if m.has("warnings"):
		warnings = m["warnings"]
	if loud:
		for id in fresh:
			if entries.has(id) and _shows_effects(entries[id]):
				effects.built(id)
	if m.has("site"):
		_read_site(m["site"])
	if m.has("terrain"):
		var t = m["terrain"]
		var sent: bool = t is Dictionary and str(t.get("h", "")) == _terrain_sent and _terrain_sent != ""
		if not sent:
			terrain.load_from(t)
			redrape()
	_after_change()


## Whether an item rises and falls with effects: the objects of the site and the equipment, not the
## badges of logical blocks, the instruments or the lines.
func _shows_effects(e: Dictionary) -> bool:
	if e.get("kind") != "item" or e.get("node") == null or not is_instance_valid(e["node"]):
		return false
	var d: Dictionary = e["data"]
	return not bool(d.get("badge", false)) and not bool(d.get("inst", false))


## Draws the objects of the site again, on the relief as it is now.
func redrape() -> void:
	for id in entries.keys():
		var d: Dictionary = entries[id]["data"]
		if entries[id]["kind"] == "item" and d.has("site"):
			_remove_entry(id)
			_add_item(d)


## Sends the relief to DWSIM after a stroke of a brush, and puts the site back on it.
func send_terrain() -> void:
	var t := terrain.to_dict()
	_terrain_sent = str(t["h"])
	link.send({"type": "terrain", "terrain": t})
	redrape()
	if props != null:
		props.refresh()
	if surroundings != null:
		surroundings.relight()


func _read_site(site) -> void:
	site_adopted = site is Dictionary and bool(site.get("adopted", false))
	if surroundings != null:
		surroundings.mascot_from_scene(site.get("mascot") if site is Dictionary else null)
	if site_builder != null:
		site_builder.set_budget(site.get("budget", {}) if site is Dictionary else {})


## The model came (or went): the ground, the shadows and the site fit the plant again, and the
## view takes in the whole model the first time it is shown.
func _on_model_loaded() -> void:
	apply_model_replacement()
	if props != null:
		props.refresh()
	_fit_ground()
	if plant_model.has_model() and _model_fitted != plant_model.glb:
		_model_fitted = plant_model.glb
		rig.fit_points(_corners(), _aspect())
	_update_title()


## The clouds of the scene changed: the ground and, for a cloud that is new, the view take them in.
var _clouds_fitted := {}


func _on_cloud_loaded() -> void:
	_fit_ground()
	var fresh := false
	for c in point_cloud.clouds:
		if c.ok and not _clouds_fitted.has(c.id):
			_clouds_fitted[c.id] = true
			fresh = true
	if fresh:
		rig.fit_points(_corners(), _aspect())
	_update_title()


func refit_ground() -> void:
	_fit_ground()


## Shows or hides what DWSIM builds from the flowsheet: the equipment, the lines, the rack and
## their labels, so an imported plant model can be seen alone.
func set_equipment_visible(on: bool) -> void:
	for root in [items_root, lines_root, insulation_root, rack_root, labels_root]:
		root.visible = on
	_fit_ground()


func _after_change() -> void:
	apply_model_replacement()
	# the items were built again: the hover marks a node that may be gone
	_hover_id = ""
	_hover_box.visible = false
	_hover_tip.visible = false
	_mouse_dirty = true
	_fit_ground()
	if _pending_select != "" and entries.has(_pending_select):
		_set_selection([_pending_select], true)
		_pending_select = ""
	else:
		_set_selection(selected.filter(func(id): return entries.has(id)), false)
	if tools != null:
		tools.refresh_ports()
	if life != null:
		life.refresh()
	if live != null:
		live.refresh()
	if twin3d != null:
		twin3d.refresh()
	if props != null:
		props.refresh()
	if surroundings != null:
		surroundings.relight()
	if crew != null:
		crew.clear()
	if maintenance != null:
		maintenance.clear()
	if mascot != null:
		mascot.rebuild()
	_value_tags()
	_update_title()


func _add_item(it: Dictionary) -> void:
	var id := str(it.get("id", ""))
	var node := builder.item(it)
	var on_site := it.has("site")
	(site_root if on_site else items_root).add_child(node)
	if on_site and str(it.get("cat", "")) != "Buildings":
		# a tree, a road or a car has no label
		entries[id] = {"node": node, "data": it, "kind": "item", "label": null}
		return
	# the tag on a light panel with a border, like the labels of the studies, so it reads over the
	# gravel, the pipe rack and the night
	var label := _LabelBox.make(str(it.get("tag", "")), TAG_ACCENT, 28, 0.0011, true)
	var b := _node_bounds(node)
	label.position = Vector3(b.get_center().x, b.end.y + 0.6, b.get_center().z)
	label.set_meta("owner_id", id)
	labels_root.add_child(label)
	entries[id] = {"node": node, "data": it, "kind": "item", "label": label}
	label.visible = _label_shown(id)
	_apply_model_item(id)


## Whether the imported plant model stands in for the equipment it shows.
func model_replaces() -> bool:
	return plant_model != null and plant_model.has_model() and plant_model.show_model


var _proxy_mat: StandardMaterial3D


## An item whose object a group of the plant model stands for: the model shows it, so the item's
## own solids hide and an invisible box of the group's size takes their place, for picking, the
## label, the values and the selection. Without the model, the item draws itself again.
func _apply_model_item(id: String) -> void:
	var e: Dictionary = entries.get(id, {})
	if e.is_empty() or e["kind"] != "item":
		return
	var info = e["data"].get("model")
	var node: Node3D = e["node"]
	var proxy: MeshInstance3D = node.get_node_or_null("model_proxy")
	if not (info is Dictionary):
		if proxy != null:
			proxy.queue_free()
		return
	var replace := model_replaces()
	for mi in node.find_children("*", "MeshInstance3D", true, false):
		if mi != proxy:
			mi.visible = not replace
	if proxy == null:
		if _proxy_mat == null:
			_proxy_mat = StandardMaterial3D.new()
			_proxy_mat.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA
			_proxy_mat.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
			_proxy_mat.albedo_color = Color(1, 1, 1, 0)
		proxy = MeshInstance3D.new()
		proxy.name = "model_proxy"
		proxy.mesh = BoxMesh.new()
		proxy.material_override = _proxy_mat
		proxy.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
		node.add_child(proxy)
	var lo: Vector3 = SceneBuilder.vec(info.get("min", [0, 0, 0]))
	var hi: Vector3 = SceneBuilder.vec(info.get("max", [0, 0, 0]))
	var box := AABB(lo, Vector3.ZERO).expand(hi)
	(proxy.mesh as BoxMesh).size = box.size.max(Vector3(0.05, 0.05, 0.05))
	proxy.global_transform = Transform3D(Basis(), box.get_center())
	proxy.visible = replace
	var label: Node3D = e.get("label")
	if label != null:
		if replace:
			# the objects of one group (the two sides of an exchanger) stack their labels
			var same := []
			for other in entries.keys():
				var od = entries[other]["data"].get("model")
				if entries[other]["kind"] == "item" and od is Dictionary and str(od.get("group", "")) == str(info.get("group", "")):
					same.append(str(other))
			same.sort()
			var k := same.find(id)
			label.position = Vector3(box.get_center().x, box.end.y + 0.6 + 0.9 * maxi(k, 0), box.get_center().z)
		else:
			var b := _node_bounds(node)
			label.position = Vector3(b.get_center().x, b.end.y + 0.6, b.get_center().z)


## Every item and line again, after the model came, went, or was shown or hidden.
func apply_model_replacement() -> void:
	var replace := model_replaces()
	for id in entries.keys():
		var e: Dictionary = entries[id]
		if e["kind"] == "item":
			_apply_model_item(id)
		elif e["kind"] == "line" and bool(e["data"].get("replaced", false)):
			(e["node"] as Node3D).visible = not replace


func _remove_entry(id: String) -> void:
	if not entries.has(id):
		return
	var e: Dictionary = entries[id]
	if e.get("node") != null and is_instance_valid(e["node"]):
		e["node"].queue_free()
	if e.get("label") != null and is_instance_valid(e["label"]):
		e["label"].queue_free()


func _set_lines(lines: Array) -> void:
	for id in entries.keys():
		if entries[id]["kind"] == "line":
			_remove_entry(id)
			entries.erase(id)
	for c in insulation_root.get_children():
		c.queue_free()
	var k := 0
	for ln in lines:
		if not (ln is Dictionary):
			continue
		var node := builder.line(ln, insulation_root)
		lines_root.add_child(node)
		var id = ln.get("id")
		var key := str(id) if id != null else "line#" + str(k)
		entries[key] = {"node": node, "data": ln, "kind": "line", "label": null}
		k += 1


func _set_rack(k) -> void:
	for c in rack_root.get_children():
		c.queue_free()
	if k is Dictionary:
		if k.has("x0"):
			rack_root.add_child(builder.rack(k))
		if k.has("supports"):
			rack_root.add_child(builder.supports(k["supports"]))


func _node_bounds(node: Node3D) -> AABB:
	var box := AABB()
	var first := true
	for mi in node.find_children("*", "MeshInstance3D", true, false):
		var b: AABB = node.transform * (mi.transform * mi.get_aabb())
		if first:
			box = b
			first = false
		else:
			box = box.merge(b)
	return box


# --- selection -------------------------------------------------------------------------------

func _set_selection(ids: Array, tell_dwsim: bool) -> void:
	for id in selected:
		_tint(id, false)
	selected = []
	for id in ids:
		var s := str(id)
		if entries.has(s) and not selected.has(s):
			selected.append(s)
			_tint(s, true)
	_show_info()
	refresh_labels()
	_update_ask_button()
	if tell_dwsim:
		var real := selected.filter(func(id): return not str(id).begins_with("line#"))
		link.send({"type": "select", "ids": real})


## The tags of the items: all of them when the panel says so (L), else only those of the selection,
## so that the tags do not crowd the plant.
func refresh_labels() -> void:
	for id in entries.keys():
		var label = entries[id].get("label")
		if label != null and is_instance_valid(label):
			label.visible = _label_shown(id)


func _label_shown(id: String) -> bool:
	var all := surroundings != null and surroundings.all_labels
	return all or selected.has(id)


func _tint(id: String, on: bool) -> void:
	if not entries.has(id):
		return
	var node = entries[id]["node"]
	if node == null or not is_instance_valid(node):
		return
	var mat: Material = _overlay_for(id, on)
	for mi in node.find_children("*", "MeshInstance3D", true, false):
		mi.material_overlay = mat


## What tints an object: a blinking red for an alarm, the selection, the hover, a steady orange for
## an object with an error.
func _overlay_for(id: String, selected_on: bool) -> Material:
	if alarms.has(id) and fmod(Time.get_ticks_msec() / 1000.0, 1.0) < 0.5:
		return _alarm_mat
	if selected_on or selected.has(id):
		return _highlight
	if id == _hover_id:
		return _hover_mat
	if highlighted.has(id):
		return _highlight_mat
	if errors.has(id):
		return _error_mat
	return null


## Marks a set of objects in a colour of their own until the next highlight message (one with no
## ids clears it). Selection, hover and alarms still show over it.
func _set_highlight(ids: Array, color: String) -> void:
	var before := highlighted.keys()
	highlighted.clear()
	for id in ids:
		highlighted[str(id)] = true
	if _highlight_mat == null:
		_highlight_mat = StandardMaterial3D.new()
		_highlight_mat.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
		_highlight_mat.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA
	var c := Color.from_string(color, Color(0.91, 0.35, 0.05))
	c.a = 0.45
	_highlight_mat.albedo_color = c
	for id in before + highlighted.keys():
		_tint(str(id), selected.has(str(id)))


func _retint_highlight() -> void:
	for id in highlighted.keys():
		_tint(str(id), selected.has(str(id)))
	if not _pin_items.is_empty():
		_set_markers(_pin_items)


## The pins DWSIM puts over objects (the place of a consequence in a HAZOP study): a stem, a
## head and a label in the pin's colour, above the object.
var _pins: Array = []
var _pin_items: Array = []


func _set_markers(items: Array) -> void:
	for n in _pins:
		if is_instance_valid(n):
			n.queue_free()
	_pins.clear()
	_pin_items = items.duplicate(true)
	var k := -1
	for it in items:
		if not (it is Dictionary):
			continue
		k += 1
		var id := str(it.get("id", ""))
		if not entries.has(id) or entries[id]["node"] == null or not is_instance_valid(entries[id]["node"]):
			continue
		var node: Node3D = entries[id]["node"]
		var box := AABB()
		var first := true
		for mi in node.find_children("*", "MeshInstance3D", true, false):
			var b: AABB = mi.global_transform * mi.get_aabb()
			box = b if first else box.merge(b)
			first = false
		if first:
			continue
		var c := Color.from_string(str(it.get("color", "#c92a2a")), Color(0.79, 0.16, 0.16))
		var top := Vector3(box.get_center().x, box.end.y, box.get_center().z)
		# pins of objects close to each other would hide each other's labels: each one a step higher
		var rise := 2.2 * (k % 3)
		var pin := Node3D.new()
		add_child(pin)
		_pins.append(pin)
		var mat := StandardMaterial3D.new()
		mat.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
		mat.albedo_color = c
		var stem := MeshInstance3D.new()
		var cyl := CylinderMesh.new()
		cyl.top_radius = 0.07
		cyl.bottom_radius = 0.07
		cyl.height = 2.0 + rise
		stem.mesh = cyl
		stem.material_override = mat
		stem.position = top + Vector3(0, (2.0 + rise) / 2.0, 0)
		pin.add_child(stem)
		var head := MeshInstance3D.new()
		var ball := SphereMesh.new()
		ball.radius = 0.4
		ball.height = 0.8
		head.mesh = ball
		head.material_override = mat
		head.position = top + Vector3(0, 2.3 + rise, 0)
		pin.add_child(head)
		# the text on a light panel with a border in the pin's colour, legible over any background
		var label := _LabelBox.make(str(it.get("text", "")), c, 36, 0.011, false, 900.0, true)
		label.position = top + Vector3(0, 2.9 + rise, 0)
		pin.add_child(label)


# --- hover: what is under the mouse, its limits and its size ----------------------------------

func _set_hover(id: String) -> void:
	if id == _hover_id:
		return
	var old := _hover_id
	_hover_id = id
	if old != "" and not selected.has(old):
		_tint(old, false)
	if id == "" or not entries.has(id):
		_hover_id = ""
		_hover_box.visible = false
		_hover_tip.visible = false
		return
	if not selected.has(id):
		_tint(id, false)
	var node = entries[id]["node"]
	var box := AABB()
	var first := true
	for mi in node.find_children("*", "MeshInstance3D", true, false):
		var b: AABB = mi.global_transform * mi.get_aabb()
		box = b if first else box.merge(b)
		first = false
	if first:
		_hover_box.visible = false
		return
	var im := ImmediateMesh.new()
	im.surface_begin(Mesh.PRIMITIVE_LINES)
	for e in [[0, 1], [1, 3], [3, 2], [2, 0], [4, 5], [5, 7], [7, 6], [6, 4], [0, 4], [1, 5], [2, 6], [3, 7]]:
		im.surface_add_vertex(box.get_endpoint(e[0]))
		im.surface_add_vertex(box.get_endpoint(e[1]))
	im.surface_end()
	_hover_box.mesh = im
	_hover_box.visible = true
	var d: Dictionary = entries[id]["data"]
	var size := "%.1f x %.1f x %.1f m" % [box.size.x, box.size.z, box.size.y] if entries[id]["kind"] == "item" else ""
	if d.has("site"):
		# an object of the site: its estimated cost instead of its bounds
		size = "about " + SiteBuilder.money(SiteObjects.cost_of(d))
	_hover_tip.text = str(d.get("tag", "")) + ("
" + size if size != "" else "")
	_hover_tip.size = Vector2.ZERO
	_hover_tip.visible = true


func _update_hover() -> void:
	if not _mouse_dirty:
		return
	_mouse_dirty = false
	var busy := _drag_button != MOUSE_BUTTON_NONE or (editor != null and editor._dragging) 		or (site_builder != null and site_builder.kind != "")
	_set_hover("" if busy or _mouse.x < 0 else _pick(_mouse))
	if _hover_tip.visible:
		_hover_tip.position = _mouse + Vector2(16, 14)


func _notification(what: int) -> void:
	if what == NOTIFICATION_WM_MOUSE_EXIT and _hover_tip != null:
		_mouse = Vector2(-1, -1)
		_mouse_dirty = true
	elif what == NOTIFICATION_WM_CLOSE_REQUEST:
		# the question is built after the notification, since the tree is busy during it
		_ask_close.call_deferred()


func _pick(screen: Vector2) -> String:
	var cam := rig.camera
	var from := cam.project_ray_origin(screen)
	var dirv := cam.project_ray_normal(screen)
	var best := INF
	var best_id := ""
	for id in entries.keys():
		var node = entries[id]["node"]
		if node == null or not is_instance_valid(node):
			continue
		if not node.is_visible_in_tree():
			continue
		for mi in node.find_children("*", "MeshInstance3D", true, false):
			if not mi.is_visible_in_tree():
				continue
			var box: AABB = mi.global_transform * mi.get_aabb()
			var hit = box.intersects_ray(from, dirv)
			if hit != null:
				var t: float = (hit - from).dot(dirv)
				if t < best:
					best = t
					best_id = id
	# a line of an item's own (a column's overhead line, a pipe of a network) stands for its item
	if entries.has(best_id) and entries[best_id]["kind"] == "line":
		var owner = entries[best_id]["data"].get("owner")
		if owner != null and entries.has(str(owner)):
			return str(owner)
	return best_id


# --- input -----------------------------------------------------------------------------------

func _unhandled_input(event: InputEvent) -> void:
	# a click on the scene leaves the text box it was typing in (the palette search, a tag), so that
	# the keys move the view again
	if event is InputEventMouseButton and event.pressed and get_viewport().gui_get_focus_owner() != null:
		get_viewport().gui_get_focus_owner().release_focus()
	# Ctrl+K opens the command search, and a click outside it closes it
	if command_search != null and command_search.handle(event):
		return
	# a menu of the bars closes first (Esc, a click on the scene); F1 opens the help
	if dock != null and dock.handle(event):
		return
	if flyby != null and flyby.active:
		# during a flyby only B and Esc count: they stop it
		if event is InputEventKey and event.pressed and (event.keycode == KEY_B or event.keycode == KEY_ESCAPE):
			flyby.stop()
		return
	if follow != null and follow.handle(event):
		return
	if event is InputEventKey and event.pressed and not event.echo and event.keycode == KEY_B and not event.ctrl_pressed:
		_ask_flyby()
		return
	if event is InputEventKey and event.pressed and not event.echo and event.keycode == KEY_F12 and assistant_chat.available:
		assistant_chat.toggle()
		return
	if field_mode != null and field_mode.handle(event):
		return
	if event is InputEventMouseMotion:
		_mouse = (event as InputEventMouseMotion).position
		_mouse_dirty = true
	if cloud_tools != null and cloud_tools.handle(event):
		return
	if model_review != null and model_review.handle(event):
		return
	if edit_mode:
		if site_builder != null and site_builder.handle(event):
			return
		if tools != null and tools.handle(event):
			return
		# a flare stack of the hazard message the user drags to a new place (before the layout editor,
		# which would take the equipment behind the stack)
		if hazard != null and hazard.handle(event):
			return
		if editor != null and editor.handle(event):
			return
	elif _locked_key(event):
		return
	if event is InputEventMouseButton:
		var mb := event as InputEventMouseButton
		if mb.pressed:
			match mb.button_index:
				# a touchpad sends many small steps (factor below 1), a mouse wheel whole ones
				MOUSE_BUTTON_WHEEL_UP:
					rig.zoom_at(pow(0.85, _wheel_steps(mb)), mb.position, _viewport_size())
				MOUSE_BUTTON_WHEEL_DOWN:
					rig.zoom_at(pow(1.0 / 0.85, _wheel_steps(mb)), mb.position, _viewport_size())
				# the sideways scroll of a touchpad turns the view
				MOUSE_BUTTON_WHEEL_LEFT:
					rig.orbit(-12.0 * _wheel_steps(mb), 0.0)
				MOUSE_BUTTON_WHEEL_RIGHT:
					rig.orbit(12.0 * _wheel_steps(mb), 0.0)
				MOUSE_BUTTON_LEFT:
					_press_at = mb.position
					# a drag that starts on the ground moves the view (with a touchpad, the click
					# and drag of one finger); a click without a drag still clears the selection.
					# In simulation mode a drag that starts on an item moves the view too.
					if not mb.double_click and (not edit_mode or _pick(mb.position) == ""):
						_drag_button = MOUSE_BUTTON_LEFT
						_drag_from = mb.position
					if mb.double_click:
						var id := _pick(mb.position)
						if id != "":
							_edit(id)
						else:
							_fit_all()
				MOUSE_BUTTON_RIGHT, MOUSE_BUTTON_MIDDLE:
					_drag_button = mb.button_index
					_drag_from = mb.position
		else:
			if mb.button_index == MOUSE_BUTTON_LEFT and mb.position.distance_to(_press_at) < 4.0 and not mb.double_click:
				var id := _pick(mb.position)
				if mb.ctrl_pressed and id != "":
					var ids := selected.duplicate()
					if ids.has(id):
						ids.erase(id)
					else:
						ids.append(id)
					_set_selection(ids, true)
				else:
					_set_selection([id] if id != "" else [], true)
			if mb.button_index == _drag_button:
				_drag_button = MOUSE_BUTTON_NONE
	elif event is InputEventMouseMotion and _drag_button != MOUSE_BUTTON_NONE:
		var mm := event as InputEventMouseMotion
		var d := mm.position - _drag_from
		_drag_from = mm.position
		# the left button moves the view and turns it with Shift or Alt; the right one turns it and
		# moves it with Shift; the middle one moves it
		var turn := mm.shift_pressed or mm.alt_pressed if _drag_button == MOUSE_BUTTON_LEFT 			else _drag_button == MOUSE_BUTTON_RIGHT and not mm.shift_pressed
		if turn:
			rig.orbit(d.x, d.y)
		else:
			rig.pan(d.x, d.y, _viewport_size().y)
	elif event is InputEventPanGesture:
		# the two-finger drag of a touchpad, where the system sends it as a gesture
		var pg := event as InputEventPanGesture
		rig.pan(-pg.delta.x * 8.0, -pg.delta.y * 8.0, _viewport_size().y)
	elif event is InputEventMagnifyGesture:
		var mg := event as InputEventMagnifyGesture
		if mg.factor > 0.0:
			rig.zoom_at(1.0 / mg.factor, mg.position, _viewport_size())
	elif event is InputEventKey and event.pressed and not event.echo:
		var k := (event as InputEventKey).keycode
		if surroundings != null and surroundings.handle_key(k):
			return
		if KEY_VIEWS.has(k):
			rig.set_view(KEY_VIEWS[k])
		else:
			match k:
				KEY_Q: rig.turn(-1)
				KEY_E: rig.turn(1)
				KEY_F:
					if (event as InputEventKey).shift_pressed and not selected.is_empty():
						_focus(selected[0])
					else:
						_fit_all()
				KEY_ENTER, KEY_KP_ENTER:
					if (event as InputEventKey).shift_pressed:
						ask_assistant()
					elif not selected.is_empty():
						_edit(selected[0])
				KEY_A:
					animate = not animate
				KEY_V:
					values_root.visible = not values_root.visible
				KEY_H:
					if live != null:
						live.set_shown(not live.shown)
				KEY_O:
					props.visible = not props.visible
					crew.visible = props.visible
					maintenance.visible = props.visible
					site_root.visible = props.visible
				KEY_K:
					crew.panel.visible = not crew.panel.visible
				KEY_L:
					surroundings.set_all_labels(not surroundings.all_labels)
					surroundings.save_settings()
				KEY_I: insulation_root.visible = not insulation_root.visible
				KEY_R: rack_root.visible = not rack_root.visible
				KEY_G: grid.visible = not grid.visible
				KEY_F3: set_edit_mode(not edit_mode)
				KEY_F2:
					if link != null and link.is_view():
						_show_toast("A screen of the control room looks; the field operator walks the plant.")
					elif field_mode.active:
						field_mode.leave()
					else:
						field_mode.enter()
				KEY_ESCAPE: _set_selection([], true)
				KEY_EQUAL, KEY_KP_ADD: rig.zoom_at(0.8, _viewport_size() / 2.0, _viewport_size())
				KEY_MINUS, KEY_KP_SUBTRACT: rig.zoom_at(1.25, _viewport_size() / 2.0, _viewport_size())


## New values from DWSIM while a dynamic simulation runs: the properties merge into what the window
## has, the flow waves take the new velocities, and the alarms and errors tint their objects.
func _apply_values(m: Dictionary) -> void:
	for group in ["items", "lines"]:
		var got = m.get(group, {})
		if not (got is Dictionary):
			continue
		for id in got.keys():
			if not entries.has(id):
				continue
			var e: Dictionary = entries[id]
			var v: Dictionary = got[id]
			var props: Dictionary = e["data"].get("props", {})
			var fresh = v.get("props", {})
			if fresh is Dictionary:
				for k in fresh.keys():
					props[k] = fresh[k]
			e["data"]["props"] = props
			if v.has("v"):
				for k in ["v", "phase", "pf", "pv"]:
					if v.has(k):
						e["data"][k] = v[k]
				SceneBuilder.set_flow(e["node"], e["data"])
	var before := alarms.keys() + errors.keys()
	alarms.clear()
	for id in m.get("alarms", []):
		alarms[str(id)] = true
	errors.clear()
	for id in m.get("errors", []):
		errors[str(id)] = true
	for id in before + alarms.keys() + errors.keys():
		_tint(str(id), selected.has(str(id)))
	_show_info()
	_value_tags()


## Small labels with the main values: temperature, pressure and flow on the lines, the first
## values of each item under its tag (V shows them).
func _value_tags() -> void:
	for c in values_root.get_children():
		c.queue_free()
	declutter_soon()
	for id in entries.keys():
		var e: Dictionary = entries[id]
		var props = e["data"].get("props", {})
		if not (props is Dictionary) or props.is_empty():
			continue
		var text := ""
		var at := Vector3.ZERO
		if e["kind"] == "line":
			var parts := []
			for k in ["Temperature (C)", "Pressure (bar)", "Mass flow (kg/h)"]:
				if props.has(k):
					parts.append(str(props[k]) + " " + k.get_slice("(", 1).trim_suffix(")"))
			text = "  ".join(parts)
			var path: Array = e["data"].get("path", [])
			if path.size() < 2:
				continue
			var mid := int(path.size() / 2)
			at = (SceneBuilder.vec(path[mid - 1]) + SceneBuilder.vec(path[mid])) / 2.0 + Vector3(0, 0.6, 0)
		else:
			var lines := []
			for k in props.keys():
				lines.append("%s: %s" % [k, props[k]])
				if lines.size() == 2:
					break
			text = "\n".join(lines)
			var b := _node_bounds(e["node"])
			at = Vector3(b.get_center().x, b.end.y + 0.1, b.get_center().z)
		if text == "":
			continue
		var l := Label3D.new()
		l.text = text
		l.billboard = BaseMaterial3D.BILLBOARD_ENABLED
		l.fixed_size = true
		l.pixel_size = 0.0009
		l.font_size = 32
		l.outline_size = 6
		l.modulate = Color(0.05, 0.3, 0.55)
		l.outline_modulate = Color(1, 1, 1, 0.9)
		l.no_depth_test = true
		l.render_priority = 9
		l.outline_render_priority = 8
		l.vertical_alignment = VERTICAL_ALIGNMENT_TOP
		l.position = at
		l.set_meta("owner_id", id)
		l.set_meta("declutter_rank", 3)
		# faded out until the declutter finds it a place, so the new values don't flash over the others
		l.transparency = 1.0
		l.add_to_group(SCREEN_LABELS)
		values_root.add_child(l)


## Asks DWSIM for the order of the flyby; without DWSIM the units go west to east.
func _ask_flyby() -> void:
	if link.state == "connected":
		link.send({"type": "flyby"})
		return
	var ids := []
	for id in entries.keys():
		var d: Dictionary = entries[id]["data"]
		if entries[id]["kind"] == "item" and not bool(d.get("badge", false)) and not bool(d.get("inst", false)) and not d.has("site"):
			ids.append(id)
	ids.sort_custom(func(a, b): return float(entries[a]["data"]["o"][0]) < float(entries[b]["data"]["o"][0]))
	_start_flyby(ids)


func _start_flyby(ids: Array) -> void:
	if follow != null:
		follow.stop()
	if ids.is_empty():
		_show_toast("There is no unit to fly over.")
		if flyby_record:
			get_tree().quit()
		return
	_hud_before.clear()
	for c in hud.get_children():
		if c == title_panel or c == flyby._card:
			continue
		if c is CanvasItem:
			_hud_before[c] = (c as CanvasItem).visible
			(c as CanvasItem).visible = false
	_mouse = Vector2(-1, -1)
	_set_hover("")
	flyby.start(ids, flyby_hold if flyby_hold > 0.0 else surroundings.flyby_hold)


func _on_flyby_finished() -> void:
	for c in _hud_before.keys():
		if is_instance_valid(c):
			(c as CanvasItem).visible = _hud_before[c]
	_hud_before.clear()
	if flyby_record:
		get_tree().quit()


## Asks the DWSIM Assistant about the selected item, or about the plant when nothing is selected
## (a line that belongs to its item has no object of its own, so the question is about the plant).
## DWSIM opens the assistant's panel in its own window with the question.
func ask_assistant() -> void:
	if assistant_chat != null and assistant_chat.available:
		var tag := selection_tag()
		if tag != "":
			assistant_chat.open("Tell me what " + tag + " does in the process, how it is doing in the simulation and what I should check about it.")
		else:
			assistant_chat.open("Give me an overview of the plant and tell me what I should check.")
		return
	ask_in_dwsim()


## Asks the DWSIM Assistant in the DWSIM window, where its page opens with the question.
func ask_in_dwsim() -> void:
	if not assistant_available:
		_show_toast("This DWSIM doesn't have the DWSIM Assistant.")
		return
	var id := ""
	if not selected.is_empty() and not str(selected[0]).begins_with("line#"):
		id = str(selected[0])
	link.send({"type": "ask", "id": id, "text": ""})


func _update_ask_button() -> void:
	if ask_button == null:
		return
	ask_button.visible = assistant_available or assistant_chat != null and assistant_chat.available
	var tag := selection_tag()
	if ask_button.icon == null and dock != null:
		ask_button.icon = dock.icon("sparkles")
	var what := ("Ask the assistant about " + tag if tag != "" else "Ask the assistant about the plant") + " (Shift+Enter)"
	if assistant_chat != null and assistant_chat.available:
		ask_button.tooltip_text = what + ", in a chat panel of this window (F12 opens it too)."
	else:
		ask_button.tooltip_text = what + ", in the DWSIM window."


## The tag of the selected item, or "" when nothing is selected (a line belongs to its item).
func selection_tag() -> String:
	if not selected.is_empty() and entries.has(selected[0]) and not str(selected[0]).begins_with("line#"):
		return str(entries[selected[0]]["data"].get("tag", ""))
	return ""


## Asks DWSIM to open the editor of an object in a floating window.
func _edit(id: String) -> void:
	if id.begins_with("line#"):
		_show_toast("This line belongs to its item; open the item's editor.")
		return
	link.send({"type": "edit", "id": id})


func _fit_all() -> void:
	rig.fit_points(_corners(), _aspect())


func _focus(id: String) -> void:
	var node = entries[id]["node"]
	var box := AABB()
	var first := true
	for mi in node.find_children("*", "MeshInstance3D", true, false):
		var b: AABB = mi.global_transform * mi.get_aabb()
		box = b if first else box.merge(b)
		first = false
	if not first:
		var keep := rig.distance
		rig.fit(box.grow(1.0), _aspect())
		rig.distance = max(keep, rig.distance)
		rig.apply()


## The entry of an object id or tag ("TT-101"), or "".
func find_entry(name: String) -> String:
	if entries.has(name):
		return name
	for id in entries.keys():
		var d = entries[id].get("data", {})
		if d is Dictionary and str(d.get("tag", "")) == name:
			return id
	return ""


## The world bounds of an entry's solids (the item, or the path of a line).
func entry_bounds(id: String) -> AABB:
	var e: Dictionary = entries[id]
	var box := AABB()
	var first := true
	if e["kind"] == "line":
		for p in e["data"].get("path", []):
			var v := SceneBuilder.vec(p)
			box = AABB(v, Vector3.ZERO) if first else box.expand(v)
			first = false
		return box
	for mi in e["node"].find_children("*", "MeshInstance3D", true, false):
		var b: AABB = mi.global_transform * mi.get_aabb()
		box = b if first else box.merge(b)
		first = false
	return box


## Glides the view to an object, closer than a plant overview, so the eye can follow where it goes.
func fly_to(id: String, seconds := 1.2) -> void:
	if not entries.has(id):
		return
	var box := entry_bounds(id)
	if box.size == Vector3.ZERO and box.position == Vector3.ZERO:
		return
	var f: Array = rig.framing(box.grow(maxf(4.0, box.size.length() * 0.6)), _aspect())
	rig.glide_to(f[0], f[1], seconds)


## Which panel stands where; the dock places them on every frame (dock.gd, layout), in this order
## within each region. The lists may hold nulls: a panel a module has not made yet.
func dock_regions() -> Dictionary:
	var tw = twin3d
	return {
		"title": title_panel,
		"top": [tw.banner if tw != null else null],
		"right": [info_panel,
			model_review.panel if model_review != null else null,
			cloud_tools.panel if cloud_tools != null else null,
			cloud_bridge.panel if cloud_bridge != null else null,
			cloud_check.panel if cloud_check != null else null],
		"bottom_right": [editor.panel if editor != null else null,
			site_builder.budget_panel if site_builder != null else null],
		"bar": [tw.time_bar if tw != null else null],
		"bottom": [site_builder.bar if site_builder != null else null,
			tools.hint_panel if tools != null else null,
			crew.panel if crew != null else null,
			live.trend_panel if live != null else null],
		"left": [tw.maint_panel if tw != null else null],
		"left_bottom": [hazard.legend_panel if hazard != null else null,
			hud.get_node_or_null("environment_panel")],
	}


## The title strip in a room of the window: the name gives up its width first (it trims), then the
## counts; the strip is as narrow as what it shows.
func fit_title(room: float) -> void:
	var row := title_label.get_parent() as HBoxContainer
	var font := title_label.get_theme_font("font")
	var name_w := font.get_string_size(title_label.text, HORIZONTAL_ALIGNMENT_LEFT, -1, title_label.get_theme_font_size("font_size")).x + 2.0
	var sfont := status_label.get_theme_font("font")
	var status_w := sfont.get_string_size(status_label.text, HORIZONTAL_ALIGNMENT_LEFT, -1, status_label.get_theme_font_size("font_size")).x + 2.0
	var st := title_panel.get_theme_stylebox("panel")
	var others := (st.get_minimum_size().x if st != null else 0.0)
	var gap := float(row.get_theme_constant("separation"))
	for c in [mode_button, ask_button]:
		if (c as Control).visible:
			others += (c as Control).get_combined_minimum_size().x + gap
	others += gap
	var left := maxf(room - others, 120.0)
	var nw := minf(name_w, maxf(left * 0.6, left - status_w))
	var sw := minf(status_w, maxf(left - nw, 0.0))
	title_label.custom_minimum_size.x = roundf(nw)
	status_label.custom_minimum_size.x = roundf(sw)
	status_label.visible = sw > 24.0
	var w := nw + sw + others
	title_note.custom_minimum_size.x = maxf(w - (st.get_minimum_size().x if st != null else 0.0), 0.0) if title_note.visible else 0.0
	title_panel.size = Vector2.ZERO


## Where the panels of the left side start: right of the left bar.
func left_x() -> float:
	return (dock.left_edge() if dock != null else 0.0) + 12.0


## Where a panel beside the left column starts (the chat): right of the column's panels.
func beside_column_x() -> float:
	return (dock.column_right if dock != null else 0.0) + 12.0


## Where a panel that spans [x0, x1] stands on: above the bottom bar when it crosses it, else 12 above
## the bottom of the window.
func floor_y(x0: float, x1: float) -> float:
	var size := _viewport_size()
	return (dock.floor_at(x0, x1, size) if dock != null else size.y) - 12.0


## Shrinks a panel, all of it alike, so that it fits in a room of the window (down to half its size);
## at its full size when it fits.
func _fit(panel: Control, room: Vector2) -> void:
	if panel.size.x <= 0.0 or panel.size.y <= 0.0:
		return
	var s := clampf(minf(room.x / panel.size.x, room.y / panel.size.y), 0.5, 1.0)
	panel.scale = Vector2(s, s)


func _viewport_size() -> Vector2:
	return get_viewport().get_visible_rect().size


func _aspect() -> float:
	var s := _viewport_size()
	return s.x / max(s.y, 1.0)


# --- heads-up display ------------------------------------------------------------------------

func _panel_style(alpha := 1.0) -> StyleBoxFlat:
	var s := StyleBoxFlat.new()
	s.bg_color = Color(0.97, 0.98, 0.99, alpha)
	s.border_color = Color(1, 1, 1, alpha)
	s.set_border_width_all(1)
	s.set_corner_radius_all(8)
	s.content_margin_left = 10
	s.content_margin_right = 10
	s.content_margin_top = 8
	s.content_margin_bottom = 8
	return s


## The background of a text that tells what the keys do, over the plant: a dark translucent
## rectangle without a border, so the white text reads over the sky, the gravel and the night.
func hint_style() -> StyleBoxFlat:
	var s := StyleBoxFlat.new()
	s.bg_color = Color(0.05, 0.07, 0.1, 0.62)
	s.set_border_width_all(0)
	s.set_corner_radius_all(6)
	s.content_margin_left = 12
	s.content_margin_right = 12
	s.content_margin_top = 6
	s.content_margin_bottom = 6
	return s


## Puts the hint background on a label and takes off the outline its text had without it.
func as_hint(label: Label) -> void:
	label.add_theme_stylebox_override("normal", hint_style())
	label.add_theme_constant_override("outline_size", 0)


var _glass_material: ShaderMaterial
var _theme: Theme

## A panel of the window: the same width as the others, the shared light theme and a frosted,
## translucent background (shaders/glass.gdshader) through which the plant shows.
func _glass(panel: Control, width := PANEL_W) -> void:
	if _glass_material == null:
		_glass_material = ShaderMaterial.new()
		_glass_material.shader = load("res://shaders/glass.gdshader")
	panel.material = _glass_material
	panel.theme = _light_theme()
	panel.custom_minimum_size.x = width


## Light input fields and buttons for the panels (Godot's own theme is dark), at the panels' font size.
func _light_theme() -> Theme:
	if _theme != null:
		return _theme
	var t := Theme.new()
	_theme = t
	t.default_font_size = FONT_SIZE
	t.set_color("font_color", "Label", Color(0.11, 0.15, 0.2))
	var dark := Color(0.11, 0.15, 0.2)
	var box := func(bg: Color, border: Color) -> StyleBoxFlat:
		var sb := StyleBoxFlat.new()
		sb.bg_color = bg
		sb.border_color = border
		sb.set_border_width_all(1)
		sb.set_corner_radius_all(4)
		sb.content_margin_left = 8
		sb.content_margin_right = 8
		sb.content_margin_top = 3
		sb.content_margin_bottom = 3
		return sb
	t.set_stylebox("normal", "LineEdit", box.call(Color(1, 1, 1), Color(0.78, 0.81, 0.85)))
	t.set_stylebox("focus", "LineEdit", box.call(Color(1, 1, 1), Color(0.24, 0.5, 0.84)))
	t.set_color("font_color", "LineEdit", dark)
	t.set_color("caret_color", "LineEdit", dark)
	t.set_stylebox("normal", "Button", box.call(Color(0.95, 0.96, 0.97), Color(0.78, 0.81, 0.85)))
	t.set_stylebox("hover", "Button", box.call(Color(0.9, 0.93, 0.97), Color(0.24, 0.5, 0.84)))
	t.set_stylebox("pressed", "Button", box.call(Color(0.84, 0.89, 0.96), Color(0.24, 0.5, 0.84)))
	t.set_stylebox("hover_pressed", "Button", box.call(Color(0.8, 0.86, 0.95), Color(0.24, 0.5, 0.84)))
	t.set_stylebox("disabled", "Button", box.call(Color(0.93, 0.94, 0.95, 0.6), Color(0.85, 0.87, 0.9)))
	t.set_color("font_disabled_color", "Button", Color(0.55, 0.58, 0.62))
	for c in ["font_color", "font_hover_color", "font_pressed_color", "font_hover_pressed_color", "font_focus_color"]:
		t.set_color(c, "Button", dark)
	# the arrows of a number field are white in Godot's own theme, and the panels are light
	for c in ["up_icon_modulate", "up_hover_icon_modulate", "up_pressed_icon_modulate", "down_icon_modulate", "down_hover_icon_modulate", "down_pressed_icon_modulate"]:
		t.set_color(c, "SpinBox", Color(0.27, 0.32, 0.38))
	for c in ["up_disabled_icon_modulate", "down_disabled_icon_modulate"]:
		t.set_color(c, "SpinBox", Color(0.27, 0.32, 0.38, 0.35))
	return t


func _build_hud() -> void:
	hud = CanvasLayer.new()
	hud.add_to_group(HUD_LAYERS)
	add_child(hud)

	# the title strip: one line with the name, the counts, the mode and the assistant; a second line
	# only while a plant model or a point cloud has something to say (loading, not found)
	var top := PanelContainer.new()
	title_panel = top
	top.name = "title_panel"
	var top_style := _panel_style()
	top_style.content_margin_top = 5
	top_style.content_margin_bottom = 5
	top.add_theme_stylebox_override("panel", top_style)
	_glass(top, 0.0)
	var vb := VBoxContainer.new()
	vb.add_theme_constant_override("separation", 2)
	top.add_child(vb)
	var row := HBoxContainer.new()
	row.name = "title_row"
	row.add_theme_constant_override("separation", 10)
	vb.add_child(row)
	title_label = Label.new()
	title_label.add_theme_font_size_override("font_size", 14)
	title_label.text_overrun_behavior = TextServer.OVERRUN_TRIM_ELLIPSIS
	title_label.vertical_alignment = VERTICAL_ALIGNMENT_CENTER
	title_label.add_theme_color_override("font_color", Color(0.11, 0.15, 0.2))
	row.add_child(title_label)
	status_label = Label.new()
	status_label.add_theme_color_override("font_color", Color(0.27, 0.32, 0.38))
	status_label.vertical_alignment = VERTICAL_ALIGNMENT_CENTER
	status_label.text_overrun_behavior = TextServer.OVERRUN_TRIM_ELLIPSIS
	row.add_child(status_label)
	mode_button = Button.new()
	mode_button.name = "mode_button"
	mode_button.focus_mode = Control.FOCUS_NONE
	mode_button.size_flags_vertical = Control.SIZE_SHRINK_CENTER
	mode_button.add_theme_constant_override("icon_max_width", 14)
	mode_button.add_theme_constant_override("h_separation", 6)
	mode_button.pressed.connect(func(): set_edit_mode(not edit_mode))
	row.add_child(mode_button)
	ask_button = Button.new()
	ask_button.name = "ask_button"
	ask_button.focus_mode = Control.FOCUS_NONE
	ask_button.size_flags_vertical = Control.SIZE_SHRINK_CENTER
	ask_button.visible = false
	ask_button.add_theme_constant_override("icon_max_width", 16)
	ask_button.add_theme_color_override("icon_normal_color", Color(0.05, 0.3, 0.6))
	ask_button.add_theme_color_override("icon_hover_color", Color(0.24, 0.5, 0.84))
	ask_button.pressed.connect(ask_assistant)
	row.add_child(ask_button)
	title_note = Label.new()
	title_note.name = "title_note"
	title_note.add_theme_color_override("font_color", Color(0.27, 0.32, 0.38))
	title_note.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	title_note.visible = false
	vb.add_child(title_note)
	hud.add_child(top)

	info_panel = PanelContainer.new()
	info_panel.add_theme_stylebox_override("panel", _panel_style())
	_glass(info_panel)
	info_panel.visible = false
	info_text = RichTextLabel.new()
	info_text.bbcode_enabled = true
	info_text.fit_content = true
	info_text.scroll_active = false
	info_text.custom_minimum_size = Vector2(PANEL_W - 20, 0)
	info_text.add_theme_font_size_override("normal_font_size", FONT_SIZE)
	info_text.add_theme_font_size_override("bold_font_size", FONT_SIZE)
	info_text.add_theme_color_override("default_color", Color(0.11, 0.15, 0.2))
	info_panel.add_child(info_text)
	hud.add_child(info_panel)

	# the help of the keys and the mouse (F1, or the keyboard at the bottom): closed until asked for
	card = PanelContainer.new()
	card.name = "keys_card"
	card.add_theme_stylebox_override("panel", _panel_style())
	_glass(card, 0.0)
	var columns := HBoxContainer.new()
	columns.add_theme_constant_override("separation", 20)
	card.add_child(columns)
	var half := ceili(SHORTCUTS.size() / 2.0)
	for c in 2:
		var col := VBoxContainer.new()
		col.add_theme_constant_override("separation", 6)
		columns.add_child(col)
		for g in SHORTCUTS.slice(c * half, (c + 1) * half):
			var head := Label.new()
			head.text = g[0]
			head.add_theme_font_size_override("font_size", 13)
			head.add_theme_color_override("font_color", Color(0.05, 0.3, 0.6))
			col.add_child(head)
			var gridc := GridContainer.new()
			gridc.columns = 2
			gridc.add_theme_constant_override("h_separation", 12)
			gridc.add_theme_constant_override("v_separation", 1)
			for keys in g[1]:
				for i in 2:
					var l := Label.new()
					l.text = keys[i]
					l.add_theme_font_size_override("font_size", FONT_SIZE)
					l.add_theme_color_override("font_color", Color(0.11, 0.15, 0.2) if i == 0 else Color(0.27, 0.32, 0.38))
					if i == 0:
						# the keys are the same in every language
						l.auto_translate_mode = Node.AUTO_TRANSLATE_MODE_DISABLED
						l.custom_minimum_size = Vector2(96, 0)
					else:
						l.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
						l.custom_minimum_size = Vector2(200, 0)
					gridc.add_child(l)
			col.add_child(gridc)
	card.visible = false
	hud.add_child(card)

	_hover_tip = Label.new()
	var tip_style := _panel_style(0.9)
	tip_style.set_content_margin_all(5)
	_hover_tip.add_theme_stylebox_override("normal", tip_style)
	_hover_tip.add_theme_color_override("font_color", Color(0.11, 0.15, 0.2))
	_hover_tip.add_theme_font_size_override("font_size", FONT_SIZE)
	_hover_tip.mouse_filter = Control.MOUSE_FILTER_IGNORE
	_hover_tip.visible = false
	hud.add_child(_hover_tip)

	toast = Label.new()
	toast.name = "toast"
	toast.add_theme_color_override("font_color", Color(0.6, 0.1, 0.1))
	var toast_style := _panel_style(0.92)
	toast_style.set_content_margin_all(7)
	toast.add_theme_stylebox_override("normal", toast_style)
	toast.mouse_filter = Control.MOUSE_FILTER_IGNORE
	toast.visible = false
	hud.add_child(toast)
	view_cube = ViewCube.new(self)
	hud.add_child(view_cube)
	dock = _Dock.new(self)
	dock.name = "dock"
	add_child(dock)
	dock.build(hud)
	command_search = CommandSearch.new(self)
	command_search.build(hud)
	# the button that folds every panel down to its title, in the bottom row
	panels_button = dock.buttons["fold"]
	_update_panels_button()
	_update_title()


## Folds every panel that folds, or opens them all when one of them is folded.
func toggle_panels() -> void:
	var open := _folds.any(func(f): return not f["open"])
	for f in _folds:
		_set_fold(f, open)


## Switches between simulation mode, where the layout is locked, and edit mode. When the window
## leaves edit mode, it ends a drag in progress, drops the tool in use, closes the build bar of the
## site and hides the palette and the Place panel. A field station and a screen of the control
## room stay in simulation mode.
func set_edit_mode(on: bool) -> void:
	if on and link != null and (link.is_field() or link.is_view()):
		_show_toast("A field station or a screen of the control room does not edit the plant.")
		on = false
	edit_mode = on
	if on and toast != null and toast.text.begins_with("Simulation mode"):
		toast.visible = false
	if editor != null and editor._dragging and not on:
		editor._finish_drag()
	if hazard != null and hazard._dragging and not on:
		hazard._dragging = false
		hazard.position = Vector3.ZERO
	if tools != null:
		tools.set_tool(BuildTools.Tool.SELECT)
	if site_builder != null and not on:
		site_builder.close()
	# locked, the palette and the build tools of the site do not stay open
	if dock != null and not on and (dock.is_open("equipment") or dock.is_open("site")):
		dock.close()
	if editor != null:
		editor.refresh()
	_update_mode_button()


func _update_mode_button() -> void:
	if mode_button == null:
		return
	if dock != null:
		mode_button.icon = dock.icon("pencil" if edit_mode else "lock")
	if edit_mode:
		mode_button.text = "Edit mode"
		mode_button.tooltip_text = "Equipment can be moved, turned, added, connected and deleted. Click (or F3) to go back to simulation mode."
		mode_button.add_theme_color_override("font_color", Color(0.75, 0.33, 0.02))
		mode_button.add_theme_color_override("font_hover_color", Color(0.85, 0.4, 0.05))
		mode_button.add_theme_color_override("icon_normal_color", Color(0.75, 0.33, 0.02))
		mode_button.add_theme_color_override("icon_hover_color", Color(0.85, 0.4, 0.05))
	else:
		mode_button.text = "Simulation"
		mode_button.tooltip_text = "The layout is locked, so that a drag moves the view and does not move the equipment. Click (or F3) to edit the layout."
		mode_button.add_theme_color_override("font_color", Color(0.11, 0.35, 0.2))
		mode_button.add_theme_color_override("font_hover_color", Color(0.05, 0.3, 0.6))
		mode_button.add_theme_color_override("icon_normal_color", Color(0.11, 0.35, 0.2))
		mode_button.add_theme_color_override("icon_hover_color", Color(0.05, 0.3, 0.6))


## In simulation mode, the keys that would move, build or delete something only say how to edit.
func _locked_key(event: InputEvent) -> bool:
	if not (event is InputEventKey) or not event.pressed or event.echo:
		return false
	var k := event as InputEventKey
	var locked := false
	if k.ctrl_pressed or k.meta_pressed:
		locked = k.keycode == KEY_Z or k.keycode == KEY_Y
	else:
		locked = k.keycode in [KEY_U, KEY_C, KEY_P, KEY_T, KEY_DELETE, KEY_PAGEUP, KEY_PAGEDOWN]
	if locked:
		_show_toast("Simulation mode: the layout is locked. Press F3 to edit it.")
	return locked


func _update_panels_button() -> void:
	if panels_button != null and dock != null:
		var folded := _folds.any(func(f): return not f["open"])
		panels_button.icon = dock.icon("arrows-maximize" if folded else "arrows-minimize")
		panels_button.tooltip_text = "Open every panel again" if folded else "Fold every panel down to its title, to see more of the plant"


## Puts the content of a panel under a title button that folds it. A folded panel shows only its
## title; a click on the title opens it again.
func _foldable(panel: PanelContainer, title: String, open: bool) -> void:
	var body := panel.get_child(0) as Control
	panel.remove_child(body)
	var box := VBoxContainer.new()
	var head := Button.new()
	head.flat = true
	head.focus_mode = Control.FOCUS_NONE
	head.alignment = HORIZONTAL_ALIGNMENT_LEFT
	head.add_theme_color_override("font_color", Color(0.11, 0.15, 0.2))
	head.add_theme_color_override("font_hover_color", Color(0.05, 0.3, 0.6))
	box.add_child(head)
	box.add_child(body)
	panel.add_child(box)
	var f := {"panel": panel, "body": body, "head": head, "title": title, "open": open}
	_folds.append(f)
	head.pressed.connect(func(): _set_fold(f, not f["open"]))
	_set_fold(f, open)


func _set_fold(f: Dictionary, open: bool) -> void:
	f["open"] = open
	(f["body"] as Control).visible = open
	var head := f["head"] as Button
	head.text = ("-  " if open else "+  ") + str(f["title"])
	head.tooltip_text = "Fold this panel" if open else "Open this panel"
	# the panel comes down to the height of what it shows, at the width it has (a panel with wrapped
	# text would grow taller at its narrowest width)
	var panel := f["panel"] as Control
	if panel.is_inside_tree():
		panel.size.y = 0.0
	_update_panels_button()


## When the user closes the window, it asks first, so that a click on the wrong corner keeps the
## plant open. A window that records a flyby closes at once.
func _ask_close() -> void:
	if flyby_record:
		get_tree().quit()
		return
	if _close_dialog == null:
		_close_dialog = ConfirmationDialog.new()
		_close_dialog.title = "DWSIM 3D Designer/Viewer"
		_close_dialog.dialog_text = "Close the 3D window?"
		_close_dialog.ok_button_text = "Close"
		_close_dialog.min_size = Vector2i(420, 0)
		_close_dialog.confirmed.connect(func(): get_tree().quit())
		add_child(_close_dialog)
	_close_dialog.popup_centered()


## The steps of a wheel event: its factor when the device gives one (a touchpad), else one.
func _wheel_steps(mb: InputEventMouseButton) -> float:
	return clampf(mb.factor, 0.05, 4.0) if mb.factor > 0.0 else 1.0


## The view from the keyboard, while the arrows are held: Left and Right move the plant sideways,
## Up and Down zoom in and out, Ctrl+Up and Ctrl+Down move it up and down, and with Shift the
## arrows turn and tilt the view. When the selection can move, the arrows nudge it instead
## (LayoutEditor), and a text field with the focus keeps its arrows.
func _keyboard_view(delta: float) -> void:
	if (field_mode != null and field_mode.active) or (follow != null and follow.active) or (flyby != null and flyby.active):
		return
	if get_viewport().gui_get_focus_owner() != null:
		return
	var x := float(Input.is_key_pressed(KEY_RIGHT)) - float(Input.is_key_pressed(KEY_LEFT))
	var y := float(Input.is_key_pressed(KEY_DOWN)) - float(Input.is_key_pressed(KEY_UP))
	if x == 0.0 and y == 0.0:
		return
	if editor != null and not editor.movable().is_empty():
		return
	var h := _viewport_size().y
	if Input.is_key_pressed(KEY_SHIFT):
		# 60 degrees a second round, 30 up or down
		rig.orbit(-x * 200.0 * delta, -y * 100.0 * delta)
	elif Input.is_key_pressed(KEY_CTRL):
		rig.pan(0.0, y * 0.6 * h * delta, h)
	else:
		# 60 % of the view a second sideways; the zoom doubles or halves in a second
		if x != 0.0:
			rig.pan(-x * 0.6 * h * delta, 0.0, h)
		if y != 0.0:
			rig.zoom_at(pow(2.0, y * delta), _viewport_size() / 2.0, _viewport_size())


func _process(delta: float) -> void:
	_report_ui_state(delta)
	_keyboard_view(delta)
	if animate:
		SceneBuilder.advance_flow(delta)
	_prop_impostors(delta)
	_declutter_labels(delta)
	var size := _viewport_size()
	if dock != null:
		dock.layout(size)
		_dock_clock -= delta
		if _dock_clock <= 0.0:
			_dock_clock = 0.25
			dock.refresh()
	# the message at the top centre, under the title strip and the panels beside it (and below the hint
	# of the field operator)
	var toast_y: float = dock.top_band if dock != null else 12.0
	if field_mode != null and field_mode.active:
		toast_y = maxf(toast_y, 100.0)
	toast.position = Vector2((size.x - toast.size.x) / 2.0, toast_y)
	_update_hover()
	# the waves of the flow are drawn by a shader, which the low-power mode does not redraw
	OS.low_processor_usage_mode = not animate
	get_tree().call_group("flow", "set_visible", animate and surroundings != null and surroundings.show_flow)
	for id in alarms.keys():
		_tint(id, selected.has(id))
	if animate:
		var t := Time.get_ticks_msec() / 1000.0
		for n in get_tree().get_nodes_in_group("spin"):
			(n as Node3D).rotate_object_local(n.get_meta("spin_axis", Vector3.UP), float(n.get_meta("spin", 1.0)) * delta)
		for n in get_tree().get_nodes_in_group("blink"):
			(n as Node3D).visible = fmod(t * float(n.get_meta("rate", 1.0)) + float(n.get_meta("phase", 0.0)), 1.0) < 0.6
	if _toast_time > 0.0:
		_toast_time -= delta
		if _toast_time <= 0.0:
			toast.visible = false


func _update_title() -> void:
	# the title of the window names the simulation as the main window of DWSIM does: [name (file)]
	if not flyby_record:
		var t := "DWSIM 3D Designer/Viewer"
		if scene_name != "":
			t += " - [%s%s]" % [scene_name, (" (" + scene_file + ")") if scene_file != "" else ""]
		get_window().title = t
	if title_label == null:
		return
	title_label.text = scene_name if scene_name != "" else "DWSIM 3D"
	if link != null and link.is_field():
		title_label.text = "Field station: %s  (%s)" % [link.station_name, title_label.text]
	elif link != null and link.is_view():
		title_label.text = "Control room: %s  (%s)%s" % [link.station_name, title_label.text, ("  -  " + link.tls_text()) if link.use_tls else ""]
	var n_items := 0
	var n_lines := 0
	for e in entries.values():
		if e["kind"] == "item":
			# the objects of the site are not items of the plant
			if not (e["data"] as Dictionary).has("site"):
				n_items += 1
		else:
			n_lines += 1
	var state := link.state if link != null else "offline"
	var text := "%d items, %d lines" % [n_items, n_lines]
	if plant_model != null and not plant_model.info.is_empty():
		text += ", plant model " + str(plant_model.info.get("name", ""))
		if plant_model.loading:
			text += " (loading)"
		elif not bool(plant_model.info.get("found", true)) and str(plant_model.info.get("glb", "")) == "":
			text += " (file not found)"
		var c: String = plant_model.counts()
		if c != "":
			text += " (" + c + ")"
	if point_cloud != null and point_cloud.has_clouds():
		text += ", " + point_cloud.summary()
	if state != "connected":
		text += "  (" + state + ")"
	if warnings.size() > 0:
		text += "  -  %d warnings" % warnings.size()
	status_label.text = text
	var notes := []
	if plant_model != null and plant_model.status != "":
		notes.append(plant_model.status)
	if point_cloud != null and point_cloud.status != "":
		notes.append(point_cloud.status)
	title_note.text = "\n".join(notes)
	title_note.visible = not notes.is_empty()


func _show_info() -> void:
	if editor != null:
		editor.refresh()
	if selected.is_empty():
		info_panel.visible = false
		return
	var e: Dictionary = entries[selected[0]]
	var d: Dictionary = e["data"]
	var t := "[b]%s[/b]\n[color=#5d6b7a]%s[/color]\n" % [_esc(str(d.get("tag", ""))), _esc(str(d.get("desc", "")))]
	var props = d.get("props", {})
	if props is Dictionary:
		t += "[table=2]"
		for k in props.keys():
			t += "[cell][color=#5d6b7a]%s[/color]  [/cell][cell]%s[/cell]" % [_esc(str(k)), _esc(str(props[k]))]
		t += "[/table]"
	if selected.size() > 1:
		t += "\n[color=#5d6b7a]and %d more selected[/color]" % (selected.size() - 1)
	info_text.text = t
	info_panel.size = Vector2.ZERO
	info_panel.visible = true


static func _esc(s: String) -> String:
	return s.replace("[", "[lb]")


func _show_toast(text: String) -> void:
	toast.text = text
	toast.size = Vector2.ZERO  # down to the new text
	toast.move_to_front()
	toast.visible = true
	_toast_time = 6.0


# --- pictures --------------------------------------------------------------------------------

## A picture of a view at a size, as PNG bytes.
func _capture(view: String, width: int, height: int, fit := true) -> PackedByteArray:
	# the low-power mode draws only when something changes, and a window that is not on screen
	# may not be drawn at all: draw on every frame while the picture is taken, then force a draw
	var low := OS.low_processor_usage_mode
	OS.low_processor_usage_mode = false
	if fit and width > 0 and height > 0:
		get_window().size = Vector2i(width, height)
	# "--capture-clean": the pictures without the panels
	if "--capture-clean" in OS.get_cmdline_user_args():
		hud.visible = false
	for i in 3:
		await get_tree().process_frame
	if view != "":
		rig.set_view(view, false)
	if fit:
		rig.fit_points(_corners(), _aspect())
		_fit_ground()
		# "--capture-zoom=2" takes in twice as much (the site around the plant, say)
		for arg in OS.get_cmdline_user_args():
			if arg.begins_with("--capture-zoom="):
				rig.view_size *= maxf(0.1, float(arg.get_slice("=", 1)))
				rig.apply()
			# "--capture-focus=<tag>" centres the pictures on that unit
			elif arg.begins_with("--capture-focus="):
				var tag := arg.get_slice("=", 1)
				for id in entries.keys():
					if str(entries[id]["data"].get("tag", "")) == tag:
						rig.target = _node_bounds(entries[id]["node"]).get_center()
						rig.apply()
	for i in 3:
		await get_tree().process_frame
	RenderingServer.force_draw(false)
	var img := get_viewport().get_texture().get_image()
	OS.low_processor_usage_mode = low
	return img.save_png_to_buffer()


func _capture_for_link(m: Dictionary) -> void:
	var view := str(m.get("view", ""))
	var png: PackedByteArray
	if bool(m.get("fit", true)):
		png = await capture_keeping_view(view, int(m.get("width", 0)), int(m.get("height", 0)))
	else:
		# what the user sees now: the camera as it is, at the window's size
		png = await _capture("", 0, 0, false)
	link.send({"type": "capture.result", "ref": m.get("ref"), "view": view, "png": Marshalls.raw_to_base64(png)})


# --- what the user does in the window, for the assistant's suggestions ---------------------------

var _ui_state_sig := ""
var _ui_state_t := 0.0


## Sends "ui.state" when what the window shows changes, at most twice a second: whether it has the
## focus, the view, the mode (view, field, build, flyby), the selected ids, the hour, the weather,
## the effect drawn over the plant and the tool of the build bar.
func _report_ui_state(delta: float) -> void:
	_ui_state_t += delta
	if _ui_state_t < 0.5:
		return
	_ui_state_t = 0.0
	if link == null or link.state != "connected":
		return
	var st := ui_state()
	var sig := JSON.stringify(st)
	if sig == _ui_state_sig:
		return
	_ui_state_sig = sig
	var m: Dictionary = st.duplicate()
	m["type"] = "ui.state"
	link.send(m)


func ui_state() -> Dictionary:
	var mode := "view"
	if field_mode != null and field_mode.active:
		mode = "field"
	elif flyby != null and flyby.active:
		mode = "flyby"
	elif site_builder != null and (site_builder.active() or (dock != null and dock.is_open("site"))):
		mode = "build"
	var tool := ""
	if mode == "build":
		tool = "demolish" if site_builder.demolishing else site_builder.kind
	var effect := ""
	if hazard != null and hazard.kinds.size() > 0:
		effect = hazard.title if hazard.title != "" else str(hazard.kinds[0])
	return {
		"focused": get_window().has_focus(),
		"view": view_name(),
		"mode": mode,
		"selected": selected.duplicate(),
		"hour": snappedf(surroundings.hour, 0.25) if surroundings != null else 12.0,
		"weather": PlantEnvironment.WEATHER_NAMES[surroundings.weather] if surroundings != null else "Clear",
		"effect": effect,
		"builder_tool": tool,
		"editing": edit_mode,
	}


## The fixed view the camera shows, or "custom" when the user turned it elsewhere.
func view_name() -> String:
	if rig.elevation >= 89.0:
		return "Plan"
	for v in CameraRig.VIEWS.keys():
		var want: Array = CameraRig.VIEWS[v]
		if v == "Plan":
			continue
		var daz := fposmod(rig.azimuth - float(want[0]) + 180.0, 360.0) - 180.0
		if absf(daz) < 1.0 and absf(rig.elevation - float(want[1])) < 1.0:
			return v
	return "custom"


## "camera" {view, zoom, focus, fit}: moves the camera of the open window the way the user would,
## to a fixed view, then frames the whole plant (fit) or one item (focus, an object id), then zooms
## (above 1 shows more, below 1 comes closer).
func _camera_from_link(m: Dictionary) -> void:
	var view := str(m.get("view", ""))
	if view != "":
		rig.set_view(view, false)
	var focus := str(m.get("focus", ""))
	if focus != "" and entries.has(focus):
		_focus(focus)
	elif bool(m.get("fit", view != "")):
		rig.fit_points(_corners(), _aspect())
	var zoom := float(m.get("zoom", 1.0))
	if zoom > 0.0 and absf(zoom - 1.0) > 1e-6:
		rig.view_size = clampf(rig.view_size * zoom, 0.5, 100000.0)
		rig.apply()


## "env" {hour, weather, quality, labels}: the hour of the day, the weather ("Clear", "Cloudy",
## "Rain", "Storm", "Snow", "Fog"), the quality ("Low", "Medium", "High") and the tags of every item.
func _env_from_link(m: Dictionary) -> void:
	var s = surroundings
	if m.has("hour"):
		s.set_hour(float(m["hour"]))
	if m.has("weather"):
		var w: int = PlantEnvironment.WEATHER_NAMES.find(str(m["weather"]).capitalize())
		if w >= 0:
			s.set_weather(w)
	if m.has("quality"):
		var q: int = PlantEnvironment.QUALITY_NAMES.find(str(m["quality"]).capitalize())
		if q >= 0:
			s.set_quality(q)
	if m.has("labels"):
		s.set_all_labels(bool(m["labels"]))


## A picture of a view that leaves the user's window as it was: the camera, the window's size and
## state, and the panels (the pictures the link asks for while someone works in the window).
func capture_keeping_view(view: String, width: int, height: int) -> PackedByteArray:
	var win := get_window()
	var keep := {
		"azimuth": rig.azimuth, "elevation": rig.elevation, "target": rig.target,
		"view_size": rig.view_size, "distance": rig.distance,
		"mode": win.mode, "size": win.size, "hud": hud.visible,
	}
	# a picture of a fixed view shows the plant, without the panels
	hud.visible = false
	var png: PackedByteArray = await _capture(view, width, height)
	if win.mode != keep["mode"]:
		win.mode = keep["mode"]
	if keep["mode"] == Window.MODE_WINDOWED and win.size != keep["size"]:
		win.size = keep["size"]
	hud.visible = keep["hud"]
	rig.animate_to(keep["azimuth"], keep["elevation"], false)
	rig.target = keep["target"]
	rig.view_size = keep["view_size"]
	rig.distance = keep["distance"]
	rig.apply()
	return png


## Without DWSIM: draws a saved scene and, when asked, saves pictures of it and quits.
func _measure(seconds: float) -> void:
	OS.low_processor_usage_mode = false
	DisplayServer.window_set_vsync_mode(DisplayServer.VSYNC_DISABLED)
	# "--measure-zoom=0.1" looks at a tenth of the plant, from its middle: the heavy case of a point cloud
	for arg in OS.get_cmdline_user_args():
		if arg.begins_with("--measure-zoom="):
			rig.target = _bounds().get_center()
			rig.view_size *= maxf(0.01, float(arg.get_slice("=", 1)))
			rig.apply()
	for i in 30:
		await get_tree().process_frame
	# a point cloud is measured once the nodes of the view are all here
	var cloud_wait := Time.get_ticks_msec() + 60000
	while point_cloud != null and point_cloud.has_clouds() and not point_cloud.settled() and Time.get_ticks_msec() < cloud_wait:
		await get_tree().process_frame
	var frames := Engine.get_frames_drawn()
	var start := Time.get_ticks_msec()
	var worst := 0.0
	var last := start
	while Time.get_ticks_msec() - start < seconds * 1000.0:
		await get_tree().process_frame
		var now := Time.get_ticks_msec()
		worst = maxf(worst, now - last)
		last = now
	var elapsed := (Time.get_ticks_msec() - start) / 1000.0
	var fps := (Engine.get_frames_drawn() - frames) / maxf(elapsed, 0.001)
	print("measure: %.1f fps, slowest frame %.1f ms, %d draw calls, %d primitives, video memory %.0f MB" % [
		fps, worst, Performance.get_monitor(Performance.RENDER_TOTAL_DRAW_CALLS_IN_FRAME),
		Performance.get_monitor(Performance.RENDER_TOTAL_PRIMITIVES_IN_FRAME),
		Performance.get_monitor(Performance.RENDER_VIDEO_MEM_USED) / 1048576.0])
	if point_cloud != null and point_cloud.has_clouds():
		print("measure: point cloud %d points in %d nodes drawn" % [point_cloud.drawn_points, point_cloud.drawn_nodes])


func _run_offline() -> void:
	var scene_file := ""
	var capture_dir := ""
	var views := PackedStringArray()
	var size := Vector2i(1400, 900)
	for arg in OS.get_cmdline_user_args():
		if arg.begins_with("--dwsim-scene="):
			scene_file = arg.get_slice("=", 1)
		elif arg.begins_with("--capture-dir="):
			capture_dir = arg.get_slice("=", 1)
		elif arg.begins_with("--views="):
			views = arg.get_slice("=", 1).split(",", false)
		elif arg.begins_with("--size="):
			var wh := arg.get_slice("=", 1).split("x")
			if wh.size() == 2:
				size = Vector2i(int(wh[0]), int(wh[1]))
	if scene_file == "":
		return
	var text := FileAccess.get_file_as_string(scene_file)
	var parsed = JSON.parse_string(text)
	if not (parsed is Dictionary):
		push_error("not a scene: " + scene_file)
		get_tree().quit(2)
		return
	var scene: Dictionary = parsed.get("scene", parsed) if parsed.get("type", "") == "scene.full" else parsed
	_load_scene(scene)
	# the objects DWSIM marks (a HAZOP node), saved with the scene for the pictures
	var mark = scene.get("highlight")
	if mark is Dictionary:
		_set_highlight(mark.get("ids", []), str(mark.get("color", "#e8590c")))
	var pins = scene.get("markers")
	if pins is Array:
		_set_markers(pins)
	# the effect of a release a process safety study shows, saved with the scene for the pictures
	var effect = scene.get("hazard")
	if effect is Dictionary:
		hazard.show_effect(effect)
	if plant_model.loading:
		await plant_model.loaded
	for arg in OS.get_cmdline_user_args():
		if arg == "--hide-equipment":
			set_equipment_visible(false)
			rig.fit_points(_corners(), _aspect())
		elif arg == "--hide-keys":
			# the help of the keys (F1) closed, for a picture of the whole plant
			dock.close()
		elif arg.begins_with("--zoom="):
			# the view this many times wider (a check of the plant seen from far)
			rig.view_size *= float(arg.get_slice("=", 1))
			rig.apply()
	# more messages, as DWSIM would send them (values, a selection), from "--dwsim-messages=file"
	for arg in OS.get_cmdline_user_args():
		if arg.begins_with("--dwsim-messages="):
			var more = JSON.parse_string(FileAccess.get_file_as_string(arg.get_slice("=", 1)))
			if more is Array:
				for msg in more:
					if msg is Dictionary:
						_on_message(msg)
	if model_review.loading:
		await model_review.loaded
	if model_review.active:
		for arg in OS.get_cmdline_user_args():
			if arg == "--review-frame" and not model_review.selected_groups.is_empty():
				model_review.frame(model_review.selected_groups[0])
	for arg in OS.get_cmdline_user_args():
		if arg == "--rounds":
			crew.panel.visible = true
	# "--measure=<s>": draws without vsync for that long, prints the frame rate, the draw calls,
	# the triangles and the video memory, and quits (a check of how heavy a scene is); with a
	# point cloud it also prints the points drawn
	for arg in OS.get_cmdline_user_args():
		if arg.begins_with("--measure="):
			await _measure(float(arg.get_slice("=", 1)))
			get_tree().quit()
			return
	if capture_dir == "":
		return
	# "--capture-after=<s>": let the plant live a while first (the rounds, the flow)
	for arg in OS.get_cmdline_user_args():
		if arg.begins_with("--capture-after="):
			OS.low_processor_usage_mode = false
			await get_tree().create_timer(float(arg.get_slice("=", 1))).timeout
	if views.is_empty():
		views = PackedStringArray(["IsoSE"])
	DirAccess.make_dir_recursive_absolute(capture_dir)
	for v in views:
		var png: PackedByteArray = await _capture(v, size.x, size.y)
		var f := FileAccess.open(capture_dir.path_join(v + ".png"), FileAccess.WRITE)
		if f != null:
			f.store_buffer(png)
			f.close()
	get_tree().quit()
