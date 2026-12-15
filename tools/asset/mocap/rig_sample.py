"""Blender: 읽기 전용 포즈 평가, 직교 투영과 깊이 검사."""
from pathlib import Path
import bpy, json, numpy as np
from mathutils.bvhtree import BVHTree
from math import sin,cos
base=Path(__file__).resolve().parents[3]
bpy.ops.wm.open_mainfile(filepath=str(base/'assets/characters/lizardfolk_girl/lizardfolk_girl.blend'),load_ui=False)
stage=base/'artifacts/asset-lizardfolk-20261215/rig/_stage';stage.mkdir(parents=True,exist_ok=True)
rig=bpy.data.objects['Fern'];obj=bpy.data.objects['FernMesh'];scene=bpy.context.scene
names=[b.name for b in rig.pose.bones];assert len(names)==13
parent=[names.index(b.parent.name) if b.parent else -1 for b in rig.pose.bones]
assert all(len(v.groups)==1 and v.groups[0].weight==1 for v in obj.data.vertices)
ids=np.array([names.index(obj.vertex_groups[v.groups[0].group].name) for v in obj.data.vertices]);count=np.bincount(ids)
obj.data.calc_loop_triangles();tris=np.array([t.vertices[:] for t in obj.data.loop_triangles]);group=ids[tris[:,0]];assert (ids[tris]==group[:,None]).all()
colors=np.array([obj.data.color_attributes['Tint'].data[t.loops[0]].color_srgb[:3] for t in obj.data.loop_triangles])
info=dict(names=names,parent=parent,count=count.tolist(),frames={},contacts={})
# 평행 투영 좌표는 모델 내부 단위. 앞이 -Y.
def raster(points,angle,N,tag):
    m=np.array([[cos(angle),sin(angle),0],[0,0,-1],[sin(angle),-cos(angle),0]])
    v=points@m.T;v[:,:2]=v[:,:2]*(N/2.32)+[N*.55,N*.94]
    z=np.full((N,N),-np.inf);buf=np.full((N,N),-1,np.int32)
    for j,((x,y,d),(x1,y1,d1),(x2,y2,d2)) in enumerate(v[tris]):
        l=max(0,int(min(x,x1,x2)));r=min(N,int(max(x,x1,x2))+1);u=max(0,int(min(y,y1,y2)));b=min(N,int(max(y,y1,y2))+1)
        dx=x1-x;dy=y1-y;ex=x2-x;ey=y2-y;den=dx*ey-dy*ex
        if abs(den)<1e-7 or l>=r or u>=b:continue
        X=np.arange(l,r)-x;Y=np.arange(u,b)[:,None]-y
        a=(X*ey-Y*ex)/den;c=(dx*Y-dy*X)/den;dep=d+a*(d1-d)+c*(d2-d);part=z[u:b,l:r]
        mask=(a>=0)&(c>=0)&(a+c<=1)&(dep>part);part[mask]=dep[mask];buf[u:b,l:r][mask]=j
    face=points[tris];nor=np.cross(face[:,1]-face[:,0],face[:,2]-face[:,0]);nor/=np.maximum(1e-9,np.linalg.norm(nor,axis=1)[:,None]);light=.71+.31*np.abs(nor@np.array([-.42,-.65,.63]))
    pic=np.zeros((N,N,4),np.uint8);pic[:,:,:3]=np.clip(colors*light[:,None]*255,0,255)[buf];pic[:,:,3]=np.where(buf<0,0,group[buf]+1)
    (stage/(tag+'.raw')).write_bytes(pic.tobytes())
    joints=np.array([[tuple(b.head),tuple(b.tail)] for b in rig.pose.bones])@m.T
    return (joints[:,:,:2]*(N/2.32)+[N*.55,N*.94]).round(3).tolist()
for clip,L in [('Idle',46),('Walk',20)]:
    act=bpy.data.actions[clip];rig.animation_data.action=act;start,end=act.frame_range
    for i in range(L):
        t=start+(end-start)*i/L;scene.frame_set(int(t),subframe=t-int(t));me=obj.evaluated_get(bpy.context.evaluated_depsgraph_get()).data
        points=np.array([v.co[:] for v in me.vertices]);tag=clip+str(i)
        trees=[BVHTree.FromPolygons(points.tolist(),tris[group==j].tolist(),all_triangles=True) for j in range(len(names))]
        for j,a in enumerate(trees):
            for k in range(j):
                if a.overlap(trees[k]):info['contacts'].setdefault(names[k]+'/'+names[j],[]).append(tag)
        if tag=='Idle0':
            for label,angle in [('Front',0),('Side',-1.57079633),('ThreeQuarter',.72),('Back',3.14159265)]:
                info['frames'][label]=raster(points,angle,1152,label)
        info['frames'][tag]=raster(points,-.74,640,tag)
(stage/'rig.json').write_text(json.dumps(info));print(names,count);print({k:len(v) for k,v in info['contacts'].items()})
