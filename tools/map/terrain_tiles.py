# -*- coding: utf-8 -*-
"""지형 타일 도식 (초안, by 무역클로드 2026-12-19)

지금 3D 지형 데이터(biomes.png 지형 종류, borders.png 관할구역)를 읽어
관할구역을 '지형이 같은 덩어리'로 잘라 지형 타일을 만든다.
- 타일 = 한 도시의 관할구역 안에서 같은 지형이 이어진 덩어리
- 너무 작은 조각(MIN_KM2 미만)은 같은 관할구역의 맞닿은 큰 타일에 붙인다
- 호수(또는 바다)에 맞닿은 타일은 '호숫가 타일'(바닷가 타일)
- 도시 = 자기 타일 중 하나라도 호숫가 타일이면 '호숫가 도시' (전쟁으로 타일이 넘어가면 다시 계산)
실행: venv python tools/map/terrain_tiles.py  → docs/production/research/terrain-tiles-20261219/
"""
import json, sys
from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw, ImageFont
from scipy import ndimage as ndi

sys.dont_write_bytecode = True
ROOT = Path(__file__).resolve().parents[2]
T = ROOT / "game/map3d/terrain"
OUT = ROOT / "docs/production/research/terrain-tiles-20261219"
OUT.mkdir(parents=True, exist_ok=True)

PLAIN, FOREST, MOUNTAIN, DESERT, TUNDRA, LAKE, SEA, WILD = range(8)  # tools/map/build_terrain.py와 같다
KO = {PLAIN: "평지", FOREST: "숲", MOUNTAIN: "산", DESERT: "사막", TUNDRA: "툰드라", WILD: "마물 땅"}
COL = {PLAIN: (196, 204, 140), FOREST: (92, 140, 84), MOUNTAIN: (150, 126, 104), DESERT: (226, 198, 132),
       TUNDRA: (214, 224, 228), WILD: (120, 96, 130), LAKE: (92, 150, 210), SEA: (52, 92, 140)}
MIN_KM2 = 300          # 초안: 이보다 작은 지형 조각은 이웃 타일에 붙인다
LAKE_REACH = 1         # 초안: 호수에서 1표본(약 1.9km) 안에 닿으면 호숫가

L = json.loads((T / "layout.json").read_text(encoding="utf-8"))
DATA = json.loads((ROOT / "balance-data/p0_economy.json").read_text(encoding="utf-8"))
den, (ox, oz) = L["density"], L["origin"]
KM2 = (1 / den) ** 2
biome = np.array(Image.open(T / "biomes.png"))[:, :, 0].astype(np.int16)
dist = np.array(Image.open(T / "borders.png"))[:, :, 1].astype(np.int16)
names = L["districts"]
H, W = biome.shape


def px(x, z):
    return int(round((x - ox) * den)), int(round((z - oz) * den))


# 1) 관할구역 × 지형 덩어리
tile = np.zeros((H, W), np.int32)
info = {}
nid = 0
for d in range(1, len(names) + 1):
    for b in KO:
        lab, n = ndi.label((dist == d) & (biome == b))
        for k in range(1, n + 1):
            nid += 1
            m = lab == k
            tile[m] = nid
            info[nid] = dict(city=names[d - 1], terrain=b, n=int(m.sum()))

# 2) 작은 조각을 같은 관할구역의 맞닿은 타일 중 가장 큰 것에 붙인다 (작은 것부터)
st = np.ones((3, 3), bool)
changed = True
while changed:
    changed = False
    for t in sorted(info, key=lambda t: info[t]["n"]):
        if t not in info or info[t]["n"] * KM2 >= MIN_KM2:
            continue
        m = tile == t
        ring = ndi.binary_dilation(m, st) & ~m
        nb = [u for u in np.unique(tile[ring]) if u and u != t and u in info and info[u]["city"] == info[t]["city"]]
        if not nb:
            continue
        u = max(nb, key=lambda u: info[u]["n"])
        tile[m] = u
        info[u]["n"] += info[t]["n"]
        del info[t]
        changed = True

# 3) 호숫가·바닷가
lake_near = ndi.binary_dilation(biome == LAKE, st, iterations=LAKE_REACH)
sea_near = ndi.binary_dilation(biome == SEA, st, iterations=LAKE_REACH)
tiles = []
order = sorted(info, key=lambda t: (names.index(info[t]["city"]), -info[t]["n"]))
remap = {t: i + 1 for i, t in enumerate(order)}
city_px = {c: px(*DATA["map"]["cities"][c]) for c in names}
for t in order:
    m = tile == t
    ys, xs = np.nonzero(m)
    c = info[t]["city"]
    cx, cy = city_px[c]
    tiles.append(dict(id=remap[t], city=c, terrain=KO[info[t]["terrain"]],
                      area_km2=round(info[t]["n"] * KM2), lake=bool((m & lake_near).any()),
                      sea=bool((m & sea_near).any()), city_tile=bool(tile[cy, cx] == t),
                      center_km=[round(xs.mean() / den + ox, 1), round(ys.mean() / den + oz, 1)]))
tid = np.zeros_like(tile)
for t, i in remap.items():
    tid[tile == t] = i

# 4) 도시 요약
ko = {c: DATA["cities"][c]["ko"] for c in names}
cities = []
for c in names:
    ts = [t for t in tiles if t["city"] == c]
    ct = next((t for t in ts if t["city_tile"]), None)
    mix = {}
    for t in ts:
        mix[t["terrain"]] = mix.get(t["terrain"], 0) + t["area_km2"]
    cities.append(dict(city=c, ko=ko[c], realm=DATA["cities"][c]["realm"],
                       city_terrain=ct["terrain"] if ct else "(도시 자리가 물가/경계 — 확인 필요)",
                       tiles=len(ts), terrain_km2=mix, lakeside=any(t["lake"] for t in ts),
                       coast=any(t["sea"] for t in ts),
                       lake_tiles=[t["id"] for t in ts if t["lake"]]))
json.dump(dict(_comment="초안 (by 무역클로드 2026-12-19). tools/map/terrain_tiles.py가 biomes.png·borders.png에서 만든다. "
                        "MIN_KM2=%d, LAKE_REACH=%d표본" % (MIN_KM2, LAKE_REACH), tiles=tiles, cities=cities),
          open(OUT / "terrain_tiles.json", "w", encoding="utf-8"), ensure_ascii=False, indent=1)

# 5) 전쟁 예시: 호숫가가 아닌 도시가, 맞닿은 이웃의 호숫가 타일을 가져가면 호숫가 도시가 된다
example = None
for c in cities:
    if c["lakeside"]:
        continue
    mine = np.isin(tid, [t["id"] for t in tiles if t["city"] == c["city"]])
    ring = ndi.binary_dilation(mine, st) & ~mine
    for u in np.unique(tid[ring]):
        tu = tiles[u - 1] if u else None
        if tu and tu["lake"] and not tu["city_tile"]:
            example = (c["city"], tu)
            break
    if example:
        break

# 6) 그림
ys, xs = np.nonzero(dist > 0)
x0, x1, y0, y1 = xs.min() - 20, xs.max() + 20, ys.min() - 20, ys.max() + 20


def draw(path, title, captured=None):
    img = np.zeros((H, W, 3), np.uint8)
    for b, col in COL.items():
        img[biome == b] = col
    img[dist == 0] = (img[dist == 0] * 0.55).astype(np.uint8)
    img[(biome == LAKE)] = COL[LAKE]
    own = tid.copy()
    if captured:
        winner, tl = captured
        own_city = {t["id"]: t["city"] for t in tiles}
        own_city[tl["id"]] = winner
    lakeset = [t["id"] for t in tiles if t["lake"]]
    lk = np.isin(tid, lakeset)
    hatch = ((np.add.outer(np.arange(H), np.arange(W)) // 3) % 4 == 0)
    img[lk & hatch] = (60, 120, 200)
    tb = (tid != np.roll(tid, 1, 0)) | (tid != np.roll(tid, 1, 1))
    img[tb & (tid > 0)] = (40, 40, 40)
    dd = dist.copy()
    if captured:
        dd[tid == tl["id"]] = names.index(winner) + 1
    db = ndi.binary_dilation((dd != np.roll(dd, 1, 0)) | (dd != np.roll(dd, 1, 1)), st) & (dd > 0)
    img[db] = (15, 15, 15)
    if captured:
        m = tid == tl["id"]
        img[m & ~hatch & ~db] = (240, 150, 70)
    im = Image.fromarray(img[y0:y1, x0:x1]).resize(((x1 - x0) * 2, (y1 - y0) * 2), Image.NEAREST)
    d = ImageDraw.Draw(im)
    f = ImageFont.truetype("C:/Windows/Fonts/malgunbd.ttf", 15)
    fb = ImageFont.truetype("C:/Windows/Fonts/malgunbd.ttf", 24)
    lakeside = {c["city"] for c in cities if c["lakeside"]}
    if captured:
        # 넘어간 뒤 주인 기준으로 다시 계산한다 (잃은 쪽도 빠질 수 있다)
        lakeside = {own_city[t["id"]] for t in tiles if t["lake"]}
    for c in names:
        cx, cy = city_px[c]
        X, Y = (cx - x0) * 2, (cy - y0) * 2
        r = 7 if c in lakeside else 5
        d.ellipse((X - r, Y - r, X + r, Y + r), fill=(80, 170, 255) if c in lakeside else (255, 255, 255), outline=(0, 0, 0), width=2)
        d.text((X + 9, Y - 10), ko[c], font=f, fill=(255, 255, 255), stroke_width=3, stroke_fill=(0, 0, 0))
    d.text((16, 12), title, font=fb, fill=(255, 255, 255), stroke_width=4, stroke_fill=(0, 0, 0))
    lx, ly = 16, 52
    for b in (PLAIN, FOREST, MOUNTAIN, DESERT, TUNDRA, WILD, LAKE):
        d.rectangle((lx, ly, lx + 18, ly + 14), fill=COL[b], outline=(0, 0, 0))
        d.text((lx + 24, ly - 3), KO.get(b, "호수"), font=f, fill=(255, 255, 255), stroke_width=3, stroke_fill=(0, 0, 0))
        ly += 22
    d.text((lx, ly + 4), "파란 빗금 = 호숫가 타일 / 파란 점 = 호숫가 도시", font=f, fill=(255, 255, 255), stroke_width=3, stroke_fill=(0, 0, 0))
    d.text((lx, ly + 26), "가는 선 = 타일 경계 / 굵은 선 = 관할구역", font=f, fill=(255, 255, 255), stroke_width=3, stroke_fill=(0, 0, 0))
    if captured:
        d.text((lx, ly + 48), "주황 = 전쟁으로 넘어간 타일", font=f, fill=(255, 200, 120), stroke_width=3, stroke_fill=(0, 0, 0))
    im.save(path)


draw(OUT / "terrain_tiles.png", "지형 타일 도식 (초안)")
if example:
    draw(OUT / "war_example.png", "전쟁 예시: %s가 %s의 호숫가 타일을 가져감" % (ko[example[0]], ko[example[1]["city"]]), example)

# 7) 표
lines = ["| 도시 | 도시 타일 지형 | 타일 수 | 지형 면적(km²) | 호숫가 | 바닷가 |", "|---|---|---|---|---|---|"]
for c in cities:
    mix = " · ".join("%s %d" % (k, v) for k, v in sorted(c["terrain_km2"].items(), key=lambda kv: -kv[1]))
    lines.append("| %s | %s | %d | %s | %s | %s |" % (c["ko"], c["city_terrain"], c["tiles"], mix,
                                                    "**예**" if c["lakeside"] else "", "예" if c["coast"] else ""))
(OUT / "cities_table.md").write_text("\n".join(lines) + "\n", encoding="utf-8")
print("tiles", len(tiles), "lakeside", [c["ko"] for c in cities if c["lakeside"]],
      "coast", [c["ko"] for c in cities if c["coast"]], "example", example and (ko[example[0]], example[1]))
