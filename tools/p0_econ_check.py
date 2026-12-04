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


def price(base, target, stock):
    ratio = (target / max(stock, 1.0)) ** E
    return base * min(max(ratio, LO), HI)


# 1) 전체 균형
print("[1] 품목별 균형 (하루 기준)")
for g, info in goods.items():
    p = sum(c["prod"].get(g, 0) for c in cities.values())
    q = sum(c["cons"].get(g, 0) for c in cities.values())
    print(f"  {info['ko']:6} 생산 {p:3} 소비 {q:3} 차이 {p - q:+}")

# 2) 매일 반복 계산으로 안정 상태 구하기
market = {}
for cid, c in cities.items():
    for g in goods:
        pr, cs = c["prod"].get(g, 0), c["cons"].get(g, 0)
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
    prices[(cid, g)] = price(base, m["target"], m["stock"])
    print(f"  {cities[cid]['ko']:7} {goods[g]['ko']:6} 가격 {prices[(cid, g)]:6.1f} (기준가의 {prices[(cid, g)] / base:.2f}배)")

# 3) 교역로 순위
routes = {}
for a, b, d in data["routes_game_days"]:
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
p0 = price(goods["grain"]["base"], m["target"], m["stock"])
for q in (20, 50, 200):
    p1 = price(goods["grain"]["base"], m["target"], m["stock"] - q)
    print(f"  코른펠트 곡물 {q}개 구매 -> +{(p1 / p0 - 1) * 100:.0f}%")

# 5) 식료품 손해 방지 규칙
print("\n[5] 식료품 손해 방지 규칙 점검 (산 마을이 아닌 곳에 팔 때 손해가 나면 안 된다)")
food = [g for g, i in goods.items() if i.get("class") in data.get("food_rule", {}).get("classes", [])]
ok = True
for g in food:
    for a in cities:
        if g not in cities[a]["prod"]:
            continue
        buy = prices[(a, g)]
        m = market[(a, g)]
        buy_worst = price(goods[g]["base"], m["target"], m["stock"] * 0.5)  # 생산지 재고가 절반으로 줄었을 때 매입가
        for b in cities:
            if b == a or (b, g) not in prices:
                continue
            sell = prices[(b, g)]
            floor_sell = goods[g]["base"] * LO  # 소비지에 물량이 넘칠 때 공식상 최저가
            eq = "OK" if sell >= buy else "손해"
            worst = "OK" if floor_sell >= buy_worst else "손해 가능"
            if worst != "OK" or eq != "OK":
                ok = False
            print(f"  {goods[g]['ko']} {cities[a]['ko']}->{cities[b]['ko']}: 평상시 {buy:.1f}->{sell:.1f} {eq} | 최악 {buy_worst:.1f}->{floor_sell:.1f} {worst}")
print("  결과:", "규칙 충족" if ok else "가격 공식만으로는 규칙이 깨질 수 있음 -> 별도 장치 필요 (ECONOMY.md 3.2의 A 또는 B)")
