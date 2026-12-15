"""Blender -b -P bind.py [-- model.blend Body landmarks.json new_name]
landmarks: T자, 미터, Blender 월드 좌표 {뼈:[[head],[tail]]}. 생략 시 로컬 시연.
"""
import sys,json,bpy
from mathutils import Vector as V,Matrix
from math import pi
from pathlib import Path
base=Path(__file__).resolve().parents[3];out=base/'assets/characters/rig_template';d=base/'artifacts/rig-template-r0-20261215'
args=sys.argv[sys.argv.index('--')+1:] if '--' in sys.argv else []
if args:path,model,landmarks,name=args
else:path=out.parent/'lizardfolk_girl/lizardfolk_girl.blend';model='FernMesh';name='demo'
assert name.isidentifier() and not (out/(name+'.glb')).exists() and not (out/(name+'.blend')).exists()
bpy.ops.wm.open_mainfile(filepath=str(out/'rig_template.blend'),load_ui=False)
rig=bpy.data.objects['R0'];src=bpy.data.objects['Body'];scene=bpy.context.scene
with bpy.data.libraries.load(str(path),link=False) as (a,b):
    assert model in a.objects;b.objects=[model]
target=b.objects[0];scene.collection.objects.link(target);me=target.data
if args:
    fit=json.loads(Path(landmarks).read_text());me.transform(target.matrix_world)
else:
    # 원본의 팔 내린 기준 자세를 T자로 정렬하고 원래 관절 중심으로 맞춘다.
    for v in me.vertices:
        group=target.vertex_groups[v.groups[0].group].name
        if group.endswith(('Shoulder','Elbow')):
            sign=1 if group.startswith('Left') else -1;center=V((sign*.211,0,1.46));v.co=center+Matrix.Rotation(-sign*pi/2,3,'Y')@(v.co-center)
        v.co*=.75
    fit={}
    def scale(p):return [p.x*.91,p.y*.91,p.z*.83+.004]
    for bone in rig.data.bones:fit[bone.name]=[scale(bone.head_local),scale(bone.tail_local)]
    for s,sign in [('Left',1),('Right',-1)]:
        for n,a,b in [('UpperArm',.211,.521),('LowerArm',.521,.785),('Hand',.785,.895)]:
            fit[s+n]=[[sign*x*.75,0,1.095] for x in (a,b)]
            if n!='Hand':fit[s+n+'Twist']=[[sign*x*.75,0,1.095] for x in (a*.4+b*.6,b)]
        fit[s+'Shoulder'][1]=fit[s+'UpperArm'][0]
        for n,a,b in [('UpperLeg',.98,.543),('LowerLeg',.543,.111)]:fit[s+n]=[[sign*.107*.75,0,x*.75] for x in (a,b)]
        fit[s+'Foot'][0]=fit[s+'LowerLeg'][1]
    for j,(a,b) in enumerate(zip([(0,.074,.97),(.05,.246,.838),(.184,.374,.726),(.372,.467,.663),(.563,.694,.475),(.456,.807,.269)],[(.05,.246,.838),(.184,.374,.726),(.372,.467,.663),(.563,.694,.475),(.456,.807,.269),(.406,.833,.17)])):fit['Tail'+str(j+1)]=[list(V(a)*.75),list(V(b)*.75)]
target.modifiers.clear();target.parent=None;target.matrix_world=Matrix.Identity(4);target.vertex_groups.clear();target.name='Attached'
assert set(fit)==set(rig.data.bones.keys())
# 각 뼈의 기준 좌표로 원본 몸을 워프해 가중치 전사 거리를 줄인다.
trans=[]
for g in src.vertex_groups:
    bn=rig.data.bones[g.name];a,b=map(V,fit[g.name]);q=bn.vector.rotation_difference(b-a);f=(b-a).length/bn.length
    trans.append((a,q,f,bn.head_local.copy()))
for v in src.data.vertices:
    pt=V()
    for g in v.groups:
        a,q,f,p=trans[g.group];pt+=(a+q@(v.co-p)*f)*g.weight
    v.co=pt
bpy.context.view_layer.objects.active=rig;bpy.ops.object.mode_set(mode='EDIT')
for e in rig.data.edit_bones:e.head,e.tail=fit[e.name]
bpy.ops.object.mode_set(mode='OBJECT');bpy.ops.object.select_all(action='DESELECT');target.select_set(True);bpy.context.view_layer.objects.active=target
for g in src.vertex_groups:target.vertex_groups.new(name=g.name)
mod=target.modifiers.new('Projection','DATA_TRANSFER');mod.object=src;mod.use_vert_data=True;mod.data_types_verts={'VGROUP_WEIGHTS'};mod.vert_mapping='POLYINTERP_NEAREST';mod.layers_vgroup_select_src='ALL';mod.layers_vgroup_select_dst='NAME'
bpy.context.view_layer.update();bpy.ops.object.modifier_apply(modifier=mod.name)
bpy.ops.object.vertex_group_limit_total(group_select_mode='ALL',limit=4);bpy.ops.object.vertex_group_normalize_all(lock_active=False)
counts=[len(v.groups) for v in me.vertices];assert min(counts)>0 and max(counts)<=4
from mathutils.bvhtree import BVHTree
tree=BVHTree.FromPolygons([v.co for v in src.data.vertices],[p.vertices[:] for p in src.data.polygons]);far=[v.index for v in me.vertices if tree.find_nearest(v.co)[3]>.035]
report={'vertices':len(counts),'mixed':sum(n>1 for n in counts),'max':max(counts),'over_35mm':len(far),'unused':[g.name for g in target.vertex_groups if not any(w.group==g.index and w.weight>.001 for v in me.vertices for w in v.groups)],'inspect_indices':far}
print('TRANSFER',str(report)[:330]);(d/(name+'_review.json')).write_text(json.dumps(report,indent=1))
src.parent=None;scene.collection.objects.unlink(src);target.parent=rig;target.modifiers.new('Skin','ARMATURE').object=rig
bpy.ops.wm.save_as_mainfile(filepath=str(out/(name+'.blend')));bpy.ops.export_scene.gltf(filepath=str(out/(name+'.glb')),export_animations=False)
