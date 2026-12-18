extends Node3D

func _ready() -> void:
	await get_tree().process_frame
	$Camera3D/MantisVisionPostProcess.set_enabled(true)
	await get_tree().process_frame
	await get_tree().process_frame
	print("MantisVisionPostProcess smoke scene rendered.")
	get_tree().quit()
