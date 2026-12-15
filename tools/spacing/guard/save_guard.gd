extends SceneTree
## In a disposable archive only: copy tools/spacing/guard/{SaveGuard.cs,save_guard.gd} to game/ and build.
func _initialize() -> void:
	var probe: Node = load("res://EconomyBridge.cs").new()
	probe.set("UseSave", false)
	if probe.get("UseSave") != false or not probe.has_method("CheckSaveGuard"):
		probe.free()
		push_error("Expected isolated QA assembly")
		quit(1)
		return
	var passed: bool = probe.call("CheckSaveGuard")
	probe.free()
	quit(0 if passed else 1)
