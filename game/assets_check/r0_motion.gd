extends 'res://assets_check/r0_check.gd'

const shots={'Idle':['ID',572,186],'Walk':['FW',601,80],'Run':['FR',494,50]}
var source=BoneMap.new()
var target=BoneMap.new()
var offsets={}
var parent={}
var channels=[]
var rows=[]
var heading:Basis
var fix_source={}
var rest={}
var root_height=0.0
var spring_range={}

func configure():
    source.profile=SkeletonProfileHumanoid.new()
    target.profile=source.profile
    for i in source.profile.bone_size:
        var n=source.profile.get_bone_name(i)
        target.set_skeleton_bone_name(n,n)
    var m={'Hips':'Hips','Spine':'Chest','Chest':'Chest2','UpperChest':'Chest4','Neck':'Neck','Head':'Head'}
    for s in ['Left','Right']:
        var pairs={'Shoulder':'Collar','UpperArm':'Shoulder','LowerArm':'Elbow','Hand':'Wrist','UpperLeg':'Hip','LowerLeg':'Knee','Foot':'Ankle','Toes':'Toe'}
        for n in pairs:m[s+n]=s+pairs[n]
    for n in m:source.set_skeleton_bone_name(n,m[n])
    for i in sk.get_bone_count():rest[sk.get_bone_name(i)]=sk.get_bone_global_rest(i).basis.orthonormalized()
    root_height=sk.get_bone_global_rest(sk.find_bone('Hips')).origin.y

func read_motion(cfg):
    var text=FileAccess.get_file_as_string(ProjectSettings.globalize_path('res://../assets/source/mocap/100style/Neutral_'+cfg[0]+'.bvh'))
    var h=text.split('MOTION')
    var stack=[]
    channels.clear()
    for line in h[0].split('\n'):
        var v=line.strip_edges().replace('\t',' ').split(' ',false)
        if not v.size():continue
        if v[0] in ['ROOT','JOINT','End']:
            if v[0]!='End':
                channels.append(v[1])
                parent[v[1]]=stack.back() if stack.size() else ''
            stack.append(v[1])
        if v[0]=='}':stack.pop_back()
        if v[0]=='OFFSET':offsets[stack.back()]=Vector3(float(v[1]),float(v[2]),float(v[3]))
        if v[0]=='CHANNELS':assert(v[-3]=='Yrotation' and v[-2]=='Xrotation' and v[-1]=='Zrotation')
    # 소스 T 자세의 사지 방향만 표준 축으로 정렬한다. 대상 rest 및 메시 불변.
    for s in ['Left','Right']:
        for pair in [['Shoulder','Elbow'],['Elbow','Wrist'],['Hip','Knee'],['Knee','Ankle']]:
            var axis=Vector3.DOWN if pair[0] in ['Hip','Knee'] else (Vector3.RIGHT if s=='Left' else Vector3.LEFT)
            fix_source[s+pair[0]]=Basis(Quaternion(offsets[s+pair[1]].normalized(),axis))
    var lines=h[1].strip_edges().split('\n')
    rows.clear()
    for i in range(cfg[1],cfg[1]+cfg[2]+1,2):
        var vals=lines[2+i].strip_edges().split_floats(' ',false)
        assert(vals.size()==72)
        rows.append(vals)
    var shift=xyz(rows[-1])-xyz(rows[0])
    heading=Basis(Vector3.UP,-atan2(shift.x,shift.z) if cfg[0]!='ID' else deg_to_rad(-10.0))

func xyz(v):return Vector3(v[0],v[1],v[2])

func apply_frame(i):
    var f=float(i)/(rows.size()-1)
    var world={}
    for j in channels.size():
        var n=channels[j]
        var k=j*3+3
        var r=[]
        for a in range(k,k+3):r.append(deg_to_rad(rows[i][a]+f*(rows[0][a]-rows[-1][a])))
        var delta=Basis(Vector3.UP,r[0])*Basis(Vector3.RIGHT,r[1])*Basis(Vector3.BACK,r[2])
        world[n]=world.get(parent[n],heading)*delta
    var globals={}
    for k in sk.get_bone_count():
        var n=sk.get_bone_name(k)
        var pname=target.find_profile_bone_name(n)
        if pname=='':continue
        var raw=source.get_skeleton_bone_name(pname)
        if raw=='':continue
        var par=sk.get_bone_parent(k)
        var parent_rot=globals.get(par,Basis.IDENTITY)
        var b=world[raw]*fix_source.get(raw,Basis.IDENTITY).inverse()*rest[n]
        if n.ends_with('UpperArm') or n.ends_with('LowerArm') or n.ends_with('Hand'):
            b=Basis(Vector3.BACK,deg_to_rad(11.0 if n.begins_with('Left') else -11.0))*b
        globals[k]=b
        sk.set_bone_pose_rotation(k,(parent_rot.inverse()*b).orthonormalized().get_rotation_quaternion())
    for s in ['Left','Right']:
        for part in ['UpperArm','LowerArm']:
            var idx=sk.find_bone(s+part)
            var twist=sk.find_bone(s+part+'Twist')
            var q=sk.get_bone_rest(idx).basis.get_rotation_quaternion().inverse()*sk.get_bone_pose_rotation(idx)
            var axial=Quaternion(0,q.y,0,q.w).normalized()
            var base=sk.get_bone_rest(twist).basis.get_rotation_quaternion()
            sk.set_bone_pose_rotation(twist,Quaternion.IDENTITY.slerp(axial.inverse(),.42)*base)
    var p=heading*(xyz(rows[i])-xyz(rows[0]).lerp(xyz(rows[-1]),f))*.01*root_height/.98
    p.y+=(rows[0][1]-.98*100)*.01*root_height/.98
    var hip=sk.find_bone('Hips')
    var pos=sk.get_bone_rest(hip).origin+sk.get_bone_global_rest(sk.get_bone_parent(hip)).basis.inverse()*p
    sk.set_bone_pose_position(hip,pos)
    var floor_y=10.0
    for s in ['Left','Right']:
        for part in ['Foot','Toes']:
            var idx=sk.find_bone(s+part)
            var basis=sk.get_bone_global_pose(idx)*sk.get_bone_global_rest(idx).affine_inverse()
            var bottom=sk.get_bone_global_rest(idx).origin
            bottom.y=0
            floor_y=min(floor_y,(basis*bottom).y)
    pos+=sk.get_bone_global_rest(sk.get_bone_parent(hip)).basis.inverse()*Vector3.UP*(-floor_y)
    sk.set_bone_pose_position(hip,pos)

func observe():
    for n in ['Tail4','FallLeft3','Pleat0_2','Crest1']:
        var k=sk.find_bone(n)
        var q=sk.get_bone_rest(k).basis.get_rotation_quaternion().inverse()*sk.get_bone_pose_rotation(k)
        var a=rad_to_deg(q.angle_to(Quaternion.IDENTITY))
        var mm=spring_range.get(n,[180.0,0.0])
        spring_range[n]=[min(a,mm[0]),max(a,mm[1])]

func motion():
    configure()
    springs()
    spring.modification_processed.connect(observe)
    for clip in shots:
        read_motion(shots[clip])
        var length=rows.size()-1
        apply_frame(0)
        var hand=sk.find_bone('LeftHand')
        var first=sk.get_bone_global_pose(hand).origin
        apply_frame(length)
        var error=first.distance_to(sk.get_bone_global_pose(hand).origin)
        assert(error<.0001)
        var moved=0.0
        for i in range(-length,length):
            apply_frame(posmod(i,length))
            if i<0:
                await process_frame
                continue
            if i==0:spring_range.clear()
            moved=max(moved,first.distance_to(sk.get_bone_global_pose(hand).origin))
            await snap('_stage/'+clip+'%03d'%i)
        print(clip,' count=',length,' hand=',moved,' seam=',error,' spring=',spring_range)

func check():
    view=SubViewport.new()
    view.size=Vector2i(640,640)
    view.msaa_3d=Viewport.MSAA_4X
    view.render_target_update_mode=SubViewport.UPDATE_ALWAYS
    root.add_child(view)
    stage=load('res://assets_check/rig_template_check.tscn').instantiate()
    view.add_child(stage)
    cam=stage.get_node('Camera')
    layout=JSON.parse_string(FileAccess.get_file_as_string(ProjectSettings.globalize_path(folder+'layout.json')))
    load_body('rig_template/rig_template')
    person.rotation.y=.85
    await motion()
    quit()
