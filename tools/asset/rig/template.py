"""Blender 4.3.2. +X 왼손, -Y 정면, +Z 위. 내보낼 때 한 번만 축 변환."""
import bpy,json
from mathutils import Vector as V
from math import pi,sin,cos
from pathlib import Path
here=Path(__file__).resolve().parent;base=here.parents[2];out=base/'assets/characters/rig_template';out.mkdir(exist_ok=True,parents=True)
assert not any((out/('rig_template.'+e)).exists() for e in ('glb','blend'))
bpy.ops.wm.read_factory_settings(use_empty=True);scene=bpy.context.scene
parents=json.loads((here/'profile.json').read_text());bones={};chains={};paths={}
def bone(n,a,b,p=None):
    bones[n]=(V(a),V(b))
    if p:parents[n]=p
for n,z,h in [('Root',0,.1),('Hips',.88,.98),('Spine',.98,1.09),('Chest',1.09,1.21),('UpperChest',1.21,1.33),('Neck',1.33,1.408),('Head',1.408,1.635)]:bone(n,(0,0,z),(0,0,h))
bone('Jaw',(0,-.047,1.442),(0,-.1,1.411))
sides=[('Left',1),('Right',-1)]
for s,d in sides:
    bone(s+'Eye',(.051*d,-.111,1.499),(.051*d,-.14,1.499))
    for n,x,y in [('Shoulder',.039,.176),('UpperArm',.176,.435),('LowerArm',.435,.669),('Hand',.669,.745)]:
        bone(s+n,(x*d,0,1.29),(y*d,0,1.29))
        if n.endswith('Arm'):bone(s+n+'Twist',((x*.4+y*.6)*d,0,1.29),(y*d,0,1.29),s+n)
    for j,name in enumerate(['Thumb','Index','Middle','Ring','Little']):
        x=.69 if not j else .738;y=(j-2.5)*.019;ds=[.023,.024,.025,.023,.018][j]
        for k in (['Metacarpal','Proximal','Distal'] if j==0 else ['Proximal','Intermediate','Distal']):
            dy=-.013 if not j else (j-2.5)*.001
            bone(s+name+k,(x*d,y,1.29),((x+ds)*d,y+dy,1.29));x+=ds;y+=dy
    for n,y,z,y2,z2 in [('UpperLeg',0,.88,-.014,.48),('LowerLeg',-.014,.48,0,.095),('Foot',0,.095,-.119,.04),('Toes',-.119,.04,-.188,.04)]:bone(s+n,(d*.093,y,z),(d*.093,y2,z2))
assert set(bones)==set(parents)
def chain(label,p,points):
    paths[label]=list(map(V,points));seq=[]
    for i,(a,b) in enumerate(zip(points,points[1:])):
        n=label+str(i+1);bone(n,a,b,p);p=n;seq.append(n)
    chains[label]=seq
chain('Fringe','Head',[(0,-.062,1.641),(.033,-.116,1.609),(.055,-.145,1.55),(.043,-.15,1.511)])
for s,d in sides:
    chain('Lock'+s,'Head',[(.109*d,-.046,1.57),(.146*d,-.055,1.469),(.147*d,-.095,1.38),(.152*d,-.139,1.283),(.144*d,-.162,1.208)])
    chain('Fall'+s,'Head',[(.064*d,.081,1.599),(.083*d,.13,1.479),(.09*d,.169,1.343),(.108*d,.186,1.212),(.126*d,.21,1.082),(.105*d,.234,.977)])
for j in range(8):
    a=j*pi/4;chain('Pleat'+str(j)+'_','Hips',[(w*sin(a),-h*cos(a),z) for w,h,z in [(.143,.117,.947),(.197,.167,.848),(.241,.204,.754),(.278,.237,.657)]])
chain('Tail','Hips',[(0,.092,.909),(0,.27,.882),(.039,.393,.775),(.106,.474,.641),(.181,.55,.496),(.245,.655,.359),(.262,.777,.27)])
chain('Crest','Head',[(0,.016,1.627),(0,.062,1.704),(.012,.13,1.738)])
arm=bpy.data.armatures.new('R0');rig=bpy.data.objects.new('R0',arm);scene.collection.objects.link(rig);bpy.context.view_layer.objects.active=rig;rig.select_set(True);bpy.ops.object.mode_set(mode='EDIT')
for n,(a,b) in bones.items():
    e=arm.edit_bones.new(n);e.head=a;e.tail=b
for n,p in parents.items():
    if p:arm.edit_bones[n].parent=arm.edit_bones[p]
bpy.ops.object.mode_set(mode='OBJECT')
verts=[];faces=[];weights=[];colors=[];parts=[]
def mix(x,stops):
    for (a,i),(b,j) in zip(stops,stops[1:]):
        if x<=b:
            if i==j:return {i:1}
            t=max(0,(x-a)/(b-a));t=t*t*(3-2*t);return {i:1-t,j:t}
    return {stops[-1][1]:1}
def loft(part,c,rows,fn,axis='Z',steps=4,N=36,cap=True):
    # Catmull-Rom  단면 중심, 폭, 깊이

    start=len(verts);prev=None
    for i in range((len(rows)-1)*steps+1):
        j=min(i//steps,len(rows)-2);t=i/steps-j
        def interp(a,b,c,d):return b+.5*t*(c-a+t*(2*a-5*b+4*c-d+t*(3*b-3*c+d-a)))
        x,y,z,w,h=[interp(*q) for q in zip(rows[max(0,j-1)],rows[j],rows[j+1],rows[min(j+2,len(rows)-1)])]
        k=len(verts)
        for l in range(N):
            a=2*pi*l/N;u=w*sin(a);v=-h*cos(a)
            if axis=='Z':p=(x+u,y+v,z)
            elif axis=='X':p=(x,y+u,z+v)
            elif axis=='Y':p=(x+u,y,z-v)
            else:
                tangent=(V(rows[j+1][:3])-V(rows[j][:3])).normalized();right=tangent.cross(V((0,1,0))).normalized();up=tangent.cross(right);p=V((x,y,z))+right*u+up*v
            verts.append(tuple(p));weights.append(fn(*p,i/steps,l/N));colors.append(c);parts.append(part)
            if prev is not None:
                m=(l+1)%N;faces.append((prev+l,prev+m,k+m,k+l))
        prev=k
    if cap:faces.extend([tuple(reversed(range(start,start+N))),tuple(range(prev,prev+N))])
def body(n,c,rows,stops,x=0,N=40):loft(n,c,[(x,*r) for r in rows],lambda x,y,z,t,a:mix(z,stops),N=N)
blue='336581';navy='203854';teal='259b95';sand='edb77a';skin='ffe0c8';hair='235568';silk='82b8be'
spine=[(.912,'Hips'),(1.015,'Spine'),(1.129,'Chest'),(1.244,'UpperChest'),(1.317,'UpperChest'),(1.373,'Neck'),(1.44,'Head')]
body('Body',blue,[(0,.82,.086,.073),(0,.873,.144,.103),(0,.938,.135,.104),(0,1.013,.111,.084),(0,1.096,.12,.092),(-.012,1.193,.155,.119),(0,1.259,.174,.106),(0,1.301,.158,.084),(0,1.333,.079,.062),(0,1.346,.049,.05)],spine,N=64)
body('Neck',skin,[(0,1.31,.053,.055),(0,1.379,.046,.048),(0,1.46,.056,.053)],spine)
body('Head',skin,[(-.065,1.382,.01,.011),(-.042,1.4,.065,.071),(-.019,1.447,.112,.108),(0,1.521,.131,.132),(.004,1.59,.111,.112),(0,1.636,.04,.042)],[(0,'Head')],N=64)
body('Cap',hair,[(.073,1.393,.083,.049),(.073,1.475,.134,.084),(.05,1.547,.144,.115),(.005,1.595,.132,.134),(0,1.644,.085,.078),(0,1.66,.015,.015)],[(0,'Head')],N=64)
body('Sash',sand,[(0,.936,.148,.125),(0,.953,.146,.122),(0,.976,.135,.108)],[(0,'Hips')])
for s,d in sides:
    armw=[(.091,s+'Shoulder'),(.149,s+'Shoulder'),(.203,s+'UpperArm'),(.355,s+'UpperArmTwist'),(.394,s+'UpperArm'),(.475,s+'LowerArm'),(.607,s+'LowerArmTwist'),(.637,s+'LowerArm'),(.697,s+'Hand')]
    rows=[(.119,.033),(.16,.064),(.201,.071),(.247,.059),(.35,.047),(.42,.04),(.452,.041),(.5,.045),(.591,.034),(.664,.025),(.7,.038),(.737,.037),(.75,.025)]
    if d<0:rows.reverse()
    loft('Arm',silk,[(x*d,0,1.29,r,r if x<.69 else .019) for x,r in rows],lambda x,y,z,t,a:mix(abs(x),armw),'X')
    for name in ['Thumb','Index','Middle','Ring','Little']:
        seq=[n for n in bones if n.startswith(s+name)];ps=[bones[n][0] for n in seq]+[bones[seq[-1]][1]]
        if d<0:ps.reverse();seq.reverse()
        loft('Finger',silk,[(*p,.009 if i in (1,2) else .007,.01 if i in (1,2) else .008) for i,p in enumerate(ps)],lambda x,y,z,t,a:mix(t,[(.35,seq[0]),(1.45,seq[1]),(2.55,seq[2])]),'X',3,12)
    legs=[(.047,s+'Foot'),(.138,s+'LowerLeg'),(.427,s+'LowerLeg'),(.536,s+'UpperLeg'),(.761,s+'UpperLeg'),(.881,'Hips')]
    body('Leg',navy,[(0,.057,.031,.037),(0,.11,.036,.04),(.015,.272,.059,.065),(.008,.351,.061,.068),(-.01,.443,.049,.057),(-.013,.48,.052,.058),(0,.529,.056,.065),(0,.698,.081,.089),(0,.802,.068,.079),(0,.872,.053,.066),(0,.919,.049,.055)],legs,.093*d)
    loft('Shoe',teal,[(d*.093,y,z,w,h) for y,z,w,h in [(-.188,.031,.014,.013),(-.165,.034,.047,.03),(-.117,.037,.054,.036),(-.049,.053,.049,.052),(0,.059,.044,.059),(.045,.05,.032,.043)]],lambda x,y,z,t,a:mix(y,[(-.156,s+'Toes'),(-.081,s+'Foot')]),'Y')
def pleats(x,y,z,t,a):
    u=a*8;j=int(u);w=u-j;r={}
    for k,f in [(j,1-w),((j+1)%8,w)]:
        for n,v in mix(t,[(0,'Hips'),(.8,'Pleat%d_1'%k),(1.36,'Pleat%d_2'%k),(2.51,'Pleat%d_3'%k)]).items():r[n]=r.get(n,0)+v*f
    return r
loft('Skirt',teal,[(0,0,z,w,h) for z,w,h in [(.947,.146,.121),(.848,.213,.179),(.754,.242,.205),(.657,.28,.238)]],pleats,steps=8,N=96,cap=False)
for name,seq in chains.items():
    if name.startswith('Pleat'):continue
    w=.074 if name.startswith('Fall') else .081 if name=='Tail' else .035
    loft(name,sand if name=='Crest' else teal if name=='Tail' else hair,[(*p,w*(1-.94*(i/len(seq))**2),w*.72*(1-.94*(i/len(seq))**2)) for i,p in enumerate(paths[name])],lambda x,y,z,t,a:mix(t,[(0,parents[seq[0]])]+[(i+.41,n) for i,n in enumerate(seq)]),'PATH',6,28)
mesh=bpy.data.meshes.new('Body');mesh.from_pydata(verts,[],faces);mesh.update();obj=bpy.data.objects.new('Body',mesh);scene.collection.objects.link(obj);obj.parent=rig;obj.modifiers.new('Skin','ARMATURE').object=rig
for n in bones:obj.vertex_groups.new(name=n)
for i,ws in enumerate(weights):
    assert abs(sum(ws.values())-1)<1e-5 and len(ws)<=4
    for n,v in ws.items():
        if v>0:obj.vertex_groups[n].add([i],v,'REPLACE')
import bmesh
bm=bmesh.new();bm.from_mesh(mesh);bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces));bm.to_mesh(mesh);bm.free()
for p in mesh.polygons:p.use_smooth=True
atr=mesh.color_attributes.new(name='Tint',type='BYTE_COLOR',domain='POINT')
for val,c in zip(atr.data,colors):val.color_srgb=tuple(x/255 for x in bytes.fromhex(c))+(1,)
m=bpy.data.materials.new('Tint');m.use_nodes=True;node=m.node_tree.nodes.new('ShaderNodeVertexColor');node.layer_name='Tint';bs=m.node_tree.nodes.get('Principled BSDF');bs.inputs['Roughness'].default_value=.86;m.node_tree.links.new(node.outputs[0],bs.inputs['Base Color']);mesh.materials.append(m)
mesh.calc_loop_triangles();print('STATS',len(verts),len(mesh.loop_triangles),len(bones),len(chains),sum(len([w for w in ws.values() if w>0])>1 for ws in weights))
(out/'layout.json').write_text(json.dumps(dict(chains=chains,bones={n:[list(a),list(b)] for n,(a,b) in bones.items()},parents=parents),indent=1))
bpy.ops.wm.save_as_mainfile(filepath=str(out/'rig_template.blend'))
bpy.ops.export_scene.gltf(filepath=str(out/'rig_template.glb'),export_animations=False)