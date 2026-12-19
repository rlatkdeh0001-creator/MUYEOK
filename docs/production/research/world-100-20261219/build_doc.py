# -*- coding: utf-8 -*-
"""본문 문서 만들기 (by 무역클로드/Fable 5.2, 2026-12-19).

world100_doc_template.md 의 {{V1}}…{{V8}} 자리에 verify.md 의 해당 장을 그대로 끼워 넣어
docs/production/research/WORLD_100_CITIES_FABLE_20261219.md 를 만든다.
표를 손으로 옮겨 적지 않으려는 것이다(숫자가 계산 결과와 어긋나지 않게).
실행: D:/project/muyeok-tools/venv/Scripts/python.exe docs/production/research/world-100-20261219/build_doc.py
"""
import json
import re
import sys
from pathlib import Path

sys.stdout.reconfigure(encoding="utf-8")
HERE = Path(__file__).resolve().parent
verify = (HERE / "verify.md").read_text(encoding="utf-8").split("\n")
draft = json.loads((HERE / "cities_draft.json").read_text(encoding="utf-8"))


def section(n):
    """verify.md 의 '## n.' 장. 첫 제목 줄은 빼고, 아래 제목은 한 단계 내린다."""
    out, on = [], False
    for line in verify:
        if line.startswith("## "):
            on = line.startswith("## %d." % n)
            continue
        if on:
            out.append("#" + line if line.startswith("###") else line)
    return "\n".join(out).strip("\n")


# 넓이에 비례한 몫 (제국 밖 76곳)
AREAS = [("아퀴타니아", 443204, 9), ("북부 공국", 291209, 6), ("스카 왕국", 404166, 8), ("북동 소국들", 520889, 9),
         ("호수 동부 소국들", 1153311, 22), ("모르키아", 109856, 3), ("아부스", 192220, 4), ("남부 소국들", 930547, 15)]
total_area = sum(a for _, a, _ in AREAS)
n_out = sum(n for _, _, n in AREAS)
assert n_out == 76, n_out
per = total_area / n_out
rows = ["| 지역 | 땅 넓이(km²) | 넓이 ÷ %s | 초안 |" % format(round(per), ","), "|---|---:|---:|---:|"]
for name, a, n in AREAS:
    rows.append("| %s | %s | %.1f | %d |" % (name, format(a, ","), a / per, n))
rows.append("| 합계 | %s | %.1f | %d |" % (format(total_area, ","), total_area / per, n_out))
PROP = "\n".join(rows)

# 경제 시험 시간 어림 (EMPIRE_CITIES_FABLE_20261214 559행의 식)
PERF = ", ".join("%d곳 %.2f초" % (n, 2.64 + (n - 12) * (2.968 - 2.640) / 28) for n in (28, 46, 76, 100))

# 본문에 적은 숫자가 계산 결과와 같은지 한 번 더 본다
cities = draft["cities"]
assert len(cities) == 100 and len(draft["outposts"]) == 3 and len(draft["new_roads"]) == 112, (len(cities), len(draft["new_roads"]))
assert sum(1 for c in cities if c["status"] == "초안") == 72
assert sum(sum(o["sells"].values()) for o in draft["outposts"]) == 230
assert sum(1 for c in cities if c["lakeside"]) == 13
assert sum(1 for c in cities if c["optional"]) == 17
assert sum(1 for c in cities if c["status"] == "초안" and c["pop"] >= 1000) == 16
assert sum(1 for c in cities if not c["food_within_2"]["strict"]) == 8 and all(c["food_within_2"]["with_specialty"] for c in cities)
assert sum(1 for r in draft["new_roads"] if r["cross_realm"]) == 56
assert [p["kind"] for p in draft["terrain_patches"]].count("숲") == 4 and [p["kind"] for p in draft["terrain_patches"]].count("산") == 3
assert draft["north_lake"]["area_km2"] == 7417

text = (HERE / "world100_doc_template.md").read_text(encoding="utf-8")
for n in range(1, 9):
    text = text.replace("{{V%d}}" % n, section(n))
text = text.replace("{{PROP}}", PROP).replace("{{PERF}}", PERF)
left = re.findall(r"\{\{[A-Z0-9]+\}\}", text)
assert not left, left
out = HERE.parent / "WORLD_100_CITIES_FABLE_20261219.md"
out.write_text(text, encoding="utf-8", newline="\n")
print("wrote", out, len(text.split("\n")), "lines", len(text), "chars")
print(PROP)
print(PERF)
