"""python + Pillow. rig_sample.py 실행 후 도판 제작."""
from pathlib import Path
from PIL import Image,ImageDraw,ImageFont
import json
out=Path(__file__).resolve().parents[3]/'artifacts/asset-lizardfolk-20261215/rig';stage=out/'_stage'
g=json.loads((stage/'rig.json').read_text());names=g['names']
palette=['#ffbe55','#ff8458','#ffee86','#53e2f0','#46a2fe','#fd7dab','#d899ff','#b7ed5d','#40ebb3','#36b6ac','#ff685e','#ff98cc','#b39bff']
bg='#101b29';fg='#ecf5fe';dim='#97adc4'
def label(d,x,y,text,size,col=fg,anchor='lm'):
    d.text((x,y),text,font=ImageFont.truetype('C:/Windows/Fonts/malgunbd.ttf',size),fill=col,anchor=anchor)
def model(tag,n,weight=None):
    raw=Image.frombytes('RGBA',(n,n),(stage/(tag+'.raw')).read_bytes());mask=raw.getchannel('A');body=Image.new('RGB',(n,n),bg)
    if weight is None:body.paste(raw.convert('RGB'),mask=mask.point(lambda a:154 if a else 0))
    else:
        body.paste('#425264',(0,0,n,n),mask.point(lambda a:255 if a else 0))
        for i,c in enumerate(palette):
            if weight in (i,-1):body.paste(c,(0,0,n,n),mask.point(lambda a:255 if a==i+1 else 0))
    return body

def plate(tag,title=None):
    n=1152 if title else 640;W=1440 if title else 640;dx=(W-n)//2-int(.05*n);im=Image.new('RGB',(W,n),bg);im.paste(model(tag,n),(dx,0));d=ImageDraw.Draw(im)
    pts=[[(x+dx,y) for x,y in pair] for pair in g['frames'][tag]]
    if title:
        label(d,47,53,'FERN   /   '+title,32);label(d,W-45,54,'13 BONES     ·     IDLE  01',21,dim,'rm');d.line((45,95,526,95),'#32465d',2)
        label(d,45,1113,'컬러 막대  ·  실제 뼈      /      흰 선  ·  부모 연결      /      원  ·  회전 중심',21,dim)
        for side,seq in enumerate([[2,5,6,10,11,12],[3,1,4,0,7,8,9]]):
            for i in seq:
                a,b=pts[i];x,y=(a[0]+b[0])/2,(a[1]+b[1])/2
                yy={2:254,5:345,6:492,10:605,11:801,12:1010,3:298,1:402,4:493,0:564,7:648,8:801,9:1010}[i]
                edge=W-307 if side else 307;end=W-400 if side else 400
                d.line([(edge,yy),(end,yy),(x,y)],palette[i],2);label(d,edge+(18 if side else -18),yy,names[i],28,palette[i],'lm' if side else 'rm')
    for i,(a,b) in enumerate(pts):
        j=g['parent'][i]
        if j>=0:
            d.line((pts[j][0],a),bg,8 if title else 5);d.line((pts[j][0],a),'#dfedff',4 if title else 2)
    for i,(a,b) in enumerate(pts):
        w=(11 if title else 7)+(5 if tag=='Side' and i in (3,4,7,8,9) else 0);c=palette[i]
        d.line([a,b],bg,w+5);d.line([a,b],c,w);d.circle(b,w*.51,c);d.circle(a,w*.85,c,bg,2);d.circle(a,w*.31,bg)
    if not title:
        label(d,22,25,'FERN   /   '+('IDLE' if tag.startswith('Idle') else 'WALK'),19);label(d,618,25,'13 BONES',16,dim,'rm')
        im=im.resize((512,512),Image.Resampling.LANCZOS)
    return im
for tag,title in [('Front','FRONT'),('ThreeQuarter','THREE-QUARTER'),('Side','SIDE')]:plate(tag,title).save(out/(tag+'.png'))
for clip,num,ms in [('Idle',46,3100),('Walk',20,1333)]:
    frames=[plate(clip+str(i)) for i in range(num)]
    times=[round(i*ms/(num*10))*10 for i in range(num+1)]
    frames[0].save(out/(clip+'.gif'),save_all=True,append_images=frames[1:],duration=[b-a for a,b in zip(times,times[1:])],loop=0,disposal=2)
# 각 그룹을 정면과 후면에서 확인한다.
page=Image.new('RGB',(1960,2020),'#091320');d=ImageDraw.Draw(page);label(d,40,52,'FERN   /   SKIN WEIGHTS',36);label(d,1920,56,'13개 뼈     ·     정면 / 후면     ·     색상 = 가중치 1.0',24,dim,'rm')
for slot,i in enumerate([-1,0,1,2,5,6,3,4,10,11,12,7,8,9]):
    x=30+(slot%4)*480;y=110+(slot//4)*475
    d.rounded_rectangle((x,y,x+461,y+458),15,bg);label(d,x+20,y+38,'전체' if i==-1 else names[i],26,fg if i==-1 else palette[i]);label(d,x+441,y+39,str(sum(g['count']) if i==-1 else g['count'][i])+' verts',18,dim,'rm')
    for k,tag in enumerate(['Front','Back']):
        chip=model(tag,1152,i).crop((367 if not k else 189,64,1077 if not k else 899,1110)).resize((224,330),Image.Resampling.LANCZOS);page.paste(chip,(x+6+225*k,y+92))
x=1015;y=1610
for j,line in enumerate(['모든 정점은 뼈 하나에만 고정','Hips    /    꼬리 · 치마 · 허리띠','Head    /    얼굴 · 긴 머리 · 볏','Elbow    /    팔뚝부터 손까지','회색은 해당 뼈의 영향을 받지 않는 부분입니다.']):label(d,x,y+j*67,line,29 if not j else 24,fg if not j else dim)
page.save(out/'Weights.png');page.resize((784,808)).save(stage/'grid.png')
print(sum(g['count']),g['contacts']['LeftAnkle/RightAnkle'])
for f in out.glob('*.gif'):
    im=Image.open(f);print(f.name,im.n_frames);im.seek(5);im.convert('RGB').save(stage/(f.stem+'.png'))
