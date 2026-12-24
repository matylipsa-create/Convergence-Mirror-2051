extends Node

const BooleanAtlasMasks = preload("res://Scripts/Contracts/boolean_atlas_masks.gd")

var _bridge: Node
var _orchestrator: Node
var _hud_layer: Node
var _status_label: Label
var _talkback_label: Label
var _network_label: Label
var _combat_state_label: Label
var _state_word_label: Label
var _combo_window_label: Label
var _last_hit_trophy_label: Label
var _killfeed_label: Label
var _talkback_tween: Tween
var _combat_state_tween: Tween
var _killfeed_lines: Array[String] = ["", "", "", ""]
var _killfeed_head: int = 0
var _killfeed_count: int = 0
var _form_state: int = 0
var _harpoon_mode: int = 0
var _aegis_deployed: bool = false
var _aegis_fused: bool = false
var _aegis_camera_mode: String = "off"
var _lock_on_active: bool = false
var _wall_traversal_mode: int = 0
var _mantis_enabled: bool = false

func _ready() -> void:
	_connect_once(get_tree(), &"node_added", _on_node_added)
	_hud_layer = get_parent()
	if _hud_layer != null:
		_connect_once(_hud_layer, &"MantisRequested", _on_mantis_requested)
	_build_labels()
	_orchestrator = get_node_or_null("/root/Orchestrator")
	if _orchestrator != null:
		_connect_once(_orchestrator, &"PresentationStateWordChanged", _on_state_word_changed)
		_connect_once(_orchestrator, &"CombatDeathPublished", _on_combat_death_published)
		_connect_once(_orchestrator, &"GameEventRaised", _on_orchestrator_game_event)
	var player: Node = get_tree().get_first_node_in_group("Player")
	if player != null:
		_bind_bridge(player.get_node_or_null("FrontContractBridge"))

func _bind_bridge(bridge: Node) -> void:
	if not is_instance_valid(bridge) or _bridge == bridge:
		return
	_unbind_bridge()
	_bridge = bridge
	_connect_once(_bridge, &"talkback_requested", _on_talkback)
	_connect_once(_bridge, &"horde_plan_changed", _on_horde_plan)
	_connect_once(_bridge, &"horde_wave_started", _on_horde_wave_started)
	_connect_once(_bridge, &"horde_wave_progress", _on_horde_wave_progress)
	_connect_once(_bridge, &"horde_wave_completed", _on_horde_wave_completed)
	_connect_once(_bridge, &"horde_boss_spawned", _on_horde_boss_spawned)
	_connect_once(_bridge, &"world_event_changed", _on_world_event)
	_connect_once(_bridge, &"pvp_boss_health_changed", _on_pvp_boss_health_changed)
	_connect_once(_bridge, &"pvp_boss_defeated", _on_pvp_boss_defeated)
	_connect_once(_bridge, &"network_state_changed", _on_network_state)
	_connect_once(_bridge, &"parry_started_feedback", _on_parry_started)
	_connect_once(_bridge, &"parry_feedback", _on_parry)
	_connect_once(_bridge, &"combat_feedback", _on_combat_feedback)
	_connect_once(_bridge, &"lock_on_feedback", _on_lock_on)
	_connect_once(_bridge, &"object_feedback", _on_object_action)
	_connect_once(_bridge, &"symbiosis_feedback", _on_symbiosis)
	_connect_once(_bridge, &"harpoon_mode_feedback", _on_harpoon_mode)
	_connect_once(_bridge, &"aegis_presence_changed", _on_aegis_presence)
	_connect_once(_bridge, &"aegis_fusion_feedback", _on_aegis_fusion)
	_connect_once(_bridge, &"aegis_camera_feedback", _on_aegis_camera_mode)
	_connect_once(_bridge, &"wall_traversal_feedback", _on_wall_traversal)
	_connect_once(_bridge, &"tree_exiting", _on_bridge_tree_exiting)
	_aegis_deployed = bool(_bridge.call("is_aegis_deployed"))
	_refresh_combat_state()

func _on_node_added(node: Node) -> void:
	if node.name == "FrontContractBridge":
		var player: Node = node.get_parent()
		if player != null and player.is_in_group("Player"):
			_bind_bridge(node)
	elif node.name == "MantisVisionPostProcess" and _mantis_enabled:
		if node.has_method("set_enabled"):
			node.call_deferred("set_enabled", true)

func _exit_tree() -> void:
	_disconnect_if_connected(get_tree(), &"node_added", _on_node_added)
	if _hud_layer != null:
		_disconnect_if_connected(_hud_layer, &"MantisRequested", _on_mantis_requested)
	_unbind_orchestrator()
	_unbind_bridge()

func _unbind_orchestrator() -> void:
	if not is_instance_valid(_orchestrator):
		_orchestrator = null
		return
	_disconnect_if_connected(_orchestrator, &"PresentationStateWordChanged", _on_state_word_changed)
	_disconnect_if_connected(_orchestrator, &"CombatDeathPublished", _on_combat_death_published)
	_disconnect_if_connected(_orchestrator, &"GameEventRaised", _on_orchestrator_game_event)
	_orchestrator = null

func _unbind_bridge() -> void:
	if not is_instance_valid(_bridge):
		_bridge = null
		return
	_disconnect_if_connected(_bridge, &"talkback_requested", _on_talkback)
	_disconnect_if_connected(_bridge, &"horde_plan_changed", _on_horde_plan)
	_disconnect_if_connected(_bridge, &"horde_wave_started", _on_horde_wave_started)
	_disconnect_if_connected(_bridge, &"horde_wave_progress", _on_horde_wave_progress)
	_disconnect_if_connected(_bridge, &"horde_wave_completed", _on_horde_wave_completed)
	_disconnect_if_connected(_bridge, &"horde_boss_spawned", _on_horde_boss_spawned)
	_disconnect_if_connected(_bridge, &"world_event_changed", _on_world_event)
	_disconnect_if_connected(_bridge, &"pvp_boss_health_changed", _on_pvp_boss_health_changed)
	_disconnect_if_connected(_bridge, &"pvp_boss_defeated", _on_pvp_boss_defeated)
	_disconnect_if_connected(_bridge, &"network_state_changed", _on_network_state)
	_disconnect_if_connected(_bridge, &"parry_started_feedback", _on_parry_started)
	_disconnect_if_connected(_bridge, &"parry_feedback", _on_parry)
	_disconnect_if_connected(_bridge, &"combat_feedback", _on_combat_feedback)
	_disconnect_if_connected(_bridge, &"lock_on_feedback", _on_lock_on)
	_disconnect_if_connected(_bridge, &"object_feedback", _on_object_action)
	_disconnect_if_connected(_bridge, &"symbiosis_feedback", _on_symbiosis)
	_disconnect_if_connected(_bridge, &"harpoon_mode_feedback", _on_harpoon_mode)
	_disconnect_if_connected(_bridge, &"aegis_presence_changed", _on_aegis_presence)
	_disconnect_if_connected(_bridge, &"aegis_fusion_feedback", _on_aegis_fusion)
	_disconnect_if_connected(_bridge, &"aegis_camera_feedback", _on_aegis_camera_mode)
	_disconnect_if_connected(_bridge, &"wall_traversal_feedback", _on_wall_traversal)
	_disconnect_if_connected(_bridge, &"tree_exiting", _on_bridge_tree_exiting)
	_bridge = null

func _on_bridge_tree_exiting() -> void:
	_unbind_bridge()

func _on_mantis_requested(enabled: bool) -> void:
	_mantis_enabled = enabled
	get_tree().call_group("MantisVisionPostProcess", "set_enabled", enabled)

func _connect_once(source: Object, signal_name: StringName, callable: Callable) -> void:
	if not is_instance_valid(source):
		return
	if not source.has_signal(signal_name):
		push_error("HUDContractReactions: signal '%s' is missing." % signal_name)
		return
	if not source.is_connected(signal_name, callable):
		var connect_error: Error = source.connect(signal_name, callable)
		if connect_error != OK:
			push_error("HUDContractReactions: failed to connect '%s': %s." % [
				signal_name, error_string(connect_error)
			])

func _disconnect_if_connected(source: Object, signal_name: StringName, callable: Callable) -> void:
	if (
		is_instance_valid(source)
		and source.has_signal(signal_name)
		and source.is_connected(signal_name, callable)
	):
		source.disconnect(signal_name, callable)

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

	_state_word_label = Label.new()
	_state_word_label.text = "STATE // CHAR 0000 / SYS 00 / META 00"
	_state_word_label.position = Vector2(12.0, 256.0)
	_state_word_label.add_theme_font_size_override("font_size", 10)
	_state_word_label.add_theme_color_override("font_color", Color(0.55, 0.82, 1.0))
	_state_word_label.mouse_filter = Control.MOUSE_FILTER_IGNORE
	overlay.add_child(_state_word_label)

	_combo_window_label = Label.new()
	_combo_window_label.text = ""
	_combo_window_label.position = Vector2(12.0, 336.0)
	_combo_window_label.add_theme_font_size_override("font_size", 10)
	_combo_window_label.add_theme_color_override("font_color", Color(0.35, 0.95, 0.82))
	_combo_window_label.mouse_filter = Control.MOUSE_FILTER_IGNORE
	overlay.add_child(_combo_window_label)

	_last_hit_trophy_label = Label.new()
	_last_hit_trophy_label.text = ""
	_last_hit_trophy_label.position = Vector2(12.0, 352.0)
	_last_hit_trophy_label.add_theme_font_size_override("font_size", 10)
	_last_hit_trophy_label.add_theme_color_override("font_color", Color(1.0, 0.78, 0.31))
	_last_hit_trophy_label.mouse_filter = Control.MOUSE_FILTER_IGNORE
	overlay.add_child(_last_hit_trophy_label)

	_killfeed_label = Label.new()
	_killfeed_label.text = ""
	_killfeed_label.position = Vector2(12.0, 272.0)
	_killfeed_label.add_theme_font_size_override("font_size", 11)
	_killfeed_label.add_theme_color_override("font_color", Color(1.0, 0.78, 0.31))
	_killfeed_label.mouse_filter = Control.MOUSE_FILTER_IGNORE
	overlay.add_child(_killfeed_label)

func _on_state_word_changed(state_word: int) -> void:
	var word: int = state_word & 0xFFFFFFFF
	var character_id: int = BooleanAtlasMasks.get_character_id(word)
	var system_id: int = BooleanAtlasMasks.get_system_id(word)
	var player_meta: int = BooleanAtlasMasks.get_player_meta_flags(word)
	if _state_word_label != null:
		_state_word_label.text = "STATE // CHAR %04X / SYS %02X / META %02X" % [
			character_id, system_id, player_meta
		]
	if _combo_window_label != null:
		var combo_window_extended: bool = BooleanAtlasMasks.is_set(
			word, BooleanAtlasMasks.COMBO_WINDOW_EXT
		)
		_combo_window_label.text = "COMBO WINDOW EXTENDED" if combo_window_extended else ""
		_combo_window_label.visible = combo_window_extended
	if _last_hit_trophy_label != null:
		var last_hit_trophy: bool = BooleanAtlasMasks.is_set(
			word, BooleanAtlasMasks.LAST_HIT_TROPHY
		)
		_last_hit_trophy_label.text = "LAST HIT TROPHY" if last_hit_trophy else ""
		_last_hit_trophy_label.visible = last_hit_trophy

func _on_combat_death_published(
	actor_id: int,
	killer_id: int,
	is_last_hit: bool,
	wave_idx: int
) -> void:
	var hit_text: String = " // LAST HIT" if is_last_hit else ""
	_push_killfeed_line("KILL %04X // BY %04X // WAVE %02d%s" % [
		actor_id, killer_id, wave_idx, hit_text
	])

func _on_orchestrator_game_event(event_name: StringName, payload: Variant) -> void:
	if event_name != &"boss_kill_award" or typeof(payload) != TYPE_DICTIONARY:
		return
	var award: Dictionary = payload
	var wave_idx: int = int(award.get("waveIdx", 0))
	_push_killfeed_line("BOSS KILL AWARD // WAVE %02d" % wave_idx)

func _push_killfeed_line(line: String) -> void:
	_killfeed_lines[_killfeed_head] = line
	_killfeed_head = (_killfeed_head + 1) % _killfeed_lines.size()
	_killfeed_count = mini(_killfeed_count + 1, _killfeed_lines.size())
	_render_killfeed()

func _render_killfeed() -> void:
	if _killfeed_label == null:
		return
	var text: String = ""
	for offset: int in range(_killfeed_count):
		var line_index: int = (_killfeed_head - 1 - offset + _killfeed_lines.size()) % _killfeed_lines.size()
		if not text.is_empty():
			text += "\n"
		text += _killfeed_lines[line_index]
	_killfeed_label.text = text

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

func _on_combat_feedback(action: String, _origin: Vector3) -> void:
	if action == "damage":
		_show_feedback("COMBAT // DAMAGE TAKEN", Color(1.0, 0.55, 0.48))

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
