# -*- coding: utf-8 -*-
"""세계 지도 시안: 시안 3(판화풍)으로 온 세계를 칠한 그림 (2026-12-11, 무역클로드). 게임 코드가 아니라 기획 시안 그림이다.

사용자: "난 3이 좀더 나은데? 3으로가자 니가 지도를 보고 임의로 게임 지도를 완성해봐 도시가없어도 다 색칠해서"
- 도시·길·길 종류와 티엘 제국·남부 사막의 색은 balance-data/p0_economy.json 에서 읽는다.
- 서쪽 산맥(대로·산길, 사용자 확정)과 툰드라·사막·동호 자리는 terrain_mockups.py 의 값을 그대로 쓴다.
- 나머지는 참고 지도(assets/reference/world_map_v0.png)를 보고 그린 초안이다: 다른 나라의 경계와 색, 바다와 섬, 숲, 그 밖의 산맥.
- 남부 소국들의 경계는 고정 씨앗으로 나눈 초안이다.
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
tm.S, tm.CX, tm.CY = 2.43, 900, 558          # 1280x720 시안과 같은 범위를 1.5배 크게 그린다
P = tm.P
R = 2                                          # 바탕 래스터: km당 2픽셀
X0 = math.floor(-tm.CX / tm.S) - 2
Z0 = math.floor(-tm.CY / (tm.S * tm.SY)) - 2
X1 = math.ceil((W - tm.CX) / tm.S) + 2
Z1 = math.ceil((H - tm.CY) / (tm.S * tm.SY)) + 2
OUT = tm.ROOT / "docs/production/research/map-terrain-20261211/world_map_3_pictorial.png"


def hexrgb(h):
    return tuple(int(h[i:i + 2], 16) for i in (1, 3, 5))


# ── 나라 (km, +x 동쪽, +z 남쪽, 티엘 0,0) ─────────────────────────────────────
# 그리는 순서대로 덮는다. 아래에 깔리는 나라는 경계 너머까지 늘려서 틈이 생기지 않게 했다.
NORTH, SKA, DONGHO, ZONE, DESERT, EMPIRE, MIJI, ISLE, SEA, LAKE = 1, 2, 3, 4, 5, 6, 7, 8, 9, 10
NAMES = {NORTH: "북부 공국", SKA: "스카 왕국", DONGHO: "동호", ZONE: "남부 소국들", DESERT: "남부 사막",
         EMPIRE: "티엘 제국", MIJI: "미지의 땅"}
COLOR = {
    NORTH: (54, 66, 76),                                   # 초안: 차가운 청회색
    SKA: (68, 61, 78),                                     # 초안: 보랏빛 회색
    DONGHO: (32, 62, 66),                                  # 초안: 짙은 청록
    DESERT: hexrgb(tm.MAP["realm_colors"]["south_desert"]),
    EMPIRE: hexrgb(tm.MAP["realm_colors"]["tiel_empire"]),
    MIJI: (27, 20, 33),                                    # 초안: 거의 검은 보라
    ISLE: (60, 58, 48),
    SEA: (17, 31, 44),
    LAKE: (24, 52, 70),
}
STATE_COLORS = [(78, 54, 46), (62, 70, 44), (74, 58, 72), (48, 66, 62), (84, 70, 46), (64, 52, 60), (72, 64, 52), (54, 60, 74)]

SKA_P = [(-600, -600), (620, -600), (620, -208), (380, -214), (330, -206), (275, -216), (220, -207), (160, -220), (100, -210),
         (40, -222), (-20, -212), (-80, -224), (-140, -214), (-200, -222), (-600, -222)]
DONGHO_P = [(100, -130), (150, -160), (210, -172), (280, -178), (350, -186), (620, -190), (620, 170), (300, 165), (200, 165),
            (150, 150), (110, 120), (100, 0)]
ZONE_P = [(-600, 80), (140, 80), (150, 112), (190, 122), (240, 128), (300, 124), (360, 130), (620, 124), (620, 520), (-600, 520)]
# 사막: 남쪽이라는 자리는 사용자 확정, 모양은 초안. 지형 시안의 네모난 다각형을 둥글게 다듬었다.
DESERT_P = [(-125, 116), (-60, 108), (0, 106), (60, 101), (120, 106), (160, 118), (188, 140), (204, 172), (198, 206), (176, 230),
            (138, 246), (88, 252), (36, 245), (-14, 253), (-62, 246), (-100, 232), (-118, 206), (-108, 182), (-130, 166),
            (-138, 140)]
EMPIRE_P = [(-150, -128), (-95, -140), (-45, -152), (10, -158), (62, -152), (100, -140), (118, -116), (128, -84), (136, -46),
            (138, -10), (136, 30), (138, 70), (140, 104), (110, 106), (40, 100), (-40, 104), (-110, 110), (-168, 122),
            (-230, 130), (-240, 40), (-215, 0), (-185, -30), (-170, -70), (-160, -110)]
MIJI_P = [(-600, -300), (-228, -300), (-215, -265), (-198, -225), (-178, -185), (-155, -150), (-130, -122), (-142, -100),
          (-150, -60), (-162, -20), (-190, 15), (-230, 60), (-600, 60)]
SEA_P = [(-600, -32), (-322, -36), (-282, -24), (-250, -10), (-226, 10), (-212, 40), (-200, 72), (-190, 100), (-178, 126),
         (-168, 152), (-160, 182), (-152, 212), (-145, 242), (-138, 280), (-132, 520), (-600, 520)]
LAKE_P = tm.TERRAIN["lake"]


def circle(cx, cz, r, seed):
    rng = random.Random(seed)
    return [(cx + math.cos(a) * r * rng.uniform(0.75, 1.2), cz + math.sin(a) * r * rng.uniform(0.7, 1.15))
            for a in [k * 2 * math.pi / 11 for k in range(11)]]


ISLES = [circle(-335, -8, 10, 1), circle(-292, 8, 8, 2), circle(-205, 165, 7, 3), circle(-180, 214, 6, 4), circle(-166, 262, 8, 5)]

for _name, _amp in (("SKA_P", 5), ("DONGHO_P", 4), ("ZONE_P", 4), ("DESERT_P", 5), ("EMPIRE_P", 4), ("MIJI_P", 5), ("SEA_P", 3.5)):
    globals()[_name] = tm.wobble(globals()[_name], 6.0, _amp, seed=len(_name) * 7)

# 툰드라(색만 살짝 덮고 풀포기를 그린다): 확정한 북쪽 띠를 화면 끝까지 늘렸다.
TUNDRA_P = tm.wobble([(-142, -100), (-60, -100), (0, -96), (60, -94), (126, -96), (200, -120), (300, -135), (620, -150), (620, -600),
                      (-228, -600), (-215, -265), (-198, -225), (-178, -185), (-155, -150), (-130, -122)], 7.0, 5.0, seed=21)

# ── 산맥 능선 ─────────────────────────────────────────────────────────────────
# (능선, 산이 퍼지는 반폭 km). 서쪽 산맥(대로가 지나는 틈 포함)은 사용자 확정이라 좁게 그대로 둔다.
RIDGES_W = [(line, 4.5) for line in tm.RIDGES] + [
    ([(-84, -82), (-104, -98), (-122, -118), (-140, -136), (-152, -155), (-166, -176), (-180, -198), (-192, -220), (-204, -244),
      (-212, -268), (-220, -298)], 13),                                                                              # 미지의 땅 경계
    ([(-180, -272), (-150, -266), (-120, -282), (-85, -272), (-60, -284), (-25, -274), (0, -288), (35, -276), (60, -288), (95, -274),
      (120, -288), (150, -276), (180, -284), (215, -268), (240, -284), (270, -270), (300, -280), (335, -266), (360, -282),
      (395, -270), (430, -280)], 10),                                                                                # 스카 왕국
    ([(-150, -236), (-120, -246), (-90, -240), (-60, -248), (-40, -238)], 8),
    ([(170, -244), (200, -236), (230, -246), (262, -236), (290, -250), (320, -238), (350, -246), (385, -236), (420, -246)], 8),
    ([(150, -196), (168, -202), (185, -204), (202, -200), (220, -195)], 6),                                          # 북부 공국 언덕
    ([(-100, -190), (-86, -196), (-72, -198), (-58, -194), (-48, -190)], 6),
    ([(250, -150), (262, -130), (270, -108), (258, -88), (248, -68), (256, -48), (272, -30), (266, -8), (254, 10), (262, 32),
      (276, 50)], 10),                                                                                               # 동호 동쪽
    ([(326, -168), (344, -150), (356, -130), (346, -110), (338, -92), (350, -74), (364, -55), (358, -38), (346, -20)], 9),
    ([(205, 150), (222, 164), (245, 172), (262, 158), (285, 152), (305, 166), (328, 178), (348, 166), (368, 160), (392, 172),
      (420, 184)], 9),                                                                                               # 남동쪽
    ([(255, 222), (276, 234), (300, 240), (320, 228), (345, 222), (370, 236), (400, 244)], 8),
]
RIDGES_ALL = [line for line, _ in RIDGES_W]

FORESTS = [tm.wobble(p, 6.0, 3.0, seed=40 + i) for i, p in enumerate([
    [(40, -95), (85, -102), (110, -82), (112, -42), (95, -16), (60, -20), (42, -50)],          # 티엘과 동호 사이 (참고 지도)
    [(180, -62), (230, -70), (245, -40), (240, 10), (225, 50), (190, 52), (178, 10)],           # 동호 동쪽
    [(285, -110), (320, -118), (330, -80), (310, -50), (285, -60)],
    [(330, 60), (400, 52), (425, 100), (360, 112), (325, 95)],
    [(-40, 245), (10, 240), (30, 262), (-20, 272), (-55, 265)],                                 # 남부 소국들
])]

STATE_SEEDS = [(205, 150), (250, 140), (300, 150), (350, 145), (400, 150), (230, 195), (285, 200), (340, 195), (395, 205),
               (240, 250), (300, 252), (360, 248), (415, 255), (-110, 258), (-50, 255), (10, 262), (70, 255), (130, 262),
               (180, 250), (-158, 150), (-150, 200)]


# ── 바탕: 나라마다 칠하고 경계를 긋는다 ─────────────────────────────────────────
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


def base_layer():
    rw, rh = (X1 - X0) * R, (Z1 - Z0) * R
    realm = Image.new("L", (rw, rh), NORTH)
    dr = ImageDraw.Draw(realm)
    order = [(SKA, SKA_P), (DONGHO, DONGHO_P), (ZONE, ZONE_P), (DESERT, DESERT_P), (EMPIRE, EMPIRE_P), (MIJI, MIJI_P),
             (SEA, SEA_P)] + [(ISLE, p) for p in ISLES] + [(LAKE, LAKE_P)]
    for rid, poly in order:
        dr.polygon(to_raster(poly), fill=rid)
    # 남부 소국들: 씨앗마다 가장 가까운 땅을 나눠 가진다(좌표를 살짝 흔들어 경계를 구불구불하게).
    state = realm.copy()
    px = state.load()
    for j in range(rh):
        z = Z0 + j / R
        if z < 75:
            continue
        for i in range(rw):
            if px[i, j] != ZONE:
                continue
            x = X0 + i / R
            wx, wz = x + 5 * math.sin(z / 9.0), z + 5 * math.cos(x / 11.0)
            best, bd = 0, 1e18
            for k, (sx, sz) in enumerate(STATE_SEEDS):
                dd = (sx - wx) ** 2 + (sz - wz) ** 2
                if dd < bd:
                    best, bd = k, dd
            px[i, j] = 20 + best

    def lut(ch):
        table = []
        for v in range(256):
            col = COLOR.get(v) or (STATE_COLORS[(v - 20) % len(STATE_COLORS)] if v >= 20 else (0, 0, 0))
            table.append(col[ch])
        return table
    rgb = Image.merge("RGB", [state.point(lut(c)) for c in range(3)])
    water = realm.point(lambda v: 255 if v in (SEA, LAKE) else 0)
    wet = ImageChops.lighter(ImageChops.lighter(water, shift(water, 1, 0)), shift(water, 0, 1))
    realm_edge = ImageChops.subtract(edges(realm), wet).filter(ImageFilter.MaxFilter(3))
    state_edge = ImageChops.subtract(edges(state), ImageChops.lighter(edges(realm), wet))
    rgb.paste((206, 192, 156), mask=realm_edge.point(lambda v: v * 150 // 255))
    rgb.paste((176, 164, 132), mask=state_edge.point(lambda v: v * 105 // 255))
    left, top = P(X0, Z0)
    right, bottom = P(X1, Z1)
    img = Image.new("RGBA", (W, H), (0, 0, 0, 255))
    img.paste(rgb.resize((round(right - left), round(bottom - top)), Image.Resampling.LANCZOS), (round(left), round(top)))
    return img


# ── 기호 ───────────────────────────────────────────────────────────────────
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
        if not on_screen((x, z), 30):
            continue
        px, py = P(x, z)
        w, h = rng.uniform(10, 14) * k, rng.uniform(14, 20) * k
        if any(seg_dist(px, py - h * t, a, b) < 8 for t in (0, 0.5, 1) for road in roads for a, b in zip(road, road[1:])):
            continue
        peak(d, px, py, w, h, *PEAK)


def symbols():
    rng = random.Random(20261211)
    layer = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    d = ImageDraw.Draw(layer)
    # 옅게 덮기: 툰드라, 산지, 숲, 마물의 안개
    d.polygon([P(*p) for p in TUNDRA_P], fill=(190, 212, 224, 24))
    for line, half in RIDGES_W:
        d.polygon([P(*p) for p in tm.wobble(tm.band(line, half + 5), 5.0, 2.5, seed=len(line))], fill=(30, 24, 18, 44))
    for poly in FORESTS:
        d.polygon([P(*p) for p in poly], fill=(12, 32, 20, 90))
    for x, z in tm.jitter_grid(MIJI_P, 24, rng):
        if on_screen((x, z), 40) and not tm.inside(x, z, SEA_P):
            px, py = P(x, z)
            d.ellipse((px - 30, py - 11, px + 30, py + 11), fill=(84, 46, 108, 22))
    sym = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    s = ImageDraw.Draw(sym)
    for x, z in tm.jitter_grid(TUNDRA_P, 10, rng, 0.8):
        if on_screen((x, z)) and not near_ridge((x, z), 7) and not any(tm.inside(x, z, f) for f in FORESTS) \
                and not tm.inside(x, z, LAKE_P) and not tm.inside(x, z, MIJI_P):
            tuft(s, *P(x, z), (200, 216, 222, 150))
    tm.dunes(s, DESERT_P, rng, 15.5, (226, 206, 156, 190))
    tm.stipple(s, DESERT_P, rng, 9.0, (226, 206, 156, 110), r=1.0)
    for poly in FORESTS:
        pts = [p for p in tm.jitter_grid(poly, 6.0, rng, 0.85) if on_screen(p)]
        for x, z in sorted(pts, key=lambda p: p[1]):
            tree(s, *P(x, z), rng)
    for x, z in tm.jitter_grid(MIJI_P, 8.5, rng, 0.75):
        if on_screen((x, z)) and not tm.inside(x, z, SEA_P) and not near_ridge((x, z), 8):
            dead_tree(s, *P(x, z), rng, (150, 118, 170, 170))
    for x, z in tm.jitter_grid(SEA_P, 15, rng, 0.7):
        if on_screen((x, z)) and not any(tm.inside(x, z, isl) for isl in ISLES):
            px, py = P(x, z)
            s.arc((px - 6, py - 3, px + 6, py + 4), start=200, end=340, fill=(112, 150, 176, 110), width=1)
    # 물가선: 바다는 바다 쪽으로, 섬은 바깥으로, 호수는 안쪽으로 여러 겹
    shore = (143, 179, 199)
    s.line([P(*p) for p in SEA_P + SEA_P[:1]], fill=shore + (255,), width=2)
    for dist, alpha in ((3.0, 150), (6.5, 110), (10.5, 75), (15.0, 45)):
        ring = tm.offset_poly(SEA_P, dist)
        s.line([P(*p) for p in ring + ring[:1]], fill=shore + (alpha,), width=1)
    for isl in ISLES:
        s.line([P(*p) for p in isl + isl[:1]], fill=shore + (255,), width=2)
        for dist, alpha in ((-2.5, 140), (-5.5, 80)):
            ring = tm.offset_poly(isl, dist)
            s.line([P(*p) for p in ring + ring[:1]], fill=shore + (alpha,), width=1)
    tm.lake(s, LAKE_P, COLOR[LAKE] + (255,), shore, [(3.0, 160), (6.0, 120), (9.5, 80), (13.5, 50)])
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


REALM_LABELS = [("티엘 제국", (-27, -58), 30), ("북부 공국", (40, -186), 28), ("스카 왕국", (60, -246), 30), ("동호", (150, 4), 28),
                ("남부 사막", (40, 198), 28), ("남부 소국들", (300, 202), 26), ("미지의 땅", (-268, -130), 30)]


def legend(d):
    shore = (143, 179, 199)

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
            d.line((x + 4 + k * 3, y + 7 + k * 7, x + 48 - k * 3, y + 7 + k * 7), fill=shore)

    def g_highway(d, x, y):
        d.line((x + 2, y + 15, x + 50, y + 15), fill=tm.ROAD["highway"], width=6)

    def g_mountain_road(d, x, y):
        tm.dashed(d, [(x + 2, y + 15), (x + 50, y + 15)], tm.ROAD["mountain"], 3, dash=6)

    def g_border(d, x, y):
        d.rectangle((x, y, x + 25, y + 30), fill=COLOR[EMPIRE])
        d.rectangle((x + 26, y, x + 52, y + 30), fill=COLOR[NORTH])
        d.line((x + 26, y, x + 26, y + 30), fill=(206, 192, 156), width=2)

    items = [(g_peaks, "산맥 — 작은 산 그림"), (g_dunes, "사막 — 모래 언덕"), (g_tufts, "툰드라 — 풀포기"), (g_trees, "숲 — 나무"),
             (g_miji, "마물의 영역 — 마른 나무"), (g_water, "바다·호수 — 물가선"), (g_highway, "대로"), (g_mountain_road, "산길"),
             (g_border, "나라 경계")]
    x0, y0 = 20, 748
    d.rounded_rectangle((x0, y0, x0 + 300, y0 + 20 + 33 * len(items)), 8, fill=(16, 26, 32), outline=(70, 86, 92))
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
    spaced(d, "(마물의 영역)", (-268, -110), 18, fill=(200, 184, 214), gap=2)
    legend(d)
    return img.convert("RGB")


if __name__ == "__main__":
    OUT.parent.mkdir(parents=True, exist_ok=True)
    make().save(OUT)
    print(OUT)
