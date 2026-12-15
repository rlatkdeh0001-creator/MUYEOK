from pathlib import Path
import json
from PIL import Image,ImageDraw,ImageFont
root=Path(__file__).resolve().parents[3];d=root/'artifacts/rig-template-r0-20261215';st=d/'_stage'
proj=json.loads((st/'projections.json').read_text());layout=json.loads((root/'assets/characters/rig_template/layout.json').read_text())
def label(draw,x,y,text,size=18,color='white',anchor='lm'):
    draw.text((x,y),text,font=ImageFont.truetype('C:/Windows/Fonts/malgunbd.ttf',size),fill=color,anchor=anchor)
def load(n):return Image.open(d/(n+'.png')).convert('RGB')
for names,title,cols in [(['Before','After'],'Compare',2),(['_stage/W0','_stage/W1'],'Weights',2),(['Lift','Elbow','Knee','Squat','Twist','Look'],'Poses',3)]:
    im=Image.new('RGB',(900*cols,850*(len(names)//cols)),'#152638');draw=ImageDraw.Draw(im)
    for i,n in enumerate(names):
        x=i%cols*900;y=i//cols*850;im.paste(load(n),(x,y+50));label(draw,x+24,y+24,{'Before':'01    기존 13뼈 · 대기','After':'02    전사 후 113뼈 · 팔 내림','_stage/W0':'정면    /    뼈 색상 혼합','_stage/W1':'후면    /    뼈 색상 혼합'}.get(n,n),22)
    im.save(d/(title+'.png'));im.resize((im.width//2,im.height//2)).save(st/(title+'.jpg'))
for tag,bones in proj.items():
    im=Image.new('RGB',(2080,1860),'#102030');a=load(tag).resize((1800,1600));im.paste(Image.blend(Image.new('RGB',a.size,'#102030'),a,.45),(140,130));draw=ImageDraw.Draw(im)
    label(draw,38,52,tag.split('/')[-1].upper()+'   /   113 BONES',32);label(draw,2040,52,'01     HUMANOID       /       02     TWIST       /       03     SPRING',21,'#91bdcd','rm')
    pts={k:[(140+x*2,130+y*2) for x,y in p] for k,p in bones.items()}
    def col(n):
        if 'Twist' in n:return '#ff8091'
        if n.endswith(tuple('0123456789')):return '#ffcc59'
        return '#80e4ff' if n.startswith('Left') else '#92f2bd' if n.startswith('Right') else '#ffffff'
    rows=sorted(pts,key=lambda n:pts[n][0][0]);left=rows[:56]
    for side,group in enumerate([left,rows[56:]]):
        for j,n in enumerate(sorted(group,key=lambda n:sum(y for x,y in pts[n]))):
            x=1744 if side else 336;y=113+29*j;xx,yy=pts[n][0];shade=col(n)
            draw.line([(x,y),(x+(-40 if side else 40),y),(xx,yy)],tuple(int(shade[i:i+2],16)//2 for i in (1,3,5)),1)
            label(draw,x+(9 if side else -9),y,n,19,shade,'lm' if side else 'rm')
    for n,(a,b) in pts.items():
        draw.line([a,b],'#081420',9);draw.line([a,b],col(n),5);draw.circle(a,5,col(n),'#13243d',1)
    im.save(d/(tag.split('/')[-1]+'.png'));im.resize((832,744)).save(st/(tag.split('/')[-1]+'.jpg'))
