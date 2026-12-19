# -*- coding: utf-8 -*-
"""도시 100개 세계 초안 (by 무역클로드/Fable 5.2, 2026-12-19). 게임 코드가 아니라 기획 초안 계산이다.

이 파일의 새 도시 72곳·거점 3곳의 자리, 이름, 나라 묶음, 교역품, 인구는 모두 초안이다.
지금 28곳은 balance-data/p0_economy.json 에서 그대로 읽는다(데이터 파일은 고치지 않는다).
다만 2026-12-19 확정 '도시마다 1차 자원 최소 2개'에 맞추려고 TERRAIN_TILES 5차의 가안 표(GAAN)를 계산 안에서만 덧씌운다.
같은 날 정해진 것도 넣었다: 목재·석회는 가공품, 2칸 안 식량, 호밀·순록, 북부 호수와 건어물, 사탕수수-설탕-럼주, 대추야자·수박, 오아시스.
실행: D:/project/muyeok-tools/venv/Scripts/python.exe docs/production/research/world-100-20261219/world100_draft.py
만드는 것(같은 폴더): cities_draft.json, verify.md, map_draft.png
"""
import json
import math
import sys
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFont
from scipy import ndimage as ndi

sys.dont_write_bytecode = True
HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
import w100lib as wl  # noqa: E402

sys.stdout.reconfigure(encoding="utf-8")
DATA = wl.DATA
GOODS = dict(DATA["goods"])
PROC = {k: v for k, v in DATA["processing"].items() if not k.startswith("_")}
# 2026-12-19 사용자가 정한 지역 특산 품목(GOODS.md 2.3). 아직 balance-data 에 없어서 이 계산 안에서만 더한다. 분류·값은 초안/미정.
NEW_GOODS = {
    "rye": dict(ko="호밀", **{"class": "식료품"}, src="확정 2026-12-19 (북부 1차 자원)"),
    "reindeer": dict(ko="순록", **{"class": "가축"}, src="확정 2026-12-19 (북부 1차 자원)"),
    "dried_fish": dict(ko="건어물", **{"class": "식료품"}, src="확정 2026-12-19 (북부 호수 둘레, 생선 → 건어물)"),
    "sugarcane": dict(ko="사탕수수", **{"class": "식료품"}, src="확정 2026-12-19 (남부 전용, 사막 안 호숫가·오아시스 둘레). 분류는 초안"),
    "sugar": dict(ko="설탕", **{"class": "조미료"}, src="확정 2026-12-19 (사탕수수 → 설탕). 분류는 초안"),
    "rum": dict(ko="럼주", **{"class": "주류"}, src="확정 2026-12-19 (설탕 → 럼주)"),
    "date": dict(ko="대추야자", **{"class": "식료품"}, src="사용자 제안·과자 재료 확정 2026-12-19 (남부 사막 1차 자원)"),
    "watermelon": dict(ko="수박", **{"class": "식료품"}, src="사용자 제안 2026-12-19 (남부 사막 1차 자원)"),
}
GOODS.update(NEW_GOODS)
PROC.update({"dried_fish": {"input": "fish"}, "sugar": {"input": "sugarcane"}, "rum": {"input": "sugar"}})
# 과자 = (꿀 또는 설탕 또는 대추야자) + 향신료 (확정 2026-12-19). 묶음 안에서는 하나만 있으면 된다.
ALT_INPUTS = {"sweets": [["honey", "sugar", "date"], ["spice"]]}
MIN_KM = DATA["map"]["min_city_km"]
ROAD_MULT = DATA["travel"]["offroad"]["distance_mult"]      # 1.2: 직선 → 길 거리 환산(초안, 지금 '길 없음' 환산과 같게)
OFFROAD_SPEED = DATA["travel"]["offroad"]["speed_mult"]      # 0.5
KM_DAY = DATA["travel"]["base_km_per_day"]                   # 25


def G(name):
    return GOODS[name]["ko"]


# ── 지형 → 1차 자원 (TERRAIN_TILES_20261219 4.2 초안. 2026-12-19 5차에서 목재·석회는 가공품이라 표에서 빠졌다) ──
ALLOWED = {
    "평지": ["grain", "barley", "livestock", "wool", "grape", "honey", "woad", "clay", "salt", "saltpeter", "herbs"],
    "숲": ["logs", "honey", "herbs", "fur"],
    "산": ["iron_ore", "silver_ore", "stone", "saltpeter", "salt"],
    "호숫가": ["fish", "clay", "salt", "silica"],
    "사막": ["spice", "incense", "silica", "salt"],
    "툰드라": ["fur", "wool"],
    "마물 땅": ["monster", "monster_drug", "herbs"],
}
# 4.2 표에 덧붙이는 짝(초안): 지역 특산 품목을 사용자 말에 맞춰 지형에 묶었다.
ALLOWED["툰드라"] += ["rye", "reindeer"]            # 북부: 호밀·순록 (확정 2026-12-19, 지형 짝은 초안)
ALLOWED["사막"] += ["date", "watermelon"]           # 남부 사막: 대추야자·수박 (사용자 제안)
ALLOWED["사막 물가"] = ["sugarcane"]                 # 사막 안 호숫가·오아시스 둘레 (확정 2026-12-19)
# 조건부 칸(이 문서의 제안, 질문): 바닷가 생선. 4.2 표에는 바닷가가 없다.
# 2칸 안 식량 규칙(확정 2026-12-19): 식량 1차 자원 = 곡물·보리·생선·포도·가축. 지역 특산 식량까지 넣은 넓은 셈도 같이 본다.
FOOD_PRIMARY = ["grain", "barley", "fish", "grape", "livestock"]
FOOD_SPECIAL = ["rye", "reindeer", "date", "watermelon"]
MONSTER_GOODS = ["monster", "monster_drug"]

# ── 지금 도시의 1차 자원 2개 채우기 (TERRAIN_TILES 5차의 가안 표 그대로. 사용자 확인 전) ──
# 도시: (뺄 가공품, 더할 1차 자원)
GAAN = {"tiel": ("arquebus", "livestock"), "eisenburg": ("armor", "fur"), "marktdorf": ("sweets", "grain"),
        "lamarche": (None, "stone"), "montroche": (None, "fur")}

# ── 북부에 새로 만드는 호수 (확정 2026-12-19 '북부지역에도 호수를 하나'. 자리·크기는 초안) ──
NORTH_LAKE = dict(ko="북부 호수 (이름 미정)", x=-40.0, z=-795.0, rx=62.0, rz=38.0)

# ── 새 도시 72곳 (모두 초안) ──
# id, 한국어, 원어, 뜻, 구역, 나라(소국 묶음), x km, z km, 시작 인구, 1차 자원, 가공품, 덧붙임 칸[(품목, 조건)] — 도시마다 하나까지
N = []


def add(*row):
    N.append(row)


F = ("fish", "바닷가")   # 조건부 칸(제안): 바닷가 생선
# 아퀴타니아 (서쪽 = 프랑스식)
add("valclair", "발클레르", "Valclair", "맑은 골짜기", "aquitania", "aquitania", -420, 322, 100, ["grape", "honey"], ["wine"], [])
add("gardefort", "가르드포르", "Gardefort", "굳센 망루", "aquitania", "aquitania", -562, -75, 1000, ["grain", "herbs"], ["sausage"], [])
add("bellecombe", "벨콩브", "Bellecombe", "고운 골짜기", "aquitania", "aquitania", -405, 120, 1000, ["wool", "woad"], ["cloth", "dyed_cloth"], [])
add("merlande", "메를랑드", "Merlande", "바닷가 황무지", "aquitania", "aquitania", -705, 128, 100, ["barley", "livestock"], ["beer"], [F])
add("hautepierre", "오트피에르", "Hautepierre", "높은 바위", "aquitania", "aquitania", -315, -458, 100, ["stone", "saltpeter", "fur"], [], [])
add("champdor", "샹도르", "Champdor", "황금 들", "aquitania", "aquitania", -630, 352, 100, ["grain", "clay"], ["brick"], [F])
# 북부 공국 (북쪽 = 덴마크식)
add("stenbjerg", "스텐비에르", "Stenbjerg", "돌산", "north_duchy", "north_duchy", -555, -720, 100, ["iron_ore", "stone", "fur", "rye"], [], [])
add("kolddal", "콜달", "Kolddal", "찬 골짜기", "north_duchy", "north_duchy", -375, -652, 100, ["wool", "salt", "reindeer"], ["cloth"], [])
add("ulvsted", "울브스테드", "Ulvsted", "늑대 터", "north_duchy", "north_duchy", -150, -698, 100, ["fish", "fur", "silver_ore"], ["dried_fish"], [])
add("hvidborg", "비드보르", "Hvidborg", "흰 성", "north_duchy", "north_duchy", 75, -698, 1000, ["fish", "wool"], ["dried_fish", "armor"], [])
add("granlund", "그란룬", "Granlund", "가문비 숲", "north_duchy", "north_duchy", 292, -735, 100, ["fur", "logs", "herbs", "rye"], [], [])
add("oesterby", "외스터뷔", "Østerby", "동쪽 마을", "north_duchy", "north_duchy", 360, -592, 100, ["wool", "fur", "rye"], ["beer"], [])
# 스카 왕국 (덴마크식)
add("fjeldby", "피엘뷔", "Fjeldby", "산 마을", "ska", "ska", -690, -1058, 100, ["iron_ore", "fur"], ["iron"], [F])
add("klippeborg", "클리페보르", "Klippeborg", "절벽 성", "ska", "ska", -386, -1022, 100, ["silver_ore", "stone", "wool", "rye"], [], [])
add("skagaard", "스카고르", "Skagård", "스카의 뜰", "ska", "ska", 82, -1080, 1000, ["iron_ore", "fur"], ["iron", "arquebus"], [])
add("saelvig", "셀비", "Sælvig", "물범 만", "ska", "ska", 310, -1090, 100, ["fur", "wool", "salt"], [], [F])
add("jerndal", "예른달", "Jerndal", "철의 골짜기", "ska", "ska", -504, -872, 1000, ["iron_ore", "stone"], ["iron", "sword"], [])
add("ravnborg", "라운보르", "Ravnborg", "까마귀 성", "ska", "ska", -158, -938, 100, ["saltpeter", "fur", "rye"], ["powder"], [])
add("rensted", "렌스테드", "Rensted", "순록 터", "ska", "ska", 82, -885, 100, ["fish", "reindeer", "fur"], ["dried_fish"], [])
add("taarnby", "토른뷔", "Tårnby", "탑 마을", "ska", "ska", 330, -930, 100, ["silver_ore", "wool", "reindeer"], ["silver"], [])
# 북동 소국들 (덴마크식은 초안 — 이름 규칙 미정)
add("hvalsund", "발순", "Hvalsund", "고래 해협", "ne", "ne_a", 555, -1012, 100, ["fur", "wool"], ["cloth"], [F])
add("mosegaard", "모세고르", "Mosegård", "늪 뜰", "ne", "ne_a", 540, -712, 1000, ["saltpeter", "wool", "rye"], ["powder"], [])
add("soelvbjerg", "쇨비에르", "Sølvbjerg", "은 산", "ne", "ne_a", 742, -786, 100, ["silver_ore", "stone", "fur", "reindeer"], [], [])
add("naesby", "네스뷔", "Næsby", "곶 마을", "ne", "ne_a", 825, -1035, 100, ["iron_ore", "fur"], ["iron"], [F])
add("birkeskov", "비르케스코우", "Birkeskov", "자작나무 숲", "ne", "ne_b", 975, -780, 100, ["logs", "fur", "reindeer"], ["wood"], [])
add("sandvig", "산비", "Sandvig", "모래 만", "ne", "ne_b", 1095, -1035, 100, ["salt", "silver_ore"], ["silver"], [F])
add("elgholm", "엘홀름", "Elgholm", "엘크 섬", "ne", "ne_b", 1222, -802, 100, ["fur", "saltpeter", "wool", "reindeer"], [], [])
add("oesterhavn", "외스터하운", "Østerhavn", "동쪽 항구", "ne", "ne_c", 1470, -810, 100, ["fur", "wool", "rye"], ["cloth"], [])
add("havnsoe", "하운쇠", "Havnsø", "항구 호수", "ne", "ne_c", 1388, -1028, 100, ["iron_ore", "stone", "fur"], [], [F])
# 호수 동부 소국들 (폴란드식은 초안 — 동쪽 이름 규칙 미정)
add("przystan", "프시스탄", "Przystań", "나루", "east", "east_a", 550, -395, 1000, ["fish", "fur", "barley"], [], [])
add("rybnik", "리브니크", "Rybnik", "물고기 터", "east", "east_a", 655, -205, 100, ["fish", "silica", "logs"], ["glass"], [])
add("wielkopole", "비엘코폴레", "Wielkopole", "큰 들", "east", "east_a", 840, -368, 100, ["grain", "livestock", "iron_ore"], ["iron"], [])
add("jeziorsk", "예조르스크", "Jeziorsk", "호수 도시", "east", "east_b", 652, 75, 1000, ["fish", "salt", "honey"], ["sweets"], [])
add("krasnobrzeg", "크라스노브제크", "Krasnobrzeg", "고운 물가", "east", "east_b", 640, 330, 100, ["fish", "grape", "clay"], ["wine"], [])
add("dabrowa", "돔브로바", "Dąbrowa", "참나무 숲", "east", "east_b", 885, 195, 100, ["grain", "barley", "logs"], ["beer"], [])
add("czarnolas", "차르놀라스", "Czarnolas", "검은 숲", "east", "east_b", 862, -82, 1000, ["logs", "fur"], ["wood", "furniture"], [])
add("kamieniec", "카미에니에츠", "Kamieniec", "돌 성", "east", "east_c", 1065, -262, 100, ["stone", "silver_ore", "herbs"], ["silver"], [])
add("gorsk", "구르스크", "Górsk", "산 도시", "east", "east_c", 1222, -165, 100, ["iron_ore", "saltpeter", "wool"], ["iron"], [])
add("starogrod", "스타로그루트", "Starogród", "옛 성", "east", "east_c", 1110, 15, 1000, ["grain", "woad", "livestock"], ["meat"], [])
add("zimnagora", "짐나구라", "Zimnagóra", "찬 산", "east", "east_c", 1208, -428, 100, ["stone", "logs", "honey"], ["lime"], [])
add("zlotopole", "즈워토폴레", "Złotopole", "황금 들", "east", "east_d", 975, 382, 100, ["grain", "barley", "livestock"], [], [])
add("nowogrod", "노보그루트", "Nowogród", "새 성", "east", "east_d", 1148, 218, 100, ["wool", "clay"], ["cloth", "brick"], [])
add("lipowo", "리포보", "Lipowo", "보리수 마을", "east", "east_d", 1245, 382, 100, ["honey", "livestock", "herbs"], [], [])
add("polanka", "폴란카", "Polanka", "숲속 빈터", "east", "east_d", 1320, 82, 1000, ["grain", "grape"], ["wine", "spirits"], [])
add("morzyn", "모진", "Morzyn", "바다 마을", "east", "east_e", 1470, -338, 100, ["grain", "wool", "salt"], [], [F])
add("bialogrod", "비아워그루트", "Białogród", "흰 성", "east", "east_e", 1485, -98, 100, ["barley", "livestock", "stone"], ["beer"], [])
add("zurawin", "주라빈", "Żurawin", "두루미 마을", "east", "east_e", 1508, 158, 100, ["grain", "woad", "honey"], [], [F])
add("borowo", "보로보", "Borowo", "솔숲 마을", "east", "east_e", 1470, 375, 100, ["logs", "fur"], ["wood"], [F])
add("sniezyn", "시니에진", "Śnieżyn", "눈 마을", "east", "east_f", 810, -555, 100, ["fur", "wool", "salt", "reindeer"], [], [])
add("wilczyn", "빌친", "Wilczyn", "늑대 마을", "east", "east_f", 1095, -570, 100, ["fur", "silver_ore", "barley"], [], [])
add("wiatrowo", "비아트로보", "Wiatrowo", "바람 마을", "east", "east_f", 1440, -585, 100, ["wool", "livestock", "saltpeter"], [], [F])
# 모르키아 (베르베르식. 이름은 WORLD '나중에 추가'의 티즈랏·아자간을 그대로 썼다)
add("azagan", "아자간", "Azagan", "(뜻 미정)", "morkia", "morkia", -555, 548, 100, ["salt", "silica"], ["glass"], [F])
add("tizrat", "티즈랏", "Tizrat", "(뜻 미정)", "morkia", "morkia", -405, 480, 100, ["spice", "stone", "salt", "watermelon"], [], [])
# 아부스 (남쪽 = 아랍식)
add("bab_shamal", "바브알샤말", "Bab al-Shamal", "북쪽 문", "abus", "abus", 142, 465, 1000, ["spice", "salt", "silica", "date"], [], [])
add("ain_zarqa", "아인자르카", "Ain Zarqa", "푸른 샘", "abus", "abus", 338, 540, 100, ["incense", "silica", "watermelon"], ["glass"], [])
add("bir_safra", "비르사프라", "Bir Safra", "노란 우물", "abus", "abus", -60, 555, 100, ["sugarcane", "date", "incense"], ["sugar"], [])
add("qasr_abus", "카스르아부스", "Qasr Abus", "아부스 성", "abus", "abus", 150, 668, 1000, ["incense", "saltpeter"], ["powder", "rum"], [])
# 남부 소국들 (아랍식)
add("marsa", "마르사", "Marsa", "포구", "south", "south_a", -450, 772, 100, ["salt", "spice", "silica"], [], [F])
add("ras_bahr", "라스알바흐르", "Ras al-Bahr", "바다의 곶", "south", "south_a", -322, 915, 100, ["incense", "silica"], ["glass"], [F])
add("wadi_nur", "와디누르", "Wadi Nur", "빛의 골짜기", "south", "south_a", -218, 712, 100, ["spice", "incense", "salt", "date"], [], [])
add("ramla", "람라", "Ramla", "모래땅", "south", "south_b", -22, 885, 1000, ["silica", "salt"], ["glass", "rum"], [])
add("nakhla", "나클라", "Nakhla", "대추야자", "south", "south_b", 225, 870, 100, ["sugarcane", "date", "spice"], ["sugar"], [])
add("burj_rih", "부르즈알리흐", "Burj al-Rih", "바람의 탑", "south", "south_b", 450, 862, 100, ["incense", "silica", "salt", "watermelon"], [], [])
add("qantara", "칸타라", "Qantara", "다리", "south", "south_c", 560, 470, 1000, ["fish", "sugarcane"], ["sugar", "rum"], [])
add("jabal_nar", "자발나르", "Jabal Nar", "불의 산", "south", "south_c", 772, 600, 100, ["iron_ore", "spice", "date"], ["sword"], [])
add("suq_layl", "수크알라일", "Suq al-Layl", "밤 장터", "south", "south_c", 682, 855, 100, ["incense", "silica"], ["glass"], [F])
add("tell_abyad", "텔아비아드", "Tell Abyad", "흰 언덕", "south", "south_d", 1012, 608, 100, ["sugarcane", "watermelon", "salt"], ["sugar"], [])
add("zahra", "자흐라", "Zahra", "꽃", "south", "south_d", 922, 878, 100, ["spice", "incense", "date"], ["sweets"], [])
add("rimal", "리말", "Rimal", "모래들", "south", "south_d", 1178, 862, 100, ["silica", "salt"], ["glass"], [F])
add("hisn_aswad", "히슨아스와드", "Hisn Aswad", "검은 요새", "south", "south_e", 1245, 608, 100, ["silver_ore", "stone", "incense", "watermelon"], [], [])
add("sharq", "샤르크", "Sharq", "동쪽", "south", "south_e", 1478, 615, 100, ["spice", "salt", "incense", "date"], [], [])
add("minya", "미냐", "Minya", "(뜻 미정)", "south", "south_e", 1432, 878, 1000, ["incense", "silica"], ["glass", "craft"], [])

# ── 마물의 땅 거점 3곳 (초안. 나라가 아니다 — 사용자 확정 2026-12-19) ──
# id, 한국어, 원어(서쪽 = 프랑스식), 뜻, x, z, 파는 것{품목: 한 번 공급량}
OUTPOSTS = [
    ("rochebrune", "로슈브륀", "Rochebrune", "갈색 바위", -820, -110, {"monster": 30, "monster_drug": 30}),
    ("mortefontaine", "모르트퐁텐", "Mortefontaine", "죽은 샘", -1050, -520, {"monster_drug": 80}),
    ("bout_du_monde", "부뒤몽드", "Bout-du-Monde", "세상의 끝", -1150, -950, {"monster": 90}),
]
SUPPLY_PERIOD_DAYS = 180   # 초안: 한 해에 두 번

# 나라(소국 묶음) 표시 이름. 소국 이름은 가칭(가운데 도시 이름을 빌림) — 사용자가 짓는다.
STATE_KO = {"tiel_empire": "티엘 제국", "aquitania": "아퀴타니아", "morkia": "모르키아", "north_duchy": "북부 공국", "ska": "스카 왕국",
            "abus": "아부스",
            "ne_a": "북동 소국 가 (모세고르 쪽, 가칭)", "ne_b": "북동 소국 나 (비르케스코우 쪽, 가칭)", "ne_c": "북동 소국 다 (외스터하운 쪽, 가칭)",
            "east_a": "동부 소국 가 (프시스탄 쪽, 가칭)", "east_b": "동부 소국 나 (예조르스크 쪽, 가칭)", "east_c": "동부 소국 다 (스타로그루트 쪽, 가칭)",
            "east_d": "동부 소국 라 (노보그루트 쪽, 가칭)", "east_e": "동부 소국 마 (비아워그루트 쪽, 가칭)", "east_f": "동부 소국 바 (빌친 쪽, 가칭)",
            "south_a": "남부 소국 가 (와디누르 쪽, 가칭)", "south_b": "남부 소국 나 (람라 쪽, 가칭)", "south_c": "남부 소국 다 (칸타라 쪽, 가칭)",
            "south_d": "남부 소국 라 (텔아비아드 쪽, 가칭)", "south_e": "남부 소국 마 (미냐 쪽, 가칭)"}
GROUP_OF = {"tiel_empire": "티엘 제국", "aquitania": "아퀴타니아", "morkia": "모르키아", "north_duchy": "북부 공국", "ska": "스카 왕국", "abus": "아부스"}
for _s in STATE_KO:
    if _s.startswith("ne_"):
        GROUP_OF[_s] = "북동 소국들"
    elif _s.startswith("east_"):
        GROUP_OF[_s] = "호수 동부 소국들"
    elif _s.startswith("south_"):
        GROUP_OF[_s] = "남부 소국들"
GROUP_ORDER = ["티엘 제국", "아퀴타니아", "북부 공국", "스카 왕국", "북동 소국들", "호수 동부 소국들", "모르키아", "아부스", "남부 소국들"]

# ── 지도에 넣을 작은 숲·산 (자리는 아래에서 찾는다) ──
# (도시, 넣을 지형, 왜)
PATCH_REQ = [
    ("torburg", "숲", "지금 도시: 원목"), ("frostheim", "숲", "지금 도시: 약초"),
    ("granlund", "숲", "새 도시: 원목·약초"), ("birkeskov", "숲", "새 도시: 원목"),
    ("qasr_abus", "산", "새 도시: 초석"), ("jabal_nar", "산", "새 도시: 철광석"), ("hisn_aswad", "산", "새 도시: 은광석·석재"),
    ("bir_safra", "오아시스", "새 도시: 사탕수수"), ("nakhla", "오아시스", "새 도시: 사탕수수"), ("tell_abyad", "오아시스", "새 도시: 사탕수수"),
]
PATCH_R = {"숲": 16.0, "산": 17.0, "오아시스": 7.0}    # 반지름 km (초안) → 숲 약 800km², 산 약 900km², 오아시스 약 150km²


# ── 도시 묶기 ─────────────────────────────────────────────────────────────
cities = {}
for cid, (x, z) in DATA["map"]["cities"].items():
    c = DATA["cities"][cid]
    prod = list(c["prod"])
    cities[cid] = dict(ko=c["ko"], native=c["de"], meaning="", zone=wl.zone_at(x, z), realm=c["realm"], x=x, z=z, pop=c["pop"],
                       primary=[g for g in prod if g not in PROC], processed=[g for g in prod if g in PROC], optional=[],
                       status="지금 있음", capital=bool(c.get("capital")), gaan="")
    if cid in GAAN:
        drop, addp = GAAN[cid]
        if drop:
            assert drop in cities[cid]["processed"], (cid, drop)
            cities[cid]["processed"].remove(drop)
        assert addp not in cities[cid]["primary"], (cid, addp)
        cities[cid]["primary"].append(addp)
        cities[cid]["gaan"] = ("%s 뺌, " % G(drop) if drop else "") + "%s 더함" % G(addp)
for (cid, ko, native, meaning, zone, state, x, z, pop, pri, pro, opt) in N:
    assert cid not in cities, cid
    cities[cid] = dict(ko=ko, native=native, meaning=meaning, zone=zone, realm=state, x=x, z=z, pop=pop, primary=pri, processed=pro,
                       optional=[list(o) for o in opt], status="초안", capital=False, gaan="")
ids = list(cities)
XY = np.array([[cities[c]["x"], cities[c]["z"]] for c in ids])
errors = []


def check(ok, msg):
    if not ok:
        errors.append(msg)
        print("!! FAIL", msg)


# 기본 검사: 자리의 구역, 이름 겹침
for cid, c in cities.items():
    check(wl.zone_at(c["x"], c["z"]) == c["zone"], "%s: 자리의 구역이 %s 가 아니다(%s)" % (cid, c["zone"], wl.zone_at(c["x"], c["z"])))
check(len({c["ko"] for c in cities.values()}) == len(cities), "한국어 이름이 겹친다")
check(len({c["native"] for c in cities.values()}) == len(cities), "원어 이름이 겹친다")

# ── 관할구역과 지형 (지금 지도) ──
dist, info0 = wl.analyze(cities)
# 북부 호수를 넣은 지형: 길과 '수정 뒤' 검사는 이 지형으로 본다
jj, ii = np.mgrid[0:wl.H, 0:wl.W]
XK, ZK = ii / wl.den + wl.ox, jj / wl.den + wl.oz
lake_mask = (((XK - NORTH_LAKE["x"]) / NORTH_LAKE["rx"]) ** 2 + ((ZK - NORTH_LAKE["z"]) / NORTH_LAKE["rz"]) ** 2 <= 1) & ~np.isin(wl.biome, [wl.SEA, wl.LAKE])
BIO = wl.biome.copy()
BIO[lake_mask] = wl.LAKE
NORTH_LAKE["area_km2"] = int(lake_mask.sum() * wl.KM2)
NORTH_LAKE["on"] = {wl.KO[int(t)]: int(n * wl.KM2) for t, n in zip(*np.unique(wl.biome[lake_mask], return_counts=True))}
NORTH_LAKE["realms"] = {wl.ZONE_KO[z]: int((lake_mask & wl.zone_mask(z)).sum() * wl.KM2) for z in wl.ZONES if (lake_mask & wl.zone_mask(z)).any()}


# ── 길 (새 도시가 낀 쌍만 새로 정한다. 지금 36개는 그대로) ──
def key(a, b):
    return tuple(sorted((a, b)))


existing_roads = {key(a, b): km for a, b, km in DATA["routes_km"]}
D = np.linalg.norm(XY[:, None] - XY[None], axis=2)
idx = {c: k for k, c in enumerate(ids)}


def line_stats(a, b, bend=None):
    """길(직선 또는 꺾임점 하나)이 지나는 것: 남의 관할구역 비율, 물 비율, 지형별 km, 길이"""
    pts = [tuple(XY[idx[a]])] + ([bend] if bend else []) + [tuple(XY[idx[b]])]
    third = water = total = 0
    bio = {}
    length = 0.0
    for (x0, z0), (x1, z1) in zip(pts, pts[1:]):
        d = float(np.hypot(x1 - x0, z1 - z0))
        length += d
        n = max(2, int(d / 2))
        for t in np.linspace(0, 1, n):
            i, j = wl.px(x0 + (x1 - x0) * t, z0 + (z1 - z0) * t)
            o = dist[j, i]
            bb = int(BIO[j, i])
            total += 1
            if bb in (wl.LAKE, wl.SEA):
                water += 1
            elif o not in (idx[a] + 1, idx[b] + 1):
                third += 1
            bio[wl.KO[bb]] = bio.get(wl.KO[bb], 0) + d / n
    return third / total, water / total, bio, length


cand = {}
for a in ids:
    for b, border in info0[a]["neighbors"].items():
        if a < b and border >= 20 and (cities[a]["status"] == "초안" or cities[b]["status"] == "초안"):
            th, wa, bio, length = line_stats(a, b)
            bend = None
            if th <= 0.12 and wa > 0.05:
                # 직선이 호수·바다를 스친다: 가운데를 옆으로 20~80km 밀어 물을 피하는 꺾임점을 찾는다(물가를 돌아가는 길)
                (x0, z0), (x1, z1) = XY[idx[a]], XY[idx[b]]
                d0 = float(np.hypot(x1 - x0, z1 - z0))
                nx, nz = -(z1 - z0) / d0, (x1 - x0) / d0
                for off in (20, -20, 40, -40, 60, -60, 80, -80):
                    for frac in (0.5, 0.35, 0.65):
                        bp = (float(x0 + (x1 - x0) * frac + nx * off), float(z0 + (z1 - z0) * frac + nz * off))
                        t2, w2, b2, l2 = line_stats(a, b, bp)
                        if t2 <= 0.12 and w2 <= 0.02:
                            bend, th, wa, bio, length = bp, t2, w2, b2, l2
                            break
                    if bend:
                        break
            if th <= 0.12 and wa <= 0.05:
                cand[key(a, b)] = dict(border=border, d=float(D[idx[a], idx[b]]), bio=bio, length=length,
                                       bend=[round(bend[0], 1), round(bend[1], 1)] if bend else None)
# 상대 이웃 그래프(RNG)를 '갈 수 있는 이웃' 안에서만 쓴다:
# a·b 모두와 맞닿아 있고(길을 낼 수 있고) 둘 모두에 a–b보다 가까운 셋째 도시 c가 있으면 a–b 길은 내지 않는다(c를 거치면 되므로).
# 호수 건너편 도시처럼 맞닿지 않은 도시는 막는 도시로 치지 않는다.
linkable = set(cand) | set(existing_roads)
for a in ids:
    for b, border in info0[a]["neighbors"].items():
        if border >= 20:
            linkable.add(key(a, b))
new_roads = {}
for (a, b), cnd in cand.items():
    d = cnd["d"]
    ia, ib = idx[a], idx[b]
    blocked = False
    for c in ids:
        if c in (a, b):
            continue
        ic = idx[c]
        if D[ia, ic] < d - 1e-6 and D[ib, ic] < d - 1e-6 and key(a, c) in linkable and key(b, c) in linkable:
            blocked = True
            break
    if not blocked:
        new_roads[(a, b)] = cnd
# 끊긴 덩어리가 있으면 가장 짧은 후보로 잇는다
parent = {c: c for c in ids}


def find(u):
    while parent[u] != u:
        parent[u] = parent[parent[u]]
        u = parent[u]
    return u


for (a, b) in list(existing_roads) + list(new_roads):
    parent[find(a)] = find(b)
added_for_link = []
while len({find(c) for c in ids}) > 1:
    best = min(((cnd["d"], k) for k, cnd in cand.items() if k not in new_roads and find(k[0]) != find(k[1])), default=None)
    if best is None:
        break
    new_roads[best[1]] = cand[best[1]]
    added_for_link.append(best[1])
    parent[find(best[1][0])] = find(best[1][1])
check(len({find(c) for c in ids}) == 1, "길 그물이 하나로 이어지지 않는다")
for k, r in new_roads.items():
    mt, ds = r["bio"].get("산", 0), r["bio"].get("사막", 0)
    r["kind"] = "산길" if mt >= 20 else ("사막길" if ds >= 0.5 * r["length"] else "보통")
    r["km"] = int(round(r["length"] * ROAD_MULT))
    r["cross"] = cities[k[0]]["realm"] != cities[k[1]]["realm"]


def road_pts(a, b):
    r = new_roads[(a, b)]
    return [tuple(XY[idx[a]])] + ([tuple(r["bend"])] if r["bend"] else []) + [tuple(XY[idx[b]])]

# ── 작은 숲·산 자리 찾기 ──
road_mask = Image.new("L", (wl.W, wl.H), 0)
dr = ImageDraw.Draw(road_mask)
for (a, b) in existing_roads:
    bends = DATA["map"]["roads"].get(a + "|" + b) or DATA["map"]["roads"].get(b + "|" + a) or []
    pts = [tuple(DATA["map"]["cities"][a])] + [tuple(p) for p in bends] + [tuple(DATA["map"]["cities"][b])]
    if a + "|" + b not in DATA["map"]["roads"] and b + "|" + a in DATA["map"]["roads"]:
        pts = [tuple(DATA["map"]["cities"][b])] + [tuple(p) for p in bends] + [tuple(DATA["map"]["cities"][a])]
    dr.line([wl.px(*p) for p in pts], fill=255, width=1)
for (a, b) in new_roads:
    dr.line([wl.px(*p) for p in road_pts(a, b)], fill=255, width=1)
road_d = ndi.distance_transform_edt(np.array(road_mask) == 0) * wl.KM
city_mask = np.ones((wl.H, wl.W), bool)
for c in ids:
    i, j = wl.px(cities[c]["x"], cities[c]["z"])
    city_mask[j, i] = False
city_d = ndi.distance_transform_edt(city_mask) * wl.KM
patches = []
oasis_of = {}
oasis_mask = np.zeros((wl.H, wl.W), bool)
biome2 = BIO.copy()
for cid, kind, why in PATCH_REQ:
    r = PATCH_R[kind]
    k = idx[cid]
    base_ok = {"숲": [wl.PLAIN, wl.TUNDRA], "산": [wl.PLAIN, wl.DESERT, wl.TUNDRA], "오아시스": [wl.DESERT]}[kind]
    inside = (dist == k + 1) & np.isin(biome2, base_ok) & ~oasis_mask
    edge_d = ndi.distance_transform_edt(inside) * wl.KM          # 같은 관할구역·같은 바탕 지형의 가장자리까지
    own = np.hypot(ii / wl.den + wl.ox - cities[cid]["x"], jj / wl.den + wl.oz - cities[cid]["z"])
    found = None
    for lo, hi in ((35, 70), (30, 110), (25, 160)):
        ok = inside & (edge_d >= r + 8) & (road_d >= r + 15) & (city_d >= r + 20) & (own >= lo) & (own <= hi)
        if ok.any():
            score = np.where(ok, own, 1e9)
            j, i = np.unravel_index(np.argmin(score), score.shape)
            found = (round(i / wl.den + wl.ox, 1), round(j / wl.den + wl.oz, 1), float(own[j, i]))
            break
    check(found is not None, "%s: 작은 %s 자리를 못 찾았다" % (cid, kind))
    if not found:
        continue
    px_, pz_, dcity = found
    m = np.hypot(ii / wl.den + wl.ox - px_, jj / wl.den + wl.oz - pz_) <= r
    base = wl.KO[int(np.bincount(biome2[m]).argmax())]
    if kind == "오아시스":
        # 오아시스는 작은 물가다. 호수(배·생선)와는 따로 센다 — 호숫가 도시로 치지 않는다(초안, 질문).
        oasis_mask |= m
        oasis_of[cid] = (px_, pz_)
    else:
        biome2[m] = wl.FOREST if kind == "숲" else wl.MOUNTAIN
    patches.append(dict(city=cid, ko=cities[cid]["ko"], kind=kind, x=px_, z=pz_, r_km=r, area_km2=int(m.sum() * wl.KM2), on=base,
                        from_city_km=round(dcity), why=why, draft_xy=[round(px_ / 3.75, 2), round(pz_ / 3.75, 2)]))

_, info1 = wl.analyze(cities, biome2)
for cid in ids:
    info0[cid]["oasis"] = False
    info1[cid]["oasis"] = cid in oasis_of


# ── 지형-생산물 짝 검사 ──
def terrain_bound(c):
    """지형에 묶인 품목 = 1차 자원 (목재·석회는 가공품이라 뺀다 — TERRAIN_TILES 5차 정정)"""
    return list(c["primary"])


def match(c, inf, table, goods, lakeside_key="호숫가"):
    """품목마다 맞는 지형 타일을 하나씩 준다(한 덩어리도 300km²마다 타일 하나로 뗄 수 있다). 못 준 품목을 돌려준다."""
    cap = {t: int(a // wl.MIN_TILE_KM2) for t, a in inf["terrain"].items()}
    if inf["lakeside"]:
        cap["호숫가"] = 9
    if inf["coast"]:
        cap["바닷가"] = 9
    if inf["terrain"].get("사막", 0) > 0 and (inf["lakeside"] or inf["oasis"]):
        cap["사막 물가"] = 9
    # 맞는 지형이 여럿이면 넓은 지형부터 준다(호숫가는 호수에만 나는 것 말고는 맨 뒤)
    area_of = dict(inf["terrain"])
    options = {g: sorted([t for t, gs in table.items() if g in gs and cap.get(t, 0) > 0], key=lambda t: -area_of.get(t, -1))
               for g in goods}
    assign = {}

    def go(k, cap_):
        if k == len(goods):
            return True
        g = goods[k]
        for t in options[g]:
            if cap_.get(t, 0) > 0:
                cap_[t] -= 1
                assign[g] = t
                if go(k + 1, cap_):
                    return True
                cap_[t] += 1
        return False
    order_goods = sorted(goods, key=lambda g: len(options[g]))
    goods = order_goods
    if go(0, dict(cap)):
        return [], dict(assign)
    # 실패: 맞는 지형이 아예 없는 품목
    bad = [g for g in goods if not options[g]]
    return bad or goods, {}


rows_fit = []
for cid, c in cities.items():
    tb = terrain_bound(c)
    bad0, _ = match(c, info0[cid], ALLOWED, tb)
    bad1, asg = match(c, info1[cid], ALLOWED, tb)
    c["tile_of"] = asg
    c["mismatch_now"] = bad0
    c["mismatch_after"] = bad1
    # 조건부 칸: 바닷가 생선만 (제안)
    opt_bad = [g for g, cond in c["optional"] if not (cond == "바닷가" and g == "fish" and info1[cid]["coast"])]
    c["optional_bad"] = opt_bad
    check(not bad1, "%s: 지도 수정 뒤에도 지형과 안 맞는 품목 %s" % (cid, bad1))
    check(not opt_bad, "%s: 조건부 칸이 조건과 안 맞는다 %s" % (cid, opt_bad))

mismatch_now = {cid: c["mismatch_now"] for cid, c in cities.items() if c["mismatch_now"]}


# ── 교역품 수, 품목, 차수 ──
def tier(g):
    if g not in PROC:
        return 1
    p = PROC[g]
    ins = [p["input"]] if "input" in p else [q["input"] for q in p["inputs"]]
    return 1 + max(tier(q) for q in ins)


def inputs(g):
    p = PROC[g]
    return [p["input"]] if "input" in p else [q["input"] for q in p["inputs"]]


for cid, c in cities.items():
    n = len(c["primary"]) + len(c["processed"])
    cap = 5 if c["capital"] else 4
    c["n_goods"] = n
    check(3 <= n <= cap or (c["status"] == "지금 있음" and 2 <= n <= cap), "%s: 교역품 %d개" % (cid, n))
    check(n + len(c["optional"]) <= cap, "%s: 조건부 칸까지 %d개" % (cid, n + len(c["optional"])))
    for g in c["primary"] + c["processed"] + [o[0] for o in c["optional"]]:
        check(g in GOODS, "%s: 없는 품목 %s" % (cid, g))
    for g in c["primary"]:
        check(g not in PROC, "%s: %s 는 가공품인데 1차에 적었다" % (cid, g))
    for g in c["processed"]:
        check(g in PROC, "%s: %s 는 가공품이 아니다" % (cid, g))
        if c["status"] == "초안":
            check(tier(g) < 3 or c["pop"] >= 1000, "%s: 3차 %s 인데 인구 %d" % (cid, g, c["pop"]))
    check(not any(g in MONSTER_GOODS for g in c["primary"] + c["processed"] + [o[0] for o in c["optional"]]), "%s: 도시에 마물 소재가 있다" % cid)

# 가공품의 원료: 자기 도시에서 나오나, 사 와야 하나(가장 가까운 산지)
makers = {}
for cid, c in cities.items():
    for g in c["primary"] + c["processed"]:
        makers.setdefault(g, []).append(cid)
for cid, c in cities.items():
    need = []
    have = c["primary"] + c["processed"]
    for g in c["processed"]:
        for grp in (ALT_INPUTS.get(g) or [[q] for q in inputs(g)]):
            if any(q in have for q in grp):
                continue
            src = [u for q in grp for u in makers.get(q, [])]
            check(bool(src), "%s: %s 의 원료 %s 를 내는 도시가 없다" % (cid, g, grp))
            if src:
                s = min(src, key=lambda u: D[idx[cid], idx[u]])
                q = next(q for q in grp if s in makers.get(q, []))
                need.append(dict(good=q, for_=g, nearest=s, km=int(D[idx[cid], idx[s]])))
    c["imports"] = need

# ── 1차 자원 최소 2개 (확정 2026-12-19), 가안으로 뺀 가공품이 새 도시에 있는지 ──
few_primary = [c for c in ids if len(cities[c]["primary"]) < 2]
check(not few_primary, "1차 자원이 2개 미만인 도시: %s" % few_primary)
moved = {}
for cid, (drop, _a) in GAAN.items():
    if drop:
        moved[drop] = [u for u in makers.get(drop, []) if cities[u]["status"] == "초안"]
        check(bool(moved[drop]), "가안으로 뺀 %s 를 만드는 새 도시가 없다" % drop)

# ── 도시 타일이 다른 도시 땅과 닿지 않나 (확정 목표 2026-12-19) ──
# tile_map.py 는 '경계에서 4표본(약 7.5km) 안쪽은 도시 타일이 될 수 없다'로 지킨다. 여기서는 도시 자리에서 7.5km 안에 남의 관할구역이 없는지 보고,
# 15km 안에 있는 곳은 따로 적는다(도시 타일이 작아지는 곳).
def other_within(km):
    res = []
    for k, cid in enumerate(ids):
        i, j = wl.px(cities[cid]["x"], cities[cid]["z"])
        w = int(km * wl.den) + 1
        sub = dist[max(0, j - w):j + w + 1, max(0, i - w):i + w + 1]
        yy, xx = np.mgrid[max(0, j - w):j + w + 1, max(0, i - w):i + w + 1]
        close = np.hypot(xx - i, yy - j) * wl.KM <= km
        if ((sub > 0) & (sub != k + 1) & close).any():
            res.append(cid)
    return res


CLEAR_KM = 7.5
near_other = other_within(CLEAR_KM)
near_15 = other_within(15.0)
# 새 도시는 15km로 검사한다(초안이 책임지는 범위). 지금 있는 도시가 걸리면 고치지 않고 '발견'으로 적는다(자리는 사용자 확정 데이터).
check(not [c for c in near_15 if cities[c]["status"] == "초안"], "새 도시 자리 15km 안에 남의 관할구역: %s" % near_15)
existing_close = {}
for cid in near_15:
    k = idx[cid]
    i, j = wl.px(cities[cid]["x"], cities[cid]["z"])
    w = int(15 * wl.den) + 2
    sub = dist[max(0, j - w):j + w + 1, max(0, i - w):i + w + 1]
    yy, xx = np.mgrid[max(0, j - w):j + w + 1, max(0, i - w):i + w + 1]
    other = (sub > 0) & (sub != k + 1)
    dd_ = np.hypot(xx - i, yy - j) * wl.KM
    jmin = np.unravel_index(np.where(other, dd_, 1e9).argmin(), dd_.shape)
    existing_close[cid] = (round(float(dd_[jmin]), 1), ids[int(sub[jmin]) - 1])

# ── 최소 거리 ──
Dn = D.copy()
np.fill_diagonal(Dn, 1e9)
pair = np.unravel_index(Dn.argmin(), Dn.shape)
min_pair = (ids[pair[0]], ids[pair[1]], float(Dn.min()))
n_under = int((Dn < MIN_KM).sum() // 2)
check(n_under == 0, "150km 미만 쌍 %d" % n_under)
OXY = np.array([[o[4], o[5]] for o in OUTPOSTS])
for o in OUTPOSTS:
    check(wl.zone_at(o[4], o[5]) == "wild", "%s: 거점이 마물의 땅(주인 없는 곳)이 아니다" % o[0])
    dmin = float(np.min(np.hypot(XY[:, 0] - o[4], XY[:, 1] - o[5])))
    check(dmin >= MIN_KM, "%s: 거점이 도시에서 %.0fkm" % (o[0], dmin))

# ── 소국이 한 덩어리인지 ──
for st in STATE_KO:
    mem = [c for c in ids if cities[c]["realm"] == st]
    if len(mem) <= 1:
        continue
    seen, todo = {mem[0]}, [mem[0]]
    while todo:
        u = todo.pop()
        for v, bl in info0[u]["neighbors"].items():
            if bl >= 20 and v in mem and v not in seen:
                seen.add(v)
                todo.append(v)
    check(len(seen) == len(mem), "%s: 땅이 한 덩어리가 아니다" % st)

# ── 길 그래프: 티엘에서의 거리 ──
adj = {c: {} for c in ids}
for (a, b), km in existing_roads.items():
    adj[a][b] = adj[b][a] = km
for (a, b), r in new_roads.items():
    adj[a][b] = adj[b][a] = r["km"]


def dijkstra(src):
    import heapq
    dd = {src: 0.0}
    prev = {}
    pq = [(0.0, src)]
    while pq:
        d, u = heapq.heappop(pq)
        if d > dd[u]:
            continue
        for v, w in adj[u].items():
            if d + w < dd.get(v, 1e18):
                dd[v] = d + w
                prev[v] = u
                heapq.heappush(pq, (d + w, v))
    return dd, prev


from_tiel, prev_tiel = dijkstra("tiel")
for c in ids:
    cities[c]["road_km_from_tiel"] = int(round(from_tiel[c]))

# ── 2칸 안 식량 (확정 2026-12-19): 자기·이웃·이웃의 이웃(길 기준) 안에 1차 자원 식량을 내는 도시가 있어야 한다 ──
def within2(c):
    s = {c} | set(adj[c])
    for u in list(s):
        s |= set(adj[u])
    return s


def has_food(c, foods):
    return any(g in foods for g in cities[c]["primary"])


food_strict_fail, food_wide_fail = [], []
for c in ids:
    near2 = within2(c)
    ok_s = any(has_food(u, FOOD_PRIMARY) for u in near2)
    ok_w = any(has_food(u, FOOD_PRIMARY + FOOD_SPECIAL) for u in near2)
    cities[c]["food2_strict"], cities[c]["food2_wide"] = ok_s, ok_w
    if not ok_s:
        food_strict_fail.append(c)
    if not ok_w:
        food_wide_fail.append(c)
check(not food_wide_fail, "2칸 안에 1차 자원 식량(특산 식량 포함)이 없는 도시: %s" % food_wide_fail)

# ── 거점 가는 길 ──
outposts = []
for (oid, ko, native, meaning, x, z, sells) in OUTPOSTS:
    dd = np.hypot(XY[:, 0] - x, XY[:, 1] - z)
    order = np.argsort(dd)
    gate = ids[int(order[0])]
    straight = float(dd[order[0]])
    off_km = straight * ROAD_MULT
    auto_days = off_km / (KM_DAY * OFFROAD_SPEED)
    bio = wl.line_biomes((cities[gate]["x"], cities[gate]["z"]), (x, z))
    aq = min((c for c in ids if cities[c]["realm"] == "aquitania"), key=lambda c: dd[idx[c]])
    food_ids = [c for c in ids if any(GOODS[g_]["class"] == "식료품" for g_ in cities[c]["primary"] + cities[c]["processed"])]
    fd = min(food_ids, key=lambda c: dd[idx[c]])
    outposts.append(dict(id=oid, ko=ko, native=native, meaning=meaning, x=x, z=z, zone="wild", realm=None, sells=sells,
                         supply_period_days=SUPPLY_PERIOD_DAYS, gate=gate, gate_ko=cities[gate]["ko"], straight_km=int(straight),
                         offroad_km=int(off_km), auto_days_one_way=round(auto_days, 1), manual_days_one_way=round(auto_days / 2, 1),
                         tiel_to_gate_km=int(from_tiel[gate]), line_km={k: int(v) for k, v in bio.items()},
                         nearest_aquitania=aq, nearest_aquitania_km=int(dd[idx[aq]]), nearest_food_city=fd, nearest_food_km=int(dd[idx[fd]]),
                         second_gate=ids[int(order[1])], second_km=int(dd[order[1]])))

# ── 결과 파일 ──
out_cities = []
for cid in ids:
    c = cities[cid]
    inf = info1[cid]
    out_cities.append(dict(
        id=cid, ko=c["ko"], native=c["native"], meaning=c["meaning"], status=c["status"], group=GROUP_OF[c["realm"]], realm=c["realm"],
        realm_ko=STATE_KO[c["realm"]], x=c["x"], z=c["z"], pop=c["pop"], city_tile=inf["city_biome"],
        district_km2=inf["area"], terrain_km2=inf["terrain"], lakeside=inf["lakeside"], coast=inf["coast"],
        primary=c["primary"], processed=c["processed"], optional=c["optional"], tile_of=c["tile_of"], gaan=c["gaan"], oasis=inf["oasis"],
        food_within_2=dict(strict=c["food2_strict"], with_specialty=c["food2_wide"]),
        mismatch_now=c["mismatch_now"], imports=c["imports"], road_km_from_tiel=c["road_km_from_tiel"],
        neighbors={k: int(v) for k, v in sorted(inf["neighbors"].items(), key=lambda kv: -kv[1]) if v >= 20}))
roads_out = [dict(a=a, b=b, km=r["km"], straight_km=int(r["d"]), kind=r["kind"], border_km=int(r["border"]), cross_realm=r["cross"],
                  bend=r["bend"], added_to_connect=((a, b) in added_for_link)) for (a, b), r in sorted(new_roads.items())]
json.dump(dict(
    _comment="초안 (by 무역클로드/Fable 5.2, 2026-12-19). world100_draft.py 가 만든다. status '지금 있음' 28곳은 balance-data 그대로, "
             "'초안' 72곳과 거점 3곳은 자리·이름·나라 묶음·교역품·인구 모두 초안이다. 좌표는 km(티엘 0,0, +x 동, +z 남). "
             "optional = 사용자 답에 달린 조건부 칸(바닷가 생선 — 제안). gaan = 지금 도시의 1차 자원 2개 채우기 가안(TERRAIN_TILES 5차). "
             "new_goods = 2026-12-19에 정한 지역 특산 품목(아직 balance-data 에 없음).",
    cities=out_cities, outposts=outposts, new_roads=roads_out, terrain_patches=patches, north_lake=NORTH_LAKE,
    new_goods={k: dict(ko=v["ko"], cls=v["class"], src=v["src"], made_from=(PROC[k]["input"] if k in PROC else None)) for k, v in NEW_GOODS.items()},
    terrain_goods_table=ALLOWED, sweets_inputs=ALT_INPUTS["sweets"],
    realms={k: dict(ko=v, group=GROUP_OF[k]) for k, v in STATE_KO.items()}),
    open(HERE / "cities_draft.json", "w", encoding="utf-8"), ensure_ascii=False, indent=1)

# ── 표 (verify.md) ──
L = []
P = L.append


def gl(gs):
    return "·".join(G(g) for g in gs) if gs else ""


def random_packing(zone, trials=3, seed=1):
    """150km 간격을 지키며 무작위로 채워 넣으면 몇 곳이 들어가나 (가장 많이 들어간 시도). 실제로 가능한 수의 아래쪽 어림."""
    rng = np.random.default_rng(seed)
    m = wl.zone_mask(zone)
    ys_, xs_ = np.nonzero(m[::3, ::3])
    pts_all = np.stack([xs_ * 3 / wl.den + wl.ox, ys_ * 3 / wl.den + wl.oz], 1)
    best = 0
    for _ in range(trials):
        grid = {}
        n = 0
        for q in rng.permutation(len(pts_all)):
            x, z = pts_all[q]
            gx, gz = int(x // MIN_KM), int(z // MIN_KM)
            if all((u - x) ** 2 + (v - z) ** 2 >= MIN_KM ** 2 for dx in (-1, 0, 1) for dz in (-1, 0, 1) for (u, v) in grid.get((gx + dx, gz + dz), ())):
                grid.setdefault((gx, gz), []).append((x, z))
                n += 1
        best = max(best, n)
    return best


P("# 도시 100개 초안 — 계산 결과 (world100_draft.py 가 만든 파일. 손으로 고치지 않는다)\n")
P("## 1. 나라별 합계\n")
P("| 지역 | 지금 | 추가 | 합계 | 나라 수 | 땅 넓이(km²) | 도시 한 곳의 몫(km²) | 가장 가까운 이웃까지 평균(km) | 150km로 들어가는 수: 육각 식 | 무작위로 채워 본 수 |")
P("|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|")
zone_of_group = {"티엘 제국": ["empire"], "아퀴타니아": ["aquitania"], "북부 공국": ["north_duchy"], "스카 왕국": ["ska"], "북동 소국들": ["ne"],
                 "호수 동부 소국들": ["east"], "모르키아": ["morkia"], "아부스": ["abus"], "남부 소국들": ["south"]}
tot = [0, 0, 0, 0]
cap_sum = [0.0, 0]
Dn_ = D.copy()
np.fill_diagonal(Dn_, 1e9)
for g in GROUP_ORDER:
    mem = [c for c in ids if GROUP_OF[cities[c]["realm"]] == g]
    now = sum(1 for c in mem if cities[c]["status"] == "지금 있음")
    area = sum(int(wl.zone_mask(z).sum() * wl.KM2) for z in zone_of_group[g])
    hexmax = area / (math.sqrt(3) / 2 * MIN_KM ** 2)
    pack = sum(random_packing(z) for z in zone_of_group[g])
    nst = len({cities[c]["realm"] for c in mem})
    nn = float(np.mean([Dn_[idx[c]].min() for c in mem]))
    P("| %s | %d | %d | %d | %d | %s | %s | %.0f | %.1f | %d |" % (g, now, len(mem) - now, len(mem), nst, format(area, ","), format(area // len(mem), ","), nn, hexmax, pack))
    tot[0] += now; tot[1] += len(mem) - now; tot[2] += len(mem); tot[3] += nst
    cap_sum[0] += hexmax; cap_sum[1] += pack
P("| **합계** | **%d** | **%d** | **%d** | **%d** | | | | **%.0f** | **%d** |" % (tot[0], tot[1], tot[2], tot[3], cap_sum[0], cap_sum[1]))
P("\n- 육각 식: 넓이 ÷ ((√3 ÷ 2) × 150²). 무작위로 채워 본 수: 그 지역 땅에 150 km 간격을 지키며 무작위 순서로 점을 놓아 더 못 놓을 때까지 채운 수(3번 중 가장 많은 것).")
P("- 마물의 땅 거점 %d곳은 위 합계에 넣지 않았다." % len(OUTPOSTS))
check(tot[2] == 100, "도시 합계가 100이 아니다: %d" % tot[2])

P("\n## 2. 검증 요약\n")
P("| 검사 | 식 | 결과 |")
P("|---|---|---|")
P("| 도시 합계 | 지금 28 + 초안 72 | %d |" % len(ids))
P("| 최소 거리 | 모든 쌍의 직선 거리 최솟값 ≥ %d km | 가장 가까운 쌍 %s–%s %.1f km, %d km 미만 %d쌍 |" % (
    MIN_KM, cities[min_pair[0]]["ko"], cities[min_pair[1]]["ko"], min_pair[2], MIN_KM, n_under))
new_idx = [k for k, c in enumerate(ids) if cities[c]["status"] == "초안"]
P("| 새 도시의 가장 가까운 이웃 | 새 72곳마다 가장 가까운 도시까지 직선 거리 | 평균 %.0f km, 최소 %.0f km, 최대 %.0f km |" % (
    Dn[new_idx].min(1).mean(), Dn[new_idx].min(1).min(), Dn[new_idx].min(1).max()))
cnt = {}
for c in cities.values():
    cnt[c["n_goods"]] = cnt.get(c["n_goods"], 0) + 1
P("| 도시당 교역품 수 | 1차 + 가공품 (조건부 칸 빼고). 3~4개, 수도 5개 | %s |" % ", ".join("%d개 %d곳" % (k, v) for k, v in sorted(cnt.items())))
P("| 조건부 칸까지 | 1차 + 가공품 + 조건부 ≤ 4 (수도 5) | 넘는 도시 0곳, 조건부 칸이 있는 도시 %d곳 |" % sum(1 for c in cities.values() if c["optional"]))
P("| 지형-생산물 (지금 지도) | 1차 자원마다 맞는 지형 타일(300 km² 이상)이 관할구역에 있나 (목재·석회는 가공품이라 안 본다) | 안 맞는 도시 %d곳: %s |" % (
    len(mismatch_now), ", ".join("%s(%s)" % (cities[k]["ko"], gl(v)) for k, v in mismatch_now.items())))
P("| 지형-생산물 (북부 호수 1 + 작은 숲·산·오아시스 %d곳을 넣은 뒤) | 같은 식 | 안 맞는 도시 %d곳 |" % (len(patches), sum(1 for c in cities.values() if c["mismatch_after"])))
P("| 1차 자원 최소 2개 (확정 2026-12-19) | 도시마다 1차 자원 수 ≥ 2. 지금 5곳은 TERRAIN_TILES 5차 가안 표를 적용 | 2개 미만 %d곳 |" % len(few_primary))
P("| 가안으로 뺀 가공품의 새 자리 | 화승총·갑옷·과자를 만드는 새 도시가 있나 | %s |" % ", ".join("%s → %s" % (G(g), "·".join(cities[u]["ko"] for u in us)) for g, us in moved.items()))
P("| 2칸 안 식량 (확정 2026-12-19) | 자기·이웃·이웃의 이웃(길) 안에 1차 자원 식량을 내는 도시가 있나. 좁게 = 곡물·보리·생선·포도·가축 / 넓게 = + 호밀·순록·대추야자·수박 | 좁게: 못 채운 도시 %d곳%s / 넓게: %d곳 |" % (
    len(food_strict_fail), (" (" + ", ".join(cities[c]["ko"] for c in food_strict_fail) + ")") if food_strict_fail else "", len(food_wide_fail)))
P("| 도시 타일 띄우기 (확정 목표 2026-12-19) | 새 도시: 도시 자리에서 15 km 안에 다른 도시의 관할구역이 없나. 지금 도시: 7.5 km(tile_map.py 의 4표본)와 15 km로 재서 적기만 한다 | 새 도시 어긴 곳 0. 지금 도시 가운데 15 km 안에 남의 땅이 있는 곳: %s |" % (
    ", ".join("%s — %.1f km 앞이 %s 땅%s" % (cities[c]["ko"], v[0], cities[v[1]]["ko"], " (7.5 km 안)" if c in near_other else "") for c, v in existing_close.items()) or "없음"))
lake_cities = [c for c in ids if info1[c]["lakeside"] and not info0[c]["lakeside"]]
P("| 북부 호수 | 가운데 (%.0f, %.0f), 반지름 %.0f × %.0f km 타원, 넓이 %s km² | 호숫가가 되는 도시 %d곳: %s |" % (
    NORTH_LAKE["x"], NORTH_LAKE["z"], NORTH_LAKE["rx"], NORTH_LAKE["rz"], format(NORTH_LAKE["area_km2"], ","), len(lake_cities), ", ".join(cities[c]["ko"] for c in lake_cities)))
emp_monster = [c for c in ids if cities[c]["realm"] == "tiel_empire" and any(g in MONSTER_GOODS for g in cities[c]["primary"] + cities[c]["processed"])]
any_monster = [c for c in ids if any(g in MONSTER_GOODS for g in cities[c]["primary"] + cities[c]["processed"] + [o[0] for o in cities[c]["optional"]])]
P("| 마물 소재 | 제국 도시의 생산에 마물 가죽·마물 약재가 있나 / 도시 100곳 어디에든 있나 | 제국 %d곳 / 모든 도시 %d곳 (거점 %d곳에만 있다) |" % (
    len(emp_monster), len(any_monster), len(OUTPOSTS)))
P("| 3차 가공품 | 새 도시의 3차는 시작 인구 1,000 이상 도시에만 (배치 원칙, EMPIRE_GOODS 7.1) | 어긴 곳 0 |")
P("| 가공품 원료 | 원료를 내는 도시가 세계에 한 곳 이상 | 없는 원료 0 |")
P("| 소국 땅 | 같은 소국의 관할구역이 서로 맞닿아 한 덩어리인가 | 모두 한 덩어리 |")
P("| 새 길 | 맞닿은 관할구역끼리만(맞닿음 20 km 이상), 길이 남의 땅을 12%% 넘게 지나지 않음, 물 5%% 이하(직선이 물을 스치면 꺾임점 하나로 물가를 돌아감) | 새 길 %d개 모두 통과 (물가를 돌아가는 길 %d개) |" % (
    len(new_roads), sum(1 for r in new_roads.values() if r["bend"])))
P("| 길 그물 | 도시 100곳이 길로 하나로 이어지나 | 이어짐 (끊긴 곳을 잇느라 더한 길 %d개) |" % len(added_for_link))
P("| 거점 | 주인 없는 마물의 땅 안, 도시에서 %d km 이상 | %d곳 모두 통과 |" % (MIN_KM, len(OUTPOSTS)))
P("| 이름 | 한국어·원어 이름이 겹치지 않음 | 겹침 0 |")
P("\n- 실패한 검사: %d개%s" % (len(errors), "" if not errors else " → " + " / ".join(errors)))

P("\n## 3. 도시 표 (초안 72곳)\n")
P("도시 타일 = 도시가 선 자리의 지형(래스터 R값). 관할 지형 = 관할구역 안 지형별 넓이(천 km², 300 km² 미만 조각은 뺌). 괄호 = 그 1차 자원이 나오는 타일 지형.\n")
for g in GROUP_ORDER[1:]:
    P("\n### %s\n" % g)
    P("| id | 이름 | 원어 (뜻) | 나라 | 자리 (x, z) km | 도시 타일 | 관할 지형 (천 km²) | 1차 자원 (타일) | 가공품 | 사 올 원료 (가까운 산지, 직선 km) | 조건부 칸 | 물가 | 인구 |")
    P("|---|---|---|---|---|---|---|---|---|---|---|---|---:|")
    for cid in ids:
        c = cities[cid]
        if GROUP_OF[c["realm"]] != g or c["status"] != "초안":
            continue
        inf = info1[cid]
        ter = " ".join("%s %.1f" % (k, v / 1000) for k, v in sorted(inf["terrain"].items(), key=lambda kv: -kv[1]))
        pri = ", ".join("%s(%s)" % (G(x), c["tile_of"].get(x, "?")) for x in c["primary"])
        imp = ", ".join("%s ← %s %d" % (G(m["good"]), cities[m["nearest"]]["ko"], m["km"]) for m in c["imports"])
        opt = ", ".join("%s(%s)" % (G(o[0]), o[1]) for o in c["optional"])
        water = ("호숫가 " if inf["lakeside"] else "") + ("바닷가" if inf["coast"] else "")
        P("| %s | %s | %s (%s) | %s | (%d, %d) | %s | %s | %s | %s | %s | %s | %s | %s |" % (
            cid, c["ko"], c["native"], c["meaning"], STATE_KO[c["realm"]].split(" (")[0], c["x"], c["z"], inf["city_biome"], ter, pri,
            gl(c["processed"]), imp, opt, water.strip(), format(c["pop"], ",")))

P("\n## 4. 지금 28곳 — 지형 검사와 1차 자원 2개 가안\n")
P("| 도시 | 나라 | 도시 타일 | 관할 지형 (천 km²) | 1차 자원 | 가공품 | 가안 (TERRAIN_TILES 5차) | 지금 지도에서 안 맞는 것 | 수정 뒤 |")
P("|---|---|---|---|---|---|---|---|---|")
for cid in ids:
    c = cities[cid]
    if c["status"] != "지금 있음":
        continue
    inf = info1[cid]
    ter = " ".join("%s %.1f" % (k, v / 1000) for k, v in sorted(inf["terrain"].items(), key=lambda kv: -kv[1]))
    P("| %s | %s | %s | %s | %s | %s | %s | %s | %s |" % (c["ko"], STATE_KO[c["realm"]], inf["city_biome"], ter, gl(c["primary"]), gl(c["processed"]), c["gaan"],
                                               gl(c["mismatch_now"]), "맞음" if not c["mismatch_after"] else gl(c["mismatch_after"])))

P("\n## 5. 지도에 넣을 것: 북부 호수, 작은 숲·산, 오아시스\n")
P("- 북부 호수(초안): 가운데 (%.0f, %.0f), 동서 반지름 %.0f km, 남북 반지름 %.0f km, 넓이 %s km². 바탕 지형 %s. 나라별 넓이 %s. 호숫가가 되는 도시: %s.\n" % (
    NORTH_LAKE["x"], NORTH_LAKE["z"], NORTH_LAKE["rx"], NORTH_LAKE["rz"], format(NORTH_LAKE["area_km2"], ","),
    ", ".join("%s %s" % (k, format(v, ",")) for k, v in NORTH_LAKE["on"].items()), ", ".join("%s %s" % (k, format(v, ",")) for k, v in NORTH_LAKE["realms"].items()),
    ", ".join("%s(호숫가 %d km)" % (cities[c]["ko"], info1[c]["lake_km"]) for c in lake_cities)))
P("자리 찾는 식: 그 도시 관할구역 안, 바탕 지형(평지·툰드라·사막)이 반지름 + 8 km 넘게 이어지고, 길에서 반지름 + 15 km, 도시에서 반지름 + 20 km 넘게 떨어진 표본 가운데 도시에서 35~70 km(없으면 넓힘) 안에서 가장 가까운 곳.\n")
P("| 도시 | 넣을 것 | 가운데 (x, z) km | 시안 좌표 (÷3.75) | 반지름 | 넓이 | 바탕 지형 | 도시에서 | 까닭 |")
P("|---|---|---|---|---:|---:|---|---:|---|")
for p in patches:
    P("| %s | 작은 %s | (%.0f, %.0f) | (%.2f, %.2f) | %.0f km | 약 %s km² | %s | %d km | %s |" % (
        p["ko"], p["kind"], p["x"], p["z"], p["draft_xy"][0], p["draft_xy"][1], p["r_km"], format(p["area_km2"], ","), p["on"], p["from_city_km"], p["why"]))

P("\n## 6. 새 길 %d개 (초안)\n" % len(new_roads))
P("길 거리 = 그은 길이(직선, 물가를 돌면 꺾은 선) × %.1f (지금 데이터의 '길 없음' 환산값과 같게, 초안). 산길 = 길이 산을 20 km 넘게 지남, 사막길 = 길의 절반 이상이 사막.\n" % ROAD_MULT)
P("| 길 | 종류 | km | 일(25 km/일) | 맞닿음 km | 국경 | 비고 |")
P("|---|---|---:|---:|---:|---|---|")
for (a, b), r in sorted(new_roads.items(), key=lambda kv: (GROUP_ORDER.index(GROUP_OF[cities[kv[0][0]]["realm"]]), kv[0])):
    P("| %s–%s | %s | %d | %.1f | %d | %s | %s |" % (cities[a]["ko"], cities[b]["ko"], r["kind"], r["km"], r["km"] / KM_DAY, r["border"],
                                               "국경" if r["cross"] else "",
                                               " ".join(x for x in ("끊긴 곳을 잇느라 더함" if (a, b) in added_for_link else "",
                                                                    "물가를 돌아감(꺾임점 %.0f, %.0f)" % tuple(r["bend"]) if r["bend"] else "") if x)))
kinds = {}
for r in new_roads.values():
    kinds[r["kind"]] = kinds.get(r["kind"], 0) + 1
kms = np.array([r["km"] for r in new_roads.values()])
P("\n- 종류: %s. 국경을 넘는 길 %d개." % (", ".join("%s %d" % kv for kv in kinds.items()), sum(1 for r in new_roads.values() if r["cross"])))
P("- 새 길 길이: 평균 %.0f km(%.1f일), 가장 짧음 %d km, 가장 김 %d km." % (kms.mean(), kms.mean() / KM_DAY, kms.min(), kms.max()))
ex = np.array(list(existing_roads.values()))
P("- 견줌: 지금 길 %d개는 평균 %.0f km(%.1f일)." % (len(ex), ex.mean(), ex.mean() / KM_DAY))
deg = {c: len(adj[c]) for c in ids}
P("- 도시마다 길 수: %s." % ", ".join("%d개 %d곳" % (k, sum(1 for v in deg.values() if v == k)) for k in sorted(set(deg.values()))))
far = max(ids, key=lambda c: from_tiel[c])
P("- 티엘에서 길로 가장 먼 도시: %s %d km (%.0f일, 자동 ×1로 현실 %.1f시간)." % (cities[far]["ko"], from_tiel[far], from_tiel[far] / KM_DAY, from_tiel[far] / KM_DAY * 2 / 60))
# 맞닿았지만 길을 내지 않은 쌍
no_road = [k for k in cand if k not in new_roads]
P("- 맞닿았지만 길을 내지 않은 쌍(새 도시가 낀 것): %d개. 길이 없어도 다닐 수 있다(속도 ×%.1f, 확정 2026-12-14)." % (len(no_road), OFFROAD_SPEED))
# 나라 묶음 사이를 잇는 길
P("\n### 지역 사이를 잇는 길\n")
P("| 지역 쌍 | 길 |")
P("|---|---|")
links = {}
for (a, b), r in list(new_roads.items()) + [((a, b), None) for (a, b) in existing_roads]:
    ga, gb = GROUP_OF[cities[a]["realm"]], GROUP_OF[cities[b]["realm"]]
    if ga != gb:
        links.setdefault(tuple(sorted((ga, gb), key=GROUP_ORDER.index)), []).append("%s–%s" % (cities[a]["ko"], cities[b]["ko"]))
for k in sorted(links, key=lambda k: (GROUP_ORDER.index(k[0]), GROUP_ORDER.index(k[1]))):
    P("| %s ↔ %s | %s |" % (k[0], k[1], ", ".join(links[k])))

P("\n### 나라(소국) 목록과 길로 이어진 이웃 나라\n")
P("| 나라 | 도시 수 | 도시 | 길로 바로 이어진 이웃 나라 |")
P("|---|---:|---|---|")
nb_realm = {}
for (a, b) in list(new_roads) + list(existing_roads):
    ra, rb = cities[a]["realm"], cities[b]["realm"]
    if ra != rb:
        nb_realm.setdefault(ra, set()).add(rb)
        nb_realm.setdefault(rb, set()).add(ra)
for st in STATE_KO:
    mem = [c for c in ids if cities[c]["realm"] == st]
    P("| %s | %d | %s | %s |" % (STATE_KO[st], len(mem), ", ".join(cities[c]["ko"] for c in mem),
                             ", ".join(STATE_KO[x].split(" (")[0] for x in sorted(nb_realm.get(st, []), key=list(STATE_KO).index))))
P("\n- 나라 %d개, 길로 바로 이어진 이웃 나라 쌍 %d개 (지금 데이터는 나라 3개에 쌍 2개)." % (len(STATE_KO), sum(len(v) for v in nb_realm.values()) // 2))

P("\n## 7. 품목별 산지 수 (도시 100곳, 조건부 칸 빼고)\n")
P("| 품목 | 차수 | 산지 수 | 지역별 |")
P("|---|---:|---:|---|")
for g in GOODS:
    src = makers.get(g, [])
    by = {}
    for c in src:
        by[GROUP_OF[cities[c]["realm"]]] = by.get(GROUP_OF[cities[c]["realm"]], 0) + 1
    P("| %s | %d | %d | %s |" % (G(g), tier(g), len(src), ", ".join("%s %d" % (k, by[k]) for k in GROUP_ORDER if k in by)))
P("\n### 식료품을 파는 도시\n")
P("| 지역 | 도시 수 | 식료품을 내는 도시 (지금 표) | 조건부 칸(바닷가 생선)까지 열면 |")
P("|---|---:|---:|---:|")
food = [g for g, v in GOODS.items() if v["class"] == "식료품"]
for g in GROUP_ORDER:
    mem = [c for c in ids if GROUP_OF[cities[c]["realm"]] == g]
    a = sum(1 for c in mem if any(x in food for x in cities[c]["primary"] + cities[c]["processed"]))
    b = sum(1 for c in mem if any(x in food for x in cities[c]["primary"] + cities[c]["processed"]) or any(o[0] in food + ["livestock"] for o in cities[c]["optional"]))
    P("| %s | %d | %d | %d |" % (g, len(mem), a, b))

P("\n## 8. 마물의 땅 거점 (초안)\n")
P("가는 길 = 가장 가까운 도시에서 직선 × %.1f, 길 없음 속도 ×%.1f (자동 하루 %.1f km, 직접 몰면 2배). 마물의 땅 지형 배율은 미정이라 넣지 않았다.\n" % (ROAD_MULT, OFFROAD_SPEED, KM_DAY * OFFROAD_SPEED))
P("| 거점 | 원어 (뜻) | 자리 | 파는 것 (한 번 공급량, 초안) | 가장 가까운 도시 | 직선 km | 길 없음 km | 편도 자동 | 편도 직접 | 티엘→그 도시 길 km (일) | 티엘에서 편도 합계 (자동) |")
P("|---|---|---|---|---|---:|---:|---:|---:|---:|---:|")
for o in outposts:
    P("| %s | %s (%s) | (%d, %d) | %s | %s | %d | %d | %.1f일 | %.1f일 | %d (%.1f일) | %.1f일 = 현실 %.1f시간 |" % (
        o["ko"], o["native"], o["meaning"], o["x"], o["z"], ", ".join("%s %d" % (G(k), v) for k, v in o["sells"].items()), o["gate_ko"],
        o["straight_km"], o["offroad_km"], o["auto_days_one_way"], o["manual_days_one_way"], o["tiel_to_gate_km"], o["tiel_to_gate_km"] / KM_DAY,
        o["tiel_to_gate_km"] / KM_DAY + o["auto_days_one_way"], (o["tiel_to_gate_km"] / KM_DAY + o["auto_days_one_way"]) * 2 / 60))
P("\n- 가장 가까운 아퀴타니아 도시 / 식료품을 파는 가장 가까운 도시(직선): " + "; ".join("%s: %s %d km / %s %d km" % (
    o["ko"], cities[o["nearest_aquitania"]]["ko"], o["nearest_aquitania_km"], cities[o["nearest_food_city"]]["ko"], o["nearest_food_km"]) for o in outposts))
P("- 가는 직선이 지나는 지형(km): " + "; ".join("%s: %s" % (o["ko"], ", ".join("%s %d" % kv for kv in o["line_km"].items())) for o in outposts))
P("\n### 식량 (거점은 식료품을 팔지 않는다 — 확정. 가까운 도시에서 왕복치를 싣고 간다고 셈)\n")
P("식: 하루 먹는 양 = (사람 1 + 말 × 2) ÷ 30. 왕복 일수 = 편도 × 2. 짐칸 = 말 × 4 + 마차 × 10.\n")
P("| 거점 | 이동 | 왕복 일수 | 시작 일행 (말 5, 20칸) | 말 20 + 마차 5 (130칸) | 말 100 + 마차 25 (650칸) |")
P("|---|---|---:|---|---|---|")
parties = [(5, 0), (20, 5), (100, 25)]
for o in outposts:
    for label, days in (("자동", o["auto_days_one_way"] * 2), ("직접", o["manual_days_one_way"] * 2)):
        cells = []
        for horses, wagons in parties:
            eat = (1 + horses * 2) / 30 * days
            cargo = horses * 4 + wagons * 10
            cells.append("%.1f개, 짐칸의 %d%%%s" % (eat, round(eat / cargo * 100), " (못 감)" if eat > cargo else ""))
        P("| %s | %s | %.0f | %s |" % (o["ko"], label, days, " | ".join(cells)))
P("\n### 공급량과 짐칸\n")
total_supply = sum(sum(o["sells"].values()) for o in outposts)
P("- 한 번 공급량 합계(3곳): %d개. 거점 한 곳은 %s개 — 모두 100개 미만(확정 조건)." % (total_supply, "·".join(str(sum(o["sells"].values())) for o in outposts)))
val = sum(v * GOODS[k]["base"] for o in outposts for k, v in o["sells"].items())
P("- 기준가로 친 값: %s원 (마물 가죽 %d, 마물 약재 %d). 한 해(공급 %d번): %s원." % (format(val, ","), GOODS["monster"]["base"], GOODS["monster_drug"]["base"],
                                                                 360 // SUPPLY_PERIOD_DAYS, format(val * (360 // SUPPLY_PERIOD_DAYS), ",")))
for horses, wagons in parties:
    cargo = horses * 4 + wagons * 10
    P("- 짐칸 %d칸 일행: 3곳 공급량 전부(%d개)는 짐칸의 %d%%." % (cargo, total_supply, round(total_supply / cargo * 100)))
enc = DATA["encounters"]
P("- 오프라인 확률 조우(위험도 높음, 하루 %.0f%%): 편도 %s일이면 평균 %s번 만난다. 출현 비율 소형 %d%%·중형 %d%%·대형 %d%%." % (
    enc["chance_per_day"]["high"] * 100, "·".join("%.0f" % o["auto_days_one_way"] for o in outposts),
    "·".join("%.1f" % (o["auto_days_one_way"] * enc["chance_per_day"]["high"]) for o in outposts),
    enc["tier_weights"]["high"]["small"] * 100, enc["tier_weights"]["high"]["medium"] * 100, enc["tier_weights"]["high"]["large"] * 100))

(HERE / "verify.md").write_text("\n".join(L) + "\n", encoding="utf-8")

# ── 그림 ──
COL = {wl.PLAIN: (196, 204, 140), wl.FOREST: (92, 140, 84), wl.MOUNTAIN: (150, 126, 104), wl.DESERT: (226, 198, 132),
       wl.TUNDRA: (214, 224, 228), wl.WILD: (120, 96, 130), wl.LAKE: (92, 150, 210), wl.SEA: (52, 92, 140)}
SC = {"tiel_empire": (242, 239, 230), "aquitania": (122, 79, 176), "ska": (126, 200, 240), "north_duchy": (70, 110, 190), "morkia": (214, 150, 96),
      "abus": (196, 150, 40), "ne_a": (40, 150, 150), "ne_b": (30, 110, 120), "ne_c": (90, 180, 170),
      "east_a": (230, 90, 70), "east_b": (240, 140, 50), "east_c": (200, 60, 110), "east_d": (250, 180, 80), "east_e": (170, 60, 60), "east_f": (240, 120, 150),
      "south_a": (140, 90, 40), "south_b": (190, 120, 60), "south_c": (110, 70, 30), "south_d": (170, 140, 70), "south_e": (130, 110, 50)}
img = np.zeros((wl.H, wl.W, 3), np.float32)
for b, col in COL.items():
    img[biome2 == b] = col
owner_state = np.zeros((wl.H, wl.W), np.int16)
st_ids = list(STATE_KO)
tint = np.zeros((wl.H, wl.W, 3), np.float32)
for k, cid in enumerate(ids):
    m = dist == k + 1
    s = cities[cid]["realm"]
    owner_state[m] = st_ids.index(s) + 1
    tint[m] = SC[s]
land_owned = (dist > 0) & ~np.isin(biome2, [wl.LAKE, wl.SEA])
img[land_owned] = img[land_owned] * 0.62 + tint[land_owned] * 0.38
st3 = np.ones((3, 3), bool)
db = ((dist != np.roll(dist, 1, 0)) | (dist != np.roll(dist, 1, 1))) & (dist > 0)
img[db] = img[db] * 0.55
sb = ndi.binary_dilation((owner_state != np.roll(owner_state, 1, 0)) | (owner_state != np.roll(owner_state, 1, 1)), st3) & (owner_state > 0)
img[sb] = (25, 25, 25)
ys, xs = np.nonzero(biome2 != wl.SEA)
x0, x1, y0, y1 = max(0, xs.min() - 30), min(wl.W, xs.max() + 30), max(0, ys.min() - 30), min(wl.H, ys.max() + 30)
S = 2
im = Image.fromarray(img[y0:y1, x0:x1].astype(np.uint8)).resize(((x1 - x0) * S, (y1 - y0) * S), Image.NEAREST)
d = ImageDraw.Draw(im)
fnt = ImageFont.truetype("C:/Windows/Fonts/malgunbd.ttf", 15)
fnt_s = ImageFont.truetype("C:/Windows/Fonts/malgun.ttf", 13)
fnt_b = ImageFont.truetype("C:/Windows/Fonts/malgunbd.ttf", 30)
fnt_m = ImageFont.truetype("C:/Windows/Fonts/malgunbd.ttf", 22)


def scr(x, z):
    i, j = (x - wl.ox) * wl.den, (z - wl.oz) * wl.den
    return (i - x0) * S, (j - y0) * S


for (a, b) in existing_roads:
    bends = DATA["map"]["roads"].get(a + "|" + b)
    pts = [DATA["map"]["cities"][a]] + (bends or []) + [DATA["map"]["cities"][b]]
    d.line([scr(*p) for p in pts], fill=(70, 60, 50), width=3)
RC = {"보통": (255, 240, 120), "산길": (255, 140, 60), "사막길": (255, 255, 255)}
for (a, b), r in new_roads.items():
    d.line([scr(*p) for p in road_pts(a, b)], fill=RC[r["kind"]], width=2)
for p in patches:
    X, Y = scr(p["x"], p["z"])
    rr = p["r_km"] * wl.den * S + 5
    if p["kind"] == "오아시스":
        d.ellipse((X - rr + 3, Y - rr + 3, X + rr - 3, Y + rr - 3), fill=COL[wl.LAKE])
    d.ellipse((X - rr, Y - rr, X + rr, Y + rr), outline=(255, 0, 200), width=3)
X, Y = scr(NORTH_LAKE["x"], NORTH_LAKE["z"])
rx_, rz_ = NORTH_LAKE["rx"] * wl.den * S + 5, NORTH_LAKE["rz"] * wl.den * S + 5
d.ellipse((X - rx_, Y - rz_, X + rx_, Y + rz_), outline=(255, 0, 200), width=3)
for cid in ids:
    c = cities[cid]
    X, Y = scr(c["x"], c["z"])
    r = 9 if c["capital"] else (7 if c["pop"] >= 1000 else 5)
    if c["status"] == "초안":
        d.ellipse((X - r, Y - r, X + r, Y + r), fill=SC[c["realm"]], outline=(0, 0, 0), width=2)
    else:
        d.rectangle((X - r, Y - r, X + r, Y + r), fill=SC[c["realm"]], outline=(0, 0, 0), width=2)
    if info1[cid]["lakeside"]:
        d.ellipse((X - r - 4, Y - r - 4, X + r + 4, Y + r + 4), outline=(40, 120, 255), width=2)
    d.text((X + r + 3, Y - 10), c["ko"], font=fnt if c["status"] == "초안" else fnt_s, fill=(255, 255, 255), stroke_width=3, stroke_fill=(0, 0, 0))
for o in outposts:
    X, Y = scr(o["x"], o["z"])
    d.polygon([(X, Y - 11), (X - 10, Y + 8), (X + 10, Y + 8)], fill=(255, 60, 60), outline=(0, 0, 0))
    d.text((X + 12, Y - 10), o["ko"] + " (거점)", font=fnt, fill=(255, 200, 200), stroke_width=3, stroke_fill=(0, 0, 0))
    gx, gy = scr(cities[o["gate"]]["x"], cities[o["gate"]]["z"])
    for t in np.linspace(0, 1, 40)[::2]:
        ax, ay = X + (gx - X) * t, Y + (gy - Y) * t
        bx, by = X + (gx - X) * min(1, t + 0.012), Y + (gy - Y) * min(1, t + 0.012)
        d.line([(ax, ay), (bx, by)], fill=(255, 90, 90), width=2)
labels = [("티엘 제국", (60, -60)), ("아퀴타니아", (-560, 60)), ("북부 공국", (-120, -770)), ("스카 왕국", (-180, -1010)), ("북동 소국들", (1000, -920)),
          ("호수 동부 소국들", (1080, -110)), ("모르키아", (-420, 600)), ("아부스", (150, 570)), ("남부 소국들", (700, 760)), ("마물의 땅", (-1080, -330)),
          ("동호", (545, 0))]
for text, (x, z) in labels:
    X, Y = scr(x, z)
    w = d.textlength(text, font=fnt_m)
    d.text((X - w / 2, Y - 14), text, font=fnt_m, fill=(255, 245, 200), stroke_width=4, stroke_fill=(20, 20, 20))
d.text((20, 14), "도시 100개 세계 초안 (2026-12-19, 자리·이름·나라 묶음 모두 초안)", font=fnt_b, fill=(255, 255, 255), stroke_width=4, stroke_fill=(0, 0, 0))
lx, ly = 20, 62
for txt in ["네모 = 지금 있는 28곳 / 동그라미 = 새 72곳(큰 동그라미는 시작 인구 1,000) / 빨간 세모 = 마물의 땅 거점 3곳(100에 안 넣음)",
            "굵은 검은 선 = 나라(소국) 경계, 가는 선 = 관할구역 / 파란 테 = 호숫가 도시 / 분홍 테 = 새로 넣을 북부 호수·작은 숲·산·오아시스",
            "길: 짙은 갈색 = 지금 길 36개, 노랑 = 새 보통 길, 주황 = 새 산길, 하양 = 새 사막길, 빨간 점선 = 거점 가는 길(길 없음)"]:
    d.text((lx, ly), txt, font=fnt, fill=(255, 255, 255), stroke_width=3, stroke_fill=(0, 0, 0))
    ly += 22
for b in (wl.PLAIN, wl.FOREST, wl.MOUNTAIN, wl.DESERT, wl.TUNDRA, wl.WILD, wl.LAKE):
    d.rectangle((lx, ly + 4, lx + 18, ly + 18), fill=COL[b], outline=(0, 0, 0))
    d.text((lx + 24, ly), wl.KO[b], font=fnt, fill=(255, 255, 255), stroke_width=3, stroke_fill=(0, 0, 0))
    lx += 95
im.save(HERE / "map_draft.png")
print("cities", len(ids), "new roads", len(new_roads), "patches", len(patches), "errors", len(errors), "image", im.size)
print("min pair", min_pair)
print("mismatch now", {cities[k]["ko"]: v for k, v in mismatch_now.items()})
print("lake", NORTH_LAKE, [cities[c]["ko"] for c in lake_cities])
print("food strict fail", [cities[c]["ko"] for c in food_strict_fail])
print("food wide fail", [cities[c]["ko"] for c in food_wide_fail])
print("few primary", few_primary, "near other", near_other, "existing_close", existing_close, "moved", moved)
print("ERRORS", errors)
