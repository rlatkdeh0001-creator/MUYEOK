# -*- coding: utf-8 -*-
"""도시 타일 · 1차 자원 타일 지도 (초안, by 무역클로드 2026-12-19)

- 굵은 검은 실선: 게임 시작 때의 도시 관할구역 경계 (유럽 지도처럼 삐뚤빼뚤하게 흔든다)
- 점선: 관할구역 안에서 도시 타일과 1차 자원 타일의 경계 (역시 흔든다)
- 1차 자원 타일: 지형에 맞는 자리에 씨앗을 두고 나눈다. 맞는 지형이 없으면(5곳) 작은 숲·산을 그려 넣는다(초안)
- 이름: 도시 타일 위, 파란 글자 + 흰 테두리
실행: D:/project/muyeok-tools/venv/Scripts/python.exe tools/map/tile_map.py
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
PLAIN, FOREST, MOUNTAIN, DESERT, TUNDRA, LAKE, SEA, WILD = range(8)
COL = {PLAIN: (206, 210, 160), FOREST: (126, 160, 110), MOUNTAIN: (168, 150, 128), DESERT: (228, 206, 150),
       TUNDRA: (222, 228, 230), WILD: (140, 118, 146), LAKE: (120, 170, 220), SEA: (70, 108, 150)}
# 지형 → 1차 자원 (TERRAIN_TILES 4.2 초안). 'lake' = 호숫가. 목재·석회는 가공품(원목·석재로 만듦)이라 뺀다
FIT = {"grain": [PLAIN], "barley": [PLAIN], "livestock": [PLAIN], "wool": [PLAIN, TUNDRA], "grape": [PLAIN],
       "honey": [PLAIN, FOREST], "woad": [PLAIN], "clay": [PLAIN, "lake"], "salt": [PLAIN, MOUNTAIN, DESERT, "lake"],
       "saltpeter": [PLAIN, MOUNTAIN], "herbs": [PLAIN, FOREST, WILD], "logs": [FOREST],
       "fur": [FOREST, TUNDRA], "iron_ore": [MOUNTAIN], "silver_ore": [MOUNTAIN], "stone": [MOUNTAIN], "fish": ["lake", "sea"], "silica": ["lake", DESERT], "spice": [DESERT], "incense": [DESERT],
       "monster": [WILD], "monster_drug": [WILD]}
ICON = {"grain": "wheat", "barley": "barley", "grape": "berry", "woad": "flower", "honey": "flower", "herbs": "flower",
        "livestock": "sheep", "wool": "sheep", "fur": "sheep", "clay": "pot", "salt": "crystal", "saltpeter": "crystal",
        "silica": "crystal", "logs": "tree", "wood": "tree", "iron_ore": "rock", "silver_ore": "rock", "stone": "rock",
        "lime": "rock", "fish": "fish", "spice": "flower", "incense": "flower", "monster": "claw", "monster_drug": "claw"}
SEED = 20261219
S = 2  # 그림 배율
RING = True  # 도시 타일을 1차 자원 타일이 감싼다 (사용자 2026-12-19 제안 검토)

L = json.loads((T / "layout.json").read_text(encoding="utf-8"))
D = json.loads((ROOT / "balance-data/p0_economy.json").read_text(encoding="utf-8"))
den, (ox, oz) = L["density"], L["origin"]
names = L["districts"]
biome = np.array(Image.open(T / "biomes.png"))[:, :, 0].astype(np.int16)
bor = np.array(Image.open(T / "borders.png"))
realm, dist0 = bor[:, :, 0].astype(np.int16), bor[:, :, 1].astype(np.int16)
H, W = biome.shape
rng = np.random.default_rng(SEED)
yy, xx = np.mgrid[0:H, 0:W]


def warp(amps):
    """여러 크기의 부드러운 잡음을 더한 (dx, dy)"""
    dx = np.zeros((H, W)); dy = np.zeros((H, W))
    for sigma, amp in amps:
        for a in (dx, dy):
            n = ndi.gaussian_filter(rng.standard_normal((H, W)), sigma)
            a += n / n.std() * amp
    return dx, dy


# 1) 관할구역 경계를 흔든다: 흔든 자리의 관할구역을 가져오되, 같은 나라·땅일 때만
dx, dy = warp([(30, 11), (10, 5), (3, 1.5)])
sy = np.clip((yy + dy).round().astype(int), 0, H - 1)
sx = np.clip((xx + dx).round().astype(int), 0, W - 1)
cand = dist0[sy, sx]
dist = np.where((dist0 > 0) & (cand > 0) & (realm[sy, sx] == realm), cand, dist0)
# 조각 정리: 각 관할구역에서 가장 큰 덩어리만 남기고 나머지는 원래 값
for d in range(1, len(names) + 1):
    lab, n = ndi.label(dist == d)
    if n > 1:
        sizes = ndi.sum(np.ones_like(lab), lab, range(1, n + 1))
        keep = 1 + int(np.argmax(sizes))
        stray = (lab > 0) & (lab != keep)
        dist[stray] = dist0[stray]
# 도시 자리 주변은 원래 관할구역으로 지킨다 (흔들다가 도시가 남의 땅에 들어가지 않게)
for d, c in enumerate(names, 1):
    cx_, cy_ = int(round((D["map"]["cities"][c][0] - ox) * den)), int(round((D["map"]["cities"][c][1] - oz) * den))
    keep = (np.hypot(xx - cx_, yy - cy_) < 24) & (dist0 == d)  # 도시 둘레 약 45km
    dist[keep] = d

lake_near = ndi.binary_dilation(biome == LAKE, iterations=10)
sea_near = ndi.binary_dilation(biome == SEA, iterations=10)


def fits(r, mask):
    ok = np.zeros_like(mask)
    for t in FIT.get(r, []):
        ok |= (lake_near if t == "lake" else sea_near if t == "sea" else biome == t) & mask
    return ok


def px(x, z):
    return int(round((x - ox) * den)), int(round((z - oz) * den))


# 2) 관할구역마다 씨앗: 도시 + 1차 자원 1개씩
dx2, dy2 = warp([(16, 9), (6, 4), (2, 1.2)])
tile = np.zeros((H, W), np.int32)
tiles, patches = [], []
for d, c in enumerate(names, 1):
    mask = dist == d
    prims = [g for g in D["cities"][c]["prod"] if g in FIT]
    cx, cy = px(*D["map"]["cities"][c])
    seeds = [(cx, cy, None)]
    ys, xs = np.nonzero(mask)
    for r in prims:
        ok = fits(r, mask)
        oy, oxs = np.nonzero(ok)
        added = False
        if len(oy) == 0:  # 맞는 지형이 없다 → 작은 숲/산을 그려 넣을 자리를 고른다 (초안)
            oy, oxs = ys, xs
            added = True
        dmin = np.full(len(oy), np.inf)
        for sx_, sy_, _ in seeds:
            dmin = np.minimum(dmin, np.hypot(oxs - sx_, oy - sy_))
        # 너무 멀지도 가깝지도 않게: 도시에서 먼 곳을 고르되 경계 바로 옆은 피한다
        inner = ndi.distance_transform_edt(mask)[oy, oxs]
        R = max(14, np.sqrt(mask.sum() / (len(prims) + 1)) * 0.75)
        k = int(np.argmax(np.minimum(dmin, R) + np.minimum(inner, R * 0.5) * 1.5))
        seeds.append((int(oxs[k]), int(oy[k]), r))
        if added:
            need = FOREST if FOREST in FIT[r] else MOUNTAIN
            patches.append((c, r, need, int(oxs[k]), int(oy[k])))
    # 흔든 좌표로 가장 가까운 씨앗. 로이드 방식으로 씨앗을 자기 칸 가운데로 옮겨 칸 크기를 고르게 한다
    bx0, bx1, by0, by1 = xs.min(), xs.max() + 1, ys.min(), ys.max() + 1
    sub = mask[by0:by1, bx0:bx1]
    wx = xx[by0:by1, bx0:bx1] + dx2[by0:by1, bx0:bx1]
    wy = yy[by0:by1, bx0:bx1] + dy2[by0:by1, bx0:bx1]

    wt = [0.0] * len(seeds)

    def assign(seeds):
        best = np.full(sub.shape, np.inf); idx = np.zeros(sub.shape, int)
        for i, (sx_, sy_, r) in enumerate(seeds):
            dd = np.hypot(wx - sx_, wy - sy_) - wt[i]
            better = dd < best
            best[better] = dd[better]; idx[better] = i
        return idx

    fitmask = {r: fits(r, mask)[by0:by1, bx0:bx1] for r in prims}
    fixed = {r for (cc, r, *_ ) in patches if cc == c}
    for _ in range(8):
        idx = assign(seeds)
        new = [seeds[0]]
        for i, (sx_, sy_, r) in enumerate(seeds[1:], 1):
            reg = sub & (idx == i)
            if not reg.any():
                new.append((sx_, sy_, r)); continue
            ry, rx = np.nonzero(reg)
            mx, my = rx.mean() + bx0, ry.mean() + by0
            ok = fitmask[r] if r not in fixed else sub
            far = np.hypot(xx[by0:by1, bx0:bx1] - seeds[0][0], yy[by0:by1, bx0:bx1] - seeds[0][1]) > R * 0.7
            oy, oxs = np.nonzero(ok & far) if (ok & far).any() else np.nonzero(ok)
            k = int(np.argmin(np.hypot(oxs + bx0 - mx, oy + by0 - my)))
            new.append((int(oxs[k] + bx0), int(oy[k] + by0), r))
        seeds = new
    # 칸 크기 맞추기: 작은 칸은 가중치를 올려 넓힌다 (도시 타일 포함 고르게, 초안)
    target = np.sqrt(sub.sum() / len(seeds))
    for _ in range(70):
        idx = assign(seeds)
        for i in range(len(seeds)):
            wt[i] += 0.15 * (target - np.sqrt((sub & (idx == i)).sum()))
            sx_, sy_, _ = seeds[i]
            if idx[sy_ - by0, sx_ - bx0] != i:  # 칸이 자기 씨앗(도시 자리)을 놓치면 넓힌다
                wt[i] += 1.5
    idx = assign(seeds)
    if RING:
        # 도시 타일을 가운데 둥글게, 1차 자원 타일이 부채꼴로 둘레를 감싼다 → 도시 타일은 이웃 도시와 닿지 않는다
        lx = xx[by0:by1, bx0:bx1] - cx + dx2[by0:by1, bx0:bx1] * 0.7
        ly = yy[by0:by1, bx0:bx1] - cy + dy2[by0:by1, bx0:bx1] * 0.7
        rad = np.hypot(lx, ly)
        edt = ndi.distance_transform_edt(np.pad(sub, 1))[1:-1, 1:-1]
        rc = max(6.0, min(0.34 * np.sqrt(sub.sum() / np.pi), 0.5 * edt[cy - by0, cx - bx0]))
        ang = np.arctan2(ly, lx)
        res = list(range(1, len(seeds)))
        sa = [np.arctan2(seeds[i][1] - cy, seeds[i][0] - cx) for i in res]
        if len(res) > 1:  # 같은 쪽에 몰린 자원은 고르게 벌린다 (원래 방향과 반반)
            order = np.argsort(sa); n_ = len(res)
            for rank, j in enumerate(order):
                even = sa[order[0]] + 2 * np.pi * rank / n_
                dlt = (even - sa[j] + np.pi) % (2 * np.pi) - np.pi
                sa[j] = sa[j] + 0.6 * dlt
        wa = [0.0] * len(res)
        outer = sub & (rad >= rc)

        def sectors():
            best = np.full(sub.shape, np.inf); k = np.zeros(sub.shape, int)
            for j, a in enumerate(sa):
                dd = np.abs((ang - a + np.pi) % (2 * np.pi) - np.pi) - wa[j]
                b_ = dd < best
                best[b_] = dd[b_]; k[b_] = res[j]
            return k
        if res:
            tgt = np.sqrt(outer.sum() / len(res))
            for _ in range(50):
                k = sectors()
                for j in range(len(res)):
                    wa[j] += 0.004 * (tgt - np.sqrt((outer & (k == res[j])).sum()))
            idx = np.where((rad < rc) & (edt > 4), 0, sectors())  # 경계 4표본 안은 자원 타일로
        else:
            idx = np.zeros(sub.shape, int)
    for i, (sx_, sy_, r) in enumerate(seeds):
        tid = len(tiles) + 1
        reg = sub & (idx == i)
        tile[by0:by1, bx0:bx1][reg] = tid
        # 그림 자리: 칸 안에서 경계와 가장 먼 점 (칸을 벗어나지 않게)
        dt = ndi.distance_transform_edt(reg)
        if r is not None and r in fitmask and (fitmask[r] & reg).any() and r not in fixed:
            dt = dt * np.where(fitmask[r], 1.0, 0.35)
        if r is not None:  # 도시 이름 자리(도시 점 위쪽)를 피한다
            near = np.hypot((xx[by0:by1, bx0:bx1] - seeds[0][0]) * 0.6, yy[by0:by1, bx0:bx1] - seeds[0][1] + 6) < 16
            dc = np.hypot((xx[by0:by1, bx0:bx1] - seeds[0][0]) * 0.6, yy[by0:by1, bx0:bx1] - seeds[0][1] + 6)
            dt = dt * np.clip(dc / 22, 0.05, 1) * np.where(near, 0.3, 1)
        ly_, lx_ = np.unravel_index(int(np.argmax(dt)), dt.shape)
        tiles.append(dict(id=tid, city=c, resource=r, seed=(sx_, sy_), label=(int(lx_ + bx0), int(ly_ + by0)),
                          area=int(reg.sum())))
    for j, p in enumerate(patches):
        if p[0] == c:
            t = next(t for t in tiles if t["city"] == c and t["resource"] == p[1])
            patches[j] = (p[0], p[1], p[2], *t["label"])

# 3) 지형 수정 초안: 맞는 지형이 없던 자원 타일 그림 자리 주변에 작은 숲/산
bio = biome.copy()
for c, r, need, sx_, sy_ in patches:
    t = tile[sy_, sx_]
    blob = (np.hypot(xx - sx_ + dx2 * .5, yy - sy_ + dy2 * .5) < 10) & (tile == t)
    bio[blob] = need

# 3b) 물 지형 초안 (사용자 2026-12-19): 강·호수·오아시스, 사막에도 산
#   - 강은 산에서 시작해 물(호수·바다·오아시스·다른 강)로 내려가고 하류로 갈수록 넓어진다. 지날 때 0.5배속
#   - 사막과 북부는 강이 드물지만 없지는 않다 → 각 1줄. 나머지(온대)는 여러 줄
#   - 사막에 작은 산줄기 1개(강의 시작점), 북부 툰드라에 호수 1개, 사막에 오아시스 여러 개
RIVER, OASIS = 8, 9
COL[RIVER] = (96, 156, 214); COL[OASIS] = (86, 170, 196)
hgt = np.fromfile(T / "heights.r16", dtype="<u2").reshape(H, W).astype(np.float32)


def spread_pick(cand_mask, n, score=None, mind=60):
    ys_, xs_ = np.nonzero(cand_mask)
    if len(ys_) == 0:
        return []
    sc = np.zeros(len(ys_)) if score is None else score[ys_, xs_]
    out = []
    for _ in range(n):
        if out:
            dm = np.min([np.hypot(xs_ - a, ys_ - b) for a, b in out], axis=0)
            ok = dm > mind
            if not ok.any():
                break
            k = int(np.argmax(np.where(ok, sc + dm * 0.01, -1e9)))
        else:
            k = int(np.argmax(sc))
        out.append((int(xs_[k]), int(ys_[k])))
    return out


desert = bio == DESERT
de = ndi.distance_transform_edt(desert)
# 사막 산줄기: 사막 깊은 곳에 휘어진 띠
(mx_, my_), = spread_pick(de > 25, 1, de)
t_ = np.linspace(-1, 1, 120)
ridge = np.zeros((H, W), bool)
for a in t_:
    px_, py_ = mx_ + a * 70, my_ + 14 * np.sin(a * 2.2)
    ridge |= np.hypot(xx - px_ + dx2 * .6, yy - py_ + dy2 * .6) < 7 * (1 - abs(a) * .5)
ridge &= desert
bio[ridge] = MOUNTAIN; hgt[ridge] = 28000
# 오아시스 4개 (산줄기와 떨어진 사막 깊은 곳)
oases = spread_pick((de > 18) & ~ndi.binary_dilation(ridge, iterations=25), 4, de, mind=90)
for ox_, oy_ in oases:
    bio[(np.hypot(xx - ox_ + dx2 * .4, (yy - oy_) * 1.3 + dy2 * .4) < 5) & desert] = OASIS
# 북부 호수 1개: 툰드라 깊은 곳
tun = bio == TUNDRA
te = ndi.distance_transform_edt(tun)
(nx_, ny_), = spread_pick(te > 20, 1, te)
bio[(np.hypot((xx - nx_) * .8 + dx2 * .7, (yy - ny_) * 1.4 + dy2 * .7) < 18) & tun] = LAKE



def paint(path):
    """강 그리기: 상류는 아주 가늘고(반지름 0.3) 하류로 갈수록 넓어진다(최대 3.6). 산 위에는 그리지 않는다(산 우선)"""
    n_ = len(path)
    for i, (a, b) in enumerate(path):
        r_ = 0.3 + 3.3 * (i / n_) ** 1.6
        y0_, y1_, x0_, x1_ = max(0, b - 5), b + 6, max(0, a - 5), a + 6
        disk = np.hypot(xx[y0_:y1_, x0_:x1_] - a, yy[y0_:y1_, x0_:x1_] - b) <= r_
        tgt = bio[y0_:y1_, x0_:x1_]
        tgt[disk & ~np.isin(tgt, [LAKE, SEA, OASIS, MOUNTAIN])] = RIVER


def flow(sx_, sy_, target, pot_extra, maxlen=2500):
    """target(물) 쪽으로 내려가는 길. 거리장 + 높이 + 굽이 잡음"""
    dt_ = ndi.distance_transform_edt(~target)
    pot = dt_ + hs * 0.0015 + pot_extra
    path = [(sx_, sy_)]; x_, y_ = sx_, sy_; seen = {(x_, y_)}
    for _ in range(maxlen):
        if target[y_, x_]:
            return path, True
        nb = [(x_ + a, y_ + b) for a in (-1, 0, 1) for b in (-1, 0, 1) if (a or b) and 0 <= x_ + a < W and 0 <= y_ + b < H and (x_ + a, y_ + b) not in seen]
        if not nb:
            break
        lower = [p for p in nb if pot[p[1], p[0]] < pot[y_, x_]]
        x_, y_ = min(lower or nb, key=lambda p: (pot[p[1], p[0]] if lower else dt_[p[1], p[0]]))
        seen.add((x_, y_)); path.append((x_, y_))
    return path, False


def region_of(x, y):
    win = bio[max(0, y - 30):y + 30, max(0, x - 30):x + 30]
    n = win.size
    if (win == DESERT).sum() > n * .3:
        return "desert"
    if (win == TUNDRA).sum() > n * .3:
        return "north"
    return "mid"


hs = ndi.gaussian_filter(hgt, 3)
lab_, nl_ = ndi.label(bio == LAKE)
east_lake = lab_ == (1 + int(np.argmax(ndi.sum(np.ones_like(lab_), lab_, range(1, nl_ + 1)))))
rivers = []
WANT = {"mid": 6, "desert": 1, "north": 1}
mtn = (bio == MOUNTAIN) & (hs > 20000)
near_emp = ndi.binary_dilation(dist > 0, iterations=40)
srcs = spread_pick(mtn & ~ridge & near_emp, 30, -np.abs(xx - W / 2.0) * 0 + hs / 1000, mind=50) + spread_pick(mtn & ~ridge & ~near_emp, 40, hs / 1000, mind=45)
srcs = spread_pick(ridge, 2, hs / 1000, mind=20) + srcs  # 사막 산줄기에서 먼저 시도
count = {"mid": 0, "desert": 0, "north": 0}
noise = np.zeros((H, W))
for sg, am in ((40, 22), (14, 7), (5, 2)):  # 굽이치게: 큰 굽이 + 작은 굽이
    n0 = ndi.gaussian_filter(rng.standard_normal((H, W)), sg); noise += n0 / n0.std() * am / 4
for sx_, sy_ in srcs:
    rg = "desert" if ridge[sy_, sx_] else region_of(sx_, sy_)
    if count[rg] >= WANT[rg]:
        continue
    water = np.isin(bio, [LAKE, SEA, OASIS, RIVER])
    dw = ndi.distance_transform_edt(~water)
    if dw[sy_, sx_] < (25 if rg == "desert" else 50):
        continue
    if rg == "mid" and count["mid"] < 4:
        # 온대 강 4줄은 제국 땅을 가로질러 동쪽 큰 호수로 흐른다 (초안)
        tgt_mask = east_lake | (bio == RIVER)
        dt_ = ndi.distance_transform_edt(~tgt_mask)
        if dt_[sy_, sx_] > 900:
            continue
        pot = dt_ + hs * 0.0015 + noise * 4
        water = tgt_mask
        dw = dt_
    elif rg == "desert":
        # 사막 강은 산줄기에서 가장 가까운 오아시스로 흘러든다 (초안)
        tgt_mask = bio == OASIS
        dt_ = ndi.distance_transform_edt(~tgt_mask)
        pot = dt_ + hs * 0.0015 + noise * 2
        water = tgt_mask | (bio == SEA)
        dw = dt_
    else:
        pot = dw + hs * 0.0015 + noise * 4
    path = [(sx_, sy_)]; x_, y_ = sx_, sy_; seen = {(x_, y_)}
    for _ in range(4000):
        if water[y_, x_]:
            break
        nb = [(x_ + a, y_ + b) for a in (-1, 0, 1) for b in (-1, 0, 1) if (a or b) and 0 <= x_ + a < W and 0 <= y_ + b < H and (x_ + a, y_ + b) not in seen]
        if not nb:
            break
        lower = [p for p in nb if pot[p[1], p[0]] < pot[y_, x_]]
        x_, y_ = min(lower or nb, key=lambda p: (pot[p[1], p[0]] if lower else dw[p[1], p[0]]))
        seen.add((x_, y_)); path.append((x_, y_))
    if len(path) < 25 or len(path) > 1400 or not water[y_, x_]:
        continue
    paint(path)
    rivers.append((rg, len(path)))
    count[rg] += 1

# 아퀴타니아 강 (사용자 2026-12-19): 서쪽 산에서 시작해 수도 캉트(옛 보마르셰) 곁을 지나 바다로
bx_, by_ = px(*D["map"]["cities"]["beaumarche"])
aq_land = np.isin(realm, [k for k, v in L["realms"].items() if v == "aquitania"] and [int(k) for k, v in L["realms"].items() if v == "aquitania"])
cand = (bio == MOUNTAIN) & aq_land & ~ridge & (np.hypot(xx - bx_, yy - by_) > 120)
(asx, asy), = spread_pick(cand, 1, -np.hypot(xx - bx_, yy - by_).astype(np.float32) * 0 + hs / 1000)
near_city = (np.hypot(xx - bx_, yy - by_) < 9) & (np.hypot(xx - bx_, yy - by_) > 6)
p1, ok1 = flow(asx, asy, near_city, noise * 3)
p2, ok2 = flow(*p1[-1], bio == SEA, noise * 3)
if ok1 and ok2:
    paint(p1 + p2[1:])
    rivers.append(("aquitania", len(p1) + len(p2)))

# 4) 그리기
img = np.zeros((H, W, 3), np.uint8)
for b, col in COL.items():
    img[bio == b] = col
img[dist == 0] = (img[dist == 0] * 0.6).astype(np.uint8)
for b in (LAKE, SEA, RIVER, OASIS):
    img[bio == b] = COL[b]
ys, xs = np.nonzero((dist > 0) | (bio == RIVER) | (bio == OASIS) | ridge | ((bio == LAKE) & (biome != LAKE)))
x0, x1, y0, y1 = xs.min() - 15, xs.max() + 15, ys.min() - 15, ys.max() + 15
big = np.kron(img[y0:y1, x0:x1], np.ones((S, S, 1), np.uint8))
dB = np.kron(dist[y0:y1, x0:x1], np.ones((S, S), np.int16))
tB = np.kron(tile[y0:y1, x0:x1], np.ones((S, S), np.int32))
edge = lambda a: (a != np.roll(a, 1, 0)) | (a != np.roll(a, 1, 1))
city_edge = ndi.binary_dilation(edge(dB) & ((dB > 0) | (np.roll(dB, 1, 0) > 0) | (np.roll(dB, 1, 1) > 0)), iterations=2)
inner = edge(tB) & ~ndi.binary_dilation(edge(dB), iterations=1) & (tB > 0)
hh, ww = dB.shape
gy, gx = np.mgrid[0:hh, 0:ww]
dash = ((gx + gy) // 7) % 2 == 0
thick = ndi.binary_dilation(inner, iterations=2)
big[thick] = (250, 244, 225)
big[ndi.binary_dilation(inner) & dash] = (30, 25, 20)
big[city_edge] = (0, 0, 0)
im = Image.fromarray(big)
dr = ImageDraw.Draw(im)
F = lambda n: ImageFont.truetype("C:/Windows/Fonts/malgunbd.ttf", n)
fn, fs, ft = F(17), F(14), F(26)
P = lambda sx_, sy_: ((sx_ - x0) * S, (sy_ - y0) * S)


def icon(kind, X0, Y0):
    Z = 2
    X, Y = 0, 0
    def q(*v):
        return [X0 + v[i] * Z if i % 2 == 0 else Y0 + v[i] * Z for i in range(len(v))]
    k = 7
    dr.ellipse(q(X - k - 3, Y - k - 3, X + k + 3, Y + k + 3), fill=(250, 246, 232), outline=(60, 50, 40), width=2)
    if kind == "wheat":
        for o in (-3, 0, 3):
            dr.line(q(X + o, Y + 6, X + o, Y - 5), fill=(170, 130, 30), width=2)
            dr.ellipse(q(X + o - 2, Y - 7, X + o + 2, Y - 2), fill=(220, 180, 50))
    elif kind == "tree":
        dr.polygon([tuple(q(*pt)) for pt in [(X, Y - 8), (X - 6, Y + 3), (X + 6, Y + 3)]], fill=(50, 120, 60)); dr.rectangle(q(X - 1, Y + 3, X + 1, Y + 7), fill=(110, 70, 40))
    elif kind == "rock":
        dr.polygon([tuple(q(*pt)) for pt in [(X - 7, Y + 5), (X - 3, Y - 5), (X + 2, Y - 2), (X + 7, Y + 5)]], fill=(120, 120, 130), outline=(60, 60, 70))
    elif kind == "fish":
        dr.ellipse(q(X - 6, Y - 3, X + 3, Y + 3), fill=(60, 130, 200)); dr.polygon([tuple(q(*pt)) for pt in [(X + 2, Y), (X + 7, Y - 4), (X + 7, Y + 4)]], fill=(60, 130, 200))
    elif kind == "sheep":
        dr.ellipse(q(X - 6, Y - 4, X + 5, Y + 4), fill=(255, 255, 255), outline=(90, 90, 90)); dr.ellipse(q(X + 3, Y - 3, X + 7, Y + 1), fill=(60, 60, 60))
    elif kind == "crystal":
        dr.polygon([tuple(q(*pt)) for pt in [(X, Y - 7), (X - 5, Y), (X, Y + 7), (X + 5, Y)]], fill=(230, 230, 240), outline=(120, 120, 150))
    elif kind == "pot":
        dr.ellipse(q(X - 5, Y - 3, X + 5, Y + 6), fill=(180, 100, 60)); dr.rectangle(q(X - 3, Y - 6, X + 3, Y - 2), fill=(180, 100, 60))
    elif kind == "barley":
        for o in (-4, 0, 4):
            dr.line(q(X + o, Y + 6, X + o, Y - 4), fill=(150, 110, 40), width=2)
            dr.line(q(X + o - 2, Y - 7, X + o, Y - 3), fill=(200, 150, 60), width=2)
            dr.line(q(X + o + 2, Y - 7, X + o, Y - 3), fill=(200, 150, 60), width=2)
    elif kind == "berry":
        for a, b in ((-3, -2), (2, -2), (0, 3)):
            dr.ellipse(q(X + a - 3, Y + b - 3, X + a + 3, Y + b + 3), fill=(120, 50, 140))
    elif kind == "flower":
        for a, b in ((0, -4), (4, 0), (0, 4), (-4, 0)):
            dr.ellipse(q(X + a - 3, Y + b - 3, X + a + 3, Y + b + 3), fill=(200, 90, 160))
        dr.ellipse(q(X - 2, Y - 2, X + 2, Y + 2), fill=(250, 220, 60))
    elif kind == "claw":
        for o in (-4, 0, 4):
            dr.line(q(X + o - 2, Y + 6, X + o + 2, Y - 6), fill=(140, 30, 60), width=2)


ko = {g: v["ko"] for g, v in D["goods"].items()}
for t in tiles:
    if t["resource"] is None:
        continue
    X, Y = P(*t["label"])
    icon(ICON[t["resource"]], X, Y)
    dr.text((X, Y + 24), ko[t["resource"]], font=fs, fill=(30, 30, 30), anchor="mt", stroke_width=2, stroke_fill=(250, 246, 232))
for c, r, need, sx_, sy_ in patches:
    X, Y = P(sx_, sy_)
    dr.ellipse((X - 25, Y - 25, X + 25, Y + 25), outline=(220, 40, 40), width=3)
RENAME = {"beaumarche": "캉트"}  # 사용자 2026-12-19: 아퀴타니아 수도, 보마르셰 → 캉트
CAPITALS = {"tiel", "beaumarche"}
for c in names:
    X, Y = P(*px(*D["map"]["cities"][c]))
    dr.rectangle((X - 5, Y - 5, X + 5, Y + 5), fill=(40, 80, 170), outline=(255, 255, 255), width=2)
    nm = RENAME.get(c, D["cities"][c]["ko"]) + (" ★" if c in CAPITALS else "")
    w_ = dr.textlength(nm, font=fn) / 2 + 4
    boxes = [P(*t["label"]) for t in tiles if t["resource"] is not None]
    hit = lambda y0_, y1_: any(abs(bx - X) < w_ + 18 and y0_ - 20 < by < y1_ + 40 for bx, by in boxes)
    if hit(Y - 30, Y - 9) and not hit(Y + 9, Y + 30):  # 위가 그림과 겹치면 아래에 쓴다
        dr.text((X, Y + 9), nm, font=fn, fill=(30, 80, 190), anchor="mt", stroke_width=3, stroke_fill=(255, 255, 255))
    else:
        dr.text((X, Y - 9), nm, font=fn, fill=(30, 80, 190), anchor="mb", stroke_width=3, stroke_fill=(255, 255, 255))
dr.text((14, 10), "도시 타일과 1차 자원 타일 (게임 시작 때, 초안)", font=ft, fill=(255, 255, 255), stroke_width=4, stroke_fill=(0, 0, 0))
ly = 48
for txt in ("굵은 실선 = 도시 관할구역 경계", "점선 = 도시 타일 / 1차 자원 타일 경계", "파란 네모 + 이름 = 도시 타일",
            "그림 = 1차 자원 타일", "빨간 원 = 맞는 지형이 없어 작은 숲·산을 넣은 곳(초안)",
            "강(0.5배속)·호수·오아시스, 사막 산줄기·북부 호수는 초안"):
    dr.text((14, ly), txt, font=fn, fill=(255, 255, 255), stroke_width=3, stroke_fill=(0, 0, 0)); ly += 24
lx_, ly_ = 14, ly + 6
for b, nm in ((PLAIN, "평지"), (FOREST, "숲"), (MOUNTAIN, "산"), (DESERT, "사막"), (TUNDRA, "툰드라"), (LAKE, "호수"), (RIVER, "강"), (OASIS, "오아시스")):
    dr.rectangle((lx_, ly_, lx_ + 20, ly_ + 16), fill=COL[b], outline=(0, 0, 0)); dr.text((lx_ + 26, ly_ - 3), nm, font=fn, fill=(255, 255, 255), stroke_width=3, stroke_fill=(0, 0, 0)); ly_ += 22
im.save(OUT / "tile_map.png")
print("rivers", rivers, "oases", len(oases))
json.dump(dict(_comment="초안 (by 무역클로드 2026-12-19). tools/map/tile_map.py", tiles=[
    dict(id=t["id"], city=t["city"], kind="city" if t["resource"] is None else "resource", resource=t["resource"],
         seed_km=[round(t["seed"][0] / den + ox, 1), round(t["seed"][1] / den + oz, 1)]) for t in tiles],
    terrain_patches=[dict(city=c, resource=r, terrain=["평지", "숲", "산"][need], at_km=[round(a / den + ox, 1), round(b / den + oz, 1)])
                     for c, r, need, a, b in patches]),
    open(OUT / "tile_map.json", "w", encoding="utf-8"), ensure_ascii=False, indent=1)
ar=sorted(((t["area"]/den**2, D["cities"][t["city"]]["ko"], str(t["resource"])) for t in tiles), key=lambda a: a[0])
print("smallest", [(round(a), c, r) for a, c, r in ar[:6]])
touch = [D["cities"][t["city"]]["ko"] for t in tiles if t["resource"] is None and (ndi.binary_dilation(tile == t["id"], iterations=2) & (dist != names.index(t["city"]) + 1) & (dist > 0)).any()]
print("city tiles touching other cities", touch)
print("tiles", len(tiles), "patches", [(D["cities"][c]["ko"], ko[r]) for c, r, *_ in patches], "size", im.size)
