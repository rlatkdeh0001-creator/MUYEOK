"""경제 초기값 검산 스크립트 (C# Market과 독립된 손계산 모델).

balance-data/p0_economy.json을 읽어 다음을 출력한다.
  1) 필요 묶음별 하루 수요와 생산
  2) 플레이어 없이 시장이 안정됐을 때 도시별 가격 (매일 반복 계산으로 수렴)
     - 도시가 파는 품목(생산품)은 살 때 가격, 그 밖에 도시가 요구하는 품목은 팔 때 가격
  3) 교역로별 1개당 하루 이익 순위 (생산지에서 사서 다른 도시에 팔기)
  4) 플레이어가 한 번에 많이 샀을 때 가격이 얼마나 오르는지
  5) 식료품 손해 방지 규칙(ECONOMY.md 3.2) 점검 — 손실 회피(상행 원칙 시작값)일 때의 규칙이다.
     손실 허용 원칙, 수동 노선의 판매 지시, 시장 직접 판매("손해를 보고 팔까요?"에 예)는 식료품도 손해를 보고 판다
     (사용자 확정 2026-12-10, 구현 P2d-1). 그때도 손해 없이 팔 곳이 있는지는 같은 기준으로 본다
  6) 20개를 한 번에 팔 때 가격 하락

시장 모델 (사용자 확정 2026-12-04, ECONOMY 6장):
  - 도시는 자기가 생산하는 품목만 판다. 생산은 그 도시의 같은 묶음 수요를 먼저 채운다.
  - 도시의 수요는 필요 묶음(식료품, 건축자재, ...)이고, 묶음 안의 아무 품목이나 채운다.
  - 묶음이 없는 품목도 팔 수는 있지만 더 싸다.

실행: python tools/p0_econ_check.py
"""
import json
import math
import pathlib

ROOT = pathlib.Path(__file__).resolve().parents[1]
data = json.loads((ROOT / "balance-data" / "p0_economy.json").read_text(encoding="utf-8"))
pm, goods, cities = data["price_model"], data["goods"], data["cities"]
E, LO, HI, TD, R = pm["elasticity"], pm["min_ratio"], pm["max_ratio"], pm["target_days"], pm["background_trade_rate"]
EBC = pm.get("elasticity_by_class", {})
POP = data["population"]
# 수요 묶음 = GOODS.md 분류(탭). 카테고리마다 인구 단계와 가중치가 있다 (need_by_category)
GROUPS = {}
for g, info in goods.items():
    GROUPS.setdefault(info["class"], {"ko": info["class"], "goods": [], "elasticity": pm.get("elasticity_by_class", {}).get(info["class"], pm["elasticity"])})
    GROUPS[info["class"]]["goods"].append(g)
CAT = {int(k): v for k, v in POP["need_by_category"].items() if not k.startswith("_")}
CLASS_CAT = {info["class"]: info["category"] for info in goods.values()}


def elasticity_of(g):
    return EBC.get(goods[g].get("class"), E)


def scale_of(c):
    # 시장 크기 = 시장 인구 × 1인당 계수, 시장 인구 = min(인구, 100 × √인구)
    p = c["pop"]
    return min(p, POP["sqrt_coef"] * p ** 0.5) * POP["per_capita"]


def needs_of(c):
    # 인구 단계마다 카테고리의 분류들이 누적으로 더해진다
    # 값 = 그 카테고리가 열리는 인구
    return {cls: CAT[cat]["pop"] for cls, cat in CLASS_CAT.items() if c["pop"] >= CAT[cat]["pop"]}


def group_need(pop, opens_at):
    # 탭 하나의 하루 수요: 열릴 때 100, 인구 10배마다 +100 (사용자 확정 2026-12-04)
    return POP["need_per_group"]["per_decade"] * (1 + math.log10(pop / opens_at))


def group_of(g):
    for gid, grp in GROUPS.items():
        if g in grp["goods"]:
            return gid
    return None


# 가격 폭 (사용자 확정 2026-12-04): 구매지(도시가 파는 품목) -50%~+50%, 판매지 -50%~+100%. 무작위 흔들림과 나라 사건은 빼고 계산한다
PB, CB = pm["producer_band"], pm["consumer_band"]


def ratio_price(base, target, stock, e, band=None):
    lo, hi = band or CB
    ratio = (target / max(stock, 1.0)) ** e
    return base * min(max(ratio, lo), hi)


def level(cid, g):
    return cities[cid].get("price_level", {}).get(g, 1.0)


# 시장 만들기
def ingredients(output, formula):
    if "inputs" in formula and ("input" in formula or "units_per_output" in formula):
        raise ValueError(f"Ambiguous recipe: {output}")
    result = {}
    for item in formula.get("inputs", [formula]):
        raw, ratio = item["input"], item["units_per_output"]
        if raw not in goods or raw in result or not math.isfinite(ratio) or ratio <= 0:
            raise ValueError(f"Invalid ingredient: {output}/{raw}")
        result[raw] = ratio
    if not result:
        raise ValueError(f"Missing inputs: {output}")
    return result


producers, pools, side, workshops, plans = {}, {}, {}, {}, {}
recipes = {g: ingredients(g, f) for g, f in data.get("processing", {}).items() if isinstance(f, dict)}
for cid, c in cities.items():
    sc = scale_of(c)
    needs = needs_of(c)
    local_use = {}
    for gid, w in needs.items():
        need = group_need(c["pop"], w)
        local = {g: c["prod"].get(g, 0) * sc for g in GROUPS[gid]["goods"]}
        total = sum(local.values())
        supplied = min(need, total)
        for g, p in local.items():
            if p > 0:
                local_use[g] = supplied * p / total
        pools[(cid, gid)] = {"target": TD * need, "stock": TD * need, "net": supplied - need, "e": GROUPS[gid]["elasticity"], "need": need}
    for g, info in goods.items():
        prod = c["prod"].get(g, 0) * sc
        if prod > 0:
            producers[(cid, g)] = {"target": TD * prod, "stock": 0 if g in recipes else TD * prod,
                                  "net": prod - local_use.get(g, 0), "e": elasticity_of(g), "daily": prod,
                                  "household": local_use.get(g, 0)}
        elif group_of(g) not in needs:
            latent = POP["unrequested"]["latent_weight"] * sc
            side[(cid, g)] = {"target": TD * latent, "stock": TD * latent, "net": 0.0, "e": elasticity_of(g)}

    local = {g: producers[cid, g] for g in goods if (cid, g) in producers}
    order, visiting = [], set()
    def add(g):
        if g in order or g not in local or g not in recipes:
            return
        if g in visiting:
            raise ValueError(f"Workshop cycle: {cid}/{g}")
        visiting.add(g)
        for raw in recipes[g]:
            add(raw)
        visiting.remove(g)
        order.append(g)
    for g in recipes:
        add(g)
    if order:
        plans[cid] = (local, order)
    for g in order:
        for raw, ratio in recipes[g].items():
            m = workshops.setdefault((cid, raw), {"target": 0, "stock": 0, "net": 0, "e": elasticity_of(raw)})
            m["target"] += TD * local[g]["daily"] * ratio

# 1) 묶음별 균형
print("[1] 필요 묶음별 균형 (하루 기준)")
for gid, grp in GROUPS.items():
    need = sum(p["need"] for (c, k), p in pools.items() if k == gid)
    prod = sum(cities[c]["prod"].get(g, 0) * scale_of(cities[c]) for c in cities for g in grp["goods"])
    print(f"  {grp['ko']:6} 생산 {prod:9.0f} 수요 {need:9.0f} 차이 {prod - need:+9.0f}")

# 2) 1년 반복 계산
for _ in range(pm["warmup_days"]):
    updates = {}
    for cid, (local, order) in plans.items():
        made = {g: 0 if g in recipes else m["daily"] for g, m in local.items()}
        use = dict.fromkeys(local, 0)
        for g in order:
            # 모든 원료의 한도를 먼저 구하고 실제 산출량만큼만 차감한다.
            own = {r: max(0, local[r]["stock"] + made[r] - use[r]) if r in local else 0 for r in recipes[g]}
            quantity = local[g]["daily"]
            if len(recipes[g]) > 1:
                for raw, ratio in recipes[g].items():
                    quantity = min(quantity, (own[raw] + workshops[cid, raw]["stock"]) / ratio)
            for raw, ratio in recipes[g].items():
                needed = quantity * ratio
                used = min(needed, own[raw])
                if raw in local:
                    use[raw] += used
                warehouse = workshops[cid, raw]
                imported = min(needed - used, warehouse["stock"])
                warehouse["stock"] -= imported
                if len(recipes[g]) == 1:
                    quantity = (used + imported) / ratio
            made[g] = quantity
        household = {}
        for g, m in local.items():
            consumed = min(m["household"], max(0, m["stock"] + made[g] - use[g]))
            gid = group_of(g)
            household[gid] = household.get(gid, 0) + consumed
            target = m["target"] * (made[g] / m["daily"]) if g in recipes else m["target"]
            updates[id(m)] = (made[g] - consumed, target, use[g], 0 if g in recipes or use[g] > 0 else 1)
        for gid in needs_of(cities[cid]):
            m = pools[cid, gid]
            updates[id(m)] = (household.get(gid, 0) - m["need"], m["target"], 0, 1)
    for m in [*producers.values(), *pools.values(), *side.values(), *workshops.values()]:
        net, target, used, floor = updates.get(id(m), (m["net"], m["target"], 0, 1))
        m["stock"] = max(floor, m["stock"] + net + (target - m["stock"]) * R - used)


def buy_price(cid, g, stock=None):
    m = producers[(cid, g)]
    return ratio_price(goods[g]["base"] * level(cid, g), m["target"], m["stock"] if stock is None else stock, m["e"], PB)


def sell_price(cid, g, delta=0.0):
    gid = group_of(g)
    if (cid, g) in workshops:
        m = workshops[(cid, g)]
        room = max(0, int(m["target"] - m["stock"]))
        if (cid, gid) in pools and (delta > room or (delta == 0 and room == 0)):
            pool = pools[cid, gid]
            p = min(goods[g]["base"], ratio_price(goods[g]["base"], pool["target"], pool["stock"] + delta - room, pool["e"]))
        else:
            p = ratio_price(goods[g]["base"], m["target"], m["stock"] + delta, m["e"])
    elif gid is not None and (cid, gid) in pools:
        m = pools[(cid, gid)]
        p = ratio_price(1.0, m["target"], m["stock"] + delta, m["e"]) * goods[g]["base"]
    elif (cid, g) in producers:
        m = producers[(cid, g)]
        return ratio_price(goods[g]["base"] * level(cid, g), m["target"], m["stock"] + delta, m["e"], PB) * POP["resale_cap"]
    else:
        m = side[(cid, g)]
        return ratio_price(goods[g]["base"] * POP["unrequested"]["price_mult"], m["target"], m["stock"] + delta, m["e"])
    if (cid, g) in producers:
        p = min(p, buy_price(cid, g) * POP["resale_cap"])
    return p


def listed(cid, g):
    gid = group_of(g)
    return (cid, g) in producers or (cid, g) in workshops or (gid is not None and (cid, gid) in pools)


print(f"\n[2] 안정 상태 가격 ({pm['warmup_days']}일 계산 후, 생산품은 살 때, 그 밖에는 팔 때)")
prices = {}
for cid in cities:
    for g in goods:
        if not listed(cid, g):
            continue
        p = buy_price(cid, g) if (cid, g) in producers else sell_price(cid, g)
        prices[(cid, g)] = p
        print(f"  {cities[cid]['ko']:7} {goods[g]['ko']:6} 가격 {p:6.1f} (기준가의 {p / goods[g]['base']:.2f}배)")

# 3) 교역로 순위
routes = {}
KM_PER_DAY = data["travel"]["base_km_per_day"]
for a, b, d in ((a, b, km / KM_PER_DAY) for a, b, km in data["routes_km"]):
    routes[(a, b)] = d
    routes[(b, a)] = d
rows = []
for (a, b), d in routes.items():
    for g in goods:
        if (a, g) in producers:
            buy, sell = buy_price(a, g), sell_price(b, g)
            if sell > buy:
                rows.append(((sell - buy) / d, goods[g]["ko"], cities[a]["ko"], cities[b]["ko"], buy, sell, d))
print("\n[3] 교역로 순위 (1개당 하루 이익)")
for r in sorted(rows, reverse=True)[:12]:
    print(f"  {r[0]:5.2f}  {r[1]:6} {r[2]} -> {r[3]}  {r[4]:.1f} -> {r[5]:.1f}  ({r[6]}일)")

# 4) 한 번에 사들였을 때의 가격 영향
print("\n[4] 생산지에서 한 번에 사들였을 때 가격 상승")
m = producers[("kornfeld", "grain")]
p0 = buy_price("kornfeld", "grain")
for q in (20, 50, 200):
    p1 = buy_price("kornfeld", "grain", m["stock"] - q)
    print(f"  코른펠트 곡물 {q}개 구매 -> +{(p1 / p0 - 1) * 100:.0f}%")

# 5) 식료품 규칙: 산 마을이 아닌 곳 중에 손해 없이 팔 수 있는 마을이 있는가
#    (손실 회피일 때의 규칙. 손실 허용·수동 판매 지시·시장 직접 판매는 손해를 보고도 판다, 사용자 확정 2026-12-10)
print("\n[5] 식료품 규칙: 손해 없이 팔 수 있는 다른 마을이 있는가")
food = [g for g, i in goods.items() if i.get("class") in data.get("food_rule", {}).get("classes", [])]
ok = True
for g in food:
    for a in cities:
        if (a, g) not in producers:
            continue
        buy = buy_price(a, g)
        outlets = [b for b in cities if b != a and sell_price(b, g) >= buy]
        m = producers[(a, g)]
        buy_hi = buy_price(a, g, m["stock"] * 0.5)
        outlets_hi = [b for b in cities if b != a and sell_price(b, g) >= buy_hi]
        if not outlets or not outlets_hi:
            ok = False
        print(f"  {goods[g]['ko']} ({cities[a]['ko']}에서 구매) 평상시 {buy:.1f}: 팔 곳 {len(outlets)}곳 | 비싸게 샀을 때 {buy_hi:.1f}: 팔 곳 {len(outlets_hi)}곳")
print("  결과:", "규칙 충족 (손해 없이 팔 수 있는 마을이 있다)" if ok else "팔 곳이 없는 경우가 있다 -> 수치 조정 필요")

# 6) 20개를 한 번에 팔 때의 가격 하락 (도시가 생산하지 않고 요구하는 품목)
print("\n[6] 적재 20개 일괄 매도 시 가격 하락 (목표 15% 이하)")
for cid in cities:
    for g in goods:
        if not listed(cid, g) or (cid, g) in producers:
            continue
        p0, p1 = sell_price(cid, g), sell_price(cid, g, 20)
        drop = (1 - p1 / p0) * 100
        print(f"  {cities[cid]['ko']:7} {goods[g]['ko']:6} {p0:6.1f} -> {p1:6.1f}  -{drop:.0f}%{'  (초과)' if drop > 15 else ''}")
