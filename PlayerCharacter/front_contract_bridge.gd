extends Node
class_name FrontContractBridge

signal talkback_requested(category: String, message: String, gambit_id: String)
signal horde_plan_changed(wave: int, enemies: int, arena_id: String, world_boss: bool, senda_index: int)
signal horde_wave_started(wave: int, enemy_count: int, difficulty: int)
signal horde_wave_progress(wave: int, spawned: int, total: int, active: int)
signal horde_wave_completed(wave: int)
signal horde_boss_spawned(wave: int, enemy_id: String)
signal world_event_changed(active: bool, boss_id: String, next_unix_seconds: int)
signal pvp_boss_health_changed(current: float, maximum: float)
signal pvp_boss_defeated(winning_team_index: int)
signal network_state_changed(connected: bool)
signal parry_started_feedback
signal parry_feedback(succeeded: bool)
signal combat_feedback(action: String, origin: Vector3)
signal lock_on_feedback(active: bool)
signal object_feedback(action: String)
signal symbiosis_feedback(form_state: int)
signal harpoon_mode_feedback(mode: int)
signal aegis_presence_changed(deployed: bool)
signal aegis_fusion_feedback(active: bool)
signal aegis_camera_feedback(mode: String)
signal wall_traversal_feedback(mode: int)

const AEGIS_CHASSIS_VISIBILITY_LAYER: int = 2
const AEGIS_CENTRAL_FOV_KICK: float = -3.0
const AEGIS_FOCUS_FOV_DELTA: float = -2.5

var _event_bus: Node
var _orchestrator: Node
var _network: Node
var _player: Node
var _symbiosis: Node
var _scene_tree: SceneTree
var _has_received_form_state: bool = false
var _has_received_harpoon_mode: bool = false
var _lock_on_active: bool = false

var _aegis_controllers: Array[Node] = []
var _active_aegis: Node
var _aegis_camera: Camera3D
var _aegis_camera_tween: Tween
var _aegis_base_cull_mask: int = 0
var _aegis_camera_base_position: Vector3 = Vector3.ZERO
var _aegis_camera_shoulder_position: Vector3 = Vector3.ZERO
var _aegis_shoulder_view: bool = false
var _aegis_visuals: Array[MeshInstance3D] = []
var _aegis_original_layers: Array[int] = []

var _camera_effect_tween: Tween
var _feedback_camera: Camera3D
var _feedback_base_fov: float = 75.0
var _feedback_base_roll: float = 0.0

func _ready() -> void:
	_scene_tree = get_tree()
	_connect_once(_scene_tree, &"node_added", _on_node_added)
	var existing_aegis: Array[Node] = _scene_tree.get_nodes_in_group("Aegis")
	for aegis: Node in existing_aegis:
		_bind_aegis(aegis)

	_event_bus = get_node_or_null("/root/EventBus")
	if _event_bus == null:
		push_warning("FrontContractBridge: EventBus no disponible.")
	else:
		_connect_once(_event_bus, &"AegisTalkbackChanged", _on_aegis_talkback)
		_connect_once(_event_bus, &"HordePlanChanged", _on_horde_plan_changed)
		_connect_once(_event_bus, &"HordeWaveStarted", _on_horde_wave_started)
		_connect_once(_event_bus, &"HordeWaveProgress", _on_horde_wave_progress)
		_connect_once(_event_bus, &"HordeWaveCompleted", _on_horde_wave_completed)
		_connect_once(_event_bus, &"HordeBossSpawned", _on_horde_boss_spawned)
		_connect_once(_event_bus, &"WorldEventChanged", _on_world_event_changed)
		_connect_once(_event_bus, &"PvPvEBossHealthChanged", _on_pvp_boss_health_changed)
		_connect_once(_event_bus, &"PvPvEBossDefeated", _on_pvp_boss_defeated)

	_orchestrator = get_node_or_null("/root/Orchestrator")
	if _orchestrator != null and _orchestrator.has_signal("GameEventRaised"):
		_connect_once(_orchestrator, &"GameEventRaised", _on_game_event)

	_network = get_tree().root.find_child("P2PNetworkManager", true, false)
	if _network != null and _network.has_signal("ConnectionStateChanged"):
		_connect_once(_network, &"ConnectionStateChanged", _on_network_state_changed)

	var player: Node = get_tree().get_first_node_in_group("Player")
	if player == null:
		push_warning("FrontContractBridge: Player no disponible.")
	else:
		_bind_player(player)

func _exit_tree() -> void:
	if is_instance_valid(_event_bus):
		if _event_bus.AegisTalkbackChanged.is_connected(_on_aegis_talkback):
			_event_bus.AegisTalkbackChanged.disconnect(_on_aegis_talkback)
		if _event_bus.HordePlanChanged.is_connected(_on_horde_plan_changed):
			_event_bus.HordePlanChanged.disconnect(_on_horde_plan_changed)
		if _event_bus.HordeWaveStarted.is_connected(_on_horde_wave_started):
			_event_bus.HordeWaveStarted.disconnect(_on_horde_wave_started)
		if _event_bus.HordeWaveProgress.is_connected(_on_horde_wave_progress):
			_event_bus.HordeWaveProgress.disconnect(_on_horde_wave_progress)
		if _event_bus.HordeWaveCompleted.is_connected(_on_horde_wave_completed):
			_event_bus.HordeWaveCompleted.disconnect(_on_horde_wave_completed)
		if _event_bus.HordeBossSpawned.is_connected(_on_horde_boss_spawned):
			_event_bus.HordeBossSpawned.disconnect(_on_horde_boss_spawned)
		if _event_bus.WorldEventChanged.is_connected(_on_world_event_changed):
			_event_bus.WorldEventChanged.disconnect(_on_world_event_changed)
		if _event_bus.PvPvEBossHealthChanged.is_connected(_on_pvp_boss_health_changed):
			_event_bus.PvPvEBossHealthChanged.disconnect(_on_pvp_boss_health_changed)
		if _event_bus.PvPvEBossDefeated.is_connected(_on_pvp_boss_defeated):
			_event_bus.PvPvEBossDefeated.disconnect(_on_pvp_boss_defeated)
	if is_instance_valid(_orchestrator) and _orchestrator.has_signal("GameEventRaised") and _orchestrator.GameEventRaised.is_connected(_on_game_event):
		_orchestrator.GameEventRaised.disconnect(_on_game_event)
	if is_instance_valid(_network) and _network.has_signal("ConnectionStateChanged") and _network.ConnectionStateChanged.is_connected(_on_network_state_changed):
		_network.ConnectionStateChanged.disconnect(_on_network_state_changed)
	if is_instance_valid(_scene_tree) and _scene_tree.node_added.is_connected(_on_node_added):
		_scene_tree.node_added.disconnect(_on_node_added)
	if is_instance_valid(_player):
		if _player.has_signal("ParrySucceeded") and _player.ParrySucceeded.is_connected(_on_parry_succeeded):
			_player.ParrySucceeded.disconnect(_on_parry_succeeded)
		if _player.has_signal("ParryStarted") and _player.ParryStarted.is_connected(_on_parry_started):
			_player.ParryStarted.disconnect(_on_parry_started)
		if _player.has_signal("DamageTaken") and _player.DamageTaken.is_connected(_on_damage_taken):
			_player.DamageTaken.disconnect(_on_damage_taken)
		if _player.has_signal("HarpoonModeChanged") and _player.HarpoonModeChanged.is_connected(_on_harpoon_mode_changed):
			_player.HarpoonModeChanged.disconnect(_on_harpoon_mode_changed)
		if _player.has_signal("WallTraversalChanged") and _player.WallTraversalChanged.is_connected(_on_wall_traversal_changed):
			_player.WallTraversalChanged.disconnect(_on_wall_traversal_changed)
	if is_instance_valid(_symbiosis) and _symbiosis.has_signal("FormChanged") and _symbiosis.FormChanged.is_connected(_on_form_changed):
		_symbiosis.FormChanged.disconnect(_on_form_changed)
	for aegis: Node in _aegis_controllers:
		if not is_instance_valid(aegis):
			continue
		var fusion_callback: Callable = Callable(self, "_on_aegis_fusion_changed").bind(aegis)
		var exiting_callback: Callable = Callable(self, "_on_aegis_tree_exiting").bind(aegis)
		if aegis.is_connected("PilotFusionChanged", fusion_callback):
			aegis.disconnect("PilotFusionChanged", fusion_callback)
		if aegis.tree_exiting.is_connected(exiting_callback):
			aegis.tree_exiting.disconnect(exiting_callback)
	_restore_active_aegis()
	_restore_camera_feedback()

func _input(event: InputEvent) -> void:
	if _aegis_camera == null or not is_instance_valid(_aegis_camera):
		return
	if get_viewport().get_camera_3d() != _aegis_camera:
		return
	if event is InputEventKey and event.echo:
		return
	if event.is_action_pressed("camera_cycle"):
		_aegis_shoulder_view = not _aegis_shoulder_view
		_apply_aegis_camera_mode(true)
		get_viewport().set_input_as_handled()

func _bind_aegis(aegis: Node) -> bool:
	if not is_instance_valid(aegis):
		return false
	if _aegis_controllers.has(aegis):
		return true
	if not aegis.has_signal("PilotFusionChanged"):
		push_warning("FrontContractBridge: nodo del grupo Aegis sin PilotFusionChanged.")
		return false

	_aegis_controllers.append(aegis)
	var fusion_callback: Callable = Callable(self, "_on_aegis_fusion_changed").bind(aegis)
	var exiting_callback: Callable = Callable(self, "_on_aegis_tree_exiting").bind(aegis)
	_connect_once(aegis, &"PilotFusionChanged", fusion_callback)
	_connect_once(aegis, &"tree_exiting", exiting_callback)
	return true

func _on_node_added(node: Node) -> void:
	if node.name == "FrontContractBridge":
		var player: Node = node.get_parent()
		if player != null and player.is_in_group("Player"):
			_bind_player(player)
	if node.is_in_group("Aegis") and _bind_aegis(node):
		aegis_presence_changed.emit(true)

func _bind_player(player: Node) -> void:
	if _player == player or _player != null:
		return

	_player = player
	if _player.has_signal("ParrySucceeded"):
		_connect_once(_player, &"ParrySucceeded", _on_parry_succeeded)
	if _player.has_signal("ParryStarted"):
		_connect_once(_player, &"ParryStarted", _on_parry_started)
	if _player.has_signal("DamageTaken"):
		_connect_once(_player, &"DamageTaken", _on_damage_taken)
	if _player.has_signal("HarpoonModeChanged"):
		_connect_once(_player, &"HarpoonModeChanged", _on_harpoon_mode_changed)
	if _player.has_signal("WallTraversalChanged"):
		_connect_once(_player, &"WallTraversalChanged", _on_wall_traversal_changed)

	_symbiosis = _player.get_node_or_null("SymbiosisController")
	if _symbiosis != null and _symbiosis.has_signal("FormChanged"):
		_connect_once(_symbiosis, &"FormChanged", _on_form_changed)

func _on_aegis_tree_exiting(aegis: Node) -> void:
	if aegis == _active_aegis:
		_restore_active_aegis()
		_active_aegis = null
		_aegis_camera = null
		_restore_camera_feedback()
		aegis_camera_feedback.emit("off")
		aegis_fusion_feedback.emit(false)
	_aegis_controllers.erase(aegis)
	aegis_presence_changed.emit(not _aegis_controllers.is_empty())

func _on_aegis_fusion_changed(active: bool, aegis: Node) -> void:
	if active:
		if _active_aegis != null:
			_restore_active_aegis()
		_active_aegis = aegis
		_bind_aegis(aegis)
		_aegis_camera = aegis.get_node_or_null("AegisCamera") as Camera3D
		if _aegis_camera == null:
			push_error("FrontContractBridge: AegisCamera no disponible durante la fusion.")
			aegis_fusion_feedback.emit(true)
			return

		_aegis_base_cull_mask = _aegis_camera.cull_mask
		_aegis_camera_base_position = _aegis_camera.position
		_aegis_camera_shoulder_position = _aegis_camera_base_position + Vector3(0.72, 0.0, 0.0)
		_capture_aegis_visual_layers(aegis)
		_aegis_shoulder_view = false
		_apply_aegis_camera_mode(false)
		aegis_presence_changed.emit(true)
		aegis_fusion_feedback.emit(true)
		_play_camera_feedback(0.012, AEGIS_CENTRAL_FOV_KICK)
		return

	if aegis != _active_aegis:
		return
	_restore_active_aegis()
	_active_aegis = null
	_aegis_camera = null
	_aegis_shoulder_view = false
	aegis_camera_feedback.emit("off")
	aegis_fusion_feedback.emit(false)
	_restore_camera_feedback()

func _capture_aegis_visual_layers(aegis: Node) -> void:
	_aegis_visuals.clear()
	_aegis_original_layers.clear()
	var visual_nodes: Array[Node] = aegis.find_children("*", "MeshInstance3D", true, false)
	for visual_node: Node in visual_nodes:
		var visual: MeshInstance3D = visual_node as MeshInstance3D
		if visual == null:
			continue
		if visual.is_in_group("MantisVisionPostProcess"):
			continue
		_aegis_visuals.append(visual)
		_aegis_original_layers.append(visual.layers)
		visual.layers = AEGIS_CHASSIS_VISIBILITY_LAYER

func _restore_active_aegis() -> void:
	if _aegis_camera_tween != null and is_instance_valid(_aegis_camera_tween):
		_aegis_camera_tween.kill()
	for index: int in range(_aegis_visuals.size()):
		var visual: MeshInstance3D = _aegis_visuals[index]
		if is_instance_valid(visual):
			visual.layers = _aegis_original_layers[index]
	_aegis_visuals.clear()
	_aegis_original_layers.clear()
	if _aegis_camera != null and is_instance_valid(_aegis_camera):
		_aegis_camera.cull_mask = _aegis_base_cull_mask
		_aegis_camera.position = _aegis_camera_base_position

func _apply_aegis_camera_mode(animate: bool) -> void:
	if _aegis_camera == null or not is_instance_valid(_aegis_camera):
		return
	var target_position: Vector3 = _aegis_camera_shoulder_position if _aegis_shoulder_view else _aegis_camera_base_position
	_aegis_camera.cull_mask = _aegis_base_cull_mask if _aegis_shoulder_view else _aegis_base_cull_mask & ~AEGIS_CHASSIS_VISIBILITY_LAYER
	if _aegis_camera_tween != null and is_instance_valid(_aegis_camera_tween):
		_aegis_camera_tween.kill()
	if animate:
		_aegis_camera_tween = create_tween()
		_aegis_camera_tween.set_trans(Tween.TRANS_CUBIC).set_ease(Tween.EASE_OUT)
		_aegis_camera_tween.tween_property(_aegis_camera, "position", target_position, 0.22)
	else:
		_aegis_camera.position = target_position
	var mode: String = "shoulder" if _aegis_shoulder_view else "central"
	aegis_camera_feedback.emit(mode)
	if animate:
		_play_camera_feedback(0.009)

func _restore_camera_feedback() -> void:
	if _camera_effect_tween != null and is_instance_valid(_camera_effect_tween):
		_camera_effect_tween.kill()
	if _feedback_camera != null and is_instance_valid(_feedback_camera):
		_feedback_camera.fov = _feedback_base_fov
		var camera_rotation: Vector3 = _feedback_camera.rotation
		camera_rotation.z = _feedback_base_roll
		_feedback_camera.rotation = camera_rotation
	_feedback_camera = null

func _play_camera_feedback(roll_strength: float, fov_kick: float = 0.0) -> void:
	var camera: Camera3D = get_viewport().get_camera_3d()
	if camera == null:
		return
	if camera != _feedback_camera:
		_restore_camera_feedback()
		_feedback_camera = camera
		_feedback_base_fov = camera.fov
		_feedback_base_roll = camera.rotation.z
	if _camera_effect_tween != null and is_instance_valid(_camera_effect_tween):
		_camera_effect_tween.kill()

	var settled_fov: float = _feedback_base_fov + (AEGIS_FOCUS_FOV_DELTA if _lock_on_active else 0.0)
	var kicked_fov: float = clampf(settled_fov + fov_kick, 45.0, 100.0)
	var current_roll: float = camera.rotation.z
	_camera_effect_tween = create_tween()
	_camera_effect_tween.set_trans(Tween.TRANS_SINE).set_ease(Tween.EASE_OUT)
	_camera_effect_tween.tween_property(camera, "fov", kicked_fov, 0.07)
	_camera_effect_tween.parallel().tween_property(camera, "rotation:z", current_roll + roll_strength, 0.045)
	_camera_effect_tween.chain().tween_property(camera, "fov", settled_fov, 0.16)
	_camera_effect_tween.parallel().tween_property(camera, "rotation:z", _feedback_base_roll, 0.16)

func is_aegis_deployed() -> bool:
	return not _aegis_controllers.is_empty()

func _on_aegis_talkback(category: String, message: String, gambit_id: String) -> void:
	talkback_requested.emit(category, message, gambit_id)

func _on_horde_plan_changed(wave: int, enemies: int, arena_id: String, world_boss: bool, senda_index: int) -> void:
	horde_plan_changed.emit(wave, enemies, arena_id, world_boss, senda_index)

func _on_horde_wave_started(wave: int, enemy_count: int, difficulty: int) -> void:
	horde_wave_started.emit(wave, enemy_count, difficulty)

func _on_horde_wave_progress(wave: int, spawned: int, total: int, active: int) -> void:
	horde_wave_progress.emit(wave, spawned, total, active)

func _on_horde_wave_completed(wave: int) -> void:
	horde_wave_completed.emit(wave)

func _on_horde_boss_spawned(wave: int, enemy_id: String) -> void:
	horde_boss_spawned.emit(wave, enemy_id)

func _on_world_event_changed(active: bool, boss_id: String, next_unix_seconds: int) -> void:
	world_event_changed.emit(active, boss_id, next_unix_seconds)

func _on_pvp_boss_health_changed(current: float, maximum: float) -> void:
	pvp_boss_health_changed.emit(current, maximum)

func _on_pvp_boss_defeated(winning_team_index: int) -> void:
	pvp_boss_defeated.emit(winning_team_index)

func _on_game_event(event_name: StringName, payload) -> void:
	var name_text: String = String(event_name)
	if name_text == "player.lock_on_changed":
		_publish_lock_on(bool(payload))
	elif name_text.begins_with("player.object."):
		var action: String = name_text.trim_prefix("player.object.")
		publish_object_action(action)

func _on_network_state_changed(connected: bool) -> void:
	network_state_changed.emit(connected)

func _on_parry_succeeded() -> void:
	parry_feedback.emit(true)
	_play_camera_feedback(0.018, 2.8)

func _on_parry_started() -> void:
	parry_started_feedback.emit()
	_play_camera_feedback(0.008, -0.5)

func _on_damage_taken(_amount: float, _health: float) -> void:
	combat_feedback.emit("damage", Vector3.ZERO)
	_play_camera_feedback(0.014, -1.5)

func _on_form_changed(form_state: int, _height: float, _speed: float) -> void:
	symbiosis_feedback.emit(form_state)
	if _has_received_form_state:
		_play_camera_feedback(0.009, -2.0)
	_has_received_form_state = true

func _on_harpoon_mode_changed(mode: int) -> void:
	harpoon_mode_feedback.emit(mode)
	if _has_received_harpoon_mode:
		_play_camera_feedback(0.006, 0.8)
	_has_received_harpoon_mode = true

func _on_wall_traversal_changed(mode: int) -> void:
	wall_traversal_feedback.emit(mode)

func _publish_lock_on(active: bool) -> void:
	_lock_on_active = active
	lock_on_feedback.emit(active)
	_play_camera_feedback(0.004, 0.0)

func _connect_once(source: Object, signal_name: StringName, callable: Callable) -> void:
	if not is_instance_valid(source):
		return
	if not source.has_signal(signal_name):
		push_error("FrontContractBridge: signal '%s' is missing." % signal_name)
		return
	if source.is_connected(signal_name, callable):
		return
	var connect_error: Error = source.connect(signal_name, callable)
	if connect_error != OK:
		push_error("FrontContractBridge: failed to connect %s: %s." % [
			signal_name, error_string(connect_error)
		])

func publish_lock_on(active: bool) -> void:
	_publish_lock_on(active)

func publish_object_action(action: String) -> void:
	if action in ["pickup", "drop", "throw"]:
		object_feedback.emit(action)
