## The editor and exported builds run the same workload.
extends SceneTree

func _initialize():
    root.add_child.call_deferred(preload("res://scripts/presentation/studies/crowd_test.gd").new())
