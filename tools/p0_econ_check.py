"""P0 경제 초기값 검산 스크립트.

balance-data/p0_economy.json을 읽어 다음을 출력한다.
  1) 품목별 전체 생산량과 소비량의 균형
  2) 플레이어 없이 시장이 안정됐을 때 도시별 가격 (매일 반복 계산으로 수렴시킨다)
  3) 교역로별 1개당 하루 이익 순위
  4) 플레이어가 한 번에 많이 샀을 때 가격이 얼마나 오르는지
  5) 식료품 손해 방지 규칙(ECONOMY.md 3.2) 점검

실행: python tools/p0_econ_check.py
"""
import json
import pathlib

ROOT = pathlib.Path(__file__).resolve().parents[1]
data = json.loads((ROOT / "balance-data" / "p0_economy.json").read_text(encoding="utf-8"))
pm, goods, cities = data["price_model"], data["goods"], data["cities"]
E, LO, HI, TD, R = pm["elasticity"], pm["min_ratio"], pm["max_ratio"], pm["target_days"], pm["background_trade_rate"]


EBC = pm.get("elasticity_by_class", {})


def elasticity_of(g):
    return EBC.get(goods[g].get("class"), E)


POP = data["population"]


def scale_of(c):
    # 도시 시장 크기 = 시장 인구 × 1인당 계수. 시장 인구 = min(인구, 100 × √인구) (사용자 확정 2026-12-04)
    p = c["pop"]
    return min(p, POP["sqrt_coef"] * p ** 0.5) * POP["per_capita"]


def cons_of(c, g):
    # 요구 품목: 인구 단계별 요구(누적) + 도시 고유 수요, 같은 품목이면 큰 값
    w = c["cons"].get(g, 0)
    for tier in POP["demand_tiers"]:
        if c["pop"] >= tier["pop"]:
            w = max(w, tier["demand"].get(g, 0))
    return w


def price(base, target, stock, e=None):
    ratio = (target / max(stock, 1.0)) ** (E if e is None else e)
    return base * min(max(ratio, LO), HI)


# 1) 전체 균형
print("[1] 품목별 균형 (하루 기준)")
for g, info in goods.items():
    p = sum(c["prod"].get(g, 0) * scale_of(c) for c in cities.values())
    q = sum(cons_of(c, g) * scale_of(c) for c in cities.values())
    print(f"  {info['ko']:6} 생산 {p:3} 소비 {q:3} 차이 {p - q:+}")

# 2) 매일 반복 계산으로 안정 상태 구하기
market = {}
for cid, c in cities.items():
    for g in goods:
        sc = scale_of(c)
        pr, cs = c["prod"].get(g, 0) * sc, cons_of(c, g) * sc
        if pr or cs:
            target = TD * max(pr, cs)
            market[(cid, g)] = {"target": target, "stock": float(target), "prod": pr, "cons": cs}
for _ in range(365):
    for m in market.values():
        m["stock"] = max(1.0, m["stock"] + m["prod"] - m["cons"] + (m["target"] - m["stock"]) * R)

print("\n[2] 안정 상태 가격 (1년 계산 후)")
prices = {}
for (cid, g), m in market.items():
    base = goods[g]["base"]
    prices[(cid, g)] = price(base, m["target"], m["stock"], elasticity_of(g))
    print(f"  {cities[cid]['ko']:7} {goods[g]['ko']:6} 가격 {prices[(cid, g)]:6.1f} (기준가의 {prices[(cid, g)] / base:.2f}배)")

# 3) 교역로 순위
routes = {}
KM_PER_DAY = data["travel"]["base_km_per_day"]
for a, b, d in ((a, b, km / KM_PER_DAY) for a, b, km in data["routes_km"]):
    routes[(a, b)] = d
    routes[(b, a)] = d
rows = []
for (a, b), d in routes.items():
    for g in goods:
        if g in cities[a]["prod"] and (b, g) in prices and (a, g) in prices:
            buy, sell = prices[(a, g)], prices[(b, g)]
            if sell > buy:
                rows.append(((sell - buy) / d, goods[g]["ko"], cities[a]["ko"], cities[b]["ko"], buy, sell, d))
print("\n[3] 교역로 순위 (1개당 하루 이익)")
for r in sorted(rows, reverse=True)[:10]:
    print(f"  {r[0]:5.2f}  {r[1]:6} {r[2]} -> {r[3]}  {r[4]:.1f} -> {r[5]:.1f}  ({r[6]}일)")

# 4) 플레이어가 사들였을 때의 가격 영향
print("\n[4] 생산지에서 한 번에 사들였을 때 가격 상승")
m = market[("kornfeld", "grain")]
p0 = price(goods["grain"]["base"], m["target"], m["stock"], elasticity_of("grain"))
for q in (20, 50, 200):
    p1 = price(goods["grain"]["base"], m["target"], m["stock"] - q, elasticity_of("grain"))
    print(f"  코른펠트 곡물 {q}개 구매 -> +{(p1 / p0 - 1) * 100:.0f}%")

# 5) 식료품 규칙 (ECONOMY.md 3.2): 손해가 나는 값에는 팔지 않고 다음 마을로 간다.
#    그러려면 "산 마을이 아닌 곳 중에 손해 없이 팔 수 있는 마을이 적어도 하나" 있어야 한다.
print("\n[5] 식료품 규칙: 손해 없이 팔 수 있는 다른 마을이 있는가")
food = [g for g, i in goods.items() if i.get("class") in data.get("food_rule", {}).get("classes", [])]
ok = True
for g in food:
    for a in cities:
        if g not in cities[a]["prod"]:
            continue
        buy = prices[(a, g)]
        outlets = [b for b in cities if b != a and (b, g) in prices and prices[(b, g)] >= buy]
        # 스트레스: 생산지 재고가 절반일 때(값이 오른 상태에서 샀을 때)도 평상시 소비지 중 팔 곳이 남는가
        m = market[(a, g)]
        buy_hi = price(goods[g]["base"], m["target"], m["stock"] * 0.5, elasticity_of(g))
        outlets_hi = [b for b in cities if b != a and (b, g) in prices and prices[(b, g)] >= buy_hi]
        if not outlets or not outlets_hi:
            ok = False
        print(f"  {goods[g]['ko']} ({cities[a]['ko']}에서 구매) 평상시 {buy:.1f}: 팔 곳 {len(outlets)}곳 | 비싸게 샀을 때 {buy_hi:.1f}: 팔 곳 {len(outlets_hi)}곳")
print("  결과:", "규칙 충족 (손해 없이 팔 수 있는 마을이 있다)" if ok else "팔 곳이 없는 경우가 있다 -> 수치 조정 필요")

# 6) 기준 적재 20개를 소비지에 한 번에 팔 때의 가격 하락 (Fable 해결안 A(3) 불변 조건: 15% 이하 목표)
print("\n[6] 적재 20개 일괄 매도 시 가격 하락 (목표 15% 이하)")
for (cid, g), m in market.items():
    if g in cities[cid]["prod"]:
        continue
    e = elasticity_of(g)
    p0 = price(goods[g]["base"], m["target"], m["stock"], e)
    p1 = price(goods[g]["base"], m["target"], m["stock"] + 20, e)
    drop = (1 - p1 / p0) * 100
    print(f"  {cities[cid]['ko']:7} {goods[g]['ko']:6} {p0:6.1f} -> {p1:6.1f}  -{drop:.0f}%{'  (초과)' if drop > 15 else ''}")
