extends SceneTree

const folder="res://../assets/characters/rig_template/"
const dest="res://../artifacts/rig-template-r0-20261215/"
var view:SubViewport
var stage:Node3D
var person:Node3D
var sk:Skeleton3D
var spring:SpringBoneSimulator3D
var layout:Dictionary
var cam:Camera3D
var path=ProjectSettings.globalize_path(dest)
var maps=BoneMap.new()
var peak=0.0
var first_tip=Vector3.ZERO
var sk_data={}

func _initialize():
    call_deferred('check')

func load_body(file):
    if person:
        stage.remove_child(person)
        person.queue_free()
    var doc=GLTFDocument.new()
    var state=GLTFState.new()
    var err=doc.append_from_file(ProjectSettings.globalize_path('res://../assets/characters/'+file+'.glb'),state)
    if err!=OK:
        quit(2)
        return
    person=doc.generate_scene(state,30,true)
    stage.add_child(person)
    sk=person.find_children('*','Skeleton3D',true,false)[0]
    sk.reset_bone_poses()
    print(file,' bones=',sk.get_bone_count())

func rot(n,axis,deg):
    var i=sk.find_bone(n)
    var b=sk.get_bone_global_rest(i).basis.orthonormalized()
    sk.set_bone_pose_rotation(i,(sk.get_bone_rest(i).basis.orthonormalized()*b.inverse()*Basis(axis,deg_to_rad(deg))*b).get_rotation_quaternion())

func pose(tag):
    sk.reset_bone_poses()
    for side in ['Left','Right']:
        var s=1 if side=='Left' else -1
        var a=57 if tag=='Lift' else (-38 if tag=='Elbow' else -68)
        rot(side+'UpperArm',Vector3.BACK,a*s)
        if tag=='Elbow':rot(side+'LowerArm',Vector3.UP,-s*111)
        if tag=='Squat':
            rot(side+'UpperLeg',Vector3.RIGHT,-66)
            rot(side+'LowerLeg',Vector3.RIGHT,99)
            rot(side+'Foot',Vector3.RIGHT,-33)
        if tag=='Twist':
            rot(side+'LowerArmTwist',Vector3.RIGHT,36*s)
            rot(side+'Hand',Vector3.RIGHT,72*s)
    if tag=='Knee':
        rot('LeftUpperLeg',Vector3.RIGHT,-42)
        rot('LeftLowerLeg',Vector3.RIGHT,105)
    if tag=='Squat':
        sk.set_bone_pose_position(sk.find_bone('Hips'),Vector3(0,.58,-.15))
        rot('Spine',Vector3.RIGHT,24)
        for j in [0,1,7]:rot('Pleat'+str(j)+'_1',Vector3.RIGHT,-45)
    if tag=='Twist':
        for n in ['Spine','Chest','UpperChest']:rot(n,Vector3.UP,19)
    if tag=='Look':rot('Head',Vector3.UP,-57)

func marker(p,c,box=false):
    var ob=MeshInstance3D.new()
    if box:
        ob.mesh=BoxMesh.new()
        ob.mesh.size=Vector3.ONE*.077
    else:
        ob.mesh=SphereMesh.new()
        ob.mesh.radius=.042
        ob.mesh.height=.084
    var m=StandardMaterial3D.new()
    m.albedo_color=c
    ob.material_override=m
    ob.position=p
    person.add_child(ob)

func snap(tag):
    await RenderingServer.frame_post_draw
    var err=view.get_texture().get_image().save_png(path+tag+'.png')
    if err:quit(3)

func rig_plate(tag):
    await snap(tag)
    var data={}
    for n in layout.bones:
        var pts=[]
        for v in layout.bones[n]:
            var uv=cam.unproject_position(sk.global_transform*Vector3(v[0],v[2],-v[1]))
            pts.append([uv.x,uv.y])
        data[n]=pts
    sk_data[tag]=data

func springs():
    spring=SpringBoneSimulator3D.new()
    sk.add_child(spring)
    for n in ['Spine','LeftUpperLeg','RightUpperLeg']:
        var col=SpringBoneCollisionCapsule3D.new()
        spring.add_child(col)
        col.set_bone_name(n)
        col.set_radius(.119 if n=='Spine' else .083)
        col.set_height(.45 if n=='Spine' else .5)
        col.set_position_offset(Vector3(0,.152 if n=='Spine' else .19,0))
    spring.set_setting_count(layout.chains.size())
    var i=0
    for label in layout.chains:
        var seq=layout.chains[label]
        spring.set_root_bone_name(i,seq.front())
        spring.set_end_bone_name(i,seq.back())
        spring.set_extend_end_bone(i,true)
        spring.set_end_bone_length(i,.065)
        spring.set_stiffness(i,2.8 if label=='Tail' else (5.0 if label.begins_with('Pleat') else 3.2))
        spring.set_drag(i,.39)
        spring.set_gravity(i,.12)
        spring.set_radius(i,.012)
        spring.set_enable_all_child_collisions(i,true)
        i+=1
    spring.modification_processed.connect(measure)

func measure():
    var idx=sk.find_bone('Tail5')
    var q=sk.get_bone_rest(idx).basis.get_rotation_quaternion().inverse()*sk.get_bone_pose_rotation(idx)
    peak=max(peak,rad_to_deg(q.get_angle()))

func weights():
    var ob=person.find_children('*','MeshInstance3D',true,false)[0]
    var arr=ob.mesh.surface_get_arrays(0)
    var bones=arr[Mesh.ARRAY_BONES]
    var ws=arr[Mesh.ARRAY_WEIGHTS]
    var colors=PackedColorArray()
    var mixed=0
    var max_count=0
    for i in arr[0].size():
        var col=Color(0,0,0,1)
        var total=0.0
        var count=0
        for j in 4:
            var w=ws[i*4+j]
            if w>0.0:count+=1
            total+=w
            var index=bones[i*4+j]
            col+=Color.from_hsv(fmod(index*.618,1.0),.8,.82)*w
        assert(abs(total-1.0)<.001)
        max_count=max(max_count,count)
        if count>1:mixed+=1
        col.a=1.0
        colors.append(col)
    print('WEIGHTS ',colors.size(),' mixed ',mixed,' max ',max_count,' triangles ',arr[Mesh.ARRAY_INDEX].size()/3)
    arr[Mesh.ARRAY_COLOR]=colors
    var mesh=ArrayMesh.new()
    mesh.add_surface_from_arrays(Mesh.PRIMITIVE_TRIANGLES,arr)
    var mat=StandardMaterial3D.new()
    mat.vertex_color_use_as_albedo=true
    mat.shading_mode=BaseMaterial3D.SHADING_MODE_UNSHADED
    mat.cull_mode=BaseMaterial3D.CULL_DISABLED
    var original=ob.mesh
    ob.mesh=mesh
    ob.material_override=mat
    for j in 2:
        person.rotation.y=j*PI
        await snap('_stage/W'+str(j))
    ob.material_override=null
    ob.mesh=original

func check():
    DirAccess.make_dir_recursive_absolute(path+'_stage')
    view=SubViewport.new()
    view.size=Vector2i(900,800)
    view.msaa_3d=Viewport.MSAA_4X
    view.render_target_update_mode=SubViewport.UPDATE_ALWAYS
    root.add_child(view)
    stage=load('res://assets_check/rig_template_check.tscn').instantiate()
    view.add_child(stage)
    cam=stage.get_node('Camera')
    layout=JSON.parse_string(FileAccess.get_file_as_string(ProjectSettings.globalize_path(folder+'layout.json')))
    load_body('rig_template/rig_template')
    if 'spring' in OS.get_cmdline_user_args():
        pose('Rest')
        springs()
        for i in 90:
            person.rotation.y=2.2+.58*sin(TAU*i/45.0)
            if i<45:await process_frame
            else:await snap('_stage/Turn%03d'%(i-45))
        print('SPRING TURN ',peak)
        quit()
        return
    maps.profile=SkeletonProfileHumanoid.new()
    for i in maps.profile.bone_size:
        var n=maps.profile.get_bone_name(i)
        var idx=sk.find_bone(n)
        assert(idx>=0)
        maps.set_skeleton_bone_name(n,n)
        if sk.get_bone_parent(idx)>=0:assert(sk.get_bone_name(sk.get_bone_parent(idx))==maps.profile.get_bone_parent(i))
    print('PROFILE ',maps.profile.bone_size)
    for i in sk.get_bone_count():assert(sk.get_bone_rest(i).basis.get_scale().is_equal_approx(Vector3.ONE))
    for pair in [['Front',0.0],['Side',1.5707963],['Quarter',-.74]]:
        person.rotation.y=pair[1]
        await rig_plate('_stage/'+pair[0])
    FileAccess.open(path+'_stage/projections.json',FileAccess.WRITE).store_string(JSON.stringify(sk_data))
    await weights()
    for tag in ['Lift','Elbow','Knee','Squat','Twist','Look']:
        person.rotation.y=1.07 if tag in ['Knee','Squat','Elbow'] else -.34
        pose(tag)
        await snap(tag)
    sk.reset_bone_poses()
    var hand=sk.get_bone_global_rest(sk.find_bone('LeftHand')).origin
    print('LeftHand ',hand,' toes ',sk.get_bone_global_rest(sk.find_bone('LeftToes')).origin)
    marker(Vector3(.7,.05,0),Color.RED)
    marker(Vector3(0,.05,.7),Color.BLUE)
    marker(hand,Color.YELLOW,true)
    person.rotation.y=.58
    await snap('Axes')
    load_body('lizardfolk_girl/lizardfolk_girl')
    person.rotation.y=-.48
    var ap=person.find_children('*','AnimationPlayer',true,false)[0]
    ap.play('Idle')
    ap.advance(0)
    ap.pause()
    await snap('Before')
    load_body('rig_template/demo')
    person.rotation.y=-.48
    pose('Rest')
    await snap('After')
    load_body('rig_template/rig_template')
    pose('Rest')
    springs()
    for i in 24:
        person.rotation.y=.85+.3*sin(i*.21)
        await process_frame
    await snap('SpringTest')
    print('SPRINGS ',spring.get_setting_count(),' joints ',spring.get_joint_count(0),' peak ',peak)
    quit()