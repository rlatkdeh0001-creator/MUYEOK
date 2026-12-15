"""Blender 4.3.2 -b --factory-startup -P tools/asset/mocap/build.py"""
from pathlib import Path
from math import sin, cos, pi, radians, atan2
import re, bpy
from mathutils import Quaternion as Q, Vector as V, Matrix
root=Path(__file__).resolve().parents[3]
out=root/'assets/characters/merchant'
out.mkdir(parents=True,exist_ok=True)
assert not any((out/('merchant.'+ext)).exists() for ext in ('blend','glb')), '새 버전 경로 필요'
bpy.ops.wm.read_factory_settings(use_empty=True)
scene=bpy.context.scene
scene.render.fps=30
arm=bpy.data.armatures.new('Porter')
rig=bpy.data.objects.new('Merchant',arm)
scene.collection.objects.link(rig)
bpy.context.view_layer.objects.active=rig
rig.select_set(True)
bpy.ops.object.mode_set(mode='EDIT')
parents={}
def joint(name,parent,x,z):
    b=arm.edit_bones.new(name); b.head=(x,0,z); b.tail=(x,0,z+.09)
    if parent:b.parent=arm.edit_bones[parent]
    parents[name]=parent
joint('Hips',None,0,.98);joint('Chest4','Hips',0,1.11);joint('Head','Chest4',0,1.535)
for s,d in [('Left',1),('Right',-1)]:
    joint(s+'Hip','Hips',d*.107,.98);joint(s+'Knee',s+'Hip',d*.107,.543);joint(s+'Ankle',s+'Knee',d*.107,.111)
    joint(s+'Shoulder','Chest4',d*.211,1.46);joint(s+'Elbow',s+'Shoulder',d*.211,1.15)
bpy.ops.object.mode_set(mode='OBJECT')
verts=[];faces=[];groups={};colors=[]
# 각 단면: 높이, 반폭, 반깊이. 앞은 -Y.
def form(b,c,x,y,*rings,n=8):
    start=len(verts)
    for z,w,h in rings:
        for j in range(n):
            t=(j+.5)*2*pi/n
            verts.append((x+w*cos(t),y+h*sin(t),z))
    groups.setdefault(b,[]).extend(range(start,len(verts)))
    polys=[list(reversed(range(start,start+n))),list(range(len(verts)-n,len(verts)))]
    for i in range(start,len(verts)-n):
        k=start+(i-start)//n*n+(i-start+1)%n
        polys.append((i,k,k+n,i+n))
    faces.extend(polys);colors.extend([c]*len(polys))
def block(b,c,x,y,z,w,h,l):
    form(b,c,x,y,(z,w*.707107,h*.707107),(z+l,w*.707107,h*.707107),n=4)
H='Hips';C='Chest4';F='Head'
form(H,1,0,0,(.815,.237,.178),(.965,.19,.151),(1.13,.169,.134),n=10)
form(H,3,0,0,(.825,.239,.18),(.85,.232,.177),n=10)
form(C,1,0,0,(1.045,.17,.14),(1.35,.223,.164),(1.466,.225,.136),(1.51,.105,.1),n=10)
form(H,0,0,0,(1.036,.192,.158),(1.12,.184,.15))
block(H,3,0,-.149,1.047,.087,.02,.06);block(H,0,0,-.161,1.06,.052,.01,.035)
form(C,2,0,0,(1.406,.19,.18),(1.5,.171,.153),(1.554,.12,.109))
form(F,4,0,-.013,(1.485,.086,.088),(1.588,.143,.136),(1.755,.157,.15),(1.823,.113,.111),n=10)
form(F,0,0,-.031,(1.453,.056,.079),(1.556,.14,.151),(1.603,.143,.14))
form(F,4,0,-.157,(1.601,.038,.04),(1.671,.016,.016),n=5)
form(F,0,0,.056,(1.557,.143,.121),(1.753,.168,.129))
form(F,5,0,0,(1.71,.23,.209),(1.746,.262,.244),(1.768,.164,.16),(1.874,.146,.142),(1.909,.07,.071),n=12)
form(F,2,0,0,(1.76,.173,.168),(1.799,.164,.16),n=12)
block(C,6,0,.222,1.056,.397,.229,.426)
block(C,5,0,.333,1.293,.41,.055,.17)
for s,d in [('Left',1),('Right',-1)]:
    x=d*.107;u=d*.211
    block(F,0,d*.06,-.141,1.635,.023,.024,.039)
    block(C,6,d*.128,-.121,1.13,.04,.047,.331)
    block(C,0,d*.112,.359,1.061,.036,.024,.43)
    block(C,3,d*.112,.377,1.273,.05,.014,.051)
    form(s+'Hip',7,x,0,(.492,.069,.077),(.757,.101,.107),(.98,.098,.102))
    form(s+'Knee',0,x,0,(.074,.067,.075),(.394,.087,.09),(.44,.095,.099),(.555,.069,.073))
    form(s+'Knee',6,x,0,(.399,.099,.103),(.45,.096,.1))
    form(s+'Ankle',0,x,-.071,(0,.086,.159),(.077,.088,.162),(.148,.064,.084))
    form(s+'Shoulder',1,u,0,(1.112,.072,.074),(1.377,.098,.1),(1.464,.093,.092),(1.51,.051,.052))
    form(s+'Elbow',1,u,0,(.917,.064,.063),(1.097,.081,.083),(1.18,.066,.069))
    form(s+'Elbow',3,u,0,(.9,.07,.069),(.945,.069,.07))
    form(s+'Elbow',4,u,0,(.77,.044,.049),(.822,.062,.067),(.922,.047,.047))
    form(C,5,d*.207,.218,(1.42,.086,.086),(1.604,.086,.086))
# 침낭을 등짐 위에 가로로 고정
block(C,5,0,.221,1.477,.431,.162,.126)
mesh=bpy.data.meshes.new('Traveller');mesh.from_pydata(verts,[],faces);mesh.update()
obj=bpy.data.objects.new('Coat',mesh);scene.collection.objects.link(obj);obj.parent=rig
for b,indices in groups.items():obj.vertex_groups.new(name=b).add(indices,1,'REPLACE')
obj.modifiers.new('Skin','ARMATURE').object=rig
for color in ['39252a','176663','b13e27','f1b84b','da9361','dda452','864228','3a4147']:
    m=bpy.data.materials.new(color);m.diffuse_color=tuple((v/255)**2.2 for v in bytes.fromhex(color))+(1,);mesh.materials.append(m)
for p,c in zip(mesh.polygons,colors):p.material_index=c
mesh.calc_loop_triangles();print('TRIS',len(mesh.loop_triangles),'BONES',len(parents))
assert len(mesh.loop_triangles)<=2000
rig.animation_data_create()
axis=Q((1,0,0),pi/2)
def clip(code,name,start,N):
    text=(root/f'assets/source/mocap/100style/Neutral_{code}.bvh').read_text()
    header,data=text.split('MOTION');names=re.findall(r'(?:ROOT|JOINT) (\w+)',header)
    assert set(re.findall('CHANNELS.*',header))=={'CHANNELS 6 Xposition Yposition Zposition Yrotation Xrotation Zrotation','CHANNELS 3 Yrotation Xrotation Zrotation'}
    rows=[list(map(float,l.split())) for l in data.strip().splitlines()[2+start:3+start+N:2]]
    a=bpy.data.actions.new(name);a.use_fake_user=True;rig.animation_data.action=a
    delta=V(rows[-1][:3])-V(rows[0][:3]);yaw=atan2(delta.x,delta.z) if code=='FW' else radians(10)
    print(name,'stride',delta.length)
    for i,row in enumerate(rows):
        t=i/(len(rows)-1);q={}
        for j,k in enumerate(names):
            y,x,z=[radians(row[l]+t*(rows[0][l]-rows[-1][l])) for l in range(3+j*3,6+j*3)]
            local=Q((0,1,0),y)@Q((1,0,0),x)@Q((0,0,1),z)
            pre={'Hips':None,'Chest':'Hips','Chest2':'Chest','Chest3':'Chest2','Chest4':'Chest3','Neck':'Chest4','Head':'Neck'}.get(k)
            for side in ('Left','Right'):
                if k.startswith(side):pre={'Hip':'Hips','Knee':side+'Hip','Ankle':side+'Knee','Toe':side+'Ankle','Collar':'Chest4','Shoulder':side+'Collar','Elbow':side+'Shoulder','Wrist':side+'Elbow'}[k[len(side):]]
            q[k]=(q[pre] if pre else Q((0,1,0),-yaw))@local
        shift=axis@Q((0,1,0),-yaw)@((V(row[:3])-V(rows[0][:3])-t*delta)*.01);shift.z=0
        rot={};pos={}
        for b,p in parents.items():
            r=axis@q[b]@axis.inverted()
            if b.endswith(('Shoulder','Elbow')):r=r@Q((0,1,0),(-1 if b.startswith('Left') else 1)*pi/2)
            rot[b]=r;head=arm.bones[b].head_local
            pos[b]=pos[p]+rot[p]@(head-arm.bones[p].head_local) if p else head+shift
            basis=arm.bones[b].matrix_local.to_quaternion();pb=rig.pose.bones[b]
            val=basis.inverted()@(rot[p].inverted()@r if p else r)@basis
            if i:val.make_compatible(pb.rotation_quaternion)
            pb.rotation_quaternion=val;pb.keyframe_insert('rotation_quaternion',frame=i+1)
        shift.z=-min((pos[b]+rot[b]@(V(verts[j])-arm.bones[b].head_local)).z for b in ('LeftAnkle','RightAnkle') for j in groups[b])
        pb=rig.pose.bones[H];pb.location=arm.bones[H].matrix_local.to_quaternion().inverted()@shift;pb.keyframe_insert('location',frame=i+1)
    for curve in a.fcurves:
        for k in curve.keyframe_points:k.interpolation='LINEAR'
clip('ID','Idle',572,186);clip('FW','Walk',601,80)
scene.frame_end=41;scene.frame_set(1)
bpy.ops.wm.save_as_mainfile(filepath=str(out/'merchant.blend'))
bpy.ops.export_scene.gltf(filepath=str(out/'merchant.glb'),export_animation_mode='ACTIONS',export_frame_range=False,export_force_sampling=True)
