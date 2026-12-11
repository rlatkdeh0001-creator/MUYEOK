# -*- coding: utf-8 -*-
"""지형 표시 시안 3장 (2026-12-11, 무역클로드). 게임 코드가 아니라 기획 시안 그림을 만드는 스크립트다.

- 도시 자리, 길, 길 종류, 나라 색은 balance-data/p0_economy.json 에서 읽는다(게임과 같은 배치).
- 지형(툰드라·사막·호수·산맥)의 모양과 자리는 초안이라 이 파일의 TERRAIN 에 둔다.
- 지도 카메라처럼 52도 기울여 본 모습을 흉내 낸다(남북 방향만 sin 52도로 줄임, 원근은 뺌).
실행: PYTHONIOENCODING=utf-8 python tools/mockups/terrain_mockups.py
"""
import json
import math
import random
from pathlib import Path

from PIL import Image, ImageDraw, ImageFont

ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / "docs/production/research/map-terrain-20261211"
DATA = json.loads((ROOT / "balance-data/p0_economy.json").read_text(encoding="utf-8"))
MAP = DATA["map"]
FONT = "C:/Windows/Fonts/malgun.ttf"
FONT_BOLD = "C:/Windows/Fonts/malgunbd.ttf"

W, H = 1280, 720
S = 1.62                              # 화면 픽셀 / km
SY = math.sin(math.radians(52.0))     # 지도 카메라 기울기 52도
CX, CY = 600, 372
BACKDROP = (16, 28, 26)
ROAD = {"normal": (127, 151, 134), "mountain": (163, 132, 106), "desert": (217, 191, 134), "highway": (190, 206, 184)}

# ── 지형 초안 (km, +x 동쪽, +z 남쪽, 티엘이 0,0) ─────────────────────────────
TERRAIN = {
    # 북부: 툰드라 띠. 아이젠부르크(-10,-125)가 남쪽 끝 가까이에 있다.
    "tundra": [(-150, -92), (-60, -100), (0, -96), (90, -92), (205, -88), (210, -225), (-120, -225), (-150, -170)],
    # 남부: 사막. 코른펠트(-15,90)의 남쪽, 타마스트(35,145)가 안에 있다.
    "desert": [(-125, 114), (-60, 108), (0, 106), (60, 100), (120, 106), (185, 122), (205, 232), (-140, 234)],
    # 동쪽: 동호. 잘츠브뤼크(95,40)가 서쪽 물가에 있다.
    "lake": [(128, -80), (141, -94), (157, -86), (166, -52), (169, -6), (165, 44), (159, 92), (147, 110),
             (133, 104), (125, 70), (121, 30), (126, -10), (122, -46)],
}
# 서쪽 산맥의 능선 (2026-12-11 고침). 사용자: "서쪽외길은아니고 대로가 1개있고 산길은 여러개가있는식이야".
# 초안: 산맥이 티엘과 그렌츠슈타트(-105,-15) 사이를 남북으로 지난다. 티엘–그렌츠슈타트 대로가 지나는 자리(z -30~-10)만
# 끊겨 있고, 코른펠트–그렌츠슈타트(z 약 44)와 아이젠부르크–그렌츠슈타트(z 약 -45)는 산을 넘는 산길이다.
RIDGES = [
    [(-38, -160), (-55, -128), (-68, -98), (-75, -68), (-74, -44), (-72, -31)],
    [(-72, -9), (-70, 12), (-73, 40), (-78, 70), (-84, 104)],
]
# 길 종류: 대로·산길 배정은 사용자 확정 2026-12-11("좋네 내가원한게 이런거야"). 데이터(mountain_routes)에는 지형 표시 단계에서 넣고,
# 그때까지는 그림에서만 바꾼다. 지금 데이터에서는 아이젠부르크–그렌츠슈타트만 산길이다.
DRAFT_KIND = {"tiel|grenzstadt": "highway", "kornfeld|grenzstadt": "mountain"}


def P(x, z):
    return (CX + x * S, CY + z * S * SY)


def wobble(poly, step=7.0, amp=4.0, seed=7):
    """Break straight edges into an uneven coastline-like edge (deterministic)."""
    rng = random.Random(seed)
    out = []
    for (x0, z0), (x1, z1) in zip(poly, poly[1:] + poly[:1]):
        seg = math.hypot(x1 - x0, z1 - z0)
        n = max(1, int(seg / step))
        nx, nz = -(z1 - z0) / seg, (x1 - x0) / seg
        for k in range(n):
            t = k / n
            j = 0 if k == 0 else rng.uniform(-amp, amp)
            out.append((x0 + (x1 - x0) * t + nx * j, z0 + (z1 - z0) * t + nz * j))
    return out


for _key, _amp in (("tundra", 5.0), ("desert", 5.0), ("lake", 1.6)):
    TERRAIN[_key] = wobble(TERRAIN[_key], 7.0 if _key != "lake" else 5.0, _amp, seed=len(_key))


def inside(x, z, poly):
    hit = False
    j = len(poly) - 1
    for i in range(len(poly)):
        xi, zi = poly[i]
        xj, zj = poly[j]
        if (zi > z) != (zj > z) and x < (xj - xi) * (z - zi) / (zj - zi) + xi:
            hit = not hit
        j = i
    return hit


def jitter_grid(poly, step, rng, keep=1.0):
    xs = [p[0] for p in poly]
    zs = [p[1] for p in poly]
    pts = []
    z = min(zs)
    row = 0
    while z <= max(zs):
        x = min(xs) + (step / 2 if row % 2 else 0)
        while x <= max(xs):
            px = x + rng.uniform(-0.45, 0.45) * step
            pz = z + rng.uniform(-0.45, 0.45) * step
            if inside(px, pz, poly) and rng.random() < keep:
                pts.append((px, pz))
            x += step
        z += step * 0.8
        row += 1
    return pts


def resample(line, spacing):
    out = []
    for (x0, z0), (x1, z1) in zip(line, line[1:]):
        seg = math.hypot(x1 - x0, z1 - z0)
        n = max(1, int(seg / spacing))
        for k in range(n):
            t = k / n
            out.append(((x0 + (x1 - x0) * t, z0 + (z1 - z0) * t), ((x1 - x0) / seg, (z1 - z0) / seg)))
    (x0, z0), (x1, z1) = line[-2], line[-1]
    seg = math.hypot(x1 - x0, z1 - z0)
    out.append(((x1, z1), ((x1 - x0) / seg, (z1 - z0) / seg)))
    return out


def offset_poly(poly, d):
    """Move every vertex inward by d km along its averaged edge normal (good enough for a mockup)."""
    n = len(poly)
    area = sum(poly[i][0] * poly[(i + 1) % n][1] - poly[(i + 1) % n][0] * poly[i][1] for i in range(n))
    sign = 1 if area > 0 else -1
    out = []
    for i in range(n):
        a, b, c = poly[i - 1], poly[i], poly[(i + 1) % n]
        n1 = (-(b[1] - a[1]), b[0] - a[0])
        n2 = (-(c[1] - b[1]), c[0] - b[0])
        l1 = math.hypot(*n1) or 1
        l2 = math.hypot(*n2) or 1
        nx = n1[0] / l1 + n2[0] / l2
        nz = n1[1] / l1 + n2[1] / l2
        ln = math.hypot(nx, nz) or 1
        out.append((b[0] + sign * nx / ln * d, b[1] + sign * nz / ln * d))
    return out


def band(line, half):
    left, right = [], []
    for (x, z), (tx, tz) in resample(line, 6):
        nx, nz = -tz, tx
        left.append((x + nx * half, z + nz * half))
        right.append((x - nx * half, z - nz * half))
    return left + right[::-1]


def font(size, bold=False):
    return ImageFont.truetype(FONT_BOLD if bold else FONT, size)


def rgba(rgb, a):
    return (rgb[0], rgb[1], rgb[2], a)


# ── 기호 ───────────────────────────────────────────────────────────────────
def stipple(d, poly, rng, step, color, r=1.2):
    for x, z in jitter_grid(poly, step, rng):
        px, py = P(x, z)
        d.ellipse((px - r, py - r, px + r, py + r), fill=color)


def dashes(d, poly, rng, step, color, length=5.0, keep=0.85):
    for x, z in jitter_grid(poly, step, rng, keep):
        a, b = P(x - length / 2, z), P(x + length / 2, z)
        d.line((a, b), fill=color, width=1)


def tufts(d, poly, rng, step, color):
    for x, z in jitter_grid(poly, step, rng, 0.8):
        px, py = P(x, z)
        d.line((px - 4, py, px + 4, py), fill=color, width=1)
        for dx, top in ((-2.5, -4.5), (0, -6.5), (2.5, -4.5)):
            d.line((px + dx * 0.4, py, px + dx, py + top), fill=color, width=1)


def dunes(d, poly, rng, step, color):
    for x, z in jitter_grid(poly, step, rng, 0.85):
        px, py = P(x, z)
        w = rng.uniform(9, 13)
        d.arc((px - w, py - 3.5, px + w, py + 5), start=195, end=345, fill=color, width=2)


def hachures(d, line, rng, color_in, color_out):
    for (x, z), (tx, tz) in resample(line, 3.6):
        nx, nz = -tz, tx
        for side in (1, -1):
            j = rng.uniform(-0.6, 0.6)
            a = (x + nx * side * 1.2 + tx * j, z + nz * side * 1.2 + tz * j)
            m = (x + nx * side * 6.5 + tx * j, z + nz * side * 6.5 + tz * j)
            far = rng.uniform(13, 17)
            b = (x + nx * side * 7.5 + tx * j, z + nz * side * 7.5 + tz * j)
            c = (x + nx * side * far + tx * j, z + nz * side * far + tz * j)
            d.line((P(*a), P(*m)), fill=color_in, width=2)     # 가파른 쪽: 짧고 굵게
            d.line((P(*b), P(*c)), fill=color_out, width=1)    # 완만한 쪽: 길고 가늘게


def peaks(d, line, rng, light, dark, edge):
    items = []
    for i, ((x, z), (tx, tz)) in enumerate(resample(line, 8.5)):
        nx, nz = -tz, tx
        off = 6 if i % 2 else -6
        items.append((x + nx * off + rng.uniform(-1.5, 1.5), z + nz * off + rng.uniform(-1.5, 1.5)))
    items.sort(key=lambda p: P(*p)[1])
    for x, z in items:
        px, py = P(x, z)
        w = rng.uniform(10, 14)
        h = rng.uniform(14, 20)
        apex = (px, py - h)
        d.polygon([(px - w, py), apex, (px, py)], fill=light)
        d.polygon([(px, py), apex, (px + w, py)], fill=dark)
        for k in range(1, 4):
            t = k / 4
            d.line(((px + w * t * 0.9, py), (px + w * t * 0.2, py - h * (1 - t) * 0.9)), fill=edge, width=1)
        d.line([(px - w, py), apex, (px + w, py)], fill=edge, width=1)


def lake(d, poly, fill, shore, lines):
    d.polygon([P(*p) for p in poly], fill=fill)
    d.line([P(*p) for p in poly + poly[:1]], fill=shore, width=2)
    for dist, alpha in lines:
        inner = offset_poly(poly, dist)
        d.line([P(*p) for p in inner + inner[:1]], fill=rgba(shore, alpha), width=1)


# ── 공통 바탕: 나라 원판, 길, 도시 ─────────────────────────────────────────────
def base(img):
    d = ImageDraw.Draw(img)
    order = sorted(MAP["cities"], key=lambda c: 0 if DATA["cities"][c]["realm"] == "tiel_empire" else 1)
    for c in order:
        x, z = MAP["cities"][c]
        col = MAP["realm_colors"][DATA["cities"][c]["realm"]]
        rx, ry = 62 * S, 62 * S * SY
        px, py = P(x, z)
        d.ellipse((px - rx, py - ry, px + rx, py + ry), fill=col)


def roads(d):
    mountain = {tuple(sorted(r)) for r in DATA["mountain_routes"]}
    desert = {tuple(sorted(r)) for r in DATA["desert_routes"]}
    for key, bends in MAP["roads"].items():
        a, b = key.split("|")
        pts = [MAP["cities"][a]] + [tuple(p) for p in bends] + [MAP["cities"][b]]
        kind = "mountain" if tuple(sorted((a, b))) in mountain else "desert" if tuple(sorted((a, b))) in desert else "normal"
        kind = DRAFT_KIND.get(key, kind)
        if kind == "mountain":
            dashed(d, [P(*p) for p in pts], ROAD[kind], 3)   # 산길은 점선
        else:
            d.line([P(*p) for p in pts], fill=ROAD[kind], width=6 if kind == "highway" else 4, joint="curve")


def dashed(d, pts, fill, width, dash=9):
    for (x0, y0), (x1, y1) in zip(pts, pts[1:]):
        n = max(1, int(math.hypot(x1 - x0, y1 - y0) / dash))
        for k in range(0, n, 2):
            t0, t1 = k / n, min(1, (k + 1) / n)
            d.line(((x0 + (x1 - x0) * t0, y0 + (y1 - y0) * t0), (x0 + (x1 - x0) * t1, y0 + (y1 - y0) * t1)), fill=fill, width=width)


def cities(d):
    f = font(15, True)
    for c, (x, z) in MAP["cities"].items():
        px, py = P(x, z)
        r = 9 if c == "tiel" else 7
        d.rectangle((px - r, py - r, px + r, py + r), fill=(232, 239, 233), outline=(40, 52, 48))
        name = DATA["cities"][c]["ko"]
        tw = d.textlength(name, font=f)
        d.rounded_rectangle((px - tw / 2 - 6, py - r - 30, px + tw / 2 + 6, py - r - 6), 4, fill=(30, 42, 39))
        d.text((px - tw / 2, py - r - 29), name, font=f, fill=(233, 239, 236))


def labels(d, items, color=(168, 188, 184), box=True):
    f = font(14)
    for text, (x, z) in items:
        px, py = P(x, z)
        tw = d.textlength(text, font=f)
        if box:
            d.rounded_rectangle((px - tw / 2 - 6, py - 1, px + tw / 2 + 6, py + 21), 4, fill=(16, 28, 26))
        d.text((px - tw / 2, py), text, font=f, fill=color)


def frame(d, title, sub, legend):
    d.text((26, 18), title, font=font(22, True), fill=(175, 215, 165))
    d.text((26, 52), sub, font=font(14), fill=(168, 188, 184))
    d.text((26, H - 30), "지형의 모양과 자리는 초안 · 도시·길·나라 색은 지금 게임 데이터 · 52도 기울인 지도 카메라 흉내",
           font=font(13), fill=(120, 140, 136))
    x0, y0 = 1010, min(430, H - 36 - (44 * len(legend) + 20))
    d.rounded_rectangle((x0, y0, 1262, y0 + 44 * len(legend) + 20), 8, fill=(24, 36, 33), outline=(60, 78, 72))
    for i, (draw_fn, text) in enumerate(legend):
        y = y0 + 14 + 44 * i
        draw_fn(d, x0 + 14, y)
        d.text((x0 + 78, y + 6), text, font=font(14), fill=(220, 230, 226))


def swatch_box(d, x, y, fill=None):
    if fill:
        d.rectangle((x, y, x + 52, y + 30), fill=fill)


def make(variant):
    rng = random.Random(20261211)
    img = Image.new("RGBA", (W, H), BACKDROP + (255,))
    base(img)
    layer = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    d = ImageDraw.Draw(layer)
    if variant == 1:
        sand, tund, ridge_in, ridge_out = (226, 208, 160, 150), (196, 214, 222, 115), (222, 210, 182, 215), (222, 210, 182, 140)
        stipple(d, TERRAIN["desert"], rng, 6.2, sand)
        dashes(d, TERRAIN["tundra"], rng, 10.5, tund, keep=0.75)
        for line in RIDGES:
            hachures(d, line, rng, ridge_in, ridge_out)
        lake(d, TERRAIN["lake"], (24, 52, 70, 255), (143, 179, 199), [(3.0, 150), (6.5, 100), (10.5, 60)])
        title = "시안 1 · 흑백 기호 (점 · 빗금)"
        sub = "말씀하신 그대로: 사막은 점, 산맥은 빗금(하슈르). 땅 색은 그대로 두고 밝은 기호만 얹는다"
        legend = [
            (lambda d, x, y: [d.ellipse((x + 6 + i * 9, y + 8 + (i % 2) * 9, x + 8.5 + i * 9, y + 10.5 + (i % 2) * 9), fill=sand) for i in range(5)], "사막 — 점"),
            (lambda d, x, y: [d.line((x + 4 + i * 7, y + 4, x + 4 + i * 7, y + 26), fill=ridge_in, width=2) for i in range(7)], "산맥 — 빗금"),
            (lambda d, x, y: [d.line((x + 4 + (i % 2) * 14, y + 6 + i * 6, x + 22 + (i % 2) * 14, y + 6 + i * 6), fill=tund) for i in range(4)], "툰드라 — 짧은 가로선"),
            (lambda d, x, y: [d.rectangle((x, y, x + 52, y + 30), fill=(24, 52, 70)), d.line((x + 4, y + 10, x + 48, y + 10), fill=(143, 179, 199)), d.line((x + 4, y + 18, x + 48, y + 18), fill=(110, 140, 160))], "호수 — 물가선"),
        ]
    elif variant == 2:
        d.polygon([P(*p) for p in TERRAIN["tundra"]], fill=(150, 175, 186, 58))
        d.polygon([P(*p) for p in TERRAIN["desert"]], fill=(201, 164, 96, 70))
        for line in RIDGES:
            d.polygon([P(*p) for p in band(line, 17)], fill=(118, 102, 84, 150))
        sand, tund = (240, 214, 150, 170), (212, 228, 236, 130)
        stipple(d, TERRAIN["desert"], rng, 6.5, sand)
        dashes(d, TERRAIN["tundra"], rng, 10, tund)
        for line in RIDGES:
            hachures(d, line, rng, (235, 220, 190, 200), (235, 220, 190, 120))
        lake(d, TERRAIN["lake"], (43, 95, 128, 255), (156, 196, 216), [(3.5, 130), (8, 80)])
        title = "시안 2 · 색 면 + 기호"
        sub = "지형마다 옅은 색을 깔고 그 위에 같은 기호를 얹는다. 멀리서도 어디가 사막·산맥인지 바로 보인다"
        legend = [
            (lambda d, x, y: (d.rectangle((x, y, x + 52, y + 30), fill=(120, 101, 62)), [d.ellipse((x + 6 + i * 9, y + 9 + (i % 2) * 9, x + 8.5 + i * 9, y + 11.5 + (i % 2) * 9), fill=sand) for i in range(5)]), "사막 — 모래색 + 점"),
            (lambda d, x, y: (d.rectangle((x, y, x + 52, y + 30), fill=(92, 82, 70)), [d.line((x + 4 + i * 7, y + 4, x + 4 + i * 7, y + 26), fill=(235, 220, 190), width=2) for i in range(7)]), "산맥 — 갈회색 + 빗금"),
            (lambda d, x, y: (d.rectangle((x, y, x + 52, y + 30), fill=(70, 88, 94)), [d.line((x + 4 + (i % 2) * 14, y + 6 + i * 6, x + 22 + (i % 2) * 14, y + 6 + i * 6), fill=tund) for i in range(4)]), "툰드라 — 청회색 + 가로선"),
            (lambda d, x, y: (d.rectangle((x, y, x + 52, y + 30), fill=(43, 95, 128)), d.line((x + 4, y + 12, x + 48, y + 12), fill=(156, 196, 216))), "호수 — 파랑 + 물가선"),
        ]
    else:
        sand = (226, 206, 156, 200)
        dunes(d, TERRAIN["desert"], rng, 15, sand)
        stipple(d, TERRAIN["desert"], rng, 11, (226, 206, 156, 120), r=1.0)
        tufts(d, TERRAIN["tundra"], rng, 13.5, (200, 216, 222, 150))
        lake(d, TERRAIN["lake"], (24, 52, 70, 255), (143, 179, 199), [(3.0, 160), (6.0, 120), (9.5, 80), (13.5, 50)])
        for line in RIDGES:
            peaks(d, line, rng, (205, 192, 160, 235), (96, 84, 68, 235), (232, 222, 196, 235))
        title = "시안 3 · 그림 기호 (판화풍)"
        sub = "참고 지도처럼 작은 산 그림·모래 언덕·풀포기·물결선을 쓴다. 가장 지도 같지만 가장 복잡하다"
        legend = [
            (lambda d, x, y: [d.arc((x + 4 + i * 16, y + 8, x + 22 + i * 16, y + 20), start=195, end=345, fill=sand, width=2) for i in range(3)], "사막 — 모래 언덕"),
            (lambda d, x, y: peaks(d, [((x + 16 - CX) / S, (y + 26 - CY) / (S * SY)), ((x + 44 - CX) / S, (y + 26 - CY) / (S * SY))], random.Random(1), (205, 192, 160), (96, 84, 68), (232, 222, 196)), "산맥 — 작은 산 그림"),
            (lambda d, x, y: tufts(d, [((x - CX) / S, (y - CY) / (S * SY)), ((x + 52 - CX) / S, (y - CY) / (S * SY)), ((x + 52 - CX) / S, (y + 30 - CY) / (S * SY)), ((x - CX) / S, (y + 30 - CY) / (S * SY))], random.Random(2), 9, (200, 216, 222)), "툰드라 — 풀포기"),
            (lambda d, x, y: (d.rectangle((x, y, x + 52, y + 30), fill=(24, 52, 70)), [d.line((x + 4 + k * 3, y + 6 + k * 5, x + 48 - k * 3, y + 6 + k * 5), fill=(143, 179, 199)) for k in range(4)]), "호수 — 물결선 여러 겹"),
        ]
    legend += [
        (lambda d, x, y: d.line((x + 2, y + 15, x + 50, y + 15), fill=ROAD["highway"], width=6), "대로 — 굵은 선"),
        (lambda d, x, y: dashed(d, [(x + 2, y + 15), (x + 50, y + 15)], ROAD["mountain"], 3, dash=6), "산길 — 점선"),
    ]
    img.alpha_composite(layer)
    d = ImageDraw.Draw(img)
    roads(d)
    cities(d)
    labels(d, [("툰드라 (북부)", (80, -178)), ("남부 사막", (118, 190)), ("서쪽 산맥", (-122, 78)),
               ("대로", (-60, -6)), ("산길", (-98, 40)), ("산길", (-100, -66)), ("← 미지의 땅", (-205, -40))])
    labels(d, [("동호", (146, 4))], color=(200, 222, 232), box=False)
    frame(d, title, sub, legend)
    return img.convert("RGB")


if __name__ == "__main__":
    OUT.mkdir(parents=True, exist_ok=True)
    names = {1: "terrain_mockup_1_ink.png", 2: "terrain_mockup_2_tint.png", 3: "terrain_mockup_3_pictorial.png"}
    for v, name in names.items():
        make(v).save(OUT / name)
        print(OUT / name)
