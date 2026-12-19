# -*- coding: utf-8 -*-
"""생산물 지도 — 도시 100개 초안 (by 무역클로드 2026-12-19)

지도 보기 4종(지형·정치·생산물·외교, 사용자 2026-12-19) 중 생산물 지도 시안.
- 경계는 정치 지도와 같다(political_map.py를 먼저 돌려 pol_raster.npz를 만든다)
- 관할구역 = 가운데 도시 타일 + 1차 자원 타일 여러 개 (TERRAIN_TILES 규칙: 1차 자원마다 생산 타일 하나, 도시를 자원이 감싼다)
- 자원 타일 자리: 그 자원의 지형(tile_of)이 몰린 쪽. 호숫가·바닷가 자원은 물가 쪽
- 색은 품목 분류별, 타일마다 품목 이름. 같은 품목 타일이 2개면 2배 생산(이름 옆 ×2)
실행: python tools/map/political_map.py && python tools/map/production_map.py
"""
import json, sys
from collections import Counter
from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw, ImageFont
from scipy import ndimage as ndi

sys.dont_write_bytecode = True
ROOT = Path(__file__).resolve().parents[2]
W100 = ROOT / "docs/production/research/world-100-20261219"
sys.path.insert(0, str(W100))
import w100lib as wl  # noqa: E402

D = json.loads((W100 / "cities_draft.json").read_text(encoding="utf-8"))
E = json.loads((ROOT / "balance-data/p0_economy.json").read_text(encoding="utf-8"))
R = np.load("D:/project/muyeok-tools/mock2d/pol_raster.npz")
dist, rid, biome, ids = R["dist"], R["rid"], R["biome"], list(R["ids"])
H, W = dist.shape; den = wl.den
PLAIN, FOREST, MOUNTAIN, DESERT, TUNDRA, LAKE, SEA, WILD = range(8)
yy, xx = np.mgrid[0:H, 0:W]
C = {c["id"]: c for c in D["cities"]}

KO = {k: v["ko"] for k, v in E["goods"].items()}
KO.update({k: v["ko"] for k, v in D["new_goods"].items()})
CLS = {k: v.get("class", "") for k, v in E["goods"].items()}
CLS.update({k: v.get("cls", "") for k, v in D["new_goods"].items()})
# 분류 → 색 (초안)
GROUP = {"식량": (236, 214, 92), "가축·수렵": (214, 150, 96), "광물": (150, 150, 165), "목재·석재": (150, 115, 80),
         "약초·향료": (120, 190, 120), "물고기": (110, 175, 225), "기타": (200, 160, 210)}
def group(g):
    if g == "fish": return "물고기"
    if g in ("livestock", "reindeer", "wool", "fur"): return "가축·수렵"
    if g in ("iron_ore", "silver_ore", "saltpeter", "silica", "salt", "clay"): return "광물"
    if g in ("logs", "stone"): return "목재·석재"
    if g in ("herbs", "spice", "incense", "woad"): return "약초·향료"
    if CLS.get(g) == "식료품" or g in ("grain", "barley", "rye", "grape", "date", "watermelon", "sugarcane", "honey"): return "식량"
    return "기타"

TER = {"평지": [PLAIN], "숲": [FOREST], "산": [MOUNTAIN], "사막": [DESERT], "툰드라": [TUNDRA]}
water = np.isin(biome, [LAKE, SEA])
near_water = ndi.binary_dilation(water, iterations=int(25 * den)) & ~water
touch_water = ndi.binary_dilation(water, iterations=2) & ~water

# 타일 경계 흔들기 (사용자 2026-12-19 "남부쪽은 … 완전 직선인데 완전 직선이면안돼 … 조금 자글자글하게")
_rng = np.random.default_rng(1219)
wx = np.zeros((H, W)); wy = np.zeros((H, W))
for sg, am in ((14, 7), (5, 2.5), (2, 1)):
    for a in (wx, wy):
        n = ndi.gaussian_filter(_rng.standard_normal((H, W)), sg); a += n / n.std() * am
tile = np.zeros((H, W), np.int32)     # 0 없음, -k 도시 타일, 양수 = 자원 타일 번호
tiles = []                            # (city, good)
CORE_KM = 40
for k, c in enumerate(ids, 1):
    m = dist == k
    if not m.any():
        continue
    cx, cy = wl.px(C[c]["x"], C[c]["z"])
    edt = ndi.distance_transform_edt(m)
    rc = min(CORE_KM * den, max(3, edt[cy, cx] * 0.55))
    # 도시 타일은 원 대신 불규칙한 다각형 (사용자 2026-12-19 "도시도 동그랗게말고 다각형으로 바꾸자")
    nv = int(_rng.integers(6, 9)); th0 = _rng.uniform(0, 2 * np.pi)
    ths = th0 + np.sort(_rng.uniform(0, 2 * np.pi, nv)) * 0.5 + np.arange(nv) * np.pi / nv
    rs = rc * _rng.uniform(0.75, 1.15, nv)
    pim = Image.new("L", (W, H), 0)
    ImageDraw.Draw(pim).polygon([(cx + r * np.cos(t), cy + r * np.sin(t)) for r, t in zip(rs, ths)], fill=1)
    core = m & (np.array(pim) > 0)
    core[cy, cx] = m[cy, cx]
    tile[core] = -k
    ring = m & ~core
    goods = C[c]["primary"]
    if not goods or not ring.any():
        tile[ring] = -k; continue
    ang = np.arctan2(yy + wy - cy, xx + wx - cx)  # 흔든 자리로 각도를 재서 타일 경계가 직선이 안 되게
    seeds = []
    used = []
    for g in goods:
        t = C[c]["tile_of"].get(g, "평지")
        want = ring & (near_water if t in ("호숫가", "사막 물가", "바닷가") else np.isin(biome, TER.get(t, [PLAIN])))
        if want.sum() < 20:
            want = ring
        a = np.angle(np.exp(1j * ang[want]).mean())
        for u in used:  # 같은 쪽에 몰리면 벌린다
            if abs(np.angle(np.exp(1j * (a - u)))) < 0.9:
                a = u + 0.9 * (1 if np.angle(np.exp(1j * (a - u))) >= 0 else -1)
        used.append(a); seeds.append(a)
    # 같은 넓이 부채꼴 (사용자 2026-12-19 "자원 타일별로 크기가 너무 다른부분 … 최소 크기를 좀더 늘려야"):
    # 자원을 방향 순서로 세우고, 도시 둘레 땅을 각도 순으로 같은 개수씩 나눈다 → 타일 넓이가 같다
    order = sorted(range(len(goods)), key=lambda i: seeds[i] % (2 * np.pi))
    sa = [seeds[i] % (2 * np.pi) for i in order]
    a0 = (sa[-1] + (sa[0] + 2 * np.pi - sa[-1]) / 2) % (2 * np.pi) if len(sa) > 1 else (sa[0] + np.pi) % (2 * np.pi)
    ry, rx = np.nonzero(ring)
    def split(a0_):
        rel = (ang[ry, rx] - a0_) % (2 * np.pi)
        return np.array_split(np.argsort(rel, kind="stable"), len(goods))
    chunks = split(a0)
    # 물가 자원(생선 등)은 그 타일이 꼭 물에 닿게 (사용자 2026-12-19 "여긴 생선이 호숫가에 안닿아있어"):
    # 나누는 시작 각도를 돌려 가며 물가 자원 타일이 물에 가장 많이 닿는 것을 고른다
    wet = [k_ for k_, i in enumerate(order) if C[c]["tile_of"].get(goods[i]) in ("호숫가", "사막 물가", "바닷가")]
    if wet:
        shore_px = touch_water[ry, rx]
        def score(ch_):
            return min(int(shore_px[ch_[k_]].sum()) for k_ in wet)
        cands = [split(a0 + t) for t in np.linspace(0, 2 * np.pi, 72, endpoint=False)]
        chunks = max(cands, key=score)
    for i, ch in zip(order, chunks):
        tiles.append((c, goods[i])); tile[ry[ch], rx[ch]] = len(tiles)

# 그리기
S = 2
img = np.zeros((H, W, 3), np.uint8); img[:] = (78, 70, 84)
img[biome == WILD] = (92, 72, 100)
for i, (c, g) in enumerate(tiles, 1):
    img[tile == i] = GROUP[group(g)]
img[tile < 0] = (245, 242, 235)
img[water] = (64, 100, 140)  # 호수도 바다와 같은 색 (사용자 2026-12-19 "산출물이랑 같은색이라 어지러워")
big = np.kron(img, np.ones((S, S, 1), np.uint8))
tB = np.kron(tile, np.ones((S, S), np.int32)); dB = np.kron(dist, np.ones((S, S), np.int32)); rB = np.kron(rid, np.ones((S, S), np.int16))
edge = lambda a: (a != np.roll(a, 1, 0)) | (a != np.roll(a, 1, 1))
land = dB > 0
big[edge(tB) & land & ~edge(dB)] = (110, 100, 90)                            # 자원 타일 사이: 가는 선
big[ndi.binary_dilation(edge(dB) & land, iterations=1)] = (60, 50, 50)        # 도시 관할구역
big[ndi.binary_dilation(edge(rB) & land, iterations=2)] = (20, 15, 20)        # 나라 경계

im = Image.fromarray(big); dr = ImageDraw.Draw(im)
F = lambda n: ImageFont.truetype("C:/Windows/Fonts/malgunbd.ttf", n)
fg, fc, ft, fs = F(17), F(20), F(54), F(30)
RENAME = {}
for f in ("names_v2.json", "names_v3.json"):
    p = W100 / f
    if p.exists():
        RENAME.update({k: v["ko"] for k, v in json.loads(p.read_text(encoding="utf-8"))["cities"].items()})
RENAME.update({"beaumarche": "캉트", "hvidborg": "노데"})
cnt = Counter(tiles)
done = set()
for i, (c, g) in enumerate(tiles, 1):
    m = tile == i
    e = ndi.distance_transform_edt(m)
    j, x = np.unravel_index(int(np.argmax(e)), e.shape)
    if e[j, x] < 4:
        continue
    lbl = KO.get(g, g) + (" ×2" if cnt[(c, g)] > 1 and (c, g) not in done else "")
    done.add((c, g))
    dr.text((x * S, j * S), lbl, font=fg, fill=(40, 30, 30), anchor="mm", stroke_width=3, stroke_fill=(255, 255, 255))
for c in ids:
    X, Y = (v * S for v in wl.px(C[c]["x"], C[c]["z"]))
    dr.ellipse((X - 4, Y - 4, X + 4, Y + 4), fill=(30, 70, 170), outline=(255, 255, 255), width=2)
    dr.text((X, Y - 6), RENAME.get(c, C[c]["ko"]), font=fc, fill=(25, 70, 180), anchor="mb", stroke_width=3, stroke_fill=(255, 255, 255))
for o in D["outposts"]:
    X, Y = (v * S for v in wl.px(o["x"], o["z"]))
    dr.polygon([(X, Y - 10), (X + 8, Y), (X, Y + 10), (X - 8, Y)], fill=(200, 40, 50), outline=(255, 255, 255))
    dr.text((X, Y + 12), o["ko"] + " (거점: 마물 재료)", font=fg, fill=(255, 220, 220), anchor="mt", stroke_width=3, stroke_fill=(60, 0, 0))
dr.text((20, 16), "생산물 지도 (도시 100곳 초안)", font=ft, fill=(255, 255, 255), stroke_width=5, stroke_fill=(0, 0, 0))
y = 90
for name, col in [("도시 타일", (245, 242, 235))] + list(GROUP.items())[:-1]:
    dr.rectangle((20, y, 52, y + 28), fill=col, outline=(0, 0, 0)); dr.text((62, y + 14), name, font=fs, fill=(255, 255, 255), anchor="lm", stroke_width=4, stroke_fill=(0, 0, 0)); y += 40
dr.text((20, y + 6), "같은 자원 타일 2개 = ×2 생산 / 자원 타일 자리는 초안", font=fs, fill=(255, 255, 255), stroke_width=4, stroke_fill=(0, 0, 0))
im = im.resize((im.width * 3 // 4, im.height * 3 // 4), Image.LANCZOS)
im.save(W100 / "production_map.png")
print("saved", im.size, "tiles", len(tiles), "cities", len(ids), "goods", len(set(g for _, g in tiles)))
