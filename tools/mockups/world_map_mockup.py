# -*- coding: utf-8 -*-
"""세계 지도 시안: 시안 3(판화풍)으로 온 세계를 칠한 그림 (2026-12-11, 무역클로드). 게임 코드가 아니라 기획 시안 그림이다.

사용자: "난 3이 좀더 나은데? 3으로가자 니가 지도를 보고 임의로 게임 지도를 완성해봐 도시가없어도 다 색칠해서"
고침 (사용자 2026-12-11): "맵에있는 남부사막에 남부소국들이 있는거야 지금 남부소국들이있는곳도 사막이야",
"북부공국과 스카왕국은 저렇게 좌로길지않아 반짤라서 우측에는 소국들넣어주면돼. 맵 끝에는 대해 만들어줘서 끝이라고알려주고"
- 도시·길·길 종류와 티엘 제국·타마스트(데이터의 남부 사막)의 색은 balance-data/p0_economy.json 에서 읽는다.
- 서쪽 산맥(대로·산길, 사용자 확정)과 툰드라·동호 자리는 terrain_mockups.py 의 값을 그대로 쓴다.
- 나머지(나라와 소국의 경계·색, 대륙 해안선, 섬, 숲, 그 밖의 산맥)는 참고 지도(assets/reference/world_map_v0.png)를 보고
  그린 초안이다. 소국 경계는 고정 씨앗으로 나눴다.
실행: PYTHONIOENCODING=utf-8 python tools/mockups/world_map_mockup.py
"""
import math
import random
import sys
from pathlib import Path

from PIL import Image, ImageChops, ImageDraw, ImageFilter

sys.dont_write_bytecode = True                 # 저장소에 __pycache__ 를 만들지 않는다
sys.path.insert(0, str(Path(__file__).resolve().parent))
import terrain_mockups as tm  # noqa: E402

W, H = 1920, 1080
tm.S, tm.CX, tm.CY = 2.1, 900, 572             # 둘레의 대해까지 보이게 넓게 본다
P = tm.P
R = 2                                          # 바탕 래스터: km당 2픽셀
X0 = math.floor(-tm.CX / tm.S) - 2
Z0 = math.floor(-tm.CY / (tm.S * tm.SY)) - 2
X1 = math.ceil((W - tm.CX) / tm.S) + 2
Z1 = math.ceil((H - tm.CY) / (tm.S * tm.SY)) + 2
OUT_DIR = tm.ROOT / "docs/production/research/map-terrain-20261211"
OUT = OUT_DIR / "world_map_3_pictorial.png"


def hexrgb(h):
    return tuple(int(h[i:i + 2], 16) for i in (1, 3, 5))


# ── 나라 (km, +x 동쪽, +z 남쪽, 티엘 0,0) ─────────────────────────────────────
# 대륙을 북부 공국 색으로 깔고, 나라를 순서대로 덮은 뒤, 대륙 밖을 대해로 다시 칠한다.
NORTH, SKA, DONGHO, ZONE, TAMAST, EMPIRE, MIJI, ISLE, SEA, LAKE, NEZONE = 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11
SOUTH_STATE, NE_STATE = 20, 60                 # 소국 번호: 남부 20~, 북동 60~
COLOR = {
    NORTH: (54, 66, 76),                       # 초안: 차가운 청회색
    SKA: (68, 61, 78),                         # 초안: 보랏빛 회색
    DONGHO: (32, 62, 66),                      # 초안: 짙은 청록
    TAMAST: hexrgb(tm.MAP["realm_colors"]["south_desert"]),
    EMPIRE: hexrgb(tm.MAP["realm_colors"]["tiel_empire"]),
    MIJI: (27, 20, 33),                        # 초안: 거의 검은 보라
    ISLE: (60, 58, 48),
    SEA: (13, 25, 38),
    LAKE: (24, 52, 70),
}
SOUTH_COLORS = [(110, 88, 56), (98, 78, 50), (120, 97, 63), (104, 84, 58), (88, 72, 46), (116, 91, 59), (100, 86, 54), (108, 82, 52)]
NE_COLORS = [(70, 78, 92), (62, 76, 72), (84, 72, 88), (58, 66, 84), (78, 84, 72), (68, 62, 80), (82, 76, 66), (60, 80, 88)]

# 대륙 해안선. 남서쪽 해안은 처음 그린 바다의 물가를 그대로 쓴다.
CONT_P = [(-384, -292), (-330, -304), (-270, -298), (-210, -308), (-150, -300), (-90, -306), (-30, -298), (30, -306),
          (90, -300), (150, -308), (210, -298), (270, -304), (330, -296), (392, -300),
          (418, -250), (426, -190), (414, -130), (428, -70), (420, -10), (430, 50), (418, 110), (426, 170), (414, 230),
          (420, 262), (360, 270), (300, 262), (240, 272), (180, 264), (120, 274), (60, 266), (0, 272), (-60, 264),
          (-110, 270), (-132, 262), (-138, 240), (-145, 214), (-152, 190), (-160, 168), (-168, 148), (-178, 126),
          (-190, 100), (-200, 72), (-212, 40), (-226, 10), (-250, -10), (-282, -24), (-322, -36), (-360, -40),
          (-388, -70), (-380, -120), (-392, -170), (-382, -220), (-390, -262)]
SKA_P = [(-600, -600), (620, -600), (620, -208), (380, -214), (330, -206), (275, -216), (220, -207), (160, -220), (100, -210),
         (40, -222), (-20, -212), (-80, -224), (-140, -214), (-200, -222), (-600, -222)]
# 북쪽 동반부: 소국들 (스카 왕국과 북부 공국을 x ≈ 120에서 자름)
NE_ZONE_P = [(118, -600), (620, -600), (620, -150), (128, -150), (116, -180), (124, -220), (114, -260), (122, -300)]
DONGHO_P = [(100, -130), (150, -160), (210, -172), (280, -178), (350, -186), (620, -190), (620, 170), (300, 165), (200, 165),
            (150, 150), (110, 120), (100, 0)]
# 남부 사막: 제국 남쪽 전부. 타마스트의 나라는 그 소국 중 하나로 그린다(초안).
ZONE_P = [(-600, 80), (140, 80), (150, 112), (190, 122), (240, 128), (300, 124), (360, 130), (620, 124), (620, 520), (-600, 520)]
TAMAST_P = [(-34, 108), (20, 102), (70, 100), (112, 110), (122, 146), (104, 182), (60, 200), (8, 198), (-30, 182), (-46, 148)]
EMPIRE_P = [(-150, -128), (-95, -140), (-45, -152), (10, -158), (62, -152), (100, -140), (118, -116), (128, -84), (136, -46),
            (138, -10), (136, 30), (138, 70), (140, 104), (110, 106), (40, 100), (-40, 104), (-110, 110), (-168, 122),
            (-230, 130), (-240, 40), (-215, 0), (-185, -30), (-170, -70), (-160, -110)]
MIJI_P = [(-600, -300), (-228, -300), (-215, -265), (-198, -225), (-178, -185), (-155, -150), (-130, -122), (-142, -100),
          (-150, -60), (-162, -20), (-190, 15), (-230, 60), (-600, 60)]
LAKE_P = tm.TERRAIN["lake"]


def circle(cx, cz, r, seed):
    rng = random.Random(seed)
    return [(cx + math.cos(a) * r * rng.uniform(0.75, 1.2), cz + math.sin(a) * r * rng.uniform(0.7, 1.15))
            for a in [k * 2 * math.pi / 11 for k in range(11)]]


ISLES = [circle(-335, -8, 10, 1), circle(-360, 30, 8, 2), circle(-205, 165, 7, 3), circle(-180, 214, 6, 4),
         circle(-166, 262, 8, 5), circle(452, -60, 8, 6)]

for _name, _amp in (("CONT_P", 5), ("SKA_P", 5), ("NE_ZONE_P", 4), ("DONGHO_P", 4), ("ZONE_P", 4), ("TAMAST_P", 4),
                    ("EMPIRE_P", 4), ("MIJI_P", 5)):
    globals()[_name] = tm.wobble(globals()[_name], 6.0 if _name != "CONT_P" else 7.0, _amp, seed=len(_name) * 7)

TUNDRA_P = tm.wobble([(-142, -100), (-60, -100), (0, -96), (60, -94), (126, -96), (200, -120), (300, -135), (620, -150), (620, -600),
                      (-228, -600), (-215, -265), (-198, -225), (-178, -185), (-155, -150), (-130, -122)], 7.0, 5.0, seed=21)
SOUTH_BOX = [(-200, 96), (440, 96), (440, 290), (-200, 290)]
SCREEN_BOX = [(X0, Z0), (X1, Z0), (X1, Z1), (X0, Z1)]

# (능선, 산이 퍼지는 반폭 km). 서쪽 산맥(대로가 지나는 틈 포함)은 사용자 확정이라 좁게 그대로 둔다.
RIDGES_W = [(line, 4.5) for line in tm.RIDGES] + [
    ([(-84, -82), (-104, -98), (-122, -118), (-140, -136), (-152, -155), (-166, -176), (-180, -198), (-192, -220), (-204, -244),
      (-212, -268), (-218, -292)], 13),                                                                              # 미지의 땅 경계
    ([(-180, -258), (-150, -252), (-120, -266), (-85, -256), (-60, -268), (-25, -258), (0, -270), (35, -260), (60, -270),
      (95, -258)], 10),                                                                                              # 스카 왕국
    ([(-150, -236), (-125, -246), (-100, -240), (-75, -246)], 7),
    ([(170, -250), (200, -242), (230, -252), (262, -242), (290, -256), (320, -244), (350, -252), (380, -244)], 8),   # 북동 소국들
    ([(150, -196), (168, -202), (185, -204), (202, -200), (220, -195)], 6),
    ([(-100, -190), (-86, -196), (-72, -198), (-58, -194), (-48, -190)], 6),                                       # 북부 공국 언덕
    ([(250, -150), (262, -130), (270, -108), (258, -88), (248, -68), (256, -48), (272, -30), (266, -8), (254, 10), (262, 32),
      (276, 50)], 10),                                                                                               # 동호 동쪽
    ([(326, -168), (344, -150), (356, -130), (346, -110), (338, -92), (350, -74), (364, -55), (358, -38), (346, -20)], 9),
]
RIDGES_ALL = [line for line, _ in RIDGES_W]

FORESTS = [tm.wobble(p, 6.0, 3.0, seed=40 + i) for i, p in enumerate([
    [(40, -95), (85, -102), (110, -82), (112, -42), (95, -16), (60, -20), (42, -50)],          # 티엘과 동호 사이 (참고 지도)
    [(180, -62), (230, -70), (245, -40), (240, 10), (225, 50), (190, 52), (178, 10)],           # 동호 동쪽
    [(285, -110), (320, -118), (330, -80), (310, -50), (285, -60)],
    [(330, 60), (400, 52), (418, 100), (360, 112), (325, 95)],
])]

SOUTH_SEEDS = [(-115, 140), (-95, 205), (-40, 232), (25, 240), (90, 232), (150, 140), (165, 205), (225, 182), (240, 240),
               (300, 205), (360, 190), (330, 250), (400, 235), (395, 180)]
NE_SEEDS = [(160, -275), (220, -282), (290, -276), (360, -282), (150, -215), (210, -226), (275, -220), (340, -226),
            (398, -232), (180, -172), (250, -190), (320, -200), (392, -186)]


# ── 바탕: 나라마다 칠하고 경계를 긋는다 ─────────────────────────────────────────
STATE = None          # 소국까지 나눈 래스터 (기호를 놓을 때 땅 종류를 본다)
LAND = None           # 화면 크기의 땅 마스크 (옅은 덮개가 바다로 번지지 않게)


def to_raster(poly):
    return [((x - X0) * R, (z - Z0) * R) for x, z in poly]


def shift(im, dx, dy):
    out = im.copy()
    out.paste(im.crop((max(0, -dx), max(0, -dy), im.width - max(0, dx), im.height - max(0, dy))), (max(0, dx), max(0, dy)))
    return out


def edges(im):
    a = ImageChops.difference(im, shift(im, 1, 0)).point(lambda v: 255 if v else 0)
    b = ImageChops.difference(im, shift(im, 0, 1)).point(lambda v: 255 if v else 0)
    return ImageChops.lighter(a, b)


def to_screen(im, mode_fill):
    left, top = P(X0, Z0)
    right, bottom = P(X1, Z1)
    out = Image.new(im.mode, (W, H), mode_fill)
    out.paste(im.resize((round(right - left), round(bottom - top)), Image.Resampling.LANCZOS), (round(left), round(top)))
    return out


def base_layer():
    global STATE, LAND
    rw, rh = (X1 - X0) * R, (Z1 - Z0) * R
    realm = Image.new("L", (rw, rh), SEA)
    dr = ImageDraw.Draw(realm)
    dr.polygon(to_raster(CONT_P), fill=NORTH)
    for rid, poly in ((SKA, SKA_P), (NEZONE, NE_ZONE_P), (DONGHO, DONGHO_P), (ZONE, ZONE_P), (TAMAST, TAMAST_P),
                      (EMPIRE, EMPIRE_P), (MIJI, MIJI_P)):
        dr.polygon(to_raster(poly), fill=rid)
    outside = Image.new("L", (rw, rh), 255)
    ImageDraw.Draw(outside).polygon(to_raster(CONT_P), fill=0)
    realm.paste(SEA, mask=outside)
    for poly in ISLES:
        dr.polygon(to_raster(poly), fill=ISLE)
    dr.polygon(to_raster(LAKE_P), fill=LAKE)
    # 소국: 씨앗마다 가장 가까운 땅을 나눠 가진다(좌표를 살짝 흔들어 경계를 구불구불하게).
    state = realm.copy()
    px = state.load()
    for j in range(rh):
        z = Z0 + j / R
        for i in range(rw):
            v = px[i, j]
            if v != ZONE and v != NEZONE:
                continue
            x = X0 + i / R
            wx, wz = x + 5 * math.sin(z / 9.0), z + 5 * math.cos(x / 11.0)
            seeds, first = (SOUTH_SEEDS, SOUTH_STATE) if v == ZONE else (NE_SEEDS, NE_STATE)
            best, bd = 0, 1e18
            for k, (sx, sz) in enumerate(seeds):
                dd = (sx - wx) ** 2 + (sz - wz) ** 2
                if dd < bd:
                    best, bd = k, dd
            px[i, j] = first + best
    STATE = state

    def lut(ch):
        table = []
        for v in range(256):
            if v >= NE_STATE:
                col = NE_COLORS[(v - NE_STATE) % len(NE_COLORS)]
            elif v >= SOUTH_STATE:
                col = SOUTH_COLORS[(v - SOUTH_STATE) % len(SOUTH_COLORS)]
            else:
                col = COLOR.get(v, (0, 0, 0))
            table.append(col[ch])
        return table
    rgb = Image.merge("RGB", [state.point(lut(c)) for c in range(3)])
    water = realm.point(lambda v: 255 if v in (SEA, LAKE) else 0)
    wet = ImageChops.lighter(ImageChops.lighter(water, shift(water, 1, 0)), shift(water, 0, 1))
    group = realm.point(lambda v: ZONE if v == TAMAST else v)          # 타마스트도 남부 사막의 소국 중 하나
    realm_edge = ImageChops.subtract(edges(group), wet).filter(ImageFilter.MaxFilter(3))
    state_edge = ImageChops.subtract(edges(state), ImageChops.lighter(edges(group), wet))
    rgb.paste((206, 192, 156), mask=realm_edge.point(lambda v: v * 150 // 255))
    rgb.paste((176, 164, 132), mask=state_edge.point(lambda v: v * 105 // 255))
    LAND = to_screen(realm.point(lambda v: 0 if v == SEA else 255), 0)
    img = Image.new("RGBA", (W, H), (0, 0, 0, 255))
    img.paste(to_screen(rgb, (0, 0, 0)), (0, 0))
    return img


# ── 기호 ───────────────────────────────────────────────────────────────────
def realm_at(x, z):
    i, j = int((x - X0) * R), int((z - Z0) * R)
    if 0 <= i < STATE.width and 0 <= j < STATE.height:
        return STATE.getpixel((i, j))
    return SEA


def is_sea(x, z):
    return realm_at(x, z) == SEA


def is_desert(x, z):
    v = realm_at(x, z)
    return v == TAMAST or SOUTH_STATE <= v < NE_STATE


def seg_dist(px, pz, a, b):
    (ax, az), (bx, bz) = a, b
    vx, vz = bx - ax, bz - az
    ln = vx * vx + vz * vz
    t = 0 if ln == 0 else max(0.0, min(1.0, ((px - ax) * vx + (pz - az) * vz) / ln))
    return math.hypot(px - (ax + t * vx), pz - (az + t * vz))


def near_ridge(p, dist):
    return any(seg_dist(p[0], p[1], a, b) < dist for line in RIDGES_ALL for a, b in zip(line, line[1:]))


def on_screen(p, pad=10):
    x, y = P(*p)
    return -pad < x < W + pad and -pad < y < H + pad


def tuft(d, px, py, color):
    d.line((px - 4, py, px + 4, py), fill=color, width=1)
    for dx, top in ((-2.5, -4.5), (0, -6.5), (2.5, -4.5)):
        d.line((px + dx * 0.4, py, px + dx, py + top), fill=color, width=1)


def tree(d, px, py, rng):
    w, h = rng.uniform(3.2, 4.6), rng.uniform(7.5, 10.5)
    d.line((px, py - 1, px, py + 2), fill=(74, 60, 44, 255), width=2)
    d.ellipse((px - w, py - h, px + w, py - 1), fill=(146, 168, 128, 245), outline=(38, 52, 36, 255))
    d.ellipse((px - w + 1.4, py - h + 1.4, px - 0.4, py - h / 2), fill=(186, 204, 166, 230))


def dead_tree(d, px, py, rng, color):
    h = rng.uniform(7, 11)
    d.line((px, py, px, py - h), fill=color, width=1)
    d.line((px, py - h * 0.55, px - 3.5, py - h * 0.9), fill=color, width=1)
    d.line((px, py - h * 0.7, px + 3.5, py - h * 1.05), fill=color, width=1)


def peak(d, px, py, w, h, light, dark, edge):
    apex = (px, py - h)
    d.polygon([(px - w, py), apex, (px, py)], fill=light)
    d.polygon([(px, py), apex, (px + w, py)], fill=dark)
    for k in range(1, 4):
        t = k / 4
        d.line(((px + w * t * 0.9, py), (px + w * t * 0.2, py - h * (1 - t) * 0.9)), fill=edge, width=1)
    d.line([(px - w, py), apex, (px + w, py)], fill=edge, width=1)


PEAK = ((205, 192, 160, 240), (96, 84, 68, 240), (232, 222, 196, 240))
SHORE = (143, 179, 199)


def road_lines():
    out = []
    for key, bends in tm.MAP["roads"].items():
        a, b = key.split("|")
        out.append([P(*tm.MAP["cities"][a])] + [P(*p) for p in bends] + [P(*tm.MAP["cities"][b])])
    return out


def all_peaks(d, rng):
    """산을 능선 둘레 띠 안에 흩어 놓는다(줄 세우지 않음). 길 위에는 놓지 않아 고개처럼 길이 트인다."""
    items = []
    for line, half in RIDGES_W:
        for (x, z), (tx, tz) in tm.resample(line, 5.2):
            nx, nz = -tz, tx
            for _ in range(2 if half > 7 else 1):
                if half > 5 and rng.random() < 0.12:
                    continue
                lat, along = rng.uniform(-half, half), rng.uniform(-1.8, 1.8)
                items.append((x + nx * lat + tx * along, z + nz * lat + tz * along, rng.uniform(0.85, 1.3)))
    items.sort(key=lambda p: P(p[0], p[1])[1])
    roads = road_lines()
    for x, z, k in items:
        if not on_screen((x, z), 30) or is_sea(x, z):
            continue
        px, py = P(x, z)
        w, h = rng.uniform(10, 14) * k, rng.uniform(14, 20) * k
        if any(seg_dist(px, py - h * t, a, b) < 8 for t in (0, 0.5, 1) for road in roads for a, b in zip(road, road[1:])):
            continue
        peak(d, px, py, w, h, *PEAK)


def rings(s, poly, dists):
    for dist, alpha in dists:
        ring = tm.offset_poly(poly, dist)
        s.line([P(*p) for p in ring + ring[:1]], fill=SHORE + (alpha,), width=1)


def symbols():
    rng = random.Random(20261211)
    layer = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    d = ImageDraw.Draw(layer)
    # 옅게 덮기: 툰드라, 산지, 숲, 마물의 안개 (땅 밖으로는 번지지 않게 아래에서 자른다)
    d.polygon([P(*p) for p in TUNDRA_P], fill=(190, 212, 224, 24))
    for line, half in RIDGES_W:
        d.polygon([P(*p) for p in tm.wobble(tm.band(line, half + 5), 5.0, 2.5, seed=len(line))], fill=(30, 24, 18, 44))
    for poly in FORESTS:
        d.polygon([P(*p) for p in poly], fill=(12, 32, 20, 90))
    for x, z in tm.jitter_grid(MIJI_P, 24, rng):
        if on_screen((x, z), 40) and realm_at(x, z) == MIJI:
            px, py = P(x, z)
            d.ellipse((px - 30, py - 11, px + 30, py + 11), fill=(84, 46, 108, 22))
    layer.putalpha(ImageChops.multiply(layer.getchannel("A"), LAND))
    sym = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    s = ImageDraw.Draw(sym)
    for x, z in tm.jitter_grid(TUNDRA_P, 10, rng, 0.8):
        if on_screen((x, z)) and realm_at(x, z) in (NORTH, SKA) or (on_screen((x, z)) and realm_at(x, z) >= NE_STATE):
            if not near_ridge((x, z), 7) and not any(tm.inside(x, z, f) for f in FORESTS):
                tuft(s, *P(x, z), (200, 216, 222, 150))
    for x, z in tm.jitter_grid(SOUTH_BOX, 15.5, rng, 0.85):
        if on_screen((x, z)) and is_desert(x, z):
            px, py = P(x, z)
            w = rng.uniform(9, 13)
            s.arc((px - w, py - 3.5, px + w, py + 5), start=195, end=345, fill=(226, 206, 156, 190), width=2)
    for x, z in tm.jitter_grid(SOUTH_BOX, 9.0, rng):
        if on_screen((x, z)) and is_desert(x, z):
            px, py = P(x, z)
            s.ellipse((px - 1, py - 1, px + 1, py + 1), fill=(226, 206, 156, 110))
    for poly in FORESTS:
        pts = [p for p in tm.jitter_grid(poly, 6.0, rng, 0.85) if on_screen(p) and not is_sea(*p)]
        for x, z in sorted(pts, key=lambda p: p[1]):
            tree(s, *P(x, z), rng)
    for x, z in tm.jitter_grid(MIJI_P, 8.5, rng, 0.75):
        if on_screen((x, z)) and realm_at(x, z) == MIJI and not near_ridge((x, z), 8):
            dead_tree(s, *P(x, z), rng, (150, 118, 170, 170))
    # 대해: 물결 무늬, 해안선과 바깥쪽으로 여러 겹의 물가선
    for x, z in tm.jitter_grid(SCREEN_BOX, 16, rng, 0.7):
        if all(is_sea(x + dx, z + dz) for dx, dz in ((0, 0), (14, 0), (-14, 0), (0, 14), (0, -14))):
            px, py = P(x, z)
            s.arc((px - 6, py - 3, px + 6, py + 4), start=200, end=340, fill=(112, 150, 176, 105), width=1)
    s.line([P(*p) for p in CONT_P + CONT_P[:1]], fill=SHORE + (255,), width=2)
    rings(s, CONT_P, ((-3.0, 150), (-6.5, 110), (-10.5, 75), (-15.0, 45)))
    for isl in ISLES:
        s.line([P(*p) for p in isl + isl[:1]], fill=SHORE + (255,), width=2)
        rings(s, isl, ((-2.5, 140), (-5.5, 80)))
    tm.lake(s, LAKE_P, COLOR[LAKE] + (255,), SHORE, [(3.0, 160), (6.0, 120), (9.5, 80), (13.5, 50)])
    all_peaks(s, rng)
    layer.alpha_composite(sym)
    return layer


# ── 도시, 이름, 범례 ───────────────────────────────────────────────────────────
def cities(d):
    f = tm.font(18, True)
    for c, (x, z) in tm.MAP["cities"].items():
        px, py = P(x, z)
        r = 10 if c == "tiel" else 8
        d.rectangle((px - r, py - r, px + r, py + r), fill=(236, 240, 232), outline=(28, 38, 34), width=2)
        name = tm.DATA["cities"][c]["ko"]
        tw = d.textlength(name, font=f)
        d.rounded_rectangle((px - tw / 2 - 7, py - r - 34, px + tw / 2 + 7, py - r - 7), 5, fill=(22, 32, 29))
        d.text((px - tw / 2, py - r - 33), name, font=f, fill=(236, 242, 238))


def spaced(d, text, at, size, fill=(232, 224, 200), gap=7):
    f = tm.font(size, True)
    widths = [d.textlength(ch, font=f) for ch in text]
    x = P(*at)[0] - (sum(widths) + gap * (len(text) - 1)) / 2
    y = P(*at)[1] - size * 0.62
    for ch, w in zip(text, widths):
        d.text((x, y), ch, font=f, fill=fill, stroke_width=3, stroke_fill=(12, 14, 12))
        x += w + gap


REALM_LABELS = [("티엘 제국", (-27, -58), 30), ("북부 공국", (20, -185), 28), ("스카 왕국", (20, -232), 30), ("동호", (150, 4), 28),
                ("남부 사막", (150, 218), 30), ("미지의 땅", (-268, -130), 30), ("북동 소국들", (290, -212), 24)]
SUB_LABELS = [("(남부 소국들)", (150, 236)), ("(마물의 영역)", (-268, -110)), ("(가칭)", (290, -199))]
SEA_LABELS = [("대해", (-310, 30)), ("대해", (458, 100))]


def legend(d):
    def g_peaks(d, x, y):
        for cx in (x + 14, x + 38):
            peak(d, cx, y + 26, 10, 16, *[c[:3] for c in PEAK])

    def g_dunes(d, x, y):
        for i in range(3):
            d.arc((x + 2 + i * 16, y + 10, x + 22 + i * 16, y + 22), start=195, end=345, fill=(226, 206, 156), width=2)

    def g_tufts(d, x, y):
        for cx, cy in ((x + 12, y + 20), (x + 30, y + 26), (x + 46, y + 18)):
            tuft(d, cx, cy, (200, 216, 222))

    def g_trees(d, x, y):
        r = random.Random(3)
        for cx, cy in ((x + 10, y + 24), (x + 24, y + 20), (x + 38, y + 25), (x + 48, y + 19)):
            tree(d, cx, cy, r)

    def g_miji(d, x, y):
        d.rectangle((x, y, x + 52, y + 30), fill=COLOR[MIJI])
        r = random.Random(4)
        for cx in (x + 12, x + 26, x + 40):
            dead_tree(d, cx, y + 26, r, (150, 118, 170))

    def g_water(d, x, y):
        d.rectangle((x, y, x + 52, y + 30), fill=COLOR[SEA])
        for k in range(3):
            d.line((x + 4 + k * 3, y + 7 + k * 7, x + 48 - k * 3, y + 7 + k * 7), fill=SHORE)

    def g_highway(d, x, y):
        d.line((x + 2, y + 15, x + 50, y + 15), fill=tm.ROAD["highway"], width=6)

    def g_mountain_road(d, x, y):
        tm.dashed(d, [(x + 2, y + 15), (x + 50, y + 15)], tm.ROAD["mountain"], 3, dash=6)

    def g_border(d, x, y):
        d.rectangle((x, y, x + 25, y + 30), fill=COLOR[EMPIRE])
        d.rectangle((x + 26, y, x + 52, y + 30), fill=COLOR[NORTH])
        d.line((x + 26, y, x + 26, y + 30), fill=(206, 192, 156), width=2)

    items = [(g_peaks, "산맥 — 작은 산 그림"), (g_dunes, "사막 — 모래 언덕"), (g_tufts, "툰드라 — 풀포기"), (g_trees, "숲 — 나무"),
             (g_miji, "마물의 영역 — 마른 나무"), (g_water, "대해·호수 — 물가선"), (g_highway, "대로"), (g_mountain_road, "산길"),
             (g_border, "나라 경계 (소국끼리는 가는 선)")]
    x0, y0 = 20, 748
    d.rounded_rectangle((x0, y0, x0 + 330, y0 + 20 + 33 * len(items)), 8, fill=(16, 26, 32), outline=(70, 86, 92))
    for i, (fn, text) in enumerate(items):
        y = y0 + 10 + 33 * i
        fn(d, x0 + 14, y)
        d.text((x0 + 80, y + 5), text, font=tm.font(16), fill=(222, 230, 226))
    d.rounded_rectangle((20, 648, 350, 738), 8, fill=(16, 26, 32), outline=(70, 86, 92))
    d.text((34, 658), "세계 지도 · 시안 3 판화풍", font=tm.font(22, True), fill=(205, 222, 190))
    d.text((34, 690), "초안: 나라 경계·지형은 참고 지도를 보고 그림", font=tm.font(14), fill=(176, 192, 186))
    d.text((34, 712), "도시·길은 지금 게임 데이터", font=tm.font(14), fill=(176, 192, 186))


def make():
    img = base_layer()
    img.alpha_composite(symbols())
    d = ImageDraw.Draw(img)
    tm.roads(d)
    cities(d)
    for text, at, size in REALM_LABELS:
        spaced(d, text, at, size)
    for text, at in SUB_LABELS:
        spaced(d, text, at, 17, fill=(214, 200, 176), gap=2)
    for text, at in SEA_LABELS:
        spaced(d, text, at, 30, fill=(150, 188, 208), gap=14)
    legend(d)
    return img.convert("RGB")


if __name__ == "__main__":
    OUT_DIR.mkdir(parents=True, exist_ok=True)
    img = make()
    img.save(OUT)
    img.crop((380, 250, 1260, 830)).save(OUT_DIR / "world_map_3_center.png")
    print(OUT)
