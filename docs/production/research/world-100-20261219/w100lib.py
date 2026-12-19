# -*- coding: utf-8 -*-
"""도시 100개 초안 계산 도구 (by 무역클로드/Fable 5.2, 2026-12-19). 게임 코드가 아니다.

지금 지형 래스터(game/map3d/terrain)를 읽어, 도시 목록에 대해
- 관할구역(같은 구역 안에서 가장 가까운 도시의 땅) — tools/map/build_terrain.py 와 같은 방법
- 관할구역의 지형별 넓이, 호숫가·바닷가, 이웃 관할구역과 맞닿은 길이
를 계산한다.
"""
import json
from pathlib import Path

import numpy as np
from PIL import Image
from scipy import ndimage as ndi
from scipy.spatial import cKDTree

ROOT = Path(__file__).resolve().parents[4]
T = ROOT / "game/map3d/terrain"
L = json.loads((T / "layout.json").read_text(encoding="utf-8"))
DATA = json.loads((ROOT / "balance-data/p0_economy.json").read_text(encoding="utf-8"))
den = L["density"]
ox, oz = L["origin"]
KM = 1 / den                     # 표본 한 칸의 변(km)
KM2 = KM * KM
biome = np.array(Image.open(T / "biomes.png"))[:, :, 0].astype(np.int16)
realm_raster = np.array(Image.open(T / "borders.png"))[:, :, 0].astype(np.int16)
H, W = biome.shape
PLAIN, FOREST, MOUNTAIN, DESERT, TUNDRA, LAKE, SEA, WILD = range(8)
KO = {PLAIN: "평지", FOREST: "숲", MOUNTAIN: "산", DESERT: "사막", TUNDRA: "툰드라", LAKE: "호수", SEA: "바다", WILD: "마물 땅"}
MIN_TILE_KM2 = 300               # terrain_tiles.py 의 MIN_KM2 와 같다(초안)

# 구역: 래스터의 나라 번호 묶음. 소국 지대는 한 구역으로 보고 그 안에서 가장 가까운 도시로 나눈다(초안).
ZONES = {
    "empire": lambda r: r == 128,
    "aquitania": lambda r: r == 130,
    "morkia": lambda r: r == 129,
    "north_duchy": lambda r: r == 1,
    "ska": lambda r: r == 2,
    "abus": lambda r: r == 5,
    "ne": lambda r: (r >= 60) & (r <= 72),
    "east": lambda r: r == 3,
    "south": lambda r: (r >= 21) & (r <= 33),
    "wild": lambda r: r == 7,
}
ZONE_KO = {"empire": "티엘 제국", "aquitania": "아퀴타니아", "morkia": "모르키아", "north_duchy": "북부 공국", "ska": "스카 왕국",
           "abus": "아부스", "ne": "북동 소국들", "east": "호수 동부 소국들", "south": "남부 소국들", "wild": "마물의 땅"}


def px(x, z):
    return int(round((x - ox) * den)), int(round((z - oz) * den))


def zone_mask(name):
    return ZONES[name](realm_raster)


def zone_at(x, z):
    i, j = px(x, z)
    r = realm_raster[j, i]
    for name, fn in ZONES.items():
        if fn(np.int16(r)):
            return name
    return None


def districts(cities, biome_map=None):
    """cities: {id: dict(x, z, zone)} → (dist 래스터(1부터, 0 = 주인 없음), ids 목록)"""
    ids = list(cities)
    dist = np.zeros((H, W), np.int32)
    jj, ii = np.mgrid[0:H, 0:W]
    for zone in ZONES:
        zi = [k for k, c in enumerate(ids) if cities[c]["zone"] == zone and not cities[c].get("outpost")]
        if not zi:
            continue
        m = zone_mask(zone)
        pts = np.array([[cities[ids[k]]["x"], cities[ids[k]]["z"]] for k in zi])
        q = np.stack([ii[m] / den + ox, jj[m] / den + oz], 1)
        lab = cKDTree(pts).query(q)[1]
        dist[m] = np.array(zi)[lab] + 1
    return dist, ids


def analyze(cities, biome_map=None):
    b = biome if biome_map is None else biome_map
    dist, ids = districts(cities)
    st = np.ones((3, 3), bool)
    lake_near = ndi.binary_dilation(b == LAKE, st)
    sea_near = ndi.binary_dilation(b == SEA, st)
    out = {}
    n = len(ids)
    # 지형별 넓이: 300km² 미만 조각은 세지 않는다(타일이 못 된다)
    for k, cid in enumerate(ids):
        c = cities[cid]
        i, j = px(c["x"], c["z"])
        info = dict(city_biome=KO[int(b[j, i])], terrain={}, lakeside=False, coast=False, area=0, neighbors={})
        if c.get("outpost"):
            out[cid] = info
            continue
        m = dist == k + 1
        sl = ndi.find_objects(m.astype(np.uint8))[0]
        sub, bs = m[sl], b[sl]
        land = sub & ~np.isin(bs, [LAKE, SEA])          # 새로 넣은 호수처럼 관할구역 안에 든 물은 땅 넓이·물가 길이에서 뺀다
        info["area"] = int(land.sum() * KM2)
        for t in (PLAIN, FOREST, MOUNTAIN, DESERT, TUNDRA, WILD):
            lab, cnt = ndi.label(sub & (bs == t))
            if not cnt:
                continue
            sizes = ndi.sum(np.ones_like(lab), lab, range(1, cnt + 1)) * KM2
            big = sizes[sizes >= MIN_TILE_KM2].sum()
            if big > 0:
                info["terrain"][KO[t]] = int(big)
        info["lakeside"] = bool((land & lake_near[sl]).any())
        info["coast"] = bool((land & sea_near[sl]).any())
        info["lake_km"] = int((land & lake_near[sl]).sum() * KM)
        out[cid] = info
    # 이웃: 옆 칸의 주인이 다른 쌍의 수 × 칸의 변
    for a, bb in ((dist[:, :-1], dist[:, 1:]), (dist[:-1, :], dist[1:, :])):
        sel = (a != bb) & (a > 0) & (bb > 0)
        pa, pb = a[sel], bb[sel]
        lo, hi = np.minimum(pa, pb), np.maximum(pa, pb)
        key, cnt = np.unique(lo.astype(np.int64) * 100000 + hi, return_counts=True)
        for kk, cc in zip(key, cnt):
            u, v = ids[int(kk // 100000) - 1], ids[int(kk % 100000) - 1]
            out[u]["neighbors"][v] = out[u]["neighbors"].get(v, 0) + float(cc) * KM
            out[v]["neighbors"][u] = out[v]["neighbors"].get(u, 0) + float(cc) * KM
    return dist, out


def line_biomes(a, b, biome_map=None, step_km=2.0):
    """두 점 사이 직선이 지나는 지형별 km"""
    bm = biome if biome_map is None else biome_map
    (x0, z0), (x1, z1) = a, b
    d = float(np.hypot(x1 - x0, z1 - z0))
    n = max(2, int(d / step_km))
    res = {}
    for t in np.linspace(0, 1, n):
        i, j = px(x0 + (x1 - x0) * t, z0 + (z1 - z0) * t)
        k = KO[int(bm[j, i])]
        res[k] = res.get(k, 0) + d / n
    return res
