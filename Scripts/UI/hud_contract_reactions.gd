extends Node

var _bridge: Node
var _status_label: Label
var _talkback_label: Label
var _network_label: Label
var _combat_state_label: Label
var _talkback_tween: Tween
var _combat_state_tween: Tween
var _form_state: int = 0
var _harpoon_mode: int = 0
var _aegis_deployed: bool = false
var _aegis_fused: bool = false
var _aegis_camera_mode: String = "off"
var _lock_on_active: bool = false
var _wall_traversal_mode: int = 0

func _ready() -> void:
	get_tree().node_added.connect(_on_node_added)
	_build_labels()
	var player: Node = get_tree().get_first_node_in_group("Player")
	if player != null:
		_bind_bridge(player.get_node_or_null("FrontContractBridge"))

func _bind_bridge(bridge: Node) -> void:
	if bridge == null or _bridge == bridge:
		return
	_bridge = bridge
	_bridge.talkback_requested.connect(_on_talkback)
	_bridge.horde_plan_changed.connect(_on_horde_plan)
	_bridge.horde_wave_started.connect(_on_horde_wave_started)
	_bridge.horde_wave_progress.connect(_on_horde_wave_progress)
	_bridge.horde_wave_completed.connect(_on_horde_wave_completed)
	_bridge.horde_boss_spawned.connect(_on_horde_boss_spawned)
	_bridge.world_event_changed.connect(_on_world_event)
	_bridge.pvp_boss_health_changed.connect(_on_pvp_boss_health_changed)
	_bridge.pvp_boss_defeated.connect(_on_pvp_boss_defeated)
	_bridge.network_state_changed.connect(_on_network_state)
	_bridge.parry_started_feedback.connect(_on_parry_started)
	_bridge.parry_feedback.connect(_on_parry)
	_bridge.lock_on_feedback.connect(_on_lock_on)
	_bridge.object_feedback.connect(_on_object_action)
	_bridge.symbiosis_feedback.connect(_on_symbiosis)
	_bridge.harpoon_mode_feedback.connect(_on_harpoon_mode)
	_bridge.aegis_presence_changed.connect(_on_aegis_presence)
	_bridge.aegis_fusion_feedback.connect(_on_aegis_fusion)
	_bridge.aegis_camera_feedback.connect(_on_aegis_camera_mode)
	_bridge.wall_traversal_feedback.connect(_on_wall_traversal)
	_aegis_deployed = bool(_bridge.call("is_aegis_deployed"))
	_refresh_combat_state()

func _on_node_added(node: Node) -> void:
	if node.name == "FrontContractBridge":
		_bind_bridge(node)

func _exit_tree() -> void:
	if get_tree().node_added.is_connected(_on_node_added):
		get_tree().node_added.disconnect(_on_node_added)
	if _bridge == null:
		return
	if _bridge.talkback_requested.is_connected(_on_talkback):
		_bridge.talkback_requested.disconnect(_on_talkback)
	if _bridge.horde_plan_changed.is_connected(_on_horde_plan):
		_bridge.horde_plan_changed.disconnect(_on_horde_plan)
	if _bridge.horde_wave_started.is_connected(_on_horde_wave_started):
		_bridge.horde_wave_started.disconnect(_on_horde_wave_started)
	if _bridge.horde_wave_progress.is_connected(_on_horde_wave_progress):
		_bridge.horde_wave_progress.disconnect(_on_horde_wave_progress)
	if _bridge.horde_wave_completed.is_connected(_on_horde_wave_completed):
		_bridge.horde_wave_completed.disconnect(_on_horde_wave_completed)
	if _bridge.horde_boss_spawned.is_connected(_on_horde_boss_spawned):
		_bridge.horde_boss_spawned.disconnect(_on_horde_boss_spawned)
	if _bridge.world_event_changed.is_connected(_on_world_event):
		_bridge.world_event_changed.disconnect(_on_world_event)
	if _bridge.pvp_boss_health_changed.is_connected(_on_pvp_boss_health_changed):
		_bridge.pvp_boss_health_changed.disconnect(_on_pvp_boss_health_changed)
	if _bridge.pvp_boss_defeated.is_connected(_on_pvp_boss_defeated):
		_bridge.pvp_boss_defeated.disconnect(_on_pvp_boss_defeated)
	if _bridge.network_state_changed.is_connected(_on_network_state):
		_bridge.network_state_changed.disconnect(_on_network_state)
	if _bridge.parry_started_feedback.is_connected(_on_parry_started):
		_bridge.parry_started_feedback.disconnect(_on_parry_started)
	if _bridge.parry_feedback.is_connected(_on_parry):
		_bridge.parry_feedback.disconnect(_on_parry)
	if _bridge.lock_on_feedback.is_connected(_on_lock_on):
		_bridge.lock_on_feedback.disconnect(_on_lock_on)
	if _bridge.object_feedback.is_connected(_on_object_action):
		_bridge.object_feedback.disconnect(_on_object_action)
	if _bridge.symbiosis_feedback.is_connected(_on_symbiosis):
		_bridge.symbiosis_feedback.disconnect(_on_symbiosis)
	if _bridge.harpoon_mode_feedback.is_connected(_on_harpoon_mode):
		_bridge.harpoon_mode_feedback.disconnect(_on_harpoon_mode)
	if _bridge.aegis_presence_changed.is_connected(_on_aegis_presence):
		_bridge.aegis_presence_changed.disconnect(_on_aegis_presence)
	if _bridge.aegis_fusion_feedback.is_connected(_on_aegis_fusion):
		_bridge.aegis_fusion_feedback.disconnect(_on_aegis_fusion)
	if _bridge.aegis_camera_feedback.is_connected(_on_aegis_camera_mode):
		_bridge.aegis_camera_feedback.disconnect(_on_aegis_camera_mode)
	if _bridge.wall_traversal_feedback.is_connected(_on_wall_traversal):
		_bridge.wall_traversal_feedback.disconnect(_on_wall_traversal)

func _build_labels() -> void:
	var hud: CanvasLayer = get_parent() as CanvasLayer
	var overlay: Control = hud.get_node_or_null("Overlay") as Control
	if overlay == null:
		return

	_status_label = Label.new()
	_status_label.text = "HORDA // SENDA --"
	_status_label.position = Vector2(12.0, 196.0)
	_status_label.add_theme_font_size_override("font_size", 12)
	_status_label.add_theme_color_override("font_color", Color(0.55, 1.0, 0.58))
	_status_label.mouse_filter = Control.MOUSE_FILTER_IGNORE
	overlay.add_child(_status_label)

	_talkback_label = Label.new()
	_talkback_label.text = ""
	_talkback_label.position = Vector2(12.0, 216.0)
	_talkback_label.add_theme_font_size_override("font_size", 11)
	_talkback_label.add_theme_color_override("font_color", Color(1.0, 0.78, 0.31))
	_talkback_label.mouse_filter = Control.MOUSE_FILTER_IGNORE
	overlay.add_child(_talkback_label)

	_network_label = Label.new()
	_network_label.text = "SOLO"
	_network_label.position = Vector2(12.0, 236.0)
	_network_label.add_theme_font_size_override("font_size", 10)
	_network_label.add_theme_color_override("font_color", Color(0.68, 0.82, 0.90))
	_network_label.mouse_filter = Control.MOUSE_FILTER_IGNORE
	overlay.add_child(_network_label)

	_combat_state_label = overlay.get_node_or_null("CombatStateLabel") as Label
	if _combat_state_label == null:
		push_warning("HUDContractReactions: CombatStateLabel no disponible.")

func _show_feedback(message: String, color: Color) -> void:
	if _talkback_label == null:
		return
	if _talkback_tween != null:
		_talkback_tween.kill()
	_talkback_label.text = message
	_talkback_label.modulate = color
	_talkback_label.scale = Vector2.ONE
	_talkback_tween = create_tween()
	_talkback_tween.tween_interval(2.2)
	_talkback_tween.tween_property(_talkback_label, "modulate:a", 0.0, 0.6)

func _on_talkback(_category: String, message: String, _gambit_id: String) -> void:
	_show_feedback("AEGIS // " + message, Color(1.0, 0.78, 0.31))

func _on_horde_plan(wave: int, enemies: int, arena_id: String, world_boss: bool, senda_index: int) -> void:
	if _status_label == null:
		return
	var boss_text: String = " // WORLD BOSS" if world_boss else ""
	_status_label.text = "HORDA %02d // SENDA %02d // %d ACTIVOS // %s%s" % [
		wave, senda_index, enemies, arena_id.to_upper(), boss_text
	]

func _on_horde_wave_started(wave: int, enemy_count: int, difficulty: int) -> void:
	if _status_label != null:
		_status_label.text = "HORDA %02d // %d ENEMIGOS // DIFICULTAD %d" % [
			wave, enemy_count, difficulty
		]

func _on_horde_wave_progress(wave: int, spawned: int, total: int, active: int) -> void:
	if _status_label != null:
		_status_label.text = "HORDA %02d // GENERADOS %d/%d // ACTIVOS %d" % [
			wave, spawned, total, active
		]

func _on_horde_wave_completed(wave: int) -> void:
	if _status_label != null:
		_status_label.text = "HORDA %02d // OLEADA COMPLETADA" % wave

func _on_horde_boss_spawned(wave: int, enemy_id: String) -> void:
	if _status_label != null:
		_status_label.text = "JEFE // OLEADA %02d // %s" % [wave, enemy_id.to_upper()]

func _on_world_event(active: bool, boss_id: String, _next_unix_seconds: int) -> void:
	if _status_label == null:
		return
	if active:
		_status_label.text = "WORLD EVENT // " + boss_id

func _on_pvp_boss_health_changed(current: float, maximum: float) -> void:
	if _status_label == null or maximum <= 0.0:
		return
	var health_percent: int = roundi(clampf(current / maximum, 0.0, 1.0) * 100.0)
	_status_label.text = "DUELO // JEFE %02d%%" % health_percent

func _on_pvp_boss_defeated(winning_team_index: int) -> void:
	if _status_label != null:
		_status_label.text = "DUELO // EQUIPO %02d VENCE" % (winning_team_index + 1)

func _on_network_state(connected: bool) -> void:
	if _network_label != null:
		_network_label.text = "P2P ON" if connected else "SOLO"

func _on_parry(succeeded: bool) -> void:
	if not succeeded:
		return
	_show_feedback("PARRY // CONTRAATAQUE", Color(0.43, 0.96, 0.89))

func _on_parry_started() -> void:
	_show_feedback("PARRY // VENTANA ABIERTA", Color(0.55, 0.82, 1.0))

func _on_lock_on(active: bool) -> void:
	_lock_on_active = active
	if _status_label != null:
		_status_label.modulate = Color(1.0, 0.55, 0.55) if active else Color.WHITE
	_pulse_combat_state(Color(1.0, 0.58, 0.48) if active else Color(0.60, 0.92, 0.96))

func _on_object_action(action: String) -> void:
	var text: String = {
		"pickup": "OBJETO // LEVANTADO",
		"drop": "OBJETO // SOLTADO",
		"throw": "OBJETO // LANZADO"
	}.get(action, "")
	if text != "":
		_show_feedback(text, Color.WHITE)

func _on_symbiosis(form_state: int) -> void:
	_form_state = form_state
	_pulse_combat_state(Color(0.43, 0.96, 0.89))

func _on_harpoon_mode(mode: int) -> void:
	_harpoon_mode = mode
	_pulse_combat_state(Color(0.48, 0.84, 1.0))

func _on_aegis_presence(deployed: bool) -> void:
	_aegis_deployed = deployed
	if not deployed:
		_aegis_fused = false
		_aegis_camera_mode = "off"
	_pulse_combat_state(Color(0.43, 0.96, 0.89))

func _on_aegis_fusion(active: bool) -> void:
	_aegis_fused = active
	if active:
		_aegis_deployed = true
	_pulse_combat_state(Color(0.43, 0.96, 0.89))

func _on_aegis_camera_mode(mode: String) -> void:
	_aegis_camera_mode = mode
	_pulse_combat_state(Color(0.60, 0.92, 0.96))

func _on_wall_traversal(mode: int) -> void:
	_wall_traversal_mode = mode
	_pulse_combat_state(Color(0.55, 0.95, 0.75))

func _refresh_combat_state() -> void:
	if _combat_state_label == null:
		return
	var text: String
	if _aegis_fused:
		text = "AEGIS // PILOTADO // " + _form_name(_form_state).trim_prefix("AEGIS // ")
	elif _aegis_deployed:
		text = "AEGIS // DESPLEGADO"
	else:
		text = _form_name(_form_state)

	if _aegis_fused:
		text += " // CAM " + ("HOMBRO" if _aegis_camera_mode == "shoulder" else "NUCLEO")
	if _harpoon_mode >= 0:
		text += " // ARPON " + _harpoon_mode_name(_harpoon_mode)
	if _lock_on_active:
		text += " // LOCK-ON"
	if _wall_traversal_mode == 1:
		text += " // PARED // CARRERA"
	elif _wall_traversal_mode == 2:
		text += " // PARED // ANDAR"
	_combat_state_label.text = text

func _pulse_combat_state(color: Color) -> void:
	_refresh_combat_state()
	if _combat_state_label == null:
		return
	_combat_state_label.modulate = color
	if _combat_state_tween != null:
		_combat_state_tween.kill()
	_combat_state_label.scale = Vector2.ONE
	_combat_state_tween = create_tween()
	_combat_state_tween.set_trans(Tween.TRANS_SINE).set_ease(Tween.EASE_OUT)
	_combat_state_tween.tween_property(_combat_state_label, "scale", Vector2(1.04, 1.04), 0.07)
	_combat_state_tween.chain().tween_property(_combat_state_label, "scale", Vector2.ONE, 0.12)
	_combat_state_tween.parallel().tween_property(_combat_state_label, "modulate", Color.WHITE, 0.19)

func _form_name(form_state: int) -> String:
	match form_state:
		1:
			return "AEGIS // LIVIANO"
		2:
			return "AEGIS // MEDIO"
		3:
			return "AEGIS // PESADO"
		_:
			return "PILOTO // HUMANO"

func _harpoon_mode_name(mode: int) -> String:
	match mode:
		0:
			return "CLIMB"
		1:
			return "ATTRACT"
		2:
			return "ESCAPE"
		_:
			return "--"
