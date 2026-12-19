
from PIL import Image, ImageDraw, ImageFont
O="D:/project/muyeok-tools/mock2d/out/"
ims=[("A 지금 3D 지도","D:/project/muyeok-early/artifacts/playtest-early-20261216/captures/near.png"),
     ("B 쿼터뷰 도트 타일 (지형 높이 반영)",O+"map_B_iso_pixel.png"),
     ("C 손그림 지도 + 도트 행상",O+"map_C_painted.png")]
f=ImageFont.truetype("C:/Windows/Fonts/malgunbd.ttf",30)
W=Image.new("RGB",(1280,3*(720+50)),(24,26,30)); d=ImageDraw.Draw(W)
for k,(t,pth) in enumerate(ims):
    im=Image.open(pth).convert("RGB").resize((1280,720),Image.LANCZOS if k==0 else Image.NEAREST)
    W.paste(im,(0,k*770+50)); d.text((14,k*770+6),t,font=f,fill=(240,230,200))
W.save(O+"map_compare.png")
