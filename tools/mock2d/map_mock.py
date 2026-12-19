"""2D 지도 시안 B(쿼터뷰 도트 타일)·C(손그림 지도 + 도트 행상) (by 무역클로드)
실제 지도 데이터(heights.r16, biomes.png, p0_economy.json map)로 티엘 주변을 그린다.
python map_mock.py <repo> <sprite_png> <out_dir>
"""
import sys, os, json, math, random
import numpy as np
from PIL import Image, ImageDraw, ImageFont, ImageFilter

REPO, SPRITE, OUT = sys.argv[1], sys.argv[2], sys.argv[3]
os.makedirs(OUT, exist_ok=True)
T = REPO + "/game/map3d/terrain/"
lay = json.load(open(T + "layout.json"))
W_, H_ = lay["samples"]; DEN = lay["density"]; OX, OZ = lay["origin"]; SC = lay["scale"]
H = np.fromfile(T + "heights.r16", dtype="<u2").reshape(H_, W_).astype(float) / 10000 - 0.5   # 단위 = scale km
BI = np.array(Image.open(T + "biomes.png"))
eco = json.load(open(REPO + "/balance-data/p0_economy.json", encoding="utf-8"))
M = eco["map"]; CITY = eco["cities"]
random.seed(7)

def samp(x, z, arr):
    i = int(round((z - OZ) * DEN)); j = int(round((x - OX) * DEN))
    i = min(max(i, 0), arr.shape[0]-1); j = min(max(j, 0), arr.shape[1]-1)
    return arr[i, j]

def road_lines():
    out = []
    for key, bends in M["roads"].items():
        a, b = key.split("|")
        if a not in M["cities"] or b not in M["cities"]: continue
        pts = [M["cities"][a]] + [list(p) for p in bends] + [M["cities"][b]]
        out.append(pts)
    return out

def font(sz, bold=True, serif=False):
    cands = (["C:/Windows/Fonts/batang.ttc", "C:/Windows/Fonts/malgunbd.ttf"] if serif else
             ["C:/Windows/Fonts/malgunbd.ttf" if bold else "C:/Windows/Fonts/malgun.ttf"])
    for c in cands:
        if os.path.exists(c): return ImageFont.truetype(c, sz)
    return ImageFont.load_default()

CX, CZ = -150.0, -60.0       # 화면 중심(km): 티엘과 서쪽 산줄기가 같이 보이는 곳
_a = M['cities']['tiel']; _b = M['cities']['westheim']
CAR = (_a[0]*0.62 + _b[0]*0.38, _a[1]*0.62 + _b[1]*0.38)   # 행상: 티엘→베스트하임 길 위
spr = Image.open(SPRITE).convert("RGBA")

# ============ B. 쿼터뷰 도트 타일 ============
def mock_b():
    TK = 6.0                  # 타일 한 칸 = 6km
    TW, TH = 16, 8            # 타일 도트 크기(1배)
    EH = 3                    # 높이 한 단 = 3px
    PAL = {0: [(104,150,72),(96,140,66),(112,158,78)], 1: [(54,96,58),(48,88,52),(60,104,62)],
           2: [(132,118,96),(120,106,86),(144,130,106)], 3: [(214,186,120),(204,176,112),(222,196,130)],
           4: [(150,170,120),(140,160,112),(160,178,128)], 5: [(70,132,170),(66,126,164),(76,140,178)],
           6: [(40,80,120),(38,76,114),(44,86,126)], 7: [(96,70,104),(88,64,96),(104,78,112)]}
    cw, ch = 960, 540
    img = Image.new("RGBA", (cw, ch), (36, 70, 104, 255))
    d = ImageDraw.Draw(img)
    R = 80
    def lvl_of(k, h):
        if k in (5, 6): return 0
        return int(min(14, max(1, 1 + round(math.sqrt(max(h, 0)) * 6))))
    def scr(fi, fj):
        return cw/2 + (fi - fj) * TW/2, ch/2 + (fi + fj) * TH/2
    grid = {}
    for j in range(-R, R):
        for i in range(-R, R):
            sx, sy = scr(i, j)
            if not (-TW < sx < cw+TW and -60 < sy < ch+TH*2): continue
            x = CX + i*TK; z = CZ + j*TK
            k = int(samp(x, z, BI[..., 0])); h = float(samp(x, z, H))
            grid[i, j] = [k, lvl_of(k, h), int(samp(x, z, BI[..., 1])), 0]
    dk = lambda c, f: tuple(int(v*f) for v in c)
    for (i, j) in sorted(grid, key=lambda t: (t[0]+t[1], t[0])):
        k, lvl, g, _ = grid[i, j]
        sx, sy = scr(i, j); top = sy - lvl*EH
        c = PAL.get(k, PAL[0])[(i*7 + j*3 + g) % 3]
        if k == 2 and lvl >= 11: c = (226, 230, 232)
        if lvl > 0:
            d.polygon([(sx-TW/2, top+TH/2), (sx, top+TH), (sx, sy+TH), (sx-TW/2, sy+TH/2)], fill=dk(c, .66))
            d.polygon([(sx, top+TH), (sx+TW/2, top+TH/2), (sx+TW/2, sy+TH/2), (sx, sy+TH)], fill=dk(c, .50))
        d.polygon([(sx, top), (sx+TW/2, top+TH/2), (sx, top+TH), (sx-TW/2, top+TH/2)], fill=c)
        if k in (5, 6) and (i*3+j) % 7 == 0:
            d.line([(sx-2, top+TH/2), (sx+1, top+TH/2)], fill=(120, 170, 196))
        if k == 1 or (k == 0 and (i*13+j*7) % 23 == 0):
            for ox in ((-3, 3) if k == 1 else (0,)):
                tx, ty = sx+ox, top+TH/2-1 + (1 if ox > 0 else 0)
                d.rectangle([tx, ty-1, tx, ty+1], fill=(80, 56, 36))
                d.polygon([(tx-2, ty-1), (tx, ty-6), (tx+2, ty-1)], fill=(36, 74, 44))
                d.point((tx-1, ty-3), fill=(70, 120, 70))
        if k == 7 and (i+j) % 4 == 0:
            d.line([(sx-1, top+2), (sx-1, top+5)], fill=(50, 30, 56)); d.line([(sx+1, top+3), (sx+2, top+1)], fill=(50, 30, 56))
        grid[i, j][3] = top
    def pt(x, z):
        fi = (x - CX)/TK; fj = (z - CZ)/TK
        key = (int(round(fi)), int(round(fj)))
        lvl = grid[key][1] if key in grid else 1
        sx, sy = scr(fi, fj)
        return sx, sy - lvl*EH + TH/2
    for pts in road_lines():
        seq = []
        for a, b in zip(pts, pts[1:]):
            n = max(2, int(math.dist(a, b) / 2))
            for t in np.linspace(0, 1, n):
                seq.append(pt(a[0]+(b[0]-a[0])*t, a[1]+(b[1]-a[1])*t))
        for p_, q in zip(seq, seq[1:]):
            if -20 < p_[0] < cw+20 and -20 < p_[1] < ch+20:
                d.line([p_, q], fill=(158, 118, 72), width=2)
    labels = []
    for cid, (x, z) in M["cities"].items():
        sx, sy = pt(x, z); sx, sy = int(sx), int(sy)
        if not (0 < sx < cw and 0 < sy < ch): continue
        big = CITY.get(cid, {}).get("capital", False)
        n = 7 if big else 4
        for q in range(n):
            ox = [-5, 0, 5, -2, 3, -7, 7][q]; oy = [0, -2, 0, 2, 2, -3, -3][q]
            hx, hy = sx+ox, sy+oy
            d.rectangle([hx-2, hy-3, hx+2, hy], fill=(222, 210, 184)); d.line([(hx+2, hy-3), (hx+2, hy)], fill=(170, 156, 132))
            d.polygon([(hx-3, hy-3), (hx, hy-6), (hx+3, hy-3)], fill=(168, 62, 48))
        if big:
            d.rectangle([sx-2, sy-14, sx+2, sy-4], fill=(200, 196, 190)); d.polygon([(sx-3, sy-14), (sx, sy-19), (sx+3, sy-14)], fill=(60, 70, 120))
        labels.append((sx, sy, CITY.get(cid, {}).get("ko", cid), big))
    big = img.resize((cw*2, ch*2), Image.NEAREST)
    d2 = ImageDraw.Draw(big); d2.fontmode = "1"
    f = font(18)
    for sx, sy, nm, cap in labels:
        tw = d2.textlength(nm, font=f); X = sx*2 - tw/2; Y = sy*2 + 10
        d2.rectangle([X-5, Y-1, X+tw+5, Y+23], fill=(24, 30, 36), outline=(232, 214, 160) if cap else (120, 130, 130))
        d2.text((X, Y-2), nm, font=f, fill=(240, 232, 210))
    tx, ty = pt(*CAR)
    s2 = spr.resize((spr.width*2, spr.height*2), Image.NEAREST)
    big.alpha_composite(s2, (int(tx*2 - s2.width/2), int(ty*2 - s2.height + 6)))
    return big

# ============ C. 손그림 지도 + 도트 행상 ============
def mock_c():
    cw, ch = 1280, 720
    KM_PX = 0.45               # 1px = 0.45km (576km × 324km)
    xs = CX + (np.arange(cw) - cw/2) * KM_PX; zs = CZ + (np.arange(ch) - ch/2) * KM_PX
    jj = np.clip(np.round((xs - OX) * DEN).astype(int), 0, W_-1); ii = np.clip(np.round((zs - OZ) * DEN).astype(int), 0, H_-1)
    k = BI[ii][:, jj, 0]
    fi = (zs - OZ) * DEN; fj = (xs - OX) * DEN
    i0_ = np.clip(np.floor(fi).astype(int), 0, H_-2); j0_ = np.clip(np.floor(fj).astype(int), 0, W_-2)
    ti = (fi - i0_)[:, None]; tj = (fj - j0_)[None, :]
    h = (H[i0_][:, j0_]*(1-ti)*(1-tj) + H[i0_+1][:, j0_]*ti*(1-tj) + H[i0_][:, j0_+1]*(1-ti)*tj + H[i0_+1][:, j0_+1]*ti*tj)
    hn = (np.clip(h, -0.5, 5.0) + 0.5) / 5.5
    h = np.array(Image.fromarray(hn.astype(np.float32), "F").resize((cw//4, ch//4), Image.BILINEAR).resize((cw, ch), Image.BICUBIC)).astype(float) * 5.5 - 0.5
    PAL = {0: (178, 190, 132), 1: (112, 142, 96), 2: (172, 152, 120), 3: (226, 204, 150), 4: (196, 200, 170),
           5: (150, 186, 190), 6: (116, 156, 172), 7: (148, 122, 150)}
    col = np.zeros((ch, cw, 3))
    for kk, c in PAL.items(): col[k == kk] = c
    base = Image.fromarray(col.astype(np.uint8)).filter(ImageFilter.GaussianBlur(5))
    col = np.array(base).astype(float)
    gy, gx = np.gradient(np.sqrt(np.clip(h, 0, None)) * 60)
    shade = np.clip(1 + (-gx - gy) * 0.9 * np.clip((h - 0.3) / 0.6, 0.12, 1), 0.72, 1.22)
    land = (k != 5) & (k != 6)
    col[land] *= shade[land, None]
    rng = np.random.default_rng(3)
    noise = np.array(Image.fromarray((rng.random((ch//6, cw//6))*255).astype(np.uint8)).resize((cw, ch), Image.BICUBIC)).astype(float)/255
    col *= (0.93 + 0.10 * noise)[..., None]
    paper = np.array([238, 226, 196], float)
    col = col * 0.82 + paper * 0.18
    img = Image.fromarray(np.clip(col, 0, 255).astype(np.uint8)).convert("RGBA")
    # 해안선 잉크
    edge = np.array(Image.fromarray((land*255).astype(np.uint8)).filter(ImageFilter.FIND_EDGES)) > 0
    ink = np.array(img); ink[edge] = (70, 58, 44, 255); img = Image.fromarray(ink)
    d = ImageDraw.Draw(img)
    # 숲: 작은 나무 기호, 산: 산 기호
    for _ in range(2600):
        x = rng.integers(0, cw); y = rng.integers(0, ch)
        if k[y, x] == 1 and rng.random() < .55:
            d.ellipse([x-3, y-4, x+3, y+2], fill=(84, 116, 72), outline=(56, 72, 48)); d.line([(x, y+2), (x, y+5)], fill=(80, 60, 40))
        elif k[y, x] == 2 and rng.random() < .25:
            d.polygon([(x-7, y+4), (x, y-7), (x+7, y+4)], fill=(190, 172, 140), outline=(90, 74, 56))
            d.line([(x, y-7), (x+2, y-2), (x+1, y+4)], fill=(120, 100, 76))
    def px(x, z): return cw/2 + (x - CX)/KM_PX, ch/2 + (z - CZ)/KM_PX
    for pts in road_lines():
        seq = [px(*p) for p in pts]
        for a, b in zip(seq, seq[1:]):
            L = math.dist(a, b); n = max(1, int(L / 9))
            for t in range(n):
                if t % 2: continue
                p = (a[0]+(b[0]-a[0])*t/n, a[1]+(b[1]-a[1])*t/n); q = (a[0]+(b[0]-a[0])*(t+1)/n, a[1]+(b[1]-a[1])*(t+1)/n)
                d.line([p, q], fill=(120, 76, 44), width=3)
    f = font(22, serif=True); fb = font(26, serif=True)
    for cid, (x, z) in M["cities"].items():
        sx, sy = px(x, z)
        if not (-50 < sx < cw+50 and -50 < sy < ch+50): continue
        cap = CITY.get(cid, {}).get("capital", False)
        r = 11 if cap else 7
        d.ellipse([sx-r, sy-r, sx+r, sy+r], fill=(246, 236, 210), outline=(70, 50, 36), width=3)
        d.ellipse([sx-r/2.4, sy-r/2.4, sx+r/2.4, sy+r/2.4], fill=(150, 46, 40) if cap else (70, 50, 36))
        nm = CITY.get(cid, {}).get("ko", cid); ff = fb if cap else f
        tw = d.textlength(nm, font=ff)
        for o in [(-2, 0), (2, 0), (0, -2), (0, 2)]:
            d.text((sx - tw/2 + o[0], sy + r + 2 + o[1]), nm, font=ff, fill=(246, 236, 210))
        d.text((sx - tw/2, sy + r + 2), nm, font=ff, fill=(52, 38, 28))
    # 테두리
    d.rectangle([6, 6, cw-7, ch-7], outline=(92, 70, 48), width=4)
    tx, ty = px(*CAR)
    s3 = spr.resize((spr.width*2, spr.height*2), Image.NEAREST)
    sh = Image.new("RGBA", img.size, (0, 0, 0, 0)); ImageDraw.Draw(sh).ellipse([tx-16, ty-4, tx+16, ty+5], fill=(40, 30, 20, 90))
    img = Image.alpha_composite(img, sh)
    img.alpha_composite(s3, (int(tx - s3.width/2), int(ty - s3.height + 4)))
    return img

b = mock_b(); b.save(OUT + "/map_B_iso_pixel.png")
c = mock_c(); c.save(OUT + "/map_C_painted.png")
print("saved", b.size, c.size)
