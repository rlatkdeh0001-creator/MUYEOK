"""축척 실험 결과 검산. Python 3 표준 라이브러리만 사용한다."""
import json
import math
import sys
from pathlib import Path


def check(path, scaled=False):
    assert Path(path).is_file(), f"Missing measured output: {path}"
    data = json.loads(Path(path).read_text(encoding="utf-8-sig"))
    assert data["kmPerDay"] == 25
    focus = data["focus"]
    assert focus["path"] == ["tiel", "kornfeld", "tamast"]
    assert focus["km"] == (750 if scaled else 200)
    assert focus["days"] == focus["measuredDays"] == focus["km"] / 25
    assert len(data["roads"]) == 20
    assert all(r["days"] == r["km"] / 25 for r in data["roads"])
    assert focus["shelfLoss"]["fish"]["expired"] == scaled
    rows = data["auto"]
    days = (90,) if data["smoke"] else (360, 720)
    cases = [("calm", 2529), ("events", 2529), ("events", 7), ("events", 99)]
    patterns = {"K-T-S", "K-T", "K-S", "T-S", "T-E", "E-T-K", "T-Ta"}
    expected = {(r, m, s, seed, d) for r in patterns for m in ("auto", "profit")
                for s, seed in cases for d in days}
    expected.update((r["from"] + ">" + r["to"], "auto", "events", 2529, d)
                    for r in data["roads"] for d in days)
    if data["smoke"]:
        expected = {("K-T-S", "auto", "events", 2529, 90)}
    keys = {(r["route"], r["mode"], r["scenario"], r["seed"], r["horizon"]) for r in rows}
    assert keys == expected and len(keys) == len(rows), (expected - keys, keys - expected)
    for r in rows:
        d = r["days"]
        if r["bankrupt"]:
            assert r["negativeDays"] == 360 and 360 <= d <= r["horizon"]
        else:
            assert d == r["horizon"]
        if not scaled and r["horizon"] == 720 and ">" in r["route"]:
            frozen = {"eisenburg>lamarche": 596, "lamarche>montroche": 458,
                      "eisenburg>montroche": 613, "lamarche>beaumarche": 486}
            assert d == frozen.get(r["route"], 720)
            assert r["bankrupt"] == (r["route"] in frozen)
        if data["smoke"] and not scaled:  # W1 recheck/suite.log, 90d measurement
            assert round(r["cash"], 2) == 27471.77 and r["cargo"] == 69 and r["laps"] == 6
            assert round(r["routeFulfillment"], 8) == 0.69631755
        assert math.isclose(r["cashPerDay"], (r["cash"] - 10000) / d, abs_tol=1e-10)
        assert r["foodDue"] == 37 * d // 30
        assert r["foodEaten"] == r["fromCargo"] + r["forcedGrain"] + r["innMeals"]
        assert r["foodDue"] == r["foodEaten"] + r["hungerDebt"]
        assert 0 <= r["hungryDays"] <= min(d, r["missedUnits"])
        assert 0 <= r["hungryElapsedDays"] <= d
        assert r["expiredUnits"] >= r["expiredHeld"] >= 0
        assert r["expiredUnits"] == sum(a["expired"] for a in r["actualShelfLoss"].values())
        assert r["encounters"] == r["won"] + r["lost"] + r["fled"] + r["potion"]
        assert r["scenario"] != "calm" or r["encounters"] == r["avoided"] == 0
        assert len(r["legs"]) == len(r["stops"])
        assert r["laps"] == r["legs"][-1]["trips"]
        assert math.isclose(sum(a["elapsedDays"] for a in r["legs"]) + r["openLegDays"], d, abs_tol=1e-8)
        assert math.isclose(r["meanLapDays"] * r["laps"] + r["openLapDays"], d, abs_tol=1e-8)
        check_cities(data, r)
    if not data["smoke"]:
        rv = data["rivals"]
        levels = {"easy", "normal", "hard", "master"}
        assert len(rv) == 16
        for scenario in ("test20", "live"):
            for d in days:
                sub = [x for x in rv if x["days"] == d and x["scenario"] == scenario]
                assert {x["level"] for x in sub} == levels
                for x in sub:
                    assert x["seed"] == 2026 and x["startCash"] == 500
                    assert x["rank"] == 1 + sum(y["worth"] > x["worth"] for y in sub)
                    assert abs(x["bookError"]) < 0.01
                    check_cities(data, x)
                    if scenario == "test20":
                        assert all(c["growth"] == 0 for c in x["cities"].values())
                        if not scaled and d == 720:  # W1 suite.log, test 20 exact displayed worth
                            assert round(x["worth"]) == {"easy": 1049155, "normal": 1379292,
                                                       "hard": 1414139, "master": 1417575}[x["level"]]
    return data


def check_cities(data, r):
    cities = r["cities"]
    assert len(cities) == len(data["cityNames"]) == 12
    assert set(cities) == set(data["cityNames"])
    for c in cities.values():
        assert c["population"] == c["startPopulation"] + c["growth"]
        assert 0 <= c["fulfillment"] <= 1 and 0 <= c["fulfillmentNow"] <= 1


def comparison(before, after):
    """Match by logical keys, never file order. The input JSON retains all runs and all cities."""
    assert before["smoke"] == after["smoke"] and before["cityNames"] == after["cityNames"]
    assert before["audit"] == after["audit"]
    names = before["cityNames"]
    old, new = (x["focus"] for x in (before, after))
    lines = ["## 경제 계측 — 전 → 후", ""]
    add = lines.append
    if before.get("diagnostic") or after.get("diagnostic"):
        add("**인메모리 거리 진단 전용. 실제 1·2단계 비교가 아님.**")
    add(f"티엘 → 코른펠트 → 타마스트: {old['km']} → {new['km']} km, "
        f"25 km/일 실주행 {old['measuredDays']} → {new['measuredDays']}일, "
        f"기본 일행 식량 {old['foodUsed']} → {new['foodUsed']}개. "
        "일 시작에 새것을 실었다고 가정한 유통기한 소진율이며 가격 할인율이 아니다.")
    add("")
    add("|품목|기한(일)|기준 운송 시 소진율|도착 시 만료(전 → 후)|")
    add("|---|---:|---:|---|")
    for good, v in old["shelfLoss"].items():
        w = new["shelfLoss"][good]
        assert v["shelfDays"] == w["shelfDays"]
        states = ["만료" if t["expired"] else "유효" for t in (v, w)]
        add(f"|{good}|{v['shelfDays']}|{v['fraction']:.1%} → {w['fraction']:.1%}|{' → '.join(states)}|")
    add("")
    add("|직결 도로|km|기본 편도 일수|")
    add("|---|---:|---:|")
    roads = {(r["from"], r["to"]): r for r in after["roads"]}
    assert len(roads) == len({(r["from"], r["to"]) for r in before["roads"]}) == 20
    for a in before["roads"]:
        start, end = a["from"], a["to"]
        b = roads[start, end]
        assert b["km"] == (15 * a["km"] + 2) // 4, (start, end, a["km"], b["km"])
        add(f"|{names[start]}–{names[end]}|{a['km']} → {b['km']}|{a['days']:.2f} → {b['days']:.2f}|")
    if before["smoke"]:
        return "\n".join(lines)

    def keyed(rows, fields):
        return {tuple(r[f] for f in fields.split()): r for r in rows}

    auto, scaled = [keyed(x["auto"], "route mode scenario seed horizon") for x in (before, after)]
    assert auto.keys() == scaled.keys()
    for key, a in auto.items():
        assert a["stops"] == scaled[key]["stops"]
    add("")
    add("### 자동 노선 · 사건과 조우 켬, 시드 2529, 라이벌 없음")
    add("")
    add("K 코른펠트, T 티엘, S 잘츠브뤼크, E 아이젠부르크, Ta 타마스트. 마지막 정차지에서 출발지로 돌아오면 1회. "
        "일수는 완주 평균, 나머지는 시작부터 누적. 식량은 짐에서 소비한 양과 강제 구매·여관식을 합산했다. "
        "굶은 날은 지급하지 못한 식량이 생긴 날짜 수다. 신선도는 실제 적재품의 잔여 기한 감소량(개·일)과 만료 개수다. "
        "일당은 미완주와 미판매 재고가 반영된 현금 증감 ÷ 실제 일수이며 재고를 현금화하지 않았다.")
    add("")
    add("|기간|노선|완주 횟수|완주 일수|식량|굶은 날|기한 감소|만료|조우|자동 일당|수익 우선 일당|")
    add("|---:|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|")
    for d in (360, 720):
        for route in ("K-T-S", "K-T", "K-S", "T-S", "T-E", "E-T-K", "T-Ta"):
            def pair(k, fmt="", mode="auto"):
                vals = [m[route, mode, "events", 2529, d][k] for m in (auto, scaled)]
                return " → ".join(format(v, fmt) if v is not None else "—" for v in vals)
            cells = [str(d), route, pair("laps"), pair("meanLapDays", ".2f"), pair("foodEaten"), pair("hungryDays"),
                     pair("lostUnitDays"), pair("expiredUnits"), pair("encounters"), pair("cashPerDay", ".2f"),
                     pair("cashPerDay", ".2f", "profit")]
            add("|" + "|".join(cells) + "|")
    add("")
    for label, data in (("전", before), ("후", after)):
        frozen = [f"{a['route'].replace('>', '→')}({a['mode']}, {a['scenario']}, {a['seed']}, {a['days']}일)"
                  for a in data["auto"] if a["bankrupt"] and a["horizon"] == 720]
        add(f"- {label} · 720일 관찰 중 파산으로 멈춘 노선: " + (", ".join(frozen) or "없음"))
    rv, srv = [keyed(x["rivals"], "scenario level days") for x in (before, after)]
    assert rv.keys() == srv.keys()
    levels = dict(easy="쉬움", normal="보통", hard="어려움", master="최고")
    add("")
    add("### 라이벌 · 시드 2026, 난이도별 독립 월드")
    add("")
    add("20번 조건은 시세 잡음·나라 사건·도시 성장을 끄고, 기본 조건은 켠다. 두 조건 모두 마물 조우는 켠다. "
        "자산은 코어 Worth, 순위는 반올림 전 자산의 내림차순이다. 이 표는 원 시험의 합격 판정이 아니다.")
    add("")
    add("|조건|기간|난이도|자산|순위|")
    add("|---|---:|---|---:|---:|")
    for tag, title in (("test20", "20번"), ("live", "기본")):
        for d in (360, 720):
            for level, ko in levels.items():
                a, b = rv[tag, level, d], srv[tag, level, d]
                add(f"|{title}|{d}|{ko}|{a['worth']:,.0f} → {b['worth']:,.0f}|{a['rank']} → {b['rank']}|")
    add("")
    add("### 도시 · 기본 조건, 보통 라이벌, 유저 대기, 시드 2026")
    add("")
    add("도시 충족률은 코어 Fulfillment, 인구 증감은 시작부터 누적. 다른 난이도와 모든 유저 노선의 도시별 수치는 JSON에 포함한다.")
    add("")
    add("|기간|도시|충족률|기말 인구|인구 증감|")
    add("|---:|---|---:|---:|---:|")
    for d in (360, 720):
        for city, name in names.items():
            a, b = [m["live", "normal", d]["cities"][city] for m in (rv, srv)]
            add(f"|{d}|{name}|{a['fulfillment']:.4%} → {b['fulfillment']:.4%}|"
                f"{a['population']:,} → {b['population']:,}|{a['growth']:+,} → {b['growth']:+,}|")
    return "\n".join(lines) + "\n"


if __name__ == "__main__":
    if not __debug__:
        raise SystemExit("Do not disable assertions")
    if len(sys.argv) not in (2, 3, 4):
        raise SystemExit("python verify.py BEFORE.json [AFTER.json [new-table.md]]")
    before = check(sys.argv[1])
    if len(sys.argv) >= 3:
        after = check(sys.argv[2], True)
        markdown = comparison(before, after)
        if len(sys.argv) == 4:
            with open(sys.argv[3], "x", encoding="utf-8", newline="\n") as out:
                out.write(markdown)
    print(f"PASS: {len(before['roads'])} roads, focus, {len(before['auto'])} auto snapshots, "
          f"{len(before['rivals'])} rival snapshots per input; inputs={1 if len(sys.argv) == 2 else 2}.")