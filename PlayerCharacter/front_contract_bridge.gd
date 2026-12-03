extends Node
class_name FrontContractBridge

signal talkback_requested(category: String, message: String, gambit_id: String)
signal horde_plan_changed(wave: int, enemies: int, arena_id: String, world_boss: bool)
signal world_event_changed(active: bool, boss_id: String, next_unix_seconds: int)

var _event_bus: Node

func _ready() -> void:
	_event_bus = get_node_or_null("/root/EventBus")
	if _event_bus == null:
		push_warning("FrontContractBridge: EventBus no disponible.")
		return

	_event_bus.AegisTalkbackChanged.connect(_on_aegis_talkback)
	_event_bus.HordePlanChanged.connect(_on_horde_plan_changed)
	_event_bus.WorldEventChanged.connect(_on_world_event_changed)

func _exit_tree() -> void:
	if _event_bus == null:
		return
	if _event_bus.AegisTalkbackChanged.is_connected(_on_aegis_talkback):
		_event_bus.AegisTalkbackChanged.disconnect(_on_aegis_talkback)
	if _event_bus.HordePlanChanged.is_connected(_on_horde_plan_changed):
		_event_bus.HordePlanChanged.disconnect(_on_horde_plan_changed)
	if _event_bus.WorldEventChanged.is_connected(_on_world_event_changed):
		_event_bus.WorldEventChanged.disconnect(_on_world_event_changed)

func _on_aegis_talkback(category: String, message: String, gambit_id: String) -> void:
	talkback_requested.emit(category, message, gambit_id)

func _on_horde_plan_changed(wave: int, enemies: int, arena_id: String, world_boss: bool) -> void:
	horde_plan_changed.emit(wave, enemies, arena_id, world_boss)

func _on_world_event_changed(active: bool, boss_id: String, next_unix_seconds: int) -> void:
	world_event_changed.emit(active, boss_id, next_unix_seconds)
