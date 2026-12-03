extends Node
class_name FrontContractBridge

signal talkback_requested(category: String, message: String, gambit_id: String)
signal horde_plan_changed(wave: int, enemies: int, arena_id: String, world_boss: bool)
signal world_event_changed(active: bool, boss_id: String, next_unix_seconds: int)
signal player_profile_changed(profile_json: String)
signal network_state_changed(connected: bool)
signal parry_feedback(succeeded: bool)
signal combat_feedback(action: String, origin: Vector3)

var _event_bus: Node
var _network: Node
var _player: Node
var _profile_json: String = "{}"

func _ready() -> void:
	_event_bus = get_node_or_null("/root/EventBus")
	if _event_bus == null:
		push_warning("FrontContractBridge: EventBus no disponible.")
		return

	_event_bus.AegisTalkbackChanged.connect(_on_aegis_talkback)
	_event_bus.HordePlanChanged.connect(_on_horde_plan_changed)
	_event_bus.WorldEventChanged.connect(_on_world_event_changed)
	_event_bus.PlayerProfileChanged.connect(_on_player_profile_changed)

	_network = get_node_or_null("/root/P2PNetworkManager")
	if _network != null:
		if _network.has_signal("ConnectionStateChanged"):
			_network.ConnectionStateChanged.connect(_on_network_state_changed)

	_player = get_tree().get_first_node_in_group("Player")
	if _player != null:
		if _player.has_signal("ParrySucceeded"):
			_player.ParrySucceeded.connect(_on_parry_succeeded)
		if _player.has_signal("DamageTaken"):
			_player.DamageTaken.connect(_on_damage_taken)

func _exit_tree() -> void:
	if _event_bus == null:
		return
	if _event_bus.AegisTalkbackChanged.is_connected(_on_aegis_talkback):
		_event_bus.AegisTalkbackChanged.disconnect(_on_aegis_talkback)
	if _event_bus.HordePlanChanged.is_connected(_on_horde_plan_changed):
		_event_bus.HordePlanChanged.disconnect(_on_horde_plan_changed)
	if _event_bus.WorldEventChanged.is_connected(_on_world_event_changed):
		_event_bus.WorldEventChanged.disconnect(_on_world_event_changed)
	if _event_bus.PlayerProfileChanged.is_connected(_on_player_profile_changed):
		_event_bus.PlayerProfileChanged.disconnect(_on_player_profile_changed)
	if _network != null and _network.has_signal("ConnectionStateChanged") and _network.ConnectionStateChanged.is_connected(_on_network_state_changed):
		_network.ConnectionStateChanged.disconnect(_on_network_state_changed)
	if _player != null:
		if _player.has_signal("ParrySucceeded") and _player.ParrySucceeded.is_connected(_on_parry_succeeded):
			_player.ParrySucceeded.disconnect(_on_parry_succeeded)
		if _player.has_signal("DamageTaken") and _player.DamageTaken.is_connected(_on_damage_taken):
			_player.DamageTaken.disconnect(_on_damage_taken)

func _on_aegis_talkback(category: String, message: String, gambit_id: String) -> void:
	talkback_requested.emit(category, message, gambit_id)

func _on_horde_plan_changed(wave: int, enemies: int, arena_id: String, world_boss: bool) -> void:
	horde_plan_changed.emit(wave, enemies, arena_id, world_boss)

func _on_world_event_changed(active: bool, boss_id: String, next_unix_seconds: int) -> void:
	world_event_changed.emit(active, boss_id, next_unix_seconds)

func _on_player_profile_changed(profile_json: String) -> void:
	_profile_json = profile_json
	player_profile_changed.emit(profile_json)

func _on_network_state_changed(connected: bool) -> void:
	network_state_changed.emit(connected)

func _on_parry_succeeded() -> void:
	parry_feedback.emit(true)

func _on_damage_taken(amount: float, health: float) -> void:
	combat_feedback.emit("damage", Vector3.ZERO)
