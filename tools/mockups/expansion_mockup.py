# -*- coding: utf-8 -*-
"""확장 1단계(도시 12곳) 시안 (2026-12-11, 무역클로드). 게임 코드가 아니라 기획 시안 그림이다.

사용자 확정 2026-12-11: 1단계 12곳, 그렌츠슈타트는 마물 소재를 팔지 않음, 마물 소재는 3단계까지 뺌,
도시마다 교역품 3~4개(티엘 5개까지), 가공품은 원료가 있어야 만듦, 제국 안 지명은 독일식.
새 도시 6곳의 자리·이름·교역품·길은 초안이다. 바탕은 world_map_mockup.py 세계 지도 초안.
실행: PYTHONIOENCODING=utf-8 python tools/mockups/expansion_mockup.py
"""
import math
import sys
from pathlib import Path

from PIL import Image, ImageChops, ImageDraw

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent))
import world_map_mockup as wm  # noqa: E402

tm = wm.tm
W, H = 1600, 900
tm.S, tm.CX, tm.CY = 2.75, 860, 430
wm.W, wm.H = W, H
wm.X0 = math.floor(-tm.CX / tm.S) - 2
wm.Z0 = math.floor(-tm.CY / (tm.S * tm.SY)) - 2
wm.X1 = math.ceil((W - tm.CX) / tm.S) + 2
wm.Z1 = math.ceil((H - tm.CY) / (tm.S * tm.SY)) + 2
wm.SCREEN_BOX = [(wm.X0, wm.Z0), (wm.X1, wm.Z0), (wm.X1, wm.Z1), (wm.X0, wm.Z1)]
P = tm.P
OUT = tm.ROOT / "docs/production/research/map-expansion-20261211/expansion_stage1_12cities.png"

# 새 도시 6곳 (초안): id, 한글 이름, 독일어, 뜻, 자리(km)
NEW = [
    ("weidenfeld", "바이덴펠트", "Weidenfeld", "목초지 들판", (-46, 50)),
    ("holzhafen", "홀츠하펜", "Holzhafen", "목재 항구", (104, -58)),
    ("schneefeld", "슈네펠트", "Schneefeld", "눈 들판", (58, -122)),
    ("sandburg", "잔트부르크", "Sandburg", "모래 성", (88, 90)),
    ("bergstadt", "몽로셰", "Mont-Roché", "바위산", (-128, -82)),
    ("marktdorf", "보마르셰", "Beaumarché", "좋은 장터", (-150, 52)),
]
# 교역품 (초안): 1차 자원(생산 타일) / 가공품(도시 타일, 원료가 있어야 만듦)
GOODS = {
    "tiel": (["곡물"], ["모직물", "공예"]),
    "kornfeld": (["곡물", "보리"], ["맥주", "소시지"]),
    "eisenburg": (["철광석"], ["철물", "장검"]),
    "salzbrueck": (["소금", "생선", "약초"], []),
    "grenzstadt": (["약초", "목재"], ["장검"]),
    "tamast": (["향신료", "향료"], []),
    "weidenfeld": (["가축", "양모"], ["고기"]),
    "holzhafen": (["목재", "생선"], ["공예"]),
    "schneefeld": (["양모", "약초"], ["모직물"]),
    "sandburg": (["소금", "보리"], ["맥주"]),
    "bergstadt": (["철광석", "목재"], ["철물"]),
    "marktdorf": (["곡물", "가축"], ["고기", "소시지"]),
}
# 새 길 (초안). 산맥을 넘는 길은 산길(점선).
NEW_ROADS = {
    "tiel|weidenfeld": [], "kornfeld|weidenfeld": [],
    "tiel|holzhafen": [[55, -30]], "salzbrueck|holzhafen": [],
    "eisenburg|schneefeld": [], "holzhafen|schneefeld": [],
    "kornfeld|sandburg": [], "salzbrueck|sandburg": [],
    "grenzstadt|bergstadt": [], "eisenburg|bergstadt": [[-70, -112]],
    "grenzstadt|marktdorf": [], "weidenfeld|marktdorf": [[-82, 58]],
}
MOUNTAIN_NEW = {"eisenburg|bergstadt", "weidenfeld|marktdorf"}

for cid, ko, _, _, pos in NEW:
    tm.MAP["cities"][cid] = list(pos)
    tm.DATA["cities"][cid] = {"ko": ko, "realm": "tiel_empire", "pop": 1000}
tm.MAP["roads"].update(NEW_ROADS)
# 2026-12-11 사용자: 산맥 서쪽 세 도시는 프랑스식 이름으로 바꾸고 다른 왕국으로 독립. 이름과 경계는 초안.
tm.DATA["cities"]["grenzstadt"]["ko"] = "라마르슈"
WEST_IDS = {"grenzstadt", "bergstadt", "marktdorf"}
WEST_P = [(-45, -152), (-55, -128), (-68, -98), (-75, -68), (-74, -44), (-72, -31), (-72, -9), (-70, 12), (-73, 40), (-78, 70),
          (-84, 104), (-110, 110), (-168, 122), (-230, 130), (-240, 40), (-215, 0), (-185, -30), (-170, -70), (-160, -110),
          (-150, -128), (-95, -140)]
WEST_COLOR = (120, 150, 210)
# 2026-12-11 사용자: 타마스트는 코른펠트 좌하단으로, 그쪽은 베르베르식 남부 왕국 모르키아. 모르키아 오른쪽에 중앙 왕국 아부스. 자리·경계·길은 초안.
TAMAST_AT = (-72, 150)
tm.MAP["cities"]["tamast"] = list(TAMAST_AT)
tm.MAP["roads"].pop("tiel|tamast", None)
tm.MAP["roads"]["kornfeld|tamast"] = [[-40, 118]]
tm.DATA.setdefault("desert_routes", []).append(["kornfeld", "tamast"])
MORKIA_P = [(-215, 118), (-168, 122), (-110, 110), (-40, 104), (5, 102), (12, 150), (0, 200), (8, 270), (-215, 270)]
ABUS_P = [(5, 102), (40, 100), (110, 106), (140, 104), (175, 118), (205, 150), (195, 210), (210, 270), (8, 270), (0, 200), (12, 150)]
SOUTH_TINTS = [(MORKIA_P, (214, 150, 96)), (ABUS_P, (196, 176, 110))]
tm.DRAFT_KIND.update({k: "mountain" for k in MOUNTAIN_NEW})
NEW_IDS = {n[0] for n in NEW}


def goods_box(d, cid):
    raw, made = GOODS[cid]
    px, py = P(*tm.MAP["cities"][cid])
    f = tm.font(14, True)
    lines = [("나옴 " + "·".join(raw), (214, 232, 200))] + ([("만듦 " + "·".join(made), (244, 216, 170))] if made else [])
    w = max(d.textlength(t, font=f) for t, _ in lines)
    y0 = py + 13
    edge = (150, 186, 240) if cid in WEST_IDS else (255, 214, 120) if cid in NEW_IDS else (150, 166, 160)
    d.rounded_rectangle((px - w / 2 - 7, y0, px + w / 2 + 7, y0 + 6 + 19 * len(lines)), 5, fill=(18, 26, 24, 235), outline=edge, width=2 if cid in NEW_IDS else 1)
    for i, (t, col) in enumerate(lines):
        d.text((px - w / 2, y0 + 3 + 19 * i), t, font=f, fill=col)
    n = len(raw) + len(made)
    cap = 5 if cid == "tiel" else 4
    tag = f"{n}/{cap}"
    d.text((px + w / 2 + 11, y0 + 2), tag, font=tm.font(13, True), fill=(200, 210, 204))


def make():
    base = wm.base_layer()
    base.alpha_composite(wm.symbols())
    for cid, ko, _, _, pos in NEW:
        print(ko, pos, "realm", wm.realm_at(*pos), "empire", wm.EMPIRE, "sea" if wm.is_sea(*pos) else "")
    img = base
    mask = Image.new("L", (W, H), 0)
    ImageDraw.Draw(mask).polygon([P(*p) for p in tm.wobble(WEST_P, 6.0, 3.0, seed=77)], fill=255)
    mask = ImageChops.multiply(mask, wm.LAND)
    img.paste(WEST_COLOR + (255,), mask=mask.point(lambda v: v * 80 // 255))
    edge = ImageChops.subtract(mask, mask.filter(__import__('PIL.ImageFilter', fromlist=['x']).MinFilter(5)))
    img.paste((236, 210, 150, 255), mask=edge)
    for poly, col in SOUTH_TINTS:
        m = Image.new("L", (W, H), 0)
        ImageDraw.Draw(m).polygon([P(*p) for p in tm.wobble(poly, 6.0, 3.0, seed=91)], fill=255)
        m = ImageChops.multiply(m, wm.LAND)
        img.paste(col + (255,), mask=m.point(lambda v: v * 70 // 255))
        img.paste((240, 214, 160, 255), mask=ImageChops.subtract(m, m.filter(__import__('PIL.ImageFilter', fromlist=['x']).MinFilter(5))))
    d = ImageDraw.Draw(img)
    tm.roads(d)
    wm.cities(d)
    for cid in NEW_IDS:
        px, py = P(*tm.MAP["cities"][cid])
        d.rectangle((px - 13, py - 13, px + 13, py + 13), outline=(255, 214, 120), width=3)
    for cid in GOODS:
        goods_box(d, cid)
    wm.spaced(d, "서부 왕국 (가칭)", (-175, -10), 22, fill=(206, 222, 250), gap=3)
    wm.spaced(d, "티엘 제국", (30, -40), 22, gap=4)
    wm.spaced(d, "미지의 땅", (-262, -60), 24)
    wm.spaced(d, "모르키아", (-120, 190), 24, fill=(250, 214, 170), gap=5)
    wm.spaced(d, "아부스", (105, 175), 24, fill=(244, 228, 170), gap=6)
    wm.spaced(d, "동호", (146, 10), 22)
    d.rounded_rectangle((16, 14, 760, 96), 8, fill=(16, 22, 26, 238), outline=(70, 86, 92))
    d.text((30, 22), "확장 1단계 · 도시 12곳 (서부 왕국 독립, 타마스트는 모르키아로)", font=tm.font(24, True), fill=(205, 222, 190))
    d.text((30, 62), "나옴 = 생산 타일의 1차 자원 · 만듦 = 도시에서 원료로 만드는 가공품 · 숫자 = 교역품 수/한도", font=tm.font(15), fill=(176, 192, 186))
    note = "새 도시·프랑스식 이름·왕국 경계·타마스트 자리는 초안 · 마물 소재는 3단계까지 뺌 · 점선 = 산길"
    nw = d.textlength(note, font=tm.font(14))
    d.rounded_rectangle((W - nw - 32, H - 36, W - 14, H - 10), 6, fill=(16, 22, 26, 235), outline=(70, 86, 92))
    d.text((W - nw - 23, H - 32), note, font=tm.font(14), fill=(196, 208, 202))
    return img.convert("RGB")


if __name__ == "__main__":
    OUT.parent.mkdir(parents=True, exist_ok=True)
    make().save(OUT)
    print(OUT)
    for a_b in list(NEW_ROADS) + ["tiel|kornfeld", "tiel|eisenburg", "tiel|salzbrueck", "tiel|grenzstadt"]:
        a, b = a_b.split("|")
        pts = [tm.MAP["cities"][a]] + tm.MAP["roads"][a_b] + [tm.MAP["cities"][b]]
        km = sum(math.dist(p, q) for p, q in zip(pts, pts[1:]))
        print(f"{a_b}: {km:.0f}km")
