# -*- coding: utf-8 -*-
"""정치 지도 (나라별) — 도시 100개 초안 위에 그린다 (by 무역클로드 2026-12-19)

지도 보기 4종(지형·정치·생산물·외교, 사용자 2026-12-19) 중 정치 지도 시안.
- 나라마다 한 색. 관할구역은 같은 색 안에 옅은 가는 선, 나라 경계는 굵은 선 (팀 규칙: 한 나라는 한 색)
- 경계는 유럽 지도처럼 흔든다(tile_map.py와 같은 방법)
- 수도 ★, 마물의 땅 거점은 빨간 마름모
실행: D:/project/muyeok-tools/venv/Scripts/python.exe tools/map/political_map.py
"""
import json, sys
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
H, W = wl.H, wl.W
den, ox, oz = wl.den, wl.ox, wl.oz
biome = wl.biome.copy() if hasattr(wl, "biome") else np.array(Image.open(wl.T / "biomes.png"))[:, :, 0].astype(np.int16)
PLAIN, FOREST, MOUNTAIN, DESERT, TUNDRA, LAKE, SEA, WILD = range(8)
RENAME = {"beaumarche": "캉트", "hvidborg": "노데"}   # 사용자 2026-12-19
NV = json.loads((W100 / "names_v2.json").read_text(encoding="utf-8")) if (W100 / "names_v2.json").exists() else {"realms": {}, "cities": {}}
RENAME.update({k: v["ko"] for k, v in NV["cities"].items()})
NV3 = W100 / "names_v3.json"  # 실제 도시 이름을 한 글자씩 바꾼 것 (사용자 2026-12-19)
if NV3.exists():
    RENAME.update({k: v["ko"] for k, v in json.loads(NV3.read_text(encoding="utf-8"))["cities"].items()})
RENAME.update({"beaumarche": "캉트", "hvidborg": "노데"})  # 사용자가 직접 지은 이름이 우선
CAP_FILE = W100 / "capitals.json"
CAPITALS = (set(json.loads(CAP_FILE.read_text(encoding="utf-8")).values()) if CAP_FILE.exists() else {"tiel"}) | {"beaumarche", "hvidborg"}
CAPITALS -= {"granlund"}  # 북부 공국 수도는 노데(사용자 지정)
for r, v in NV["realms"].items():
    D["realms"][r]["ko"] = v["ko"]
rng = np.random.default_rng(20261219)
yy, xx = np.mgrid[0:H, 0:W]

cities = {c["id"]: dict(x=c["x"], z=c["z"], zone=wl.zone_at(c["x"], c["z"]), realm=c["realm"], ko=c["ko"]) for c in D["cities"]}
dist, ids = wl.districts(cities)

# 토어부르크 완충지대 (사용자 2026-12-19): 도시는 옮기지 않고 아퀴타니아 국경을 서쪽으로 밀어,
# 그 사이 땅을 토어부르크의 1차 자원 타일(완충지대)로 준다. 폭 초안 30km
BUF_KM = 30
tb = ids.index("torburg") + 1
tx, ty = wl.px(cities["torburg"]["x"], cities["torburg"]["z"])
emp_mask = wl.zone_mask("empire")
d_emp = ndi.distance_transform_edt(~emp_mask) / den
buffer_zone = wl.zone_mask("aquitania") & (d_emp <= BUF_KM) & (np.hypot(xx - tx, yy - ty) / den <= 75)
dist[buffer_zone] = tb
cities["torburg"]["buffer_km2"] = round(float(buffer_zone.sum()) / den ** 2)
_bt = np.bincount(biome[buffer_zone].ravel(), minlength=8)
print("torburg buffer km2", cities["torburg"]["buffer_km2"], "terrain", {k: round(int(v) / den ** 2) for k, v in zip(["평지", "숲", "산", "사막", "툰드라", "호수", "바다", "마물 땅"], _bt) if v})

# 나라 경계 다듬기 (사용자 2026-12-19 "모르키아가 말도안되게 먹고있는거같아 저기 조금 부드럽게"):
# 나라마다 가는 돌기(폭 SMOOTH_KM*2 미만)를 깎고, 깎인 땅은 가장 가까운 다른 땅의 관할구역에 준다
SMOOTH_KM = 22
_realm0 = np.array([0] + [list(D["realms"]).index(cities[c]["realm"]) + 1 for c in ids])[dist]
_realm0[dist == 0] = 0
_r = int(SMOOTH_KM * den)
_disk = np.hypot(*np.mgrid[-_r:_r + 1, -_r:_r + 1]) <= _r
thin = np.zeros((H, W), bool)
for k in range(1, len(D["realms"]) + 1):
    m = _realm0 == k
    if m.any():
        thin |= m & ~ndi.binary_opening(m, structure=_disk)
keep_land = (dist > 0) & ~thin
_, (iy, ix) = ndi.distance_transform_edt(~keep_land, return_indices=True)
dist = np.where(thin, dist[iy, ix], dist)
for c in ("torburg",):  # 도시 자리는 자기 땅으로
    cx, cy = wl.px(cities[c]["x"], cities[c]["z"]); dist[cy, cx] = ids.index(c) + 1
print("smoothed km2", round(float(thin.sum()) / den ** 2))

# 스카·북부 공국 서쪽 (사용자 2026-12-19 "스카왕국도 마물쪽 지형을 먹는거같은데 부드럽게하자"):
# 가장 서쪽 도시보다 서쪽이고 자기 나라 도시에서 WEST_KM보다 먼 땅은 마물의 땅으로 돌려준다(흔든 거리로 굽게)
WEST_KM = 110
_nz = np.zeros((H, W)); _nz2 = np.zeros((H, W))
for sg, am in ((25, 14), (8, 5)):
    for a in (_nz, _nz2):
        n = ndi.gaussian_filter(rng.standard_normal((H, W)), sg); a += n / n.std() * am
for rlm in ("ska", "north_duchy"):
    cs = [c for c in ids if cities[c]["realm"] == rlm]
    pts = [wl.px(cities[c]["x"], cities[c]["z"]) for c in cs]
    own = np.isin(dist, [ids.index(c) + 1 for c in cs])
    dmin = np.min([np.hypot(xx + _nz - a, yy + _nz2 - b) for a, b in pts], axis=0) / den
    west_x = min(a for a, b in pts)
    back = own & (xx + _nz * 3 < west_x + 10) & (dmin > WEST_KM)  # 서쪽만, 자르는 선도 흔든다
    _keep = own & ~back
    _lab, _n = ndi.label(_keep)
    if _n > 1:  # 떨어져 나간 조각은 다시 붙이지 않고 본토와 이어진 것만 남긴다
        _sz = ndi.sum(np.ones_like(_lab), _lab, range(1, _n + 1)); _main = 1 + int(np.argmax(_sz))
        _cityl = {_lab[b, a] for a, b in pts}
        back |= _keep & ~np.isin(_lab, list(_cityl | {_main}))
    _hole = ndi.binary_fill_holes(own & ~back) & back  # 안쪽 구멍은 메운다
    back &= ~_hole
    _wild = back | ((dist == 0) & ~np.isin(biome, [LAKE, SEA]))
    _r2 = int(18 * den); _d2 = np.hypot(*np.mgrid[-_r2:_r2 + 1, -_r2:_r2 + 1]) <= _r2
    back &= ndi.binary_opening(_wild, structure=_d2)  # 좁게 파고든 마물 땅(만 모양)은 메운다
    _orig = (dist == 0) & ~np.isin(biome, [LAKE, SEA])
    _lb, _ = ndi.label(back | _orig)
    back &= np.isin(_lb, np.unique(_lb[_orig & (_lb > 0)]))  # 원래 마물 땅과 이어진 것만 (섬 모양 구멍은 메운다)
    dist[back] = 0
    biome[back & ~np.isin(biome, [LAKE, SEA])] = WILD
    print(rlm, "returned to wild km2", round(float(back.sum()) / den ** 2))

# 경계 흔들기: 흔든 자리의 관할구역을 가져오되 땅(주인 있음)끼리만
# 그 전에: 관할구역마다 도시와 이어진 덩어리만 남기고 떨어진 조각(월경지)은 가장 가까운 이웃에 준다
# (사용자 2026-12-19 "여기도 송가리왕국의 정치지도로보이는부분이있어 수정하자")
_stray = np.zeros((H, W), bool)
for k, c in enumerate(ids, 1):
    m = dist == k
    lab_, n_ = ndi.label(m)
    if n_ > 1:
        cx, cy = wl.px(cities[c]["x"], cities[c]["z"])
        keep = lab_[cy, cx] or (1 + int(np.argmax(ndi.sum(np.ones_like(lab_), lab_, range(1, n_ + 1)))))
        _stray |= m & (lab_ != keep)
if _stray.any():
    _, (iy, ix) = ndi.distance_transform_edt(_stray | (dist == 0), return_indices=True)
    dist = np.where(_stray, dist[iy, ix], dist)
print("stray pieces km2", round(float(_stray.sum()) / den ** 2))
dx = np.zeros((H, W)); dy = np.zeros((H, W))
for sg, am in ((30, 11), (12, 3)):  # 잔물결(3, 1.5) 뺌 — 사용자 2026-12-19 "너무 꺾여서 이상한부분을 지우자"
    for a in (dx, dy):
        n = ndi.gaussian_filter(rng.standard_normal((H, W)), sg); a += n / n.std() * am
sy = np.clip((yy + dy).round().astype(int), 0, H - 1); sx = np.clip((xx + dx).round().astype(int), 0, W - 1)
cand = dist[sy, sx]
dist = np.where((dist > 0) & (cand > 0), cand, dist)
for k, c in enumerate(ids, 1):  # 도시 둘레는 지킨다
    cx, cy = wl.px(cities[c]["x"], cities[c]["z"])
    dist[(np.hypot(xx - cx, yy - cy) < 20) & (cand > 0)] = k

realms = list(D["realms"])
rid = np.zeros((H, W), np.int16)
city_realm = np.array([0] + [realms.index(cities[c]["realm"]) + 1 for c in ids])
rid = city_realm[dist]
rid[dist == 0] = 0

# 나라 경계를 아퀴타니아–마물 땅처럼 매끄럽게 (사용자 2026-12-19 "너무 꺾여서 이상한부분을 지우자"):
# 나라 지도(+주인 없는 땅)를 라벨마다 흐리게 해서 가장 큰 라벨을 고른다. 물은 그대로
SMOOTH_SIGMA = 11
water = np.isin(biome, [LAKE, SEA])
labs = np.unique(rid[~water])
score = np.full((H, W), -1.0); new = rid.copy()
for lb in labs:
    g = ndi.gaussian_filter(((rid == lb) & ~water).astype(np.float32), SMOOTH_SIGMA)
    better = g > score
    score[better] = g[better]; new[better] = lb
new[water] = rid[water]
changed = (new != rid) & ~water
for lb in labs:  # 나라가 바뀐 칸은 새 나라의 가장 가까운 관할구역으로
    sel = changed & (new == lb)
    if not sel.any():
        continue
    if lb == 0:
        dist[sel] = 0; continue
    _, (iy, ix) = ndi.distance_transform_edt(~(rid == lb), return_indices=True)
    dist[sel] = dist[iy[sel], ix[sel]]
for k, c in enumerate(ids, 1):  # 도시 자리는 자기 땅
    cx, cy = wl.px(cities[c]["x"], cities[c]["z"]); dist[cy, cx] = k
rid = city_realm[dist]; rid[dist == 0] = 0
print("smoothed realm border km2", round(float(changed.sum()) / den ** 2))

# 남은 작은 조각(갈고리·점·좁은 혹) 지우기: 나라마다 MIN_PIECE_KM2보다 작은 덩어리와
# 폭 OPEN_KM*2보다 좁게 삐져나온 곳은 둘레에서 가장 많은 나라로 메운다. 두 번 돈다
MIN_PIECE_KM2, OPEN_KM = 1500, 9
_ro = int(OPEN_KM * den); _dk = np.hypot(*np.mgrid[-_ro:_ro + 1, -_ro:_ro + 1]) <= _ro
for _it in range(2):
    bad = np.zeros((H, W), bool)
    for lb in np.unique(rid[~water]):
        m = (rid == lb) & ~water
        lab_, n_ = ndi.label(m)
        if n_:
            sz = ndi.sum(np.ones_like(lab_), lab_, range(1, n_ + 1)) / den ** 2
            bad |= np.isin(lab_, 1 + np.where(sz < MIN_PIECE_KM2)[0])
        bad |= m & ~ndi.binary_opening(m, structure=_dk)
    for k, c in enumerate(ids, 1):
        cx, cy = wl.px(cities[c]["x"], cities[c]["z"]); bad[max(0, cy - 3):cy + 4, max(0, cx - 3):cx + 4] = False
    ok = ~bad & ~water
    _, (iy, ix) = ndi.distance_transform_edt(~ok, return_indices=True)
    dist = np.where(bad, dist[iy, ix], dist)
    rid = city_realm[dist]; rid[dist == 0] = 0
    print("cleanup pass", _it, "km2", round(float(bad.sum()) / den ** 2))

# 색: 제국 하양, 아퀴타니아 보라, 스카 하늘색(WORLD 확정). 나머지는 묶음별 비슷한 색조(초안)
BASE = {"tiel_empire": (242, 239, 230), "aquitania": (150, 110, 200), "ska": (126, 200, 240), "north_duchy": (120, 160, 210),
        "morkia": (214, 150, 96), "abus": (196, 176, 110)}
GROUP_HUE = {"북동 소국들": [(150, 190, 170), (120, 170, 150), (170, 205, 185)],
             "호수 동부 소국들": [(220, 130, 130), (230, 170, 120), (200, 120, 160), (235, 200, 120), (190, 150, 120), (215, 160, 170)],
             "남부 소국들": [(230, 200, 100), (210, 170, 90), (240, 215, 140), (200, 150, 80), (225, 185, 120)]}
cols = {}
gi = {}
for r in realms:
    if r in BASE:
        cols[r] = BASE[r]
    else:
        g = D["realms"][r]["group"]; i = gi.get(g, 0); gi[g] = i + 1
        cols[r] = GROUP_HUE.get(g, [(180, 180, 180)])[i % len(GROUP_HUE.get(g, [0]))]

img = np.zeros((H, W, 3), np.uint8)
img[:] = (78, 70, 84)                       # 주인 없는 땅(마물의 땅 등)
img[biome == WILD] = (92, 72, 100)
for k, r in enumerate(realms, 1):
    img[rid == k] = cols[r]
# 산은 옅은 그림자로만 (정치 지도라 지형은 흐리게)
shade = (biome == MOUNTAIN) & (rid > 0)
img[shade] = (img[shade] * 0.94).astype(np.uint8)
img[biome == LAKE] = (120, 170, 220); img[biome == SEA] = (64, 100, 140)
nl = D["north_lake"]
lx, ly = wl.px(nl["x"], nl["z"])
img[(np.hypot((xx - lx) / (nl["rx"] * den) + dx * .01, (yy - ly) / (nl["rz"] * den) + dy * .01) < 1)] = (120, 170, 220)

S = 2
big = np.kron(img, np.ones((S, S, 1), np.uint8))
dB = np.kron(dist, np.ones((S, S), np.int32)); rB = np.kron(rid, np.ones((S, S), np.int16))
edge = lambda a: (a != np.roll(a, 1, 0)) | (a != np.roll(a, 1, 1))
land = rB > 0
jur = edge(dB) & land & ~edge(rB)
big[jur] = (big[jur] * 0.72).astype(np.uint8)      # 관할구역: 옅은 가는 선
rb = ndi.binary_dilation(edge(rB) & (ndi.binary_dilation(land, iterations=1)), iterations=2)
rb &= ~(np.kron((biome == SEA) | (biome == LAKE), np.ones((S, S), bool)) & ~land)
big[rb] = (25, 20, 25)                               # 나라 경계: 굵은 선

im = Image.fromarray(big); dr = ImageDraw.Draw(im)
F = lambda n: ImageFont.truetype("C:/Windows/Fonts/malgunbd.ttf", n)
fn, fc, fr, ft = F(22), F(26), F(46), F(54)
fs = F(30)
P = lambda x, z: tuple(v * S for v in wl.px(x, z))
# 나라 이름: 그 나라 땅의 가운데 (도시 이름과 겹치지 않게)
cm = np.ones((H, W), bool)
for c in ids:
    cx, cy = wl.px(cities[c]["x"], cities[c]["z"]); cm[max(0, cy - 8):cy + 3, max(0, cx - 30):cx + 30] = False
cdist = ndi.distance_transform_edt(cm)
for k, r in enumerate(realms, 1):
    m = rid == k
    if not m.any():
        continue
    e = ndi.distance_transform_edt(m)
    e = e * np.clip(cdist / 28.0, 0, 1)  # 도시 점·이름과 떨어진 곳
    j, i = np.unravel_index(int(np.argmax(e)), e.shape)
    nm = D["realms"][r]["ko"].split(" (")[0]
    dr.text((i * S, j * S), nm, font=fr if r in BASE else fs, fill=(40, 30, 40), anchor="mm", stroke_width=5, stroke_fill=(255, 255, 255))
for c in ids:
    X, Y = P(cities[c]["x"], cities[c]["z"])
    cap = c in CAPITALS
    r_ = 7 if cap else 4
    dr.ellipse((X - r_, Y - r_, X + r_, Y + r_), fill=(30, 70, 170), outline=(255, 255, 255), width=2)
    nm = RENAME.get(c, cities[c]["ko"]) + (" ★" if cap else "")
    dr.text((X, Y - r_ - 2), nm, font=fc if cap else fn, fill=(25, 70, 180), anchor="mb", stroke_width=3, stroke_fill=(255, 255, 255))
for o in D["outposts"]:
    X, Y = P(o["x"], o["z"])
    dr.polygon([(X, Y - 10), (X + 8, Y), (X, Y + 10), (X - 8, Y)], fill=(200, 40, 50), outline=(255, 255, 255))
    dr.text((X, Y + 12), o["ko"] + " (거점)", font=fn, fill=(255, 220, 220), anchor="mt", stroke_width=3, stroke_fill=(60, 0, 0))
dr.text((20, 16), "정치 지도 (도시 100곳 초안)", font=ft, fill=(255, 255, 255), stroke_width=5, stroke_fill=(0, 0, 0))
ly_ = 90
for txt in ("한 나라 = 한 색 / 굵은 선 = 나라 경계 / 옅은 선 = 도시 관할구역", "★ = 수도 (바깥과 가장 적게 맞닿은 도시, 초안)", "빨간 마름모 = 마물의 땅 거점",
            "소국 = 옛 나라 이름에서 한 글자 바꿈 (초안)"):
    dr.text((20, ly_), txt, font=fs, fill=(255, 255, 255), stroke_width=4, stroke_fill=(0, 0, 0)); ly_ += 38
im = im.resize((im.width * 3 // 4, im.height * 3 // 4), Image.LANCZOS)
im.save(W100 / "political_map.png")
print("saved", im.size, "realms", len(realms), "cities", len(ids))

# 생산물 지도가 같은 경계를 쓰도록 래스터 저장 (저장소 밖)
np.savez_compressed("D:/project/muyeok-tools/mock2d/pol_raster.npz", dist=dist, rid=rid, biome=biome, ids=np.array(ids), dx=dx, dy=dy)
