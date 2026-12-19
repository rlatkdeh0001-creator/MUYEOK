
from PIL import Image, ImageDraw, ImageFont
A="D:/project/muyeok-asset-15kc/artifacts/lizardfolk-rigged15k-claude-20261217/pixel/"
f=ImageFont.truetype("C:/Windows/Fonts/malgunbd.ttf",22)
tags=[("지금(약 6등신)","p64"),("시안1 약 3등신","p64_c1"),("시안2 약 2.5등신","p64_c2"),("시안3 약 2등신","p64_c3")]
S=4; W=Image.new("RGBA",(64*S*4,64*S*2+40),(120,150,90,255)); d=ImageDraw.Draw(W)
for k,(t,dd) in enumerate(tags):
    for r,fn in enumerate(["walk_S_02.png","walk_E_02.png"]):
        im=Image.open(A+dd+"/"+fn).convert("RGBA").resize((64*S,64*S),Image.NEAREST); W.alpha_composite(im,(k*64*S,40+r*64*S))
    d.text((k*64*S+10,6),t,font=f,fill=(255,255,240))
W.save(A+"chibi_compare.png")
