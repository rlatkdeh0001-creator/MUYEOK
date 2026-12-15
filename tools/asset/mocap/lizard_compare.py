from PIL import Image
from pathlib import Path
base=Path(__file__).resolve().parents[3]
d=base/'artifacts/asset-lizardfolk-20261215'
im=Image.open(d/'Idle000.png').convert('RGB')
for name,x in [('Front',0),('ThreeQuarter',530),('Side',1024)]:
    im.crop((x,0,min(x+492,1440),640)).save(d/(name+'.png'))
ref=Image.open(base/'assets/reference/lizardfolk_girl/front.png').convert('RGB').crop((687,339,1239,1075)).resize((480,640),Image.Resampling.LANCZOS)
canvas=Image.new('RGB',(960,640));canvas.paste(ref);canvas.paste(im.crop((30,0,510,640)),(480,0));canvas.save(d/'Compare.png')
