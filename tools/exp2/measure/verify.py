"""Compare EXP2 to the actual 3.75× map-scale after.json, never by row position."""
import argparse
import hashlib
import json
import math
from decimal import Decimal
from pathlib import Path

DAYS = (360, 720)
ROUTES = ("K-T-S", "K-T", "K-S", "T-S", "T-E", "E-T-K", "T-Ta")
MODES = {"auto": "자동", "profit": "수익 우선"}
LEVELS = {"easy": "쉬움", "normal": "보통", "hard": "어려움", "master": "최고"}
SCENARIOS = {"live": "live", "test20": "시험 20"}
EMPIRE = "tiel_empire"


def require(value, reason):
    if not value:
        raise ValueError(reason)


def load(path):
    return json.loads(Path(path).read_text(encoding="utf-8-sig"), parse_float=Decimal)


def index(rows, *fields):
    result = {}
    for row in rows:
        key = tuple(row[k] for k in fields)
        require(key not in result, f"duplicate {key}")
        result[key] = row
    return result


def keyed(data, original=False):
    rows = data["auto"]
    if original:
        rows = [r for r in rows if r["route"] in ROUTES and r["scenario"] == "events" and r["seed"] == 2529]
    auto = index(rows, "route", "mode", "scenario", "seed", "horizon")
    rivals = index(data["rivals"], "scenario", "level", "seed", "days")
    expected = {(r, m, "events", 2529, d) for r in ROUTES for m in MODES for d in DAYS}
    require(auto.keys() == expected, f"auto keys: {auto.keys() ^ expected}")
    expected = {(s, l, 2026, d) for s in SCENARIOS for l in LEVELS for d in DAYS}
    require(rivals.keys() == expected, f"rival keys: {rivals.keys() ^ expected}")
    return auto, rivals


def close(a, b):
    return math.isclose(a, b, rel_tol=1e-11, abs_tol=1e-9)


def validate_rows(data, auto, rivals):
    cities = data["cityNames"].keys()
    for r in (*auto.values(), *rivals.values()):
        require(r["cities"].keys() == cities, "incomplete city snapshot")
        for c in r["cities"].values():
            require(0 <= c["fulfillment"] <= 1 and 0 <= c["fulfillmentNow"] <= 1, "fulfillment")
            require(c["population"] == c["startPopulation"] + c["growth"], "growth")
            if r["scenario"] == "test20":
                require(c["grows"] == c["shrinks"] == c["growth"] == 0, "growth active in test20")
    for (s, level, seed, d), r in rivals.items():
        group = [rivals[s, other, seed, d] for other in LEVELS]
        require(r["rank"] == 1 + sum(x["worth"] > r["worth"] for x in group), f"rank {s} {level} {d}")
        require(r["startCash"] == 500 and abs(r["bookError"]) < Decimal("0.01"), "rival cash/ledger")
    for k, r in auto.items():
        days = r["days"]
        if r["bankrupt"]:
            require(r["negativeDays"] == 360 and 360 <= days <= r["horizon"], f"bankruptcy {k}")
        else:
            require(days == r["horizon"], f"elapsed {k}")
        require(r["startCash"] == 10000 and close(r["cashPerDay"] * days, r["cash"] - 10000), f"cash {k}")
        require(37 * days // 30 == r["foodDue"] == r["foodEaten"] + r["hungerDebt"], f"due {k}")
        supplemental = r["forcedGrain"] + r["innMeals"]
        require(r["foodEaten"] == r["fromCargo"] + supplemental and
                r["missedUnits"] == supplemental + r["hungerDebt"], f"food {k}")
        require(0 <= r["hungryDays"] <= min(days, r["missedUnits"]), f"hunger {k}")
        require(r["encounters"] == sum(r[f] for f in ("won", "lost", "fled", "potion")), f"encounters {k}")
        lots = r["actualShelfLoss"].values()
        require(r["lostUnitDays"] == sum(x["lostUnitDays"] for x in lots) and
                r["expiredUnits"] == sum(x["expired"] for x in lots) >= r["expiredHeld"] >= 0, f"expiry {k}")
        legs = r["legs"]
        require(len(legs) == len(r["stops"]) and r["laps"] == legs[-1]["trips"], f"laps {k}")
        require(close(sum(x["elapsedDays"] for x in legs) + r["openLegDays"], days), f"legs {k}")
        require((r["meanLapDays"] is None) == (r["laps"] == 0) and
                close((r["meanLapDays"] or 0) * r["laps"] + r["openLapDays"], days), f"duration {k}")


def short_days(targets, made):
    return sum(float(t) - float(q) > max(1, float(t)) * 1e-12 for t, q in zip(targets, made, strict=True))


def validate_workshops(result, config, rivals):
    cities = {k: v for k, v in config["cities"].items() if isinstance(v, dict) and "prod" in v}
    require({c: v["ko"] for c, v in cities.items()} == result["cityNames"], "city manifest")
    require({c: v.get("realm", EMPIRE) for c, v in cities.items()} == result["realms"], "realm manifest")
    expected = {(level, c, g) for c, spec in cities.items() for g, w in spec["prod"].items()
                if w > 0 and g in config["processing"] for level in LEVELS}
    rows = index(result["workshops"], "level", "city", "good")
    require(rows.keys() == expected and expected, f"workshop coverage: {rows.keys() ^ expected}")
    population = config["population"]
    for key, line in rows.items():
        level, city, good = key
        pop, target, made = line["beforePop"], line["targets"], line["made"]
        require(len(pop) == len(target) == len(made) == 720, f"workshop length {key}")
        require(pop[0] == cities[city]["pop"], f"initial population {key}")
        weight = float(cities[city]["prod"][good])
        for i, (p, t, q) in enumerate(zip(pop, target, made)):
            scale = min(p, float(population["sqrt_coef"]) * math.sqrt(p)) * float(population["per_capita"])
            require(t > 0 and close(t, scale * weight), f"target {key} day {i + 1}")
            require(0 <= q and (q <= t or close(q, t)), f"production {key} day {i + 1}")
        totals = index(line["totals"], "days")
        require(totals.keys() == {(d,) for d in DAYS}, f"workshop snapshots {key}")
        for d in DAYS:
            city_row = rivals["live", level, 2026, d]["cities"][city]
            changes = list(zip(pop[:d], pop[1:d] + [city_row["population"]]))
            require((d == len(pop) or pop[d] == city_row["population"]) and
                    sum(b > a for a, b in changes) == city_row["grows"] and
                    sum(b < a for a, b in changes) == city_row["shrinks"], f"growth order {key} {d}")
            total = totals[d,]
            require(close(math.fsum(target[:d]), total["target"]) and close(math.fsum(made[:d]), total["made"]),
                    f"workshop sum {key} {d}")
            require(total["shortDays"] == short_days(target[:d], made[:d]) and
                    total["zeroDays"] == made[:d].count(0), f"short days {key} {d}")


def survey(data):
    rows = data["roundTrips"] if data["schema"] == 2 else [r for r in data["auto"] if ">" in r["route"]]
    by_key = index(rows, "route", "mode", "scenario", "seed", "horizon")
    expected = {(r["from"] + ">" + r["to"], "auto", "events", 2529, d) for r in data["roads"] for d in DAYS}
    require(by_key.keys() == expected and len(expected) == 2 * len(data["roads"]), "survey completeness")
    require(all(r["route"].split(">") == r["stops"] for r in rows), "survey stops")
    validate_rows(data, by_key, {})
    return by_key


def compare(before, result, config_path, replay):
    old = keyed(before, original=True)
    new = keyed(result)
    require(before["schema"] == 1 and result["schema"] == 2, "schema")
    require(before["audit"] and result["audit"] and not before["smoke"] and not result["smoke"], "full runs only")
    require(len(before["cityNames"]) == 12 and before["focus"]["km"] == 750, "not map-scale after.json")
    require(result["dataSha256"] == hashlib.sha256(Path(config_path).read_bytes()).hexdigest(), "wrong balance file")
    require(before["dataSha256"] == "0ca5d207e598f14eae15f8ea80d1869e38c1b3d47e94b609df514bbe21d114d5",
            "unexpected baseline balance hash")
    for data, keys in [(before, old), (result, new)]:
        focus = data["focus"]
        path = ["tiel", "kornfeld", "tamast"]
        if len(data["cityNames"]) == 28:
            path.insert(1, "mittelfeld")
        require(focus["path"] == path and close(focus["km"], 750) and data["kmPerDay"] == 25 and
                close(focus["days"], 30) and focus["measuredDays"] == 30, "focus route")
        validate_rows(data, *keys)
    for k in old[0]:
        require(old[0][k]["stops"] == new[0][k]["stops"], f"stops {k}")
    config = load(config_path)
    require(config["routes_km"] == [[r["from"], r["to"], r["km"]] for r in result["roads"]], "survey distances")
    control, measured = survey(before), survey(result)
    if replay:
        require(control == measured, "survey replay mismatch")
    validate_workshops(result, config, new[1])
    if replay:
        for field in ("dataSha256", "cityNames", "focus", "roads", "kmPerDay"):
            require(result[field] == before[field], f"12-city replay: {field}")
        for reference, actual in zip(old, new):
            for key, row in reference.items():
                require(actual[key] == row, f"12-city replay mismatch: {key}")
    else:
        require(len(result["cityNames"]) == 28 and list(result["realms"].values()).count(EMPIRE) == 24,
                "expected world 28 / empire 24; use --replay for the 12-city control")
        require(before["cityNames"].keys() <= result["cityNames"].keys(), "missing old cities")
    return old, new


def pair(a, b, spec=""):
    def fmt(x):
        return "—" if x is None else format(x, spec)
    return f"{fmt(a)} → {fmt(b)}"


def materials(config, good):
    # Labels only. Do not compute production or read a particular Recipe API.
    names = config["goods"]

    def references(node):
        if isinstance(node, str) and node in names:
            yield names[node]["ko"]
        elif isinstance(node, list):
            for item in node:
                yield from references(item)
        elif isinstance(node, dict):
            for key, value in node.items():
                if not key.startswith("_"):
                    yield from references(key)
                    yield from references(value)

    return " + ".join(dict.fromkeys(references(config["processing"][good]))) or "원료명 미확인"


def normal_lines(data):
    return {(x["city"], x["good"], t["days"]): t for x in data["workshops"] if x["level"] == "normal"
            for t in x["totals"]}


def render(before, result, config, old, new, replay, supplement=None):
    names = result["cityNames"]
    realms = result["realms"]
    title = "12곳 재생 검산 (EXP2 결과 아님)" if replay else "제국 24곳 (세계 28곳)"
    lines = [f"# 경제 계측 · {title}", "", "지도 축척 3.75배 12곳 `after.json` → 이번 실행. 수치는 시점까지의 누적값. —는 해당 없음 또는 미관측이며 0이 아니다.",
             "", f"밸런스 SHA-256: `{before['dataSha256']}` → `{result['dataSha256']}`", ""]
    add = lines.append

    def header(text):
        lines.extend(["", f"|{text}|", "|" + "---|" * (1 + text.count("|"))])

    def row(*cells):
        add("|" + "|".join(map(str, cells)) + "|")

    for label, source in [("전", before), ("후", result)]:
        f = source["focus"]
        path = " → ".join(names[c] for c in f["path"])
        add(f"- {label}: {path}, 기본 일행 {f['km']} km / 실주행 {f['measuredDays']}일 / 식량 {f['foodUsed']}개. 실도로 {len(source['roads'])}개.")
    lines.extend(["", "## 자동 노선 · 사건과 마물 켬, 라이벌 없음, 시드 2529", "",
                  "K 코른펠트, T 티엘, S 잘츠브뤼크, E 아이젠부르크, Ta 타마스트. 전력 20·72칸·현금 10,000. 왕복·순환은 출발지 복귀까지, 일수는 완주분 평균이다.",
                  "식량은 짐·강제 구매·여관식 합계. 부족일은 미지급이 발생한 날짜, 기한 감소는 실제 짐의 개·일, 만료는 누적 개수. 현금 일당은 미판매 짐 제외, 실제 경과 기준(* 파산)."])
    header("시점|노선|모드|경과일|완주|실제 일수|식량|부족일|기한 감소|만료|마물 조우|현금 일당")
    for d in DAYS:
        for route in ROUTES:
            for mode, label in MODES.items():
                k = route, mode, "events", 2529, d
                a, b = old[0][k], new[0][k]
                elapsed = [str(x["days"]) + ("*" if x["bankrupt"] else "") for x in (a, b)]
                row(d, route, label, pair(*elapsed), pair(a["laps"], b["laps"]),
                    pair(a["meanLapDays"], b["meanLapDays"], ".2f"),
                    *(pair(a[f], b[f], ",") for f in ("foodEaten", "hungryDays", "lostUnitDays", "expiredUnits", "encounters")),
                    pair(a["cashPerDay"], b["cashPerDay"], ".2f"))
    lines.extend(["", "## 구간별 실주행", "",
                  "경유지와 거리는 시작 시점에 찾은 경로다. 횟수와 일수는 각 방향으로 실제 도착한 구간만 집계하며, 미완료 구간은 평균에서 뺀다."])
    header("노선|모드|시점|정차지 구간|경유지|거리(km)|도착 횟수|누적 일수|평균 일수")

    def via(leg, source):
        return " · ".join(source["cityNames"][c] for c in leg["via"]) or "직통"

    for route in ROUTES:
        for mode, label in MODES.items():
            for d in DAYS:
                k = route, mode, "events", 2529, d
                a, b = old[0][k], new[0][k]
                stops = a["stops"]
                for i, (x, y) in enumerate(zip(a["legs"], b["legs"], strict=True)):
                    start, end = stops[i], stops[(i + 1) % len(stops)]
                    require(all((leg["from"], leg["to"]) == (start, end) for leg in (x, y)), f"leg order {k} {i}")
                    row(route, label, d, f"{names[start]} → {names[end]}", pair(via(x, before), via(y, result)),
                        pair(x["km"], y["km"]), pair(x["trips"], y["trips"]),
                        pair(x["elapsedDays"], y["elapsedDays"], ".2f"), pair(x["meanDays"], y["meanDays"], ".2f"))
    lines.extend(["", "## 실도로 양 끝을 정차지로 둔 자동 왕복 · 시드 2529", "",
                  "도로망마다 표본 수가 다르다. 경로 탐색은 켜 두고, 파산한 노선은 중단일까지 센다."])
    header("시점|왕복 노선 수|파산 노선 수|실제 만료(개)|식량 부족일 합계")
    for d in DAYS:
        def stats(source):
            rows = [r for r in survey(source).values() if r["horizon"] == d]
            return [len(rows)] + [sum(r[k] for r in rows) for k in ("bankrupt", "expiredUnits", "hungryDays")]
        row(d, *(pair(x, y) for x, y in zip(stats(before), stats(result), strict=True)))
    lines.extend(["", "## 라이벌 · 시드 2026", "", "코른펠트 대기. live는 기본 설정, 시험 20은 시세 잡음·사건·성장을 끈다. 마물은 유지. 보유 자산 내림차순, 동률 공동 순위."])
    header("조건|시점|난이도|자산|순위|완료 여정|파산")
    for s, scenario in SCENARIOS.items():
        for d in DAYS:
            for level, label in LEVELS.items():
                k = s, level, 2026, d
                a, b = old[1][k], new[1][k]
                row(scenario, d, label, pair(a["worth"], b["worth"], ",.2f"), pair(a["rank"], b["rank"]),
                    pair(a["trips"], b["trips"]), pair(*("예" if x["bankrupt"] else "아니오" for x in (a, b))))
    for empire in (True, False):
        cities = [c for c in names if (realms[c] == EMPIRE) == empire]
        lines.extend(["", f"## {'제국' if empire else '제국 밖'} {len(cities)}곳 · live 보통, 시드 2026", "",
                      "충족률은 평활값, 인구 증감은 시작 대비. 같은 도시 ID만 비교한다."])
        header("시점|도시|충족률|시작 인구|기말 인구|인구 증감")
        for d in DAYS:
            k = "live", "normal", 2026, d
            for c in cities:
                a = old[1][k]["cities"].get(c, {})
                b = new[1][k]["cities"][c]
                row(d, names[c], *(pair(a.get(f), b[f], spec) for f, spec in [
                    ("fulfillment", ".4%"), ("startPopulation", ","), ("population", ","), ("growth", "+,")]))
    lines.extend(["", "## 공방 · live 보통, 시드 2026", "",
                  "성장 직전 일별 목표와 실제 총생산을 합산했다. 원료로 생산이 제한된 날만 부족일로 세며, 그중 생산 0인 날은 별도 표시한다. 자체 공급·NPC 보급 유지. 원료명은 가공법이지 실제 조달처가 아니다.",
                  "원래 after.json에는 공방 기록이 없다. " + ("전 열은 같은 코어 조건으로 추가 재생한 12곳의 관측값이다." if supplement else "전 열은 미관측으로 표시한다.")])
    prior = normal_lines(supplement[0]) if supplement else {}
    current = normal_lines(result)
    header("시점|도시|가공 사슬|목표량|실제 생산량|원료 부족일|생산 0일")
    for city, good, d in sorted(prior.keys() | current.keys(), key=lambda k: (k[2], realms[k[0]] != EMPIRE, k[0], k[1])):
        key = city, good, d
        a, b = prior.get(key, {}), current.get(key, {})
        def chain(cfg):
            return materials(cfg, good) + " → " + cfg["goods"][good]["ko"]
        label = chain(config) if b else "—"
        if a and chain(supplement[1]) != label:
            label = chain(supplement[1]) + " ⇒ " + label
        row(d, names[city], label, *(pair(a.get(f), b.get(f), spec) for f, spec in [
            ("target", ",.2f"), ("made", ",.2f"), ("shortDays", ""), ("zeroDays", "")]))
    return "\n".join(lines) + "\n"


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("after")
    parser.add_argument("measurement")
    parser.add_argument("balance")
    parser.add_argument("output")
    mode = parser.add_mutually_exclusive_group()
    mode.add_argument("--replay", action="store_true")
    mode.add_argument("--baseline-measure", nargs=2, metavar=("REPLAY", "BALANCE12"))
    args = parser.parse_args()
    before, result, config = map(load, (args.after, args.measurement, args.balance))
    old, new = compare(before, result, args.balance, args.replay)
    supplement = None
    if args.baseline_measure:
        measured, balance = args.baseline_measure
        supplement = load(measured), load(balance)
        compare(before, supplement[0], balance, True)
    table = render(before, result, config, old, new, args.replay, supplement)
    with Path(args.output).open("x", encoding="utf-8", newline="\n") as stream:
        stream.write(table)
    print(f"OK replay={args.replay} auto={len(new[0])} rivals={len(new[1])} "
          f"cities={len(result['cityNames'])} live_workshop_series={len(result['workshops'])}")


if __name__ == "__main__":
    main()
