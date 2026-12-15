"""BVH(YXZ, cm)를 임시 GLB로 변환. Godot importer용 원본만 생성."""
import bpy,re,json
from mathutils import Vector as V,Quaternion as Q
from math import atan2,pi,radians
from pathlib import Path
base=Path(__file__).resolve().parents[3];stage=base/'artifacts/rig-template-r0-20261215/_stage'
stage.mkdir(parents=True,exist_ok=True)
if not (stage/'project.godot').exists():(stage/'project.godot').write_text('config_version=5\n[application]\nconfig/name="R0Source"\n')
bpy.ops.wm.read_factory_settings(use_empty=True)
scene=bpy.context.scene;scene.render.fps=30
arm=bpy.data.armatures.new('Motion');rig=bpy.data.objects.new('Capture',arm);scene.collection.objects.link(rig);bpy.context.view_layer.objects.active=rig;rig.select_set(True)
rig.animation_data_create();axis=Q((1,0,0),pi/2)
for code,name,start,length in [('FW','Walk',601,80),('ID','Idle',572,186),('FR','Run',494,50)]:
    h,d=(base/f'assets/source/mocap/100style/Neutral_{code}.bvh').read_text().split('MOTION')
    assert set(re.findall('CHANNELS.*',h))=={'CHANNELS 6 Xposition Yposition Zposition Yrotation Xrotation Zrotation','CHANNELS 3 Yrotation Xrotation Zrotation'}
    names=re.findall(r'(?:ROOT|JOINT) (\w+)',h)
    if code=='FW':
        bpy.ops.object.mode_set(mode='EDIT');stack=[]
        for line in h.splitlines():
            words=line.split()
            if not words:continue
            if words[0] in ['ROOT','JOINT','End']:stack.append(words[1])
            if words[0]=='}':stack.pop()
            if words[0]=='OFFSET' and stack[-1]!='Site':
                b=arm.edit_bones.new(stack[-1]);b.head=(axis@V(list(map(float,words[1:]))))*.01
                if len(stack)>1:b.parent=arm.edit_bones[stack[-2]];b.head+=b.parent.head
                else:b.head=(0,0,.98)
                b.tail=b.head+V((0,0,.05))
        bpy.ops.object.mode_set(mode='OBJECT')
    rows=[list(map(float,l.split())) for l in d.strip().splitlines()[2+start:3+start+length:2]]
    delta=V(rows[-1][:3])-V(rows[0][:3]);yaw=atan2(delta.x,delta.z) if code!='ID' else radians(10)
    a=bpy.data.actions.new(name);a.use_fake_user=True;rig.animation_data.action=a
    for i,row in enumerate(rows):
        f=i/(len(rows)-1)
        for j,n in enumerate(names):
            b=rig.pose.bones[n];y,x,z=[radians(row[k]+(rows[0][k]-rows[-1][k])*f) for k in range(3+j*3,6+j*3)]
            q=Q((0,1,0),y-(yaw if j==0 else 0))@Q((1,0,0),x)@Q((0,0,1),z)
            basis=arm.bones[n].matrix_local.to_quaternion();b.rotation_quaternion=basis.inverted()@axis@q@axis.inverted()@basis;b.keyframe_insert('rotation_quaternion',frame=i)
            if j==0:
                p=Q((0,1,0),-yaw)@(V(row[:3])-V(rows[0][:3])-delta*f);p.y+=rows[0][1]-98
                b.location=basis.inverted()@axis@(p*.01);b.keyframe_insert('location',frame=i)
scene.frame_start=0;scene.frame_end=93;scene.frame_set(0)
bpy.ops.export_scene.gltf(filepath=str(stage/'motion.glb'),export_animation_mode='ACTIONS',export_frame_range=False,export_force_sampling=True)
