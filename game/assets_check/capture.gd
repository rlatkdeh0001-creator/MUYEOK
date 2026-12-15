extends SceneTree

func _initialize():
    call_deferred("check")

func check():
    var view = SubViewport.new()
    view.size = Vector2i(640, 512)
    view.msaa_3d = Viewport.MSAA_4X
    view.render_target_update_mode = SubViewport.UPDATE_ALWAYS
    root.add_child(view)
    var stage = load("res://assets_check/merchant_check.tscn").instantiate()
    view.add_child(stage)
    var dest = ProjectSettings.globalize_path("res://../artifacts/asset-mocap-20261215/")
    DirAccess.make_dir_recursive_absolute(dest)
    var doc = GLTFDocument.new()
    var state = GLTFState.new()
    var err = doc.append_from_file(ProjectSettings.globalize_path("res://../assets/characters/merchant/merchant.glb"),state)
    if err != OK:
        quit(2)
        return
    var model = doc.generate_scene(state,30,true)
    var players = []
    for i in range(2):
        var person = model if i == 0 else model.duplicate()
        stage.add_child(person)
        person.position.x = -0.674 if i == 0 else 0.674
        person.rotation.y = 0.0 if i == 0 else PI/2
        var ap = person.find_children("*","AnimationPlayer",true,false)[0]
        ap.callback_mode_process = AnimationMixer.ANIMATION_CALLBACK_MODE_PROCESS_MANUAL
        players.append(ap)
    var sk = model.find_children("*","Skeleton3D",true,false)[0]
    print(players[0].get_animation_list()," bones=",sk.get_bone_count())
    for clip in ["Walk","Idle"]:
        var count = 20 if clip == "Walk" else 46
        var duration = players[0].get_animation(clip).length
        for ap in players:
            ap.get_animation(clip).loop_mode = Animation.LOOP_LINEAR
            ap.play(clip)
            ap.advance(0)
        var bone = sk.find_bone("Head") if clip == "Idle" else sk.find_bone("RightAnkle")
        var first = sk.get_bone_global_pose(bone).origin
        var excursion = 0.0
        for n in range(count):
            await RenderingServer.frame_post_draw
            var image = view.get_texture().get_image()
            if image.save_png(dest+clip+"%03d.png"%n) != OK:
                quit(3)
                return
            excursion = max(excursion,first.distance_to(sk.get_bone_global_pose(bone).origin))
            for ap in players:
                ap.advance(duration/count)
        var seam = first.distance_to(sk.get_bone_global_pose(bone).origin)
        print(clip," length=",duration," motion=",excursion," wrap_error=",seam)
        if excursion < 0.0001 or seam > 0.001 or not players[0].is_playing():
            quit(4)
            return
    quit(0)
