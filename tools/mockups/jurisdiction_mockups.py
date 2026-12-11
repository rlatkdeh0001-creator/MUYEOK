# -*- coding: utf-8 -*-
"""관할구역·타일 지도 표시 시안 3개 (2026-12-11, 무역클로드). 게임 코드가 아니라 기획 시안 그림이다.

사용자: "시안 만들어보자" (도시 관할구역과 타일을 지도에 어떻게 그릴지)
- 바탕(나라, 지형 기호, 길, 도시)은 world_map_mockup.py 의 세계 지도 초안을 티엘 제국 쪽으로 확대해 쓴다.
- 1차 자원은 생산 타일, 가공품은 도시 타일에서 만든다. 철광석·생선은 새 품목이다(사용자 확정 2026-12-11).
- 타일 자리, 데쥬레 지방 묶음과 이름, 빼앗긴 타일 예시는 초안이다.
실행: PYTHONIOENCODING=utf-8 python tools/mockups/jurisdiction_mockups.py
"""
import math
import random
import sys
from pathlib import Path

from PIL import Image, ImageChops, ImageDraw, ImageFilter

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent))
import world_map_mockup as wm  # noqa: E402

tm = wm.tm
W, H = 1600, 900
tm.S, tm.CX, tm.CY = 2.6, 930, 409
wm.W, wm.H = W, H
wm.X0 = math.floor(-tm.CX / tm.S) - 2
wm.Z0 = math.floor(-tm.CY / (tm.S * tm.SY)) - 2
wm.X1 = math.ceil((W - tm.CX) / tm.S) + 2
wm.Z1 = math.ceil((H - tm.CY) / (tm.S * tm.SY)) + 2
wm.SCREEN_BOX = [(wm.X0, wm.Z0), (wm.X1, wm.Z0), (wm.X1, wm.Z1), (wm.X0, wm.Z1)]
P = tm.P
OUT_DIR = tm.ROOT / "docs/production/research/map-jurisdiction-20261211"

# 관할구역 (초안): 도시 타일 + 1차 자원 타일(km). 가공품은 도시 타일에서 만든다.
JUR = {
    "tiel":       {"tiles": [("곡물", (-38, 28))], "made": "모직물·공예", "tint": (214, 186, 120), "dejure": 0},
    "kornfeld":   {"tiles": [("곡물", (30, 90))], "made": "맥주·소시지", "tint": (150, 196, 118), "dejure": 0},
    "salzbrueck": {"tiles": [("소금", (92, 82)), ("약초", (62, 18)), ("생선", (116, 2))], "made": "", "tint": (118, 190, 204), "dejure": 0},
    "eisenburg":  {"tiles": [("목재", (45, -100)), ("철광석", (-48, -100))], "made": "철물·장검", "tint": (146, 162, 214), "dejure": 1},
    "grenzstadt": {"tiles": [("마물 가죽", (-138, 12)), ("마물 약재", (-128, -48))], "made": "", "tint": (200, 140, 180), "dejure": 1},
    "tamast":     {"tiles": [("향신료", (5, 172)), ("향료", (80, 168))], "made": "", "tint": (222, 172, 104), "dejure": 2},
}
DEJURE_LABELS = [("수도 지방 (초안)", (52, -40)), ("서부 지방 (초안)", (-80, -72))]
CAPTURED = ("kornfeld", 0)                     # 예시: 코른펠트의 곡물 타일을 타마스트의 나라가 가져감
CAPTOR_COLOR = (240, 196, 120)
GOOD_DOT = {"곡물": (226, 198, 96), "목재": (120, 172, 96), "약초": (150, 204, 124), "철광석": (176, 176, 188), "소금": (236, 236, 236),
            "생선": (110, 172, 224), "마물 가죽": (192, 142, 214), "마물 약재": (206, 120, 192), "향신료": (232, 142, 80), "향료": (222, 182, 140)}


def seeds():
    out = []                                   # (x, z, city, k(-1 = 도시 타일), realm)
    for c, info in JUR.items():
        cx, cz = tm.MAP["cities"][c]
        realm = wm.TAMAST if c == "tamast" else wm.EMPIRE
        out.append((cx, cz, c, -1, realm))
        for k, (_, (x, z)) in enumerate(info["tiles"]):
            out.append((x, z, c, k, realm))
    return out


SEEDS = None
CITY_ORDER = list(JUR)


def nearest(x, z, realm, wobble=True):
    wx, wz = (x + 4 * math.sin(z / 7.0), z + 4 * math.cos(x / 8.0)) if wobble else (x, z)
    best, bd = 0, 1e18
    for n, (sx, sz, _, _, r) in enumerate(SEEDS):
        if r != realm:
            continue
        dd = (sx - wx) ** 2 + (sz - wz) ** 2
        if dd < bd:
            best, bd = n + 1, dd
    return best


def tile_raster():
    st = wm.STATE
    rw, rh = st.size
    tile = Image.new("L", (rw, rh), 0)
    tp, sp = tile.load(), st.load()
    for j in range(rh):
        z = wm.Z0 + j / wm.R
        for i in range(rw):
            v = sp[i, j]
            if v == wm.EMPIRE or v == wm.TAMAST:
                tp[i, j] = nearest(wm.X0 + i / wm.R, z, v)
    return tile


def lut_of(fn):
    return [fn(v) for v in range(256)]


def jur_of(tid):
    return 0 if not 0 < tid <= len(SEEDS) else CITY_ORDER.index(SEEDS[tid - 1][2]) + 1


def dejure_of(tid):
    return 0 if not 0 < tid <= len(SEEDS) else JUR[SEEDS[tid - 1][2]]["dejure"] + 1


def captured_id():
    c, k = CAPTURED
    return next(n + 1 for n, s in enumerate(SEEDS) if s[2] == c and s[3] == k)


def stripes(width=7, period=14, angle_flip=False):
    im = Image.new("L", (W, H), 0)
    d = ImageDraw.Draw(im)
    for k in range(-H, W + H, period):
        if angle_flip:
            d.line(((k, 0), (k - H, H)), fill=255, width=width)
        else:
            d.line(((k, 0), (k + H, H)), fill=255, width=width)
    return im


def paste_mask(img, color, mask, alpha):
    img.paste(color, mask=mask.point(lambda v: v * alpha // 255))


# ── 공통으로 얹는 것: 생산 타일 표, 가공품, 빼앗긴 타일 ───────────────────────────
def badge(d, x, z, good, big=False):
    f = tm.font(15 if big else 14, True)
    px, py = P(x, z)
    tw = d.textlength(good, font=f)
    w = tw + 24
    d.rounded_rectangle((px - w / 2, py - 12, px + w / 2, py + 12), 7, fill=(18, 26, 24, 228), outline=(214, 204, 176, 255))
    dot = GOOD_DOT[good]
    d.ellipse((px - w / 2 + 7, py - 4, px - w / 2 + 15, py + 4), fill=dot)
    d.text((px - w / 2 + 19, py - 10), good, font=f, fill=(238, 236, 226))


def made_labels(d):
    f = tm.font(13)
    for c, info in JUR.items():
        if not info["made"]:
            continue
        px, py = P(*tm.MAP["cities"][c])
        text = "만듦 " + info["made"]
        tw = d.textlength(text, font=f)
        d.rounded_rectangle((px - tw / 2 - 6, py + 12, px + tw / 2 + 6, py + 31), 5, fill=(36, 30, 22, 235), outline=(196, 170, 120, 255))
        d.text((px - tw / 2, py + 13), text, font=f, fill=(240, 222, 186))


def captured_note(d):
    c, k = CAPTURED
    gx, gz = JUR[c]["tiles"][k][1]
    a, b = P(gx + 12, gz + 6), P(150, 118)
    d.line((a, b), fill=CAPTOR_COLOR + (230,), width=2)
    f = tm.font(14, True)
    lines = ["예시: 전쟁에서 빼앗긴 곡물 타일", "→ 곡물은 타마스트 시장으로 간다"]
    w = max(d.textlength(t, font=f) for t in lines)
    d.rounded_rectangle((b[0] - 6, b[1] - 4, b[0] + w + 10, b[1] + 44), 6, fill=(30, 24, 16, 235), outline=CAPTOR_COLOR + (255,))
    for i, t in enumerate(lines):
        d.text((b[0] + 2, b[1] + i * 20), t, font=f, fill=(244, 226, 190))


def frame(d, title, sub, legend_items):
    d.rounded_rectangle((16, 14, 640, 92), 8, fill=(16, 22, 26, 238), outline=(70, 86, 92))
    d.text((30, 22), title, font=tm.font(24, True), fill=(205, 222, 190))
    d.text((30, 60), sub, font=tm.font(15), fill=(176, 192, 186))
    x0 = 16
    y0 = H - 16 - (16 + 34 * len(legend_items))
    d.rounded_rectangle((x0, y0, x0 + 330, H - 16), 8, fill=(16, 26, 32, 238), outline=(70, 86, 92))
    for i, (fn, text) in enumerate(legend_items):
        y = y0 + 10 + 34 * i
        fn(d, x0 + 14, y)
        d.text((x0 + 82, y + 5), text, font=tm.font(15), fill=(222, 230, 226))
    note = "타일 자리·데쥬레 지방·빼앗긴 타일은 초안 · 도시·길은 지금 게임 데이터"
    nw = d.textlength(note, font=tm.font(13))
    d.rounded_rectangle((W - nw - 30, H - 34, W - 14, H - 10), 6, fill=(16, 22, 26, 235), outline=(70, 86, 92))
    d.text((W - nw - 22, H - 30), note, font=tm.font(13), fill=(196, 208, 202))


def g_city(d, x, y):
    d.rectangle((x + 18, y + 6, x + 34, y + 22), fill=(236, 240, 232), outline=(28, 38, 34), width=2)


def g_badge(d, x, y):
    d.rounded_rectangle((x, y + 3, x + 56, y + 25), 6, fill=(18, 26, 24), outline=(214, 204, 176))
    d.ellipse((x + 6, y + 10, x + 14, y + 18), fill=GOOD_DOT["곡물"])
    d.text((x + 18, y + 4), "곡물", font=tm.font(13, True), fill=(238, 236, 226))


def g_captured(d, x, y):
    d.rectangle((x, y, x + 56, y + 28), fill=(150, 196, 118))
    tile = Image.new("L", (57, 29), 0)
    td = ImageDraw.Draw(tile)
    for k in range(-29, 57, 8):
        td.line(((k, 0), (k + 29, 29)), fill=255, width=3)
    d.bitmap((x, y), tile, fill=CAPTOR_COLOR)
    d.rectangle((x, y, x + 56, y + 28), outline=CAPTOR_COLOR, width=2)


def g_line(color, width, dash=0):
    def fn(d, x, y):
        if dash:
            tm.dashed(d, [(x + 2, y + 14), (x + 54, y + 14)], color, width, dash=dash)
        else:
            d.line((x + 2, y + 14, x + 54, y + 14), fill=color, width=width)
    return fn


# ── 시안 2: 땅 모양 그대로 (유로파 5식) ────────────────────────────────────────
def overlay_organic(img, tile):
    jur = tile.point(lut_of(jur_of))
    dej = tile.point(lut_of(dejure_of))
    cap = tile.point(lambda v: 255 if v == captured_id() else 0)
    tint = Image.new("RGBA", tile.size, (0, 0, 0, 0))
    for n, c in enumerate(CITY_ORDER, start=1):
        m = jur.point(lambda v, n=n: 70 if v == n else 0)
        tint.paste(JUR[c]["tint"] + (255,), mask=m)
    img.alpha_composite(wm.to_screen(tint, (0, 0, 0, 0)))
    e_tile = wm.to_screen(ImageChops.subtract(wm.edges(tile), wm.edges(jur)), 0)
    e_jur = wm.to_screen(ImageChops.subtract(wm.edges(jur), wm.edges(dej)).filter(ImageFilter.MaxFilter(3)), 0)
    e_dej = wm.to_screen(wm.edges(dej).filter(ImageFilter.MaxFilter(5)), 0)
    paste_mask(img, (232, 226, 206), e_tile, 120)
    paste_mask(img, (246, 236, 204), e_jur, 235)
    paste_mask(img, (255, 214, 120), ImageChops.multiply(e_dej, stripes(9, 18)), 255)
    cap_s = wm.to_screen(cap, 0)
    paste_mask(img, CAPTOR_COLOR, ImageChops.multiply(cap_s, stripes(3, 9)), 220)
    paste_mask(img, CAPTOR_COLOR, wm.edges(cap_s.point(lambda v: 255 if v > 128 else 0)).filter(ImageFilter.MaxFilter(3)), 255)


# ── 시안 1: 헥스 칸 ───────────────────────────────────────────────────────────
HEX = 8.5
DIRS = [(1, 0, 0), (0, 1, 60), (-1, 1, 120), (-1, 0, 180), (0, -1, 240), (1, -1, 300)]


def hex_center(q, r):
    return HEX * math.sqrt(3) * (q + r / 2), HEX * 1.5 * r


def overlay_hex(img):
    cells = {}
    for r in range(int(wm.Z0 / (1.5 * HEX)) - 2, int(wm.Z1 / (1.5 * HEX)) + 3):
        for q in range(int(wm.X0 / (HEX * math.sqrt(3))) - abs(r) - 2, int(wm.X1 / (HEX * math.sqrt(3))) + abs(r) + 3):
            x, z = hex_center(q, r)
            v = wm.realm_at(x, z)
            if v == wm.EMPIRE or v == wm.TAMAST:
                cells[(q, r)] = nearest(x, z, v, wobble=False)
    seed_cells = set()
    for n, (sx, sz, _, _, _) in enumerate(SEEDS):
        best = min(cells, key=lambda c: (hex_center(*c)[0] - sx) ** 2 + (hex_center(*c)[1] - sz) ** 2)
        seed_cells.add(best)
        cells[best] = n + 1
    layer = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    d = ImageDraw.Draw(layer)
    cap = captured_id()
    hatch = stripes(3, 9)
    cap_mask = Image.new("L", (W, H), 0)
    cm = ImageDraw.Draw(cap_mask)
    for (q, r), tid in cells.items():
        x, z = hex_center(q, r)
        corners = [P(x + HEX * math.cos(math.radians(a)), z + HEX * math.sin(math.radians(a))) for a in (-30, 30, 90, 150, 210, 270)]
        tint = JUR[SEEDS[tid - 1][2]]["tint"]
        d.polygon(corners, fill=tint + (105 if (q, r) in seed_cells else 52,), outline=(230, 224, 204, 70))
        if tid == cap:
            cm.polygon(corners, fill=255)
    for (q, r), tid in cells.items():
        x, z = hex_center(q, r)
        for dq, dr, ang in DIRS:
            other = cells.get((q + dq, r + dr), 0)
            if other == tid:
                continue
            a = P(x + HEX * math.cos(math.radians(ang - 30)), z + HEX * math.sin(math.radians(ang - 30)))
            b = P(x + HEX * math.cos(math.radians(ang + 30)), z + HEX * math.sin(math.radians(ang + 30)))
            if other and jur_of(other) == jur_of(tid):
                d.line((a, b), fill=(232, 226, 206, 150), width=1)
            elif other and dejure_of(other) == dejure_of(tid):
                d.line((a, b), fill=(246, 236, 204, 240), width=3)
            elif other:
                d.line((a, b), fill=(255, 214, 120, 255), width=4)
            else:
                d.line((a, b), fill=(246, 236, 204, 200), width=2)
    img.alpha_composite(layer)
    paste_mask(img, CAPTOR_COLOR, ImageChops.multiply(cap_mask, hatch), 230)


# ── 시안 3: 점과 선 ───────────────────────────────────────────────────────────
def overlay_sites(img):
    layer = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    d = ImageDraw.Draw(layer)
    rad = 24
    for c, info in JUR.items():
        mask = Image.new("L", (W, H), 0)
        md = ImageDraw.Draw(mask)
        pts = [tm.MAP["cities"][c]] + [p for _, p in info["tiles"]]
        for x, z in pts:
            px, py = P(x, z)
            md.ellipse((px - rad * tm.S, py - rad * tm.S * tm.SY, px + rad * tm.S, py + rad * tm.S * tm.SY), fill=255)
        for (x0, z0), (x1, z1) in zip(pts[:1] * len(pts), pts[1:]):
            md.line((P(x0, z0), P(x1, z1)), fill=255, width=int(rad * tm.S * 1.2))
        mask = mask.filter(ImageFilter.GaussianBlur(6)).point(lambda v: 255 if v > 110 else 0)
        mask = ImageChops.multiply(mask, wm.LAND)
        layer.paste(info["tint"] + (60,), mask=mask)
        ring = ImageChops.subtract(mask.filter(ImageFilter.MaxFilter(5)), mask)
        layer.paste(info["tint"] + (230,), mask=ImageChops.multiply(ring, stripes(6, 12)))
    for dj in (0, 1):
        pts = []
        for c, info in JUR.items():
            if info["dejure"] == dj:
                pts += [tm.MAP["cities"][c]] + [p for _, p in info["tiles"]]
        hull = convex_hull(pts)
        ring = tm.offset_poly(hull, -34)
        tm.dashed(d, [P(*p) for p in ring + ring[:1]], (255, 214, 120, 255), 3, dash=10)
    for c, info in JUR.items():
        cx, cz = tm.MAP["cities"][c]
        for _, (x, z) in info["tiles"]:
            tm.dashed(d, [P(cx, cz), P(x, z)], (240, 232, 210, 220), 2, dash=5)
    img.alpha_composite(layer)
    c, k = CAPTURED
    gx, gz = JUR[c]["tiles"][k][1]
    px, py = P(gx, gz)
    d2 = ImageDraw.Draw(img)
    d2.ellipse((px - 30, py - 22, px + 30, py + 22), outline=CAPTOR_COLOR, width=4)


def convex_hull(points):
    pts = sorted(set(tuple(p) for p in points))
    if len(pts) <= 2:
        return pts

    def cross(o, a, b):
        return (a[0] - o[0]) * (b[1] - o[1]) - (a[1] - o[1]) * (b[0] - o[0])
    lower, upper = [], []
    for p in pts:
        while len(lower) >= 2 and cross(lower[-2], lower[-1], p) <= 0:
            lower.pop()
        lower.append(p)
    for p in reversed(pts):
        while len(upper) >= 2 and cross(upper[-2], upper[-1], p) <= 0:
            upper.pop()
        upper.append(p)
    return lower[:-1] + upper[:-1]


# ── 한 장 만들기 ───────────────────────────────────────────────────────────────
def make(variant, base, tile):
    img = base.copy()
    if variant == 1:
        overlay_hex(img)
        title = "시안 1 · 헥스 칸"
        sub = "땅을 같은 크기 육각 칸으로 나눈다. 칸 하나가 타일이고, 몇 칸을 가져가는지 바로 보인다"
        legend = [(g_city, "도시 타일 (가공품을 만듦)"), (g_badge, "생산 타일 (1차 자원)"), (g_line((232, 226, 206), 1), "타일 경계"),
                  (g_line((246, 236, 204), 3), "관할구역 경계 (도시 하나)"), (g_line((255, 214, 120), 4), "데쥬레 지방 경계"), (g_captured, "빼앗긴 타일")]
    elif variant == 2:
        overlay_organic(img, tile)
        title = "시안 2 · 땅 모양 그대로 (유로파 5식)"
        sub = "타일을 땅 모양대로 나눈다. 판화풍 지도와 가장 잘 맞고, 크킹·유로파 지도와 같은 느낌"
        legend = [(g_city, "도시 타일 (가공품을 만듦)"), (g_badge, "생산 타일 (1차 자원)"), (g_line((232, 226, 206), 1), "타일 경계"),
                  (g_line((246, 236, 204), 3), "관할구역 경계 (도시 하나)"), (g_line((255, 214, 120), 4, dash=9), "데쥬레 지방 경계"),
                  (g_captured, "빼앗긴 타일")]
    else:
        overlay_sites(img)
        title = "시안 3 · 점과 선"
        sub = "땅을 나누지 않고, 도시 둘레에 생산지 표를 점선으로 잇는다. 가장 가볍고 지금 지도와 같다"
        legend = [(g_city, "도시 타일 (가공품을 만듦)"), (g_badge, "생산 타일 (1차 자원)"), (g_line((240, 232, 210), 2, dash=5), "도시와 생산지 잇기"),
                  (g_line((214, 186, 120), 3, dash=6), "관할구역 (옅은 면)"), (g_line((255, 214, 120), 3, dash=10), "데쥬레 지방 경계"),
                  (g_captured, "빼앗긴 타일 (동그라미)")]
    d = ImageDraw.Draw(img)
    tm.roads(d)
    wm.cities(d)
    made_labels(d)
    for c, info in JUR.items():
        for good, (x, z) in info["tiles"]:
            badge(d, x, z, good)
    for text, at in DEJURE_LABELS:
        wm.spaced(d, text, at, 20, fill=(255, 222, 150), gap=3)
    wm.spaced(d, "미지의 땅", (-250, -112), 24)
    wm.spaced(d, "남부 사막", (190, 205), 24)
    captured_note(d)
    frame(d, title, sub, legend)
    return img.convert("RGB")


if __name__ == "__main__":
    OUT_DIR.mkdir(parents=True, exist_ok=True)
    SEEDS = seeds()
    base = wm.base_layer()
    base.alpha_composite(wm.symbols())
    tile = tile_raster()
    names = {1: "jurisdiction_1_hex.png", 2: "jurisdiction_2_organic.png", 3: "jurisdiction_3_sites.png"}
    for v, name in names.items():
        make(v, base, tile).save(OUT_DIR / name)
        print(OUT_DIR / name)
