extends Node

var _bridge: Node
var _status_label: Label
var _talkback_label: Label
var _network_label: Label
var _talkback_tween: Tween
var _parry_tween: Tween

func _ready() -> void:
	var player: Node = get_tree().get_first_node_in_group("Player")
	if player != null:
		_bridge = player.get_node_or_null("FrontContractBridge")

	if _bridge == null:
		push_warning("HUDContractReactions: FrontContractBridge no disponible.")
		return

	_build_labels()
	_bridge.talkback_requested.connect(_on_talkback)
	_bridge.horde_plan_changed.connect(_on_horde_plan)
	_bridge.world_event_changed.connect(_on_world_event)
	_bridge.network_state_changed.connect(_on_network_state)
	_bridge.parry_feedback.connect(_on_parry)
	_bridge.lock_on_feedback.connect(_on_lock_on)
	_bridge.object_feedback.connect(_on_object_action)

func _exit_tree() -> void:
	if _bridge == null:
		return
	if _bridge.talkback_requested.is_connected(_on_talkback):
		_bridge.talkback_requested.disconnect(_on_talkback)
	if _bridge.horde_plan_changed.is_connected(_on_horde_plan):
		_bridge.horde_plan_changed.disconnect(_on_horde_plan)
	if _bridge.world_event_changed.is_connected(_on_world_event):
		_bridge.world_event_changed.disconnect(_on_world_event)
	if _bridge.network_state_changed.is_connected(_on_network_state):
		_bridge.network_state_changed.disconnect(_on_network_state)
	if _bridge.parry_feedback.is_connected(_on_parry):
		_bridge.parry_feedback.disconnect(_on_parry)
	if _bridge.lock_on_feedback.is_connected(_on_lock_on):
		_bridge.lock_on_feedback.disconnect(_on_lock_on)
	if _bridge.object_feedback.is_connected(_on_object_action):
		_bridge.object_feedback.disconnect(_on_object_action)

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

func _on_talkback(category: String, message: String, gambit_id: String) -> void:
	if _talkback_label == null:
		return
	_talkback_label.text = "AEGIS // " + message
	_talkback_label.modulate = Color.WHITE
	if _talkback_tween != null:
		_talkback_tween.kill()
	_talkback_tween = create_tween()
	_talkback_tween.tween_property(_talkback_label, "modulate:a", 0.15, 2.8)

func _on_horde_plan(wave: int, enemies: int, arena_id: String, world_boss: bool, senda_index: int) -> void:
	if _status_label == null:
		return
	var boss_text: String = " // WORLD BOSS" if world_boss else ""
	_status_label.text = "HORDA %02d // SENDA %02d // %d ACTIVOS // %s%s" % [
		wave, senda_index, enemies, arena_id.to_upper(), boss_text
	]

func _on_world_event(active: bool, boss_id: String, next_unix_seconds: int) -> void:
	if _status_label == null:
		return
	if active:
		_status_label.text = "WORLD EVENT // " + boss_id

func _on_network_state(connected: bool) -> void:
	if _network_label != null:
		_network_label.text = "P2P ON" if connected else "SOLO"

func _on_parry(succeeded: bool) -> void:
	if _talkback_label == null or not succeeded:
		return
	_talkback_label.text = "PARRY // CONTRAATAQUE"
	if _parry_tween != null:
		_parry_tween.kill()
	_parry_tween = create_tween()
	_parry_tween.tween_property(_talkback_label, "scale", Vector2(1.08, 1.08), 0.08)
	_parry_tween.tween_property(_talkback_label, "scale", Vector2.ONE, 0.16)

func _on_lock_on(active: bool) -> void:
	if _status_label == null:
		return
	_status_label.modulate = Color(1.0, 0.55, 0.55) if active else Color.WHITE

func _on_object_action(action: String) -> void:
	if _talkback_label == null:
		return
	var text: String = {
		"pickup": "OBJETO // LEVANTADO",
		"drop": "OBJETO // SOLTADO",
		"throw": "OBJETO // LANZADO"
	}.get(action, "")
	if text != "":
		_talkback_label.text = text
