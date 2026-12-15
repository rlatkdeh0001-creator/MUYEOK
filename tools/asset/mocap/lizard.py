"""Blender 4.3.2: 행상인의 뼈대와 Action을 그대로 사용한다."""
from pathlib import Path
from math import sin,cos,pi,radians
from mathutils import Vector as V, Matrix
import bpy
root=Path(__file__).resolve().parents[3]
out=root/'assets/characters/lizardfolk_girl'
out.mkdir(parents=True,exist_ok=True)
assert not list(out.glob('*.blend')) and not list(out.glob('*.glb'))
bpy.ops.wm.open_mainfile(filepath=str(out.parent/'merchant/merchant.blend'),load_ui=False)
rig=bpy.data.objects['Merchant']
scene=bpy.context.scene
bpy.data.objects['Coat'].parent=None
scene.collection.objects.unlink(bpy.data.objects['Coat'])
rig.name='Fern';rig.scale=(.75,)*3
assert len(rig.data.bones)==13 and set(bpy.data.actions.keys())=={'Idle','Walk'}
H,C,F='Hips','Chest4','Head'
vs=[];fs=[];cs=[];groups={}
ink,hide,tan,light,cloth,pants,skin,green,jade,mint,lime,red,gold,white,amber,rose='301f26 704334 aa704c d69561 f4dfc2 dfc9a5 ffd1ae 24594b 428764 6aaa75 b1cf65 b12b37 ffd067 fff6df d7831d e89174'.split()
def face(c,*ix):fs.append(ix);cs.append(c)
def add(b,points):
    start=len(vs);vs.extend(map(V,points));groups.setdefault(b,[]).extend(range(start,len(vs)));return start

def tube(b,c,rows,n=6,pleat=False):
    for i,(x,y,z,w,h) in enumerate(rows):
        pts=[]
        for j in range(n):
            a=2*pi*j/n;f=.89 if pleat and j%2 else 1
            pts.append((x+w*sin(a)*f,y-h*cos(a)*f,z))
        k=add(b,pts)
        if not i:
            if b in (H,F) or b.endswith("Ankle") or c==cloth:face(c,*reversed(range(k,k+n)))
        else:
            for j in range(n):
                u=k+j;v=k+(j+1)%n;face(c,u-n,v-n,v,u)
    if b==F or b.endswith("Shoulder") or c==hide:face(c,*range(k,k+n))
def ring(b,c,x,y,*rows,n=6):tube(b,c,[(x,y,*r) for r in rows],n)
def line(b,c,*pts):
    for i,(x,y,z,w) in enumerate(pts):
        k=add(b,[(x-w,y,z),(x+w,y,z)])
        if i:face(c,k-2,k-1,k+1,k)
def oval(b,c,x,y,z,w,h,n=8):
    k=add(b,[(x+w*cos(j*2*pi/n),y,z+h*sin(j*2*pi/n)) for j in range(n)])
    face(c,*range(k,k+n))
# 긴 부츠와 접힌 깃, 크림색 소매, 겹가죽 어깨
for d,s in [(-1,'Right'),(1,'Left')]:
    a,k,t,u,e=[s+p for p in ('Ankle','Knee','Hip','Shoulder','Elbow')];x=.107*d;r=.217*d
    ring(a,ink,x,-.071,(0,.086,.159),(.028,.087,.16))
    tube(a,hide,[(x,-.071,.023,.087,.16),(x,-.074,.078,.084,.154),(x,-.021,.135,.069,.079),(x,0,.163,.065,.067)])
    ring(k,tan,x,0,(.08,.068,.078),(.18,.061,.061),(.39,.085,.086),(.435,.091,.092))
    for z,w in [(.146,.073),(.402,.096)]:ring(k,hide,x,0,(z,w,w),(z+.029,w,w))
    ring(k,hide,x,0,(.398,.101,.104),(.484,.096,.094))
    ring(k,tan,x,0,(.454,.102,.101),(.486,.101,.099))
    ring(k,pants,x,0,(.45,.077,.079),(.507,.089,.088),(.578,.073,.075))
    ring(t,pants,x,0,(.495,.073,.08),(.558,.08,.082),(.813,.09,.096),(.955,.061,.069))
    ring(u,skin,r,0,(1.105,.052,.056),(1.37,.065,.063))
    ring(u,cloth,r,0,(1.217,.084,.094),(1.259,.087,.095),(1.392,.071,.081))
    ring(u,hide,r,0,(1.299,.092,.099),(1.42,.109,.122))
    ring(u,tan,r,0,(1.32,.096,.105),(1.387,.1,.109))
    ring(u,hide,r,0,(1.373,.116,.138),(1.414,.119,.141))
    ring(u,tan,r,0,(1.397,.12,.143),(1.49,.093,.107),(1.525,.047,.062))
    oval(u,gold,r,-.144,1.415,.011,.011,6)
    ring(e,skin,r,0,(.765,.029,.034),(.813,.049,.054),(.888,.036,.039),(1.18,.056,.061))
    ring(e,hide,r,0,(.866,.055,.058),(1.077,.073,.078))
    ring(e,tan,r,0,(.896,.058,.061),(1.051,.074,.08))
    line(e,light,(r,-.062,.9,.008),(r,-.081,1.045,.01))
# 복장
ring(C,skin,0,0,(1.383,.084,.085),(1.61,.077,.076))
ring(C,cloth,0,0,(1.327,.188,.135),(1.449,.196,.119),(1.493,.103,.093))
ring(C,hide,0,0,(1.025,.158,.119),(1.185,.161,.131),(1.301,.193,.16),(1.42,.186,.132),n=12)
ring(C,tan,0,0,(1.055,.16,.123),(1.187,.165,.135),(1.217,.17,.143),n=12)
ring(C,tan,0,0,(1.237,.184,.155),(1.316,.201,.171),(1.402,.191,.14),n=12)
for d in (-1,1):
    line(C,light,(0,-.16,1.369,.008),(.114*d,-.123,1.42,.011),(.151*d,-.09,1.474,.01))
    oval(C,gold,d*.117,-.138,1.417,.012,.012,6)
tube(H,cloth,[(0,0,.765,.268,.218),(0,0,.817,.254,.208),(0,0,1.013,.177,.146)],24,True)
ring(H,hide,0,0,(.972,.202,.163),(1.061,.177,.142),n=12)
ring(H,red,0,0,(1.01,.193,.163),(1.043,.19,.156),(1.087,.172,.145),n=12)
for col,y,off in [(gold,0,0),(red,-.007,.016)]:
    line(H,col,(-.129,-.207+y,.8+off,.003),(-.128,-.207+y,.844+off,.061-off*.5),(-.092,-.176+y,.985,.048),(-.081,-.155+y,1.061,.032))
line(H,gold,(-.134,-.22,.845,.004),(-.105,-.22,.874,.01),(-.147,-.22,.903,.014),(-.127,-.22,.934,.012),(-.108,-.22,.922,.006))
# 등에서 한쪽으로 휘는 꼬리. 아래쪽 두 면은 연두색.
path=[(0,.074,.97,.115),(.05,.246,.838,.105),(.184,.374,.726,.092),(.372,.467,.663,.08),(.515,.582,.587,.067),(.563,.694,.475,.05),(.541,.767,.365,.036),(.456,.807,.269,.023),(.406,.833,.17,.003)]
for i,(*xyz,w) in enumerate(path):
    tangent=(V(path[min(i+1,len(path)-1)][:3])-V(path[max(i-1,0)][:3])).normalized();side=tangent.cross(V((0,0,1))).normalized();down=tangent.cross(side)
    k=add(H,[V(xyz)+w*(down*cos(j*pi/4)+side*sin(j*pi/4)) for j in range(8)])
    if i:
        for j in range(8):
            u=k+j;v=k+(j+1)%8;face(lime if j in (0,7) else jade if j in (3,4) else mint,u-8,v-8,v,u)
for x,y,z,w in path[1:6]:tube(H,mint,[(x,y,z+w*.7,w*.44,w*.62),(x+.022,y+.038,z+w*1.48,.002,.003)],4)
# 머리: 관절 기울기를 기준으로 눈과 앞머리가 정면을 보도록 조정
start=len(vs)
tube(F,skin,[(0,-.056,1.493,.033,.039),(0,-.032,1.536,.105,.103),(0,-.008,1.607,.146,.141),(0,0,1.734,.153,.15),(0,0,1.818,.094,.091)],12)
eye_start=len(vs)
for d in (-1,1):
    x=d*.066
    oval(F,ink,x,-.153,1.635,.044,.051,10);oval(F,white,x,-.155,1.629,.041,.045,10)
    oval(F,ink,x,-.157,1.632,.029,.045,10);oval(F,amber,x,-.159,1.624,.024,.035)
    oval(F,ink,x,-.161,1.636,.014,.026);oval(F,gold,x,-.162,1.601,.014,.006,6)
    oval(F,white,x-.01,-.164,1.654,.009,.012,7);oval(F,white,x+.011,-.164,1.611,.005,.005,5)
    line(F,ink,(x+.033*d,-.159,1.656,.009),(x+.05*d,-.157,1.684,.002))
    line(F,green,(x-.031*d,-.155,1.697,.003),(x+.008*d,-.155,1.712,.011),(x+.04*d,-.151,1.708,.002))
    oval(F,rose,d*.093,-.134,1.57,.019,.006)
oval(F,hide,0,-.146,1.546,.018,.003,7)
# 눈의 층을 얼굴 단면에 맞춰 측면에서 뜨지 않도록 한다.
for p in vs[eye_start:]:
    ax=abs(p.x)
    p.y+=.26*min(ax,.073)+max(0,ax-.073)*.92-.008
    if p.z<1.58:p.y-=.009
# 녹색 머리카락과 볏
ring(F,jade,0,.016,(1.71,.185,.184),(1.806,.161,.157),(1.88,.093,.099),(1.902,.027,.032),n=12)
ring(F,green,0,.103,(1.35,.137,.055),(1.562,.175,.109),(1.754,.177,.104),(1.835,.124,.072),n=10)
for j in range(-3,4):
    d=j/3
    tube(F,[jade,green,mint,jade,green,jade,mint][j+3],[(d*.311,.255,1.094+abs(d)*.143,.003,.003),(d*.219,.21,1.359,.059,.051),(d*.156,.154,1.589,.064,.071),(d*.137,.104,1.784,.056,.058),(d*.056,.042,1.876,.04,.043)],6)
for d in (-1,1):
    tube(F,jade,[(d*.112,-.145,1.351,.002,.003),(d*.164,-.11,1.502,.035,.043),(d*.164,-.05,1.669,.05,.079),(d*.141,-.035,1.788,.049,.079),(d*.063,0,1.876,.039,.062)],7)
    tube(F,mint,[(d*.278,.069,1.399,.002,.002),(d*.193,.047,1.523,.025,.035),(d*.168,.033,1.75,.032,.051),(d*.086,.026,1.851,.035,.049)],5)
for j,(x,end,z) in enumerate([(-.125,-.122,1.613),(-.081,-.112,1.681),(-.043,-.016,1.663),(.004,.034,1.629),(.052,.095,1.683),(.111,.147,1.62)]):
    y=-.184+2*x*x
    tube(F,jade if j%2 else mint,[(end,y-.008,z,.001,.001),(x,y,1.74,.045,.026),(x*.87,y+.03,1.811,.043,.026),(x*.38,-.048,1.89,.031,.024)],6)
    line(F,lime,(x,y-.029,1.763,.002),(x*.94,y-.021,1.778,.009),(x*.91,y-.017,1.79,.002))
for i in range(3):
    tube(F,lime,[(0,.021+i*.042,1.852,.039,.056),(.008,.055+i*.048,1.941-i*.019,.027,.05),(.02,.105+i*.053,2.006-i*.04,.002,.003)],6)
line(F,mint,(-.179,-.066,1.885,.001),(-.105,-.072,1.935,.013),(-.057,-.075,1.928,.015),(0,-.063,1.879,.01))
pivot=V((0,0,1.535))
for i in range(start,len(vs)):vs[i]=pivot+Matrix.Rotation(radians(-17),3,'X')@(vs[i]-pivot)
mesh=bpy.data.meshes.new('Fern');mesh.from_pydata(vs,[],fs);mesh.update();mesh.calc_loop_triangles()
print('TRIS',len(mesh.loop_triangles));assert len(mesh.loop_triangles)<=3000
obj=bpy.data.objects.new('FernMesh',mesh);scene.collection.objects.link(obj);obj.parent=rig
for b,indices in groups.items():obj.vertex_groups.new(name=b).add(indices,1,'REPLACE')
obj.modifiers.new('Skin','ARMATURE').object=rig
color=mesh.color_attributes.new(name='Tint',type='BYTE_COLOR',domain='CORNER')
for p,c in zip(mesh.polygons,cs):
    for j in p.loop_indices:color.data[j].color_srgb=tuple(x/255 for x in bytes.fromhex(c))+(1,)
m=bpy.data.materials.new('Pigment');m.use_nodes=True;m.use_backface_culling=False
node=m.node_tree.nodes.new('ShaderNodeVertexColor');node.layer_name='Tint'
bs=m.node_tree.nodes.get('Principled BSDF');bs.inputs['Roughness'].default_value=.92
m.node_tree.links.new(node.outputs[0],bs.inputs['Base Color']);mesh.materials.append(m)
rig.animation_data.action=bpy.data.actions['Idle'];scene.frame_set(1)
bpy.ops.wm.save_as_mainfile(filepath=str(out/'lizardfolk_girl.blend'))
bpy.ops.export_scene.gltf(filepath=str(out/'lizardfolk_girl.glb'),export_animation_mode='ACTIONS',export_frame_range=False,export_force_sampling=True)