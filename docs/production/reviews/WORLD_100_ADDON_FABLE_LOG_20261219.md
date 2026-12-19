[2m│[0m [1mC:\Users\wlgml\AppData\Local\hermes\profiles\ubb34-uc5ed-ud074-ub85c-ub4dc\cache\scratch\addon\inspect1.py[0m
[2m│[0m [38;2;139;134;130m@@ -0,0 +1,17 @@[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+import json, sys, io[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+sys.stdout = io.TextIOWrapper(sys.stdout.buffer, encoding='utf-8')[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+B = 'D:/project/muyeok-main/docs/production/research/world-100-20261219/'[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+d = json.load(open(B + 'cities_draft.json', encoding='utf-8'))[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+print(type(d).__name__)[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+if isinstance(d, dict):[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    for k, v in d.items():[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+        if isinstance(v, list):[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+            print('LIST', k, len(v))[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+            for x in v[:2]:[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+                print('   ', json.dumps(x, ensure_ascii=False)[:1800])[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+        elif isinstance(v, dict):[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+            print('DICT', k, len(v), list(v.keys())[:40])[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+            for kk in list(v.keys())[:2]:[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+                print('   ', kk, json.dumps(v[kk], ensure_ascii=False)[:1800])[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+        else:[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+            print('VAL', k, str(v)[:300])[0m
[2m│[0m [1mC:\Users\wlgml\AppData\Local\hermes\profiles\ubb34-uc5ed-ud074-ub85c-ub4dc\cache\scratch\addon\inspect2.py[0m
[2m│[0m [38;2;139;134;130m@@ -0,0 +1,21 @@[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+import json, sys, io[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+sys.stdout = io.TextIOWrapper(sys.stdout.buffer, encoding='utf-8')[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+p = json.load(open('D:/project/muyeok-main/balance-data/p0_economy.json', encoding='utf-8'))[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+print(list(p.keys()))[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+for k, v in p.items():[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    if isinstance(v, list):[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+        print('LIST', k, len(v)); print('   ', json.dumps(v[:3], ensure_ascii=False)[:1500])[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    elif isinstance(v, dict):[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+        print('DICT', k, len(v), list(v.keys())[:60])[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+        for kk in list(v.keys())[:2]:[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+            print('   ', kk, json.dumps(v[kk], ensure_ascii=False)[:900])[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    else:[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+        print('VAL', k, str(v)[:200])[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+print('---- goods')[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+g = p.get('goods')[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+if isinstance(g, dict):[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    for k, v in g.items(): print(k, json.dumps(v, ensure_ascii=False))[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+else:[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    for v in g: print(json.dumps(v, ensure_ascii=False))[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+print('---- processing')[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+print(json.dumps(p.get('processing'), ensure_ascii=False, indent=0)[:6000])[0m
[2m│[0m [1mC:\Users\wlgml\AppData\Local\hermes\profiles\ubb34-uc5ed-ud074-ub85c-ub4dc\cache\scratch\addon\inspect3.py[0m
[2m│[0m [38;2;139;134;130m@@ -0,0 +1,28 @@[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+import json, sys, io[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+sys.stdout = io.TextIOWrapper(sys.stdout.buffer, encoding='utf-8')[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+p = json.load(open('D:/project/muyeok-main/balance-data/p0_economy.json', encoding='utf-8'))[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+for k in ['population', 'war_cycle', 'encounters', 'travel', 'facilities', 'mountain_routes', 'desert_routes', 'realms', 'foreign_trade']:[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    print('====', k)[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    s = json.dumps(p[k], ensure_ascii=False)[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    print(s[:5000])[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+print('==== transport.horse_stock')[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+print(json.dumps(p['transport'].get('horse_stock'), ensure_ascii=False)[:2500])[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+print('==== price_model.national_events')[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+print(json.dumps(p['price_model'].get('national_events'), ensure_ascii=False)[:2500])[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+B = 'D:/project/muyeok-main/docs/production/research/'[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+d = json.load(open(B + 'world-100-20261219/cities_draft.json', encoding='utf-8'))[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+print('==== outposts'); print(json.dumps(d['outposts'], ensure_ascii=False))[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+print('==== north_lake'); print(json.dumps(d['north_lake'], ensure_ascii=False))[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+print('==== patches'); print(json.dumps(d['terrain_patches'], ensure_ascii=False)[:3000])[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+print('==== new_goods'); print(json.dumps(d['new_goods'], ensure_ascii=False))[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+print('==== terrain_goods_table'); print(json.dumps(d['terrain_goods_table'], ensure_ascii=False))[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+print('==== realms'); print(json.dumps(d['realms'], ensure_ascii=False))[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+print('==== comment'); print(d['_comment'])[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+for c in d['cities']:[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    if c['id'] in ('hvidborg', 'granlund', 'fjeldby', 'beaumarche', 'nakhla', 'bir_safra', 'qantara', 'tell_abyad', 'torburg'):[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+        print(json.dumps(c, ensure_ascii=False))[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+t = json.load(open(B + 'terrain-tiles-20261219/tile_map.json', encoding='utf-8'))[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+print('==== tile_map.json', type(t).__name__, list(t.keys())[:30] if isinstance(t, dict) else len(t))[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+if isinstance(t, dict):[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    for k, v in t.items():[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+        print(k, type(v).__name__, (len(v) if hasattr(v, '__len__') else v), json.dumps(v, ensure_ascii=False)[:400])[0m
[2m│[0m [1mC:\Users\wlgml\AppData\Local\hermes\profiles\ubb34-uc5ed-ud074-ub85c-ub4dc\cache\scratch\addon\analysis_a.py[0m
[2m│[0m [38;2;139;134;130m@@ -0,0 +1,284 @@[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+# -*- coding: utf-8 -*-[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+"""도시 100곳 추가 기획용 검산 (읽기 전용). 저장소 파일은 고치지 않는다."""[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+import json, sys, io, heapq, itertools, statistics[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+from collections import defaultdict, Counter[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+sys.stdout = io.TextIOWrapper(sys.stdout.buffer, encoding='utf-8')[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+R = 'D:/project/muyeok-main/'[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+B = R + 'docs/production/research/world-100-20261219/'[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+d = json.load(open(B + 'cities_draft.json', encoding='utf-8'))[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+v2 = json.load(open(B + 'names_v2.json', encoding='utf-8'))[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+v3 = json.load(open(B + 'names_v3.json', encoding='utf-8'))[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+cap = json.load(open(B + 'capitals.json', encoding='utf-8'))[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+p = json.load(open(R + 'balance-data/p0_economy.json', encoding='utf-8'))[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+C = {c['id']: c for c in d['cities']}[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+def nm(i):[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    if i == 'beaumarche': return '캉트'[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    if i == 'hvidborg': return '노데'[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    if i in v3['cities']: return v3['cities'][i]['ko'][0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    if i in v3['reverted_not_famous']: return v3['reverted_not_famous'][i]['ko'][0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    if i in v2['cities']: return v2['cities'][i]['ko'][0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    return C[i]['ko'][0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+def rn(r):[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    if r in v2['realms']: return v2['realms'][r]['ko'][0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    return d['realms'][r]['ko'][0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+CAP = dict(cap); CAP['north_duchy'] = 'hvidborg'   # 사용자 2차: 노데(옛 비드보르)가 북부 공국 수도[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+caps = set(CAP.values())[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+G = dict(p['goods'])[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+for k, v in d['new_goods'].items():[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    G[k] = {'ko': v['ko'], 'class': v['cls'], 'base': None}[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+CAT = {}[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+for cat, cl in {1: '식료품 조미료 가축 의약품 잡화', 2: '주류 섬유 직물 공업품 기호품', 3: '염료 광석 무기류 총포류 미술품 공예품', 4: '향신료 귀금속 향료 보석'}.items():[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    for c in cl.split(): CAT[c] = cat[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+def gk(g): return G[g]['ko'][0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+PROC = {k: v for k, v in p['processing'].items() if k != '_comment'}[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+def inputs(g):[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    if g in PROC:[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+        v = PROC[g][0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+        return [v['input']] if 'input' in v else [x['input'] for x in v['inputs']][0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    return {'dried_fish': ['fish'], 'sugar': ['sugarcane'], 'rum': ['sugar']}.get(g, [])[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+# ---- 길 그물[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+E = {}[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+mt = {frozenset(x) for x in p['mountain_routes']}; ds = {frozenset(x) for x in p['desert_routes']}[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+for a, b, km in p['routes_km']:[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    k = frozenset((a, b)); E[k] = dict(km=km, kind='산길' if k in mt else '사막길' if k in ds else '보통', new=False)[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+for r in d['new_roads']:[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    E[frozenset((r['a'], r['b']))] = dict(km=r['km'], kind=r['kind'], new=True)[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+adj = defaultdict(dict)[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+for k, v in E.items():[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    a, b = tuple(k); adj[a][b] = v['km']; adj[b][a] = v['km'][0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+ids = list(C)[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+print('도시', len(ids), '길', len(E), '기존', sum(1 for v in E.values() if not v['new']), '새', sum(1 for v in E.values() if v['new']))[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+def dijk(s, skip_edge=None, skip_node=None):[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    D = {s: 0.0}; P = {s: None}; H = {s: 0}; pq = [(0.0, s)][0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    while pq:[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+        dd, u = heapq.heappop(pq)[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+        if dd > D[u]: continue[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+        for w, km in adj[u].items():[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+            if skip_node and w == skip_node: continue[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+            if skip_edge and frozenset((u, w)) == skip_edge: continue[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+            nd = dd + km[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+            if nd < D.get(w, 1e18):[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+                D[w] = nd; P[w] = u; H[w] = H[u] + 1; heapq.heappush(pq, (nd, w))[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    return D, P, H[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+APD = {}; APP = {}; APH = {}[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+for s in ids: APD[s], APP[s], APH[s] = dijk(s)[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+assert all(len(APD[s]) == 100 for s in ids)[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+prod = {i: list(C[i]['primary']) + list(C[i]['processed']) for i in ids}[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+makers = defaultdict(list)[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+for i in ids:[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    for g in prod[i]: makers[g].append(i)[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+unknown = [g for g in makers if g not in G][0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+print('모르는 품목', unknown)[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+print('\n== A1 도시당 교역품 수 (9차 답 반영 뒤) ==')[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+cnt = Counter(len(prod[i]) for i in ids); print(sorted(cnt.items()))[0m
[2m│[0m [38;2;139;134;130m… diff 206줄 생략됨 (추가 파일/섹션 1개 포함)[0m
[2m│[0m [1mC:\Users\wlgml\AppData\Local\hermes\profiles\ubb34-uc5ed-ud074-ub85c-ub4dc\cache\scratch\addon\analysis_b.py[0m
[2m│[0m [38;2;139;134;130m@@ -0,0 +1,81 @@[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+# -*- coding: utf-8 -*-[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+"""래스터 검산 (읽기 전용): 지역 넓이, 마물 땅까지 거리, 호수 건너는 선."""[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+import sys, io, json, math[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+sys.stdout = io.TextIOWrapper(sys.stdout.buffer, encoding='utf-8')[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+sys.path.insert(0, 'D:/project/muyeok-main/docs/production/research/world-100-20261219')[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+import numpy as np[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+from scipy import ndimage as ndi[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+import w100lib as w[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+B = 'D:/project/muyeok-main/docs/production/research/world-100-20261219/'[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+d = json.load(open(B + 'cities_draft.json', encoding='utf-8'))[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+names = json.load(open('graph_out.json', encoding='utf-8'))['names'][0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+C = {c['id']: c for c in d['cities']}[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+print('래스터', w.biome.shape, '표본 km', w.KM, 'origin', w.ox, w.oz)[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+land = ~np.isin(w.biome, [w.LAKE, w.SEA])[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+print('== 구역별 넓이 (땅, km²) ==')[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+tot = 0[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+area = {}[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+for z in w.ZONES:[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    m = w.zone_mask(z) & land[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    a = float(m.sum() * w.KM2); area[z] = a; tot += a[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    bio = {w.KO[t]: int((m & (w.biome == t)).sum() * w.KM2) for t in range(8) if (m & (w.biome == t)).any()}[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    print(f'  {w.ZONE_KO[z]}: {a:,.0f}  {bio}')[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+known = np.zeros_like(land)[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+for z in w.ZONES: known |= w.zone_mask(z)[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+rest = land & ~known[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+print(f'  어느 구역도 아닌 땅: {rest.sum() * w.KM2:,.0f}', {int(v): int(c * w.KM2) for v, c in zip(*np.unique(w.realm_raster[rest], return_counts=True))} if rest.any() else '')[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+print(f'  땅 합계: {land.sum() * w.KM2:,.0f}, 호수 {(w.biome == w.LAKE).sum() * w.KM2:,.0f}')[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+print('  땅 전체에서 지형별:', {w.KO[t]: int((land & (w.biome == t)).sum() * w.KM2) for t in range(8) if (land & (w.biome == t)).any()})[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+print('== 무작위(넓이 비례)로 채집 애셋을 뿌릴 때 기대 개수 ==')[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+ncity = {'empire': 24, 'aquitania': 9, 'morkia': 3, 'north_duchy': 6, 'ska': 8, 'abus': 4, 'ne': 9, 'east': 22, 'south': 15, 'wild': 0}[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+for z in w.ZONES:[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    sh = area[z] / tot[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    print(f'  {w.ZONE_KO[z]}: 넓이 {sh * 100:4.1f}%, 동 {sh * 100:5.1f} 은 {sh * 20:4.1f} 금 {sh * 5:4.2f}, 도시 {ncity[z]} → 도시 한 곳당 동 {(sh * 100 / ncity[z]) if ncity[z] else float("nan"):.2f}')[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+# 마물 땅까지 거리[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+wild = (w.biome == w.WILD) | w.zone_mask('wild')[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+dt = ndi.distance_transform_edt(~wild) * w.KM[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+print('== 마물 땅(지형 또는 주인 없는 서쪽 땅)까지 거리 km: 가까운 도시 ==')[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+cd = {}[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+for i, c in C.items():[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    x, y = w.px(c['x'], c['z']); cd[i] = float(dt[y, x])[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+for i in sorted(cd, key=cd.get)[:22]:[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    print(f"  {names[i]} ({C[i]['realm_ko'][:6]}) {cd[i]:.0f}km, 관할 안 마물 땅 {C[i]['terrain_km2'].get('마물 땅', 0):,}km²")[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+# 길(직선)에서 마물 땅까지 최소 거리[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+p = json.load(open('D:/project/muyeok-main/balance-data/p0_economy.json', encoding='utf-8'))[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+roads = [(a, b, 'old') for a, b, _ in p['routes_km']] + [(r['a'], r['b'], r['kind']) for r in d['new_roads']][0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+risk = p['encounters']['road_risk'][0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+def seg_min(a, b):[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    n = 60; best = 1e9[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    for t in np.linspace(0, 1, n):[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+        x = C[a]['x'] + (C[b]['x'] - C[a]['x']) * t; z = C[a]['z'] + (C[b]['z'] - C[a]['z']) * t[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+        i, j = w.px(x, z); best = min(best, float(dt[j, i]))[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    return best[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+print('== 길에서 마물 땅까지 최소 거리 (직선 기준) ==')[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+rd = [][0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+for a, b, k in roads:[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    m = seg_min(a, b); old = risk.get(f'{a}|{b}') or risk.get(f'{b}|{a}')[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    rd.append((m, a, b, k, old))[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+for th in (30, 60, 100, 150):[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    print(f'  {th}km 안을 지나는 길: 전체 {sum(1 for x in rd if x[0] <= th)}, 새 길 {sum(1 for x in rd if x[0] <= th and x[3] != "old")}')[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+for m, a, b, k, old in sorted(rd)[:34]:[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    print(f"  {names[a]}–{names[b]} {m:.0f}km {k} 지금 위험도 {old}")[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+print('  지금 높음인 길의 거리:', sorted(round(m) for m, a, b, k, old in rd if old == 'high'))[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+print('  새 길 종류:', {k: sum(1 for x in rd if x[3] == k) for k in ('보통', '산길', '사막길')})[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+json.dump([(a, b, m) for m, a, b, k, old in rd], open('road_wild.json', 'w'))[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+# 호수 건너는 선[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+print('== 호수를 건너는 직선의 지형별 km ==')[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+pairs = [('seeheim', 'jeziorsk'), ('salzbrueck', 'jeziorsk'), ('suedufer', 'jeziorsk'), ('holzhafen', 'jeziorsk'), ('seeheim', 'rybnik'), ('suedufer', 'krasnobrzeg'), ('holzhafen', 'rybnik'), ('salzbrueck', 'krasnobrzeg'), ('holzhafen', 'przystan'), ('suedufer', 'qantara'), ('salzbrueck', 'rybnik'), ('seeheim', 'krasnobrzeg'), ('seeheim', 'przystan')][0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+for a, b in pairs:[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    lb = w.line_biomes((C[a]['x'], C[a]['z']), (C[b]['x'], C[b]['z']))[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    print(f"  {names[a]}–{names[b]}: " + ', '.join(f'{k} {v:.0f}' for k, v in lb.items()))[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+lake = w.biome == w.LAKE[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+lab, n = ndi.label(lake)[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+sizes = ndi.sum(lake, lab, range(1, n + 1)) * w.KM2[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+print('  호수 덩어리 넓이:', sorted((int(s) for s in sizes), reverse=True)[:5])[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+ys, xs = np.nonzero(lab == (int(np.argmax(sizes)) + 1))[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+print(f'  큰 호수 범위: x {xs.min() / w.den + w.ox:.0f}~{xs.max() / w.den + w.ox:.0f} km, z {ys.min() / w.den + w.oz:.0f}~{ys.max() / w.den + w.oz:.0f} km')[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+# 거점 둘레[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+print('== 거점 ==')[0m
[2m│[0m [38;2;139;134;130m… diff 3줄 생략됨 (추가 파일/섹션 1개 포함)[0m
[2m│[0m [1mC:\Users\wlgml\AppData\Local\hermes\profiles\ubb34-uc5ed-ud074-ub85c-ub4dc\cache\scratch\addon\analysis_c.py[0m
[2m│[0m [38;2;139;134;130m@@ -0,0 +1,140 @@[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+# -*- coding: utf-8 -*-[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+"""마지막 검산: 배, 인구 성장, 길 사이 중심성, 마물 품목 값 비율, 국경 도시, 생선 신선도."""[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+import json, sys, io, heapq, math, statistics[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+from collections import defaultdict, Counter[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+sys.stdout = io.TextIOWrapper(sys.stdout.buffer, encoding='utf-8')[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+R = 'D:/project/muyeok-main/'[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+B = R + 'docs/production/research/world-100-20261219/'[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+d = json.load(open(B + 'cities_draft.json', encoding='utf-8'))[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+p = json.load(open(R + 'balance-data/p0_economy.json', encoding='utf-8'))[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+names = json.load(open('graph_out.json', encoding='utf-8'))['names'][0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+C = {c['id']: c for c in d['cities']}[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+ids = list(C)[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+E = {}[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+mt = {frozenset(x) for x in p['mountain_routes']}; ds = {frozenset(x) for x in p['desert_routes']}[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+for a, b, km in p['routes_km']:[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    k = frozenset((a, b)); E[k] = dict(km=km, kind='산길' if k in mt else '사막길' if k in ds else '보통', new=False)[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+for r in d['new_roads']:[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    E[frozenset((r['a'], r['b']))] = dict(km=r['km'], kind=r['kind'], new=True)[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+adj = defaultdict(dict)[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+for k, v in E.items():[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    a, b = tuple(k); adj[a][b] = v['km']; adj[b][a] = v['km'][0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+def dijk(s):[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    D = {s: 0.0}; P = {s: None}; pq = [(0.0, s)][0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    while pq:[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+        dd, u = heapq.heappop(pq)[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+        if dd > D[u]: continue[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+        for w, km in adj[u].items():[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+            if dd + km < D.get(w, 1e18):[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+                D[w] = dd + km; P[w] = u; heapq.heappush(pq, (D[w], w))[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    return D, P[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+APD = {}; APP = {}[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+for s in ids: APD[s], APP[s] = dijk(s)[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+print('== C1 배로 큰 호수 건너기 (직접 몰기 하루 50km 기준, 호수 = 50 × 배 배율, 물가까지 땅은 길 없음 ×0.5 = 25km/일) ==')[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+lake = {('seeheim', 'jeziorsk'): (60, 172), ('suedufer', 'jeziorsk'): (62, 206), ('holzhafen', 'jeziorsk'): (132, 250), ('seeheim', 'rybnik'): (72, 201), ('suedufer', 'krasnobrzeg'): (64, 141), ('holzhafen', 'rybnik'): (92, 165), ('salzbrueck', 'jeziorsk'): (140, 171), ('suedufer', 'qantara'): (132, 112)}[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+for (a, b), (land, water) in lake.items():[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    road = APD[a][b][0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    row = [f'길 {road:.0f}km = {road / 50:.1f}일'][0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    for nm_, m in (('배 없음 0.25', 0.25), ('코그 0.5', 0.5), ('카락 1', 1.0), ('클리퍼 2', 2.0)):[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+        t = land / 25 + water / (50 * m)[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+        row.append(f'{nm_}: {t:.1f}일')[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    print(f'  {names[a]}–{names[b]} (땅 {land} + 호수 {water}km): ' + ' / '.join(row))[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+print('== C2 인구가 10배 되는 데 걸리는 시간 (월 성장률) ==')[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+for g in (0.005, 0.02):[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    m = math.log(10) / math.log(1 + g)[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    print(f'  월 +{g * 100:.1f}%: {m:.1f}개월 = 게임 {m / 12:.1f}년 = 현실 {m:.0f}시간 ({m / 24:.1f}일)')[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+print('  탭 하루 수요 = 100 × (1 + log10(인구 ÷ 열리는 인구)):')[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+for pop in (100, 1000, 10000, 100000):[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    row = [][0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    for cat, op in ((1, 100), (2, 1000), (3, 10000), (4, 100000)):[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+        row.append(f'카테고리 {cat}: {100 * (1 + math.log10(pop / op)):.0f}' if pop >= op else f'카테고리 {cat}: 없음')[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    print(f'    인구 {pop:,}: ' + ', '.join(row))[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+E_ = lambda pop: min(pop, 100 * math.sqrt(pop))[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+print('  시장 인구 E = min(인구, 100×√인구):', {pop: round(E_(pop)) for pop in (100, 1000, 10000, 100000)})[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+print('== C3 길 사이 중심성 (최단 길이 지나는 도시 쌍 비율) ==')[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+eb = Counter()[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+for s in ids:[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    for t in ids:[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+        if s >= t: continue[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+        u = t[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+        while APP[s][u] is not None:[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+            eb[frozenset((u, APP[s][u]))] += 1; u = APP[s][u][0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+tot = 4950[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+for k, v in eb.most_common(16):[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    a, b = tuple(k); cross = C[a]['realm'] != C[b]['realm'][0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    print(f"  {names[a]}–{names[b]} {E[k]['km']:.0f}km {E[k]['kind']} {'국경' if cross else ''}: {v} ({v / tot * 100:.1f}%)")[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+print('  산길 상위:')[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+for k, v in [(k, v) for k, v in eb.most_common() if E[k]['kind'] == '산길'][:8]:[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    a, b = tuple(k); print(f"    {names[a]}–{names[b]} {E[k]['km']:.0f}km {'국경' if C[a]['realm'] != C[b]['realm'] else ''}: {v} ({v / tot * 100:.1f}%)")[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+print('  사막길 상위:')[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+for k, v in [(k, v) for k, v in eb.most_common() if E[k]['kind'] == '사막길'][:6]:[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    a, b = tuple(k); print(f"    {names[a]}–{names[b]} {E[k]['km']:.0f}km {'국경' if C[a]['realm'] != C[b]['realm'] else ''}: {v} ({v / tot * 100:.1f}%)")[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+unused = [k for k in E if eb[k] == 0][0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+print('  어떤 최단 길에도 안 쓰이는 길:', len(unused))[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+print('== C4 마물 소재 값 비율 (지금 데이터) ==')[0m
[2m│[0m [38;2;139;134;130m… diff 62줄 생략됨 (추가 파일/섹션 1개 포함)[0m
[2m│[0m [1mC:\Users\wlgml\AppData\Local\hermes\profiles\ubb34-uc5ed-ud074-ub85c-ub4dc\cache\scratch\addon\analysis_d.py[0m
[2m│[0m [38;2;139;134;130m@@ -0,0 +1,109 @@[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+# -*- coding: utf-8 -*-[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+import json, sys, io, heapq, math, statistics[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+from collections import defaultdict, Counter[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+sys.stdout = io.TextIOWrapper(sys.stdout.buffer, encoding='utf-8')[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+R = 'D:/project/muyeok-main/'[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+B = R + 'docs/production/research/world-100-20261219/'[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+d = json.load(open(B + 'cities_draft.json', encoding='utf-8'))[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+p = json.load(open(R + 'balance-data/p0_economy.json', encoding='utf-8'))[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+v2 = json.load(open(B + 'names_v2.json', encoding='utf-8'))[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+names = json.load(open('graph_out.json', encoding='utf-8'))['names'][0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+C = {c['id']: c for c in d['cities']}[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+ids = list(C)[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+cap = json.load(open(B + 'capitals.json', encoding='utf-8')); cap['north_duchy'] = 'hvidborg'[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+def rn(r): return v2['realms'][r]['ko'] if r in v2['realms'] else d['realms'][r]['ko'][0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+E = {}[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+for a, b, km in p['routes_km']: E[frozenset((a, b))] = km[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+for r in d['new_roads']: E[frozenset((r['a'], r['b']))] = r['km'][0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+adj = defaultdict(dict)[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+for k, km in E.items():[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    a, b = tuple(k); adj[a][b] = km; adj[b][a] = km[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+def dijk(s):[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    D = {s: 0.0}; H = {s: 0}; pq = [(0.0, s)][0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    while pq:[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+        dd, u = heapq.heappop(pq)[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+        if dd > D[u]: continue[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+        for w, km in adj[u].items():[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+            if dd + km < D.get(w, 1e18): D[w] = dd + km; H[w] = H[u] + 1; heapq.heappush(pq, (D[w], w))[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    return D, H[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+APD = {}; APH = {}[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+for s in ids: APD[s], APH[s] = dijk(s)[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+prod = {i: list(C[i]['primary']) + list(C[i]['processed']) for i in ids}[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+print('== D1 인구 안 (다): 큰 나라 수도 5곳 10,000, 소국 수도 14곳 1,000 ==')[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+big5 = ['beaumarche', 'hvidborg', 'skagaard', 'qasr_abus', 'azagan'][0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+pop = {i: C[i]['pop'] for i in ids}[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+print('  지금:', sorted(Counter(pop.values()).items()), '카테고리 2/3/4 수요 도시', sum(v >= 1000 for v in pop.values()), sum(v >= 10000 for v in pop.values()), sum(v >= 100000 for v in pop.values()))[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+popB = dict(pop)[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+for c in big5: popB[c] = 10000[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+print('  (나):', sorted(Counter(popB.values()).items()), sum(v >= 1000 for v in popB.values()), sum(v >= 10000 for v in popB.values()))[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+popC = dict(popB)[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+for r, c in cap.items():[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    if c not in big5 and c != 'tiel': popC[c] = max(popC[c], 1000)[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+print('  (다):', sorted(Counter(popC.values()).items()), sum(v >= 1000 for v in popC.values()), sum(v >= 10000 for v in popC.values()), sum(v >= 100000 for v in popC.values()))[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+print('  올리는 소국 수도:', [names[c] for r, c in cap.items() if c not in big5 and c != 'tiel' and pop[c] < 1000])[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+# 카테고리 3 품목 산지에서 가장 가까운 카테고리 3 수요 도시[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+cat3_goods = ['sword', 'armor', 'arquebus', 'powder', 'craft', 'furniture'][0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+for label, pp in (('지금', pop), ('(다)', popC)):[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    buyers = [i for i in ids if pp[i] >= 10000][0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    for g in cat3_goods:[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+        mk = [i for i in ids if g in prod[i]][0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+        ds = [min(APD[m][b] for b in buyers if b != m) if any(b != m for b in buyers) else None for m in mk][0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+        print(f"   {label} {p['goods'][g]['ko']}: 산지 {[names[m] for m in mk]} → 가장 가까운 카테고리 3 수요 도시까지 {[round(x) for x in ds]} km")[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+spice = [i for i in ids if 'spice' in prod[i] or 'incense' in prod[i]][0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+print('  향신료·향료 산지 도시', len(spice))[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+print('== D2 과자 ==')[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+sw = [i for i in ids if 'sweets' in prod[i]][0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+print('  지금 산지:', [names[i] for i in sw])[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+selfok = [i for i in ids if 'spice' in prod[i] and any(x in prod[i] for x in ('honey', 'sugar', 'date'))][0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+print('  단맛 재료와 향신료를 다 스스로 내는 도시:', [(names[i], C[i]['realm'], C[i]['pop'], len(prod[i]), [p['goods'].get(g, d['new_goods'].get(g))['ko'] for g in prod[i]]) for i in selfok])[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+honey = [i for i in ids if 'honey' in prod[i]][0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+sp = [i for i in ids if 'spice' in prod[i]][0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+print('  꿀 산지와 가장 가까운 향신료 산지:')[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+for i in honey:[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    s = min(sp, key=lambda s: APD[i][s]); print(f"    {names[i]} ({C[i]['group']}, 인구 {C[i]['pop']}, 교역품 {len(prod[i])}) ← {names[s]} {APD[i][s]:.0f}km {APH[i][s]}칸")[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+buyers = [i for i in ids if C[i]['pop'] >= 1000][0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+def stat(src, who):[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    dd = [min(APD[i][s] for s in src) for i in who]; return statistics.median(dd), max(dd)[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+print('  인구 1,000 이상 30곳에서 과자 산지까지: 지금 중앙 %.0f 최대 %.0f' % stat(sw, buyers))[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+for add in (['valclair', 'bab_shamal'], ['valclair'], ['bab_shamal']):[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    print(f'   + {[names[a] for a in add]}: 중앙 %.0f 최대 %.0f / 100곳 전체 중앙 %.0f 최대 %.0f' % (stat(sw + add, buyers) + stat(sw + add, ids)))[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+print('  100곳 전체 지금: 중앙 %.0f 최대 %.0f' % stat(sw, ids))[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+print('  발클레르:', [x for x in prod['valclair']], C['valclair']['pop'], '바브알샤말:', prod['bab_shamal'], C['bab_shamal']['pop'], 'tiel km', round(APD['bab_shamal']['tiel']))[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+print('== D3 맞닿은 길이가 긴 나라 쌍 ==')[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+bl = defaultdict(float); rd = Counter()[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+for i in ids:[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    for j, v in C[i]['neighbors'].items():[0m
[2m│[0m [38;2;139;134;130m… diff 31줄 생략됨 (추가 파일/섹션 1개 포함)[0m
[2m│[0m [1mC:\Users\wlgml\AppData\Local\hermes\profiles\ubb34-uc5ed-ud074-ub85c-ub4dc\cache\scratch\addon\analysis_d.py[0m
[2m│[0m [38;2;139;134;130m@@ -49,7 +49,7 @@[0m
[2m│[0m [38;2;184;134;11m     for g in cat3_goods:[0m
[2m│[0m [38;2;184;134;11m         mk = [i for i in ids if g in prod[i]][0m
[2m│[0m [38;2;184;134;11m         ds = [min(APD[m][b] for b in buyers if b != m) if any(b != m for b in buyers) else None for m in mk][0m
[2m│[0m [38;2;255;255;255;48;2;119;20;20m-        print(f"   {label} {p['goods'][g]['ko']}: 산지 {[names[m] for m in mk]} → 가장 가까운 카테고리 3 수요 도시까지 {[round(x) for x in ds]} km")[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+        print(f"   {label} {p['goods'][g]['ko']}: 산지 {[names[m] for m in mk]} → 가장 가까운 카테고리 3 수요 도시까지 {[round(x) if x is not None else '없음' for x in ds]} km")[0m
[2m│[0m [38;2;184;134;11m spice = [i for i in ids if 'spice' in prod[i] or 'incense' in prod[i]][0m
[2m│[0m [38;2;184;134;11m print('  향신료·향료 산지 도시', len(spice))[0m
[2m│[0m
[2m│[0m [1mC:\Users\wlgml\AppData\Local\hermes\profiles\ubb34-uc5ed-ud074-ub85c-ub4dc\cache\scratch\addon\analysis_e.py[0m
[2m│[0m [38;2;139;134;130m@@ -0,0 +1,51 @@[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+# -*- coding: utf-8 -*-[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+import json, sys, io, heapq, statistics, math[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+from collections import defaultdict[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+sys.stdout = io.TextIOWrapper(sys.stdout.buffer, encoding='utf-8')[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+R = 'D:/project/muyeok-main/'[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+B = R + 'docs/production/research/world-100-20261219/'[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+d = json.load(open(B + 'cities_draft.json', encoding='utf-8'))[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+p = json.load(open(R + 'balance-data/p0_economy.json', encoding='utf-8'))[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+names = json.load(open('graph_out.json', encoding='utf-8'))['names'][0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+C = {c['id']: c for c in d['cities']}; ids = list(C)[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+E = {}[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+for a, b, km in p['routes_km']: E[frozenset((a, b))] = km[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+for r in d['new_roads']: E[frozenset((r['a'], r['b']))] = r['km'][0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+adj = defaultdict(dict)[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+for k, km in E.items():[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    a, b = tuple(k); adj[a][b] = km; adj[b][a] = km[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+def dijk(s):[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    D = {s: 0.0}; pq = [(0.0, s)][0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    while pq:[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+        dd, u = heapq.heappop(pq)[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+        if dd > D[u]: continue[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+        for w, km in adj[u].items():[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+            if dd + km < D.get(w, 1e18): D[w] = dd + km; heapq.heappush(pq, (D[w], w))[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    return D[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+APD = {s: dijk(s) for s in ids}[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+prod = {i: list(C[i]['primary']) + list(C[i]['processed']) for i in ids}[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+def stat(src, who=ids):[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    dd = [min(APD[i][s] for s in src) for i in who]; return round(statistics.mean(dd)), round(statistics.median(dd)), round(max(dd))[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+df = [i for i in ids if 'dried_fish' in prod[i]][0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+print('건어물 지금 (평균, 중앙, 최대):', stat(df))[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+for add in (['zurawin'], ['suq_layl'], ['zurawin', 'suq_layl'], ['zurawin', 'ras_bahr'], ['zurawin', 'suq_layl', 'sandvig']):[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    print('  +', [names[a] for a in add], stat(df + add), [(prod[a], C[a]['pop']) for a in add])[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+sw = [i for i in ids if 'sweets' in prod[i]][0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+buyers = [i for i in ids if C[i]['pop'] >= 1000][0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+print('과자 + 캉트·바브알샤말 (인구 1,000 이상 30곳):', stat(sw + ['beaumarche', 'bab_shamal'], buyers), '/ 발클레르·바브알샤말:', stat(sw + ['valclair', 'bab_shamal'], buyers))[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+print('캉트–발클레르 길', round(APD['beaumarche']['valclair']), '발클레르–티즈랏', round(APD['valclair']['tizrat']), '캉트–티즈랏', round(APD['beaumarche']['tizrat']))[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+print('생선 없는 내륙: 크라쿠니에서 건어물 산지까지 지금', round(min(APD['gorsk'][s] for s in df)), '→ 슈체민 넣으면', round(min(APD['gorsk'][s] for s in df + ['zurawin'])))[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+print('호수 반지름 20km 넓이', round(math.pi * 400), '7km', round(math.pi * 49), '6km 칸으로 지름', round(40 / 6, 1), round(14 / 6, 1))[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+cap = json.load(open(B + 'capitals.json', encoding='utf-8')); cap['north_duchy'] = 'hvidborg'[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+print('교역품 4개인 수도(다섯째 칸이 빈 곳):', [names[c] for c in cap.values() if len(prod[c]) == 4], len([c for c in cap.values() if len(prod[c]) == 4]))[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+print('남부(사막 22곳)에서 가장 가까운 약초·가축·원목/목재·모직물 산지:')[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+south = [i for i in ids if C[i]['group'] in ('모르키아', '아부스', '남부 소국들')][0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+for g in (['herbs'], ['livestock', 'reindeer'], ['logs', 'wood', 'clay'], ['cloth', 'dyed_cloth'], ['fur', 'wool']):[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    src = [i for i in ids if any(x in prod[i] for x in g)][0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    dd = {i: min(APD[i][s] for s in src) for i in south}[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    print('  ', g, '중앙', round(statistics.median(dd.values())), '최소', round(min(dd.values())), '최대', round(max(dd.values())))[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+north = [i for i in ids if C[i]['group'] in ('스카 왕국', '북동 소국들')][0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+for g in (['herbs'], ['beer', 'wine', 'spirits', 'rum'], ['logs', 'wood', 'clay']):[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    src = [i for i in ids if any(x in prod[i] for x in g)][0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    dd = {i: min(APD[i][s] for s in src) for i in north}[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    print('  북(스카+북동 17곳)', g, '중앙', round(statistics.median(dd.values())), '최소', round(min(dd.values())), '최대', round(max(dd.values())))[0m
[2m│[0m [1mC:\Users\wlgml\AppData\Local\hermes\profiles\ubb34-uc5ed-ud074-ub85c-ub4dc\cache\scratch\addon\analysis_f.py[0m
[2m│[0m [38;2;139;134;130m@@ -0,0 +1,39 @@[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+# -*- coding: utf-8 -*-[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+import json, sys, io, heapq, statistics[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+from collections import defaultdict[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+sys.stdout = io.TextIOWrapper(sys.stdout.buffer, encoding='utf-8')[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+R = 'D:/project/muyeok-main/'[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+B = R + 'docs/production/research/world-100-20261219/'[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+d = json.load(open(B + 'cities_draft.json', encoding='utf-8'))[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+p = json.load(open(R + 'balance-data/p0_economy.json', encoding='utf-8'))[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+names = json.load(open('graph_out.json', encoding='utf-8'))['names'][0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+C = {c['id']: c for c in d['cities']}; ids = list(C)[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+E = {}[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+for a, b, km in p['routes_km']: E[frozenset((a, b))] = km[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+for r in d['new_roads']: E[frozenset((r['a'], r['b']))] = r['km'][0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+adj = defaultdict(dict)[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+for k, km in E.items():[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    a, b = tuple(k); adj[a][b] = km; adj[b][a] = km[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+def dijk(s):[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    D = {s: 0.0}; pq = [(0.0, s)][0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    while pq:[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+        dd, u = heapq.heappop(pq)[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+        if dd > D[u]: continue[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+        for w, km in adj[u].items():[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+            if dd + km < D.get(w, 1e18): D[w] = dd + km; heapq.heappush(pq, (D[w], w))[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    return D[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+APD = {s: dijk(s) for s in ids}[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+prod = {i: list(C[i]['primary']) + list(C[i]['processed']) for i in ids}[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+def stat(src, who=ids):[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    dd = [min(APD[i][s] for s in src) for i in who]; return round(statistics.mean(dd)), round(statistics.median(dd)), round(max(dd)), names[max(who, key=lambda i: min(APD[i][s] for s in src))][0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+sw = [i for i in ids if 'sweets' in prod[i]][0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+b1 = [i for i in ids if C[i]['pop'] >= 1000][0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+print('과자 지금: 30곳', stat(sw, b1), '100곳', stat(sw))[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+print('과자 + 캉트·카스르아부스: 30곳', stat(sw + ['beaumarche', 'qasr_abus'], b1), '100곳', stat(sw + ['beaumarche', 'qasr_abus']))[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+print('카스르아부스:', prod['qasr_abus'], '향신료', round(min(APD['qasr_abus'][s] for s in ids if 'spice' in prod[s])), [names[s] for s in ids if 'spice' in prod[s] and APD['qasr_abus'][s] < 300], '대추야자', round(min(APD['qasr_abus'][s] for s in ids if 'date' in prod[s])), [names[s] for s in ids if 'date' in prod[s] and APD['qasr_abus'][s] < 300], '티엘까지', round(APD['qasr_abus']['tiel']))[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+print('캉트: 꿀', round(min(APD['beaumarche'][s] for s in ids if 'honey' in prod[s])), '향신료', round(min(APD['beaumarche'][s] for s in ids if 'spice' in prod[s])), '티엘까지', round(APD['beaumarche']['tiel']))[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+print('제국 24곳에서 과자까지: 지금', stat(sw, [i for i in ids if C[i]['realm'] == 'tiel_empire']), '→', stat(sw + ['beaumarche', 'qasr_abus'], [i for i in ids if C[i]['realm'] == 'tiel_empire']))[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+df = [i for i in ids if 'dried_fish' in prod[i]][0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+print('건어물 지금', stat(df), '+ 슈체민·가데', stat(df + ['zurawin', 'suq_layl']))[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+far = [i for i in ids if min(APD[i][s] for s in ids if 'fish' in prod[s]) > 500][0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+print('생선이 500km 넘게 먼 20곳에서 건어물까지: 지금', stat(df, far), '→', stat(df + ['zurawin', 'suq_layl'], far))[0m
[2m│[0m [1mdocs\production\research\WORLD_100_ADDON_FABLE_20261219.md[0m
[2m│[0m [38;2;139;134;130m@@ -0,0 +1,419 @@[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+# 도시 100곳 지도 — 추가 기획 (Fable 5.2, 2026-12-19) — 제안[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+> 요청 (사용자): "구현은 안하지만 지금 지도에서는 만들수있잖아? fable5.2써서 더 추가할거있는지 추가기획해보라고하자"[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+>[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+> 이 문서는 **제안**이다. 내가 채운 숫자·이름·배치는 모두 **초안**이라고 적었다. 사용자가 이미 정한 것은 바꾸자고 하지 않았고, 사용자가 큰 틀만 말한 것은 4장 질문으로 돌렸다.[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+> 코드·데이터·다른 문서는 고치지 않았다. 커밋도 하지 않았다.[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+>[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+> **못 한 것**: 지도 그림 3장(`political_map.png`, `production_map.png`, `tile_map.png`)은 **눈으로 보지 못했다**(그림을 볼 도구가 없다). 아래 내용은 전부 `cities_draft.json`, `names_v2/v3.json`, `capitals.json`, `balance-data/p0_economy.json`, 지형 래스터를 python으로 계산한 것이다. 강의 자리는 데이터에 없어서 "길이 강을 건너는 곳"은 세지 못했다. 새 도시 72곳에는 생산량 값이 없어서 "얼마나 많이 나나"는 못 보고 **산지 수와 길 거리**만 봤다.[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+>[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+> 이름은 `names_v3` → `names_v2` → 초안 순서로 덮어쓴 최종 이름이다. 자주 나오는 곳: 캉트(옛 보마르셰), 노데(비드보르), 포즈단(프시스탄), 그니에즈코(리브니크), 크루슈비차(예조르스크), 팀북타(칸타라), 젠사(자발나르), 니아니(나클라), 쿠카와(텔아비아드), 은지미(자흐라), 마시브(샤르크), 바라키시(미냐), 타가자(람라), 왈라타(부르즈알리흐), 가데(수크알라일), 페사(라스알바흐르), 슈체민(주라빈), 크라쿠니(구르스크), 토르조크(모세고르), 코렐라(쇨비에르), 체르딘(하운쇠), 이스코르(외스터하운), 흘리노프(산비).[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+## 0. 한 쪽 요약 — 가장 중요한 제안 5개[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+1. **비싼 물건을 제값에 사 줄 도시가 티엘 하나뿐이다 → 나라 수도의 시작 인구를 올린다 (P1).**[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+   수요 규칙(확정)은 인구 1만 명부터 카테고리 3(무기·총포·공예·광석·염료), 10만 명부터 카테고리 4(향신료·향료·귀금속)를 산다. 지금 초안 인구는 100명 70곳, 1,000명 29곳, 10만 명 1곳(티엘)이다. 그래서 향신료·향료를 내는 남쪽 17곳, 은 4곳, 장검·갑옷·화승총·공예·가구 산지의 손님이 티엘 한 곳이다. 수도 14곳은 인구 100이고, 8개 나라는 수도보다 큰 도시가 따로 있다.[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+   초안: 큰 나라 수도 5곳(캉트·노데·스카고르·카스르아부스·아자간) 10,000명, 소국 수도 14곳 1,000명. 카테고리 3을 사는 도시가 1곳 → 6곳이 된다.[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+2. **새 길 112개에 마물 위험도가 없다 → 초안: 높음 8 · 중간 53 · 낮음 51 (P5).**[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+   마물이 어디에 얼마나 나오는지는 길 위험도로 정한다(MONSTERS 2.1). 내일 구현에 값이 필요하다. 높음 = 마물의 땅에서 150 km 안을 지나는 길, 중간 = 산길·사막길, 낮음 = 나머지.[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+3. **"마물의 ○○" 등급표 초안 (P9).** 거점 인구 단계(100 → 1,000 → 1만 → 10만)마다 한 등급씩: 마물 가죽·마물 약재 → 마물 뿔·이빨 공예 → 마정석 → 마물의 용연향. 품목 이름은 GOODS에 이미 있는 것과 사용자가 말한 용연향만 썼다. 값은 지금 데이터의 비율(같은 분류 일반품의 약 2.7배)을 그대로 늘린 초안이다. 거점을 지킬 장검은 관문에서 8~13일 거리에 있지만 화승총은 스카고르 한 곳뿐이라 세 거점 모두 편도 91~101일이다(P10).[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+4. **기호품(과자)과 건어물의 산지가 너무 적다 → 수도의 빈 다섯째 칸에 4곳 넣는다 (P2).**[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+   과자 산지는 세계에 2곳이고 인구 1,000 이상 30곳에서 가장 가까운 산지까지 중앙값이 1,344 km(54일)다. 건어물은 북부 호수 3곳뿐이다. 수도 15곳은 교역품이 4개라 다섯째 칸이 비어 있다(수도는 5개까지, 확정). 초안: 과자 → 캉트·카스르아부스, 건어물 → 슈체민·가데. 다른 도시의 품목은 빼지 않는다.[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+5. **지도 땅의 60.5%에 길 밖 규칙이 없다 → 사막·툰드라·마물 땅의 채집물 표와 속도 배율을 정한다 (P11, 질문 9·10).**[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+   길 밖 속도 배율은 숲·산·호수·강만 있고, 채집물 표도 평지·숲·산·호숫가만 있다. 100곳 지도는 사막 22.3% + 툰드라 23.3% + 마물 땅 14.9%다. 채집 애셋 동 100개를 넓이대로 뿌리면 약 60개가 표 없는 땅에 생긴다. 추천: 이미 확정한 "지형 → 1차 자원" 표를 채집물 표로 그대로 쓴다.[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+**내일 구현 전에 먼저 볼 것 (3장)**: 교역품 한도를 넘은 도시 8곳(바닷가 생선을 넣으면서 5개가 됨), 사막 호수 3곳이 데이터에 아직 오아시스로 남아 있음, `capitals.json`의 북부 공국 수도가 노데가 아니라 그란룬으로 적혀 있음, 새 72곳에 말·낙타를 파는 곳이 없음.[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+**그 밖의 발견**: 동호를 배로 건너면 길보다 최대 4.2배 빠르다(제하임–크루슈비차, 길 24.1일 → 카락선 5.8일). 배는 유저만 쓰므로 유저만의 지름길이다(P7). 길 그물은 촘촘해서 "여기만 막으면 끊기는" 고개가 없다(P6).[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+## 1. 지금 지도에서 확인한 숫자[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+### 1.1 계산 방법[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+- 길 그물: 지금 길 36개(`routes_km`) + 새 길 112개 = 148개(보통 87, 산길 25, 사막길 36, 평균 261 km). 도시 100곳이 모두 이어진다. 거리는 길을 따라간 가장 짧은 km다(하루 25 km).[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+- 교역품: 도시마다 `primary`(1차 자원) + `processed`(가공품). 9차 답(바닷가 28곳 생선, 피엘뷔 순록)이 들어간 값이다.[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+- 분류와 카테고리: `balance-data`의 `goods`와 초안의 `new_goods`(호밀·순록·건어물·사탕수수·설탕·럼주·대추야자·수박)를 그대로 썼다.[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+- 맞닿은 길이: `cities_draft.json`의 `neighbors`(관할구역끼리 맞닿은 km). 8차 답의 경계 다듬기는 그림에만 있어서 이 값은 **다듬기 전**이다.[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+- 넓이와 마물 땅까지 거리: 지형 래스터(`game/map3d/terrain`, 한 칸 1.875 km).[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+### 1.2 분류 × 지역: 그 분류의 품목을 하나라도 내는 도시 수[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+| 분류 (카테고리) | 제국 24 | 아퀴타니아 9 | 북부 공국 6 | 스카 8 | 북동 9 | 호수 동부 22 | 모르키아 3 | 아부스 4 | 남부 15 | 합 |[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+| 식료품 (1) | 17 | 5 | 5 | 6 | 6 | 15 | 2 | 3 | 15 | 74 |[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+| 조미료 (1) | 6 | 1 | 1 | 1 | 1 | 6 | 2 | 2 | 9 | 29 |[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+| 가축 (1) | 6 | 2 | 1 | 3 | 3 | 7 | **0** | **0** | **0** | 22 |[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+| 의약품 (1) | 5 | 2 | 1 | **0** | **0** | 2 | **0** | **0** | **0** | 10 |[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+| 잡화 (1) | 5 | 3 | 1 | **0** | 1 | 7 | **0** | **0** | **0** | 17 |[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+| 주류 (2) | 5 | 2 | 1 | **0** | **0** | 4 | **0** | 1 | 2 | 15 |[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+| 섬유 (2) | 7 | 3 | 6 | 7 | 8 | 9 | **0** | **0** | **0** | 40 |[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+| 직물 (2) | 2 | 1 | 1 | **0** | 2 | 1 | **0** | **0** | **0** | 7 |[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+| 공업품 (2) | 6 | 4 | 1 | 4 | 3 | 7 | 2 | 1 | 6 | 34 |[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+| 기호품 (2) | **0** | **0** | **0** | **0** | **0** | 1 | **0** | **0** | 1 | 2 |[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+| 염료 (3) | 1 | 1 | 0 | 0 | 0 | 2 | 0 | 0 | 0 | 4 |[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+| 광석 (3) | 4 | 2 | 2 | 6 | 6 | 6 | 1 | 3 | 9 | 39 |[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+| 무기류 (3) | 1 | 1 | 1 | 1 | 0 | 0 | 0 | 0 | 1 | 5 |[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+| 총포류 (3) | 1 | 0 | 0 | 2 | 1 | 0 | 0 | 1 | 0 | 5 |[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+| 공예품 (3) | 2 | 0 | 0 | 0 | 0 | 1 | 0 | 0 | 1 | 4 |[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+| 향신료 (4) | 0 | 0 | 0 | 0 | 0 | 0 | 2 | 1 | 6 | 9 |[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+| 귀금속 (4) | 1 | 0 | 0 | 1 | 1 | 1 | 0 | 0 | 0 | 4 |[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+| 향료 (4) | 0 | 0 | 0 | 0 | 0 | 0 | 1 | 3 | 8 | 12 |[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+- 미술품과 보석은 품목이 없다(GOODS: "모든 분류를 다 채울 필요는 없다").[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+- 산지가 가장 많은 품목: 생선 40곳, 모피 26, 양모 21, 곡물 19, 소금 19. 가장 적은 품목: 화승총 1, 갑옷 1, 과자 2, 가구 2, 증류주 2, 석회 2, 염색 모직물 2, 시계·목각 공예 2, 건어물 3, 럼주 3, 소시지 3, 벽돌 3.[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+- **남쪽 사막 22곳**(모르키아·아부스·남부)에는 가축·의약품·잡화·섬유·직물이 한 곳도 없다. **스카와 북동 17곳**에는 의약품·주류가 한 곳도 없다.[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+- 카테고리 1(인구 100부터 모든 도시가 찾는 것)에서 가장 가까운 산지까지 길 거리: 식료품 최대 475 km, 조미료 최대 850 km, **가축 최대 1,133 km(500 km 넘는 도시 27곳), 의약품 최대 1,475 km(49곳), 잡화 최대 1,251 km(36곳)**.[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+### 1.3 인구와 수요[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+수요 규칙(확정 2026-12-04): 탭은 인구 단계마다 열린다. 100명 = 카테고리 1, 1,000명 = 카테고리 2, 1만 명 = 카테고리 3, 10만 명 = 카테고리 4. 요구하지 않는 품목은 팔 수만 있고 기준가의 0.7배다.[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+| | 100명 | 1,000명 | 1만 명 | 10만 명 |[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+|---|---:|---:|---:|---:|[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+| 지금 초안 도시 수 | 70 | 29 | 0 | 1 (티엘) |[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+| 그 도시가 사는 카테고리 | 1 | 1·2 | 1·2·3 | 1·2·3·4 |[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+- 카테고리 2를 사는 도시 30곳, **카테고리 3을 사는 도시 1곳, 카테고리 4를 사는 도시 1곳**.[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+- 카테고리 3 품목을 내는 도시는 48곳, 카테고리 4 품목을 내는 도시는 21곳(향신료·향료 17곳, 은 4곳)이다.[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+- 광석·염료는 공방이 원료로 사 간다(철광석 10곳, 규사 9곳, 초석 4곳, 은광석 4곳, 대청 2곳). 향신료는 과자 공방 2곳이 쓴다. **향료·은·장검·갑옷·화승총·시계·목각 공예·가구는 원료로 쓰는 공방이 없어서 제값에 사는 곳이 티엘뿐이다.**[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+- 산지에서 티엘까지 길 거리: 향신료 668~2,072 km(중앙 1,171 km = 47일), 향료 771~2,392 km(중앙 1,282 km), 은 824~2,277 km(중앙 1,611 km).[0m
[2m│[0m [38;2;139;134;130m… diff 341줄 생략됨 (추가 파일/섹션 1개 포함)[0m
[2m│[0m [1mC:\Users\wlgml\AppData\Local\hermes\profiles\ubb34-uc5ed-ud074-ub85c-ub4dc\cache\scratch\addon\analysis_g.py[0m
[2m│[0m [38;2;139;134;130m@@ -0,0 +1,27 @@[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+# -*- coding: utf-8 -*-[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+import json, sys, io, heapq[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+from collections import defaultdict[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+sys.stdout = io.TextIOWrapper(sys.stdout.buffer, encoding='utf-8')[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+R = 'D:/project/muyeok-main/'[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+B = R + 'docs/production/research/world-100-20261219/'[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+d = json.load(open(B + 'cities_draft.json', encoding='utf-8'))[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+p = json.load(open(R + 'balance-data/p0_economy.json', encoding='utf-8'))[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+names = json.load(open('graph_out.json', encoding='utf-8'))['names'][0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+E = {}[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+for a, b, km in p['routes_km']: E[frozenset((a, b))] = km[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+for r in d['new_roads']: E[frozenset((r['a'], r['b']))] = r['km'][0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+adj = defaultdict(dict)[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+for k, km in E.items():[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    a, b = tuple(k); adj[a][b] = km; adj[b][a] = km[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+def path(s, t):[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    D = {s: 0.0}; P = {s: None}; pq = [(0.0, s)][0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    while pq:[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+        dd, u = heapq.heappop(pq)[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+        if dd > D[u]: continue[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+        for w, km in adj[u].items():[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+            if dd + km < D.get(w, 1e18): D[w] = dd + km; P[w] = u; heapq.heappush(pq, (D[w], w))[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    out = []; u = t[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    while u is not None: out.append(names[u]); u = P[u][0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    return round(D[t], 1), out[::-1][0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+for s, t in (('marktdorf', 'gardefort'), ('hvidborg', 'gardefort'), ('skagaard', 'gardefort'), ('lamarche', 'gardefort'), ('skagaard', 'tiel'), ('hvidborg', 'tiel'), ('seeheim', 'jeziorsk')):[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+    print(names[s], '→', names[t], path(s, t))[0m
[2m│[0m [1mdocs\production\research\WORLD_100_ADDON_FABLE_20261219.md[0m
[2m│[0m [38;2;139;134;130m@@ -106,7 +106,7 @@[0m
[2m│[0m
[2m│[0m [38;2;184;134;11m ### P1. 나라 수도의 시작 인구를 올린다 (초안)[0m
[2m│[0m [38;2;184;134;11m - **무엇**: 큰 나라 수도 5곳(캉트·노데·스카고르·카스르아부스·아자간)을 **10,000명**, 소국 수도 14곳을 **1,000명**으로 시작한다(초안). 티엘 10만 명은 그대로다. 수요 규칙은 건드리지 않는다.[0m
[2m│[0m [38;2;255;255;255;48;2;119;20;20m-- **왜**: 1.3의 숫자. 카테고리 3·4를 제값에 사는 도시가 티엘 하나라서, 남쪽 21곳의 주력품과 북쪽의 은·무기가 모두 한 도시로만 흐른다. 스카고르의 화승총은 가장 가까운 손님(티엘)까지 1,470 km, 노데의 갑옷은 1,011 km다. 그리고 수도 14곳이 인구 100이라 그 나라에서 가장 작은 축이다.[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+- **왜**: 1.3의 숫자. 카테고리 3·4를 제값에 사는 도시가 티엘 하나라서, 남쪽 17곳의 향신료·향료와 북쪽·동쪽의 은·무기가 모두 한 도시로만 흐른다. 스카고르의 화승총은 가장 가까운 손님(티엘)까지 1,470 km, 노데의 갑옷은 1,011 km다. 그리고 수도 14곳이 인구 100이라 그 나라에서 가장 작은 축이다.[0m
[2m│[0m [38;2;184;134;11m - **바뀌는 숫자** (python 검산):[0m
[2m│[0m
[2m│[0m [38;2;184;134;11m | | 100명 | 1,000명 | 1만 명 | 10만 명 | 카테고리 2 수요 | 카테고리 3 수요 | 카테고리 4 수요 |[0m
[2m│[0m [1mdocs\production\research\WORLD_100_ADDON_FABLE_20261219.md[0m
[2m│[0m [38;2;139;134;130m@@ -179,7 +179,7 @@[0m
[2m│[0m [38;2;184;134;11m | 사베 왕국 | 3 | 향료 3, 은광석, 시계·목각 공예 | 가축·의약품·잡화·주류·섬유·직물·기호품 | 향료와 공예. 동남 끝 |[0m
[2m│[0m
[2m│[0m [38;2;184;134;11m - **왜**: 외교 지도·소문·나라 설명에 바로 쓸 수 있다. 숫자는 데이터 그대로이고 "한 줄"만 내 초안이다.[0m
[2m│[0m [38;2;255;255;255;48;2;119;20;20m-- **발견**: 북동 3나라와 마조비셰는 모두 모피·양모·생선이라 서로 구별이 약하다. 모르키아·노브고레드·뱌트라·페롬·폴레나·포메라나·마조비셰·마렌 8나라는 세계 산지의 30%를 넘는 품목이 없다.[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+- **발견**: 북동 3나라와 마조비셰는 모두 모피·양모·생선이라 서로 구별이 약하다. 모르키아·노브고레드·뱌트라·페롬·폴레나·포메라나·마조비셰·마렌 8나라는 세계 산지의 30% 이상을 가진 품목도, 세계에 하나뿐인 품목도 없다.[0m
[2m│[0m [38;2;184;134;11m - **장점**: 지금 데이터만으로 나온다. **단점**: 품목 배치가 바뀌면 다시 계산해야 한다.[0m
[2m│[0m [38;2;184;134;11m - **추천**: 이 표를 나라 설명 초안으로 쓴다. 구별이 약한 나라에 특산품을 더 줄지는 사용자가 정한다(질문 15).[0m
[2m│[0m
[2m│[0m [1mdocs\production\research\WORLD_100_ADDON_FABLE_20261219.md[0m
[2m│[0m [38;2;139;134;130m@@ -403,7 +403,7 @@[0m
[2m│[0m
[2m│[0m [38;2;184;134;11m ## 5. 참고와 검산[0m
[2m│[0m
[2m│[0m [38;2;255;255;255;48;2;119;20;20m-- 검산 스크립트는 저장소에 넣지 않았다(결과 파일 하나만 쓰라는 지시). 자리: `C:/Users/wlgml/AppData/Local/hermes/profiles/ubb34-uc5ed-ud074-ub85c-ub4dc/cache/scratch/addon/` (`analysis_a.py`~`analysis_f.py`, 결과 `out_a.txt`~`out_d.txt`). 이 폴더는 24시간 쓰지 않으면 지워진다. 남기려면 `world-100-20261219/`로 옮기면 된다.[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+- 검산 스크립트는 저장소에 넣지 않았다(결과 파일 하나만 쓰라는 지시). 자리: `C:/Users/wlgml/AppData/Local/hermes/profiles/ubb34-uc5ed-ud074-ub85c-ub4dc/cache/scratch/addon/` (`analysis_a.py`~`analysis_g.py`, 결과 `out_a.txt`~`out_d.txt`). 이 폴더는 24시간 쓰지 않으면 지워진다. 남기려면 `world-100-20261219/`로 옮기면 된다.[0m
[2m│[0m [38;2;184;134;11m   - `analysis_a.py`: 길 그물, 품목·분류 표, 나라별 표, 원료 거리, 호수 건너기, 거점 보급선[0m
[2m│[0m [38;2;184;134;11m   - `analysis_b.py`: 래스터 넓이, 마물 땅까지 거리, 호수를 건너는 선의 지형 (`D:/project/muyeok-tools/venv`의 python)[0m
[2m│[0m [38;2;184;134;11m   - `analysis_c.py`~`analysis_f.py`: 배 날수, 인구 성장 시간, 위험도 초안, 인구 안, 과자·건어물 넣은 뒤 거리[0m
[2m│[0m [1mdocs\production\research\WORLD_100_ADDON_FABLE_20261219.md[0m
[2m│[0m [38;2;139;134;130m@@ -406,7 +406,7 @@[0m
[2m│[0m [38;2;184;134;11m - 검산 스크립트는 저장소에 넣지 않았다(결과 파일 하나만 쓰라는 지시). 자리: `C:/Users/wlgml/AppData/Local/hermes/profiles/ubb34-uc5ed-ud074-ub85c-ub4dc/cache/scratch/addon/` (`analysis_a.py`~`analysis_g.py`, 결과 `out_a.txt`~`out_d.txt`). 이 폴더는 24시간 쓰지 않으면 지워진다. 남기려면 `world-100-20261219/`로 옮기면 된다.[0m
[2m│[0m [38;2;184;134;11m   - `analysis_a.py`: 길 그물, 품목·분류 표, 나라별 표, 원료 거리, 호수 건너기, 거점 보급선[0m
[2m│[0m [38;2;184;134;11m   - `analysis_b.py`: 래스터 넓이, 마물 땅까지 거리, 호수를 건너는 선의 지형 (`D:/project/muyeok-tools/venv`의 python)[0m
[2m│[0m [38;2;255;255;255;48;2;119;20;20m-  - `analysis_c.py`~`analysis_f.py`: 배 날수, 인구 성장 시간, 위험도 초안, 인구 안, 과자·건어물 넣은 뒤 거리[0m
[2m│[0m [38;2;255;255;255;48;2;19;87;20m+  - `analysis_c.py`~`analysis_g.py`: 배 날수, 인구 성장 시간, 위험도 초안, 인구 안, 과자·건어물 넣은 뒤 거리, 보급선 경로 확인[0m
[2m│[0m [38;2;184;134;11m - 게임에서 돌려 본 숫자는 없다. 모두 초안 데이터 위의 계산이다.[0m
[2m│[0m [38;2;184;134;11m - 유사 게임 출처 (모두 **검색 요약만 확인**, 본문은 열지 않았다):[0m
[2m│[0m [38;2;184;134;11m   1. Steam 가이드 "List: Effective production towns by good" (Patrician III) — 도시마다 잘 만드는 품목이 다르고, 향신료는 유럽에서 나지 않고 몇 도시에만 들어온다: https://steamcommunity.com/sharedfiles/filedetails/?id=567242601[0m
추가 기획 문서를 썼습니다. 커밋은 하지 않았고, 다른 파일은 고치지 않았습니다.

D:/project/muyeok-main/docs/production/research/WORLD_100_ADDON_FABLE_20261219.md
(요약 5개, 제안 P1~P13, 구현 전 데이터 어긋남 8건, 질문 16개)

지도 그림 3장은 눈으로 보지 못했습니다(그림을 볼 도구가 없음). 전부 cities_draft.json, 이름·수도 파일, balance-data, 지형 래스터를 python으로 계산한 결과이고, 게임에서 돌려 본 숫자는 없습니다.

가장 중요한 제안 5개

1. 비싼 물건을 제값에 사 줄 도시가 티엘 하나뿐입니다.
   - 수요 규칙(확정)상 인구 1만부터 카테고리 3, 10만부터 카테고리 4를 사는데, 초안 인구는 100명 70곳 · 1,000명 29곳 · 10만 1곳입니다.
   - 향신료·향료 산지 17곳, 은 4곳, 장검·갑옷·화승총·공예·가구의 손님이 티엘 한 곳입니다.
   - 수도 14곳이 인구 100이고, 8개 나라는 수도보다 큰 도시가 따로 있습니다.
   - 초안: 큰 나라 수도 5곳 10,000명, 소국 수도 14곳 1,000명. 카테고리 3을 사는 도시가 1곳에서 6곳이 됩니다.

2. 새 길 112개에 마물 위험도가 없습니다. 내일 구현에 값이 필요합니다.
   - 초안: 높음 8(마물의 땅 150 km 안), 중간 53(산길·사막길), 낮음 51.

3. "마물의 ○○" 등급표 초안입니다.
   - 거점 인구 단계마다 한 등급: 마물 가죽·약재, 마물 뿔·이빨 공예, 마정석, 마물의 용연향 순서.
   - 이름은 GOODS에 있는 것과 사용자가 말한 용연향만 썼고, 값은 지금 데이터 비율(약 2.7배)을 늘린 초안입니다.
   - 거점을 지킬 장검은 관문에서 8~13일 거리지만, 화승총은 스카고르 한 곳뿐이라 세 거점 모두 편도 91~101일입니다.

4. 과자 산지가 세계에 2곳, 건어물이 3곳뿐입니다.
   - 인구 1,000 이상 30곳에서 과자 산지까지 중앙값이 1,344 km입니다.
   - 수도 15곳은 다섯째 칸이 비어 있습니다. 초안: 과자는 캉트·카스르아부스, 건어물은 슈체민·가데. 넣으면 중앙값이 624 km로 줄고, 다른 도시 품목은 빼지 않습니다.
   - 건어물을 바닷가로 넓히는 것은 사용자가 "북부 호수 둘레"라고 한 품목이라 질문으로 남겼습니다.

5. 땅의 60.5%(사막·툰드라·마물 땅)에 길 밖 속도 배율도 채집물 표도 없습니다.
   - 추천: 이미 확정한 "지형 → 1차 자원" 표를 채집물 표로 그대로 씁니다.

내일 구현 전에 볼 것

- 교역품 한도(도시 4, 수도 5)를 넘은 도시가 8곳입니다. 바닷가 생선을 넣으면서 5개가 됐습니다: 피엘뷔, 클리페보르, 라운보르, 이스코르, 비아워그루트, 타가자, 왈라타, 바라키시.
- 사막 호수 3곳이 데이터에 아직 오아시스(반지름 7 km, 호숫가 아님)로 남아 있습니다. 호숫가 규칙을 적용하면 비르사프라·쿠카와에 생선이 들어가 5개가 됩니다.
- capitals.json의 북부 공국 수도가 노데(hvidborg)가 아니라 그란룬으로 적혀 있습니다.
- 새 72곳에 말·낙타 파는 곳이 없습니다. 제국 밖에서 탈것을 사는 곳은 타마스트 한 곳뿐입니다.

그 밖의 발견

- 동호를 배로 건너면 길보다 최대 4.2배 빠릅니다(제하임–크루슈비차, 길 24.1일 대 카락선 5.8일). 배는 유저만 쓰니 유저만의 지름길입니다.
- 길 그물이 촘촘해서 "여기만 막으면 끊기는" 고개는 없습니다. 최단 길이 가장 많이 지나는 도시는 외스터뷔(20.8%)인데 인구가 100입니다.
- 남쪽 사막 22곳에는 가축·의약품·잡화·섬유·직물 산지가 하나도 없고, 스카·북동 17곳에는 의약품·주류가 없습니다. 지형 규칙상 메우기 어려워 교역 축으로 두자고 했습니다.

먼저 정해 주실 것 (문서 4장 질문 1~4)

1. 한도 넘은 8곳: 물가 생선은 한도에 세지 않는다(추천) / 하나씩 뺀다 / 한도를 5로 올린다
2. 사막 호수: 생선을 넣고 반지름 20 km쯤(초안)으로 키운다(추천) / 크기는 지금대로 / 생선·배를 두지 않는다
3. 수도 인구: 큰 나라 수도 5곳 10,000 + 소국 수도 14곳 1,000(추천)
4. 새 길 위험도를 초안(8·53·51)으로 시작할지

나머지 질문 5~16은 마물 등급표 세부, 채집, 뱃길, 강과 길이 만나는 곳, 외교 시작 관계 등입니다.

확인할 점

- 작업 중에 main에 커밋 2개(66fd658, bc516dd)가 새로 올라왔고, tools/map/production_map.py와 production_map.png가 수정 중 상태입니다. 제가 한 것이 아닙니다. cities_draft.json은 그대로라 계산에는 영향이 없습니다.
- 래스터 계산 때 world-100-20261219 폴더에 __pycache__가 생겨서 그 파일 하나만 지웠습니다.
- 검산 스크립트는 저장소가 아니라 scratch 폴더(문서 5장에 경로)에 있고 24시간 뒤 지워집니다. 남기려면 world-100-20261219 폴더로 옮기면 됩니다.

session_id: local-425b336af17adcc06fbc228b8272861242974d27545e977d29d9d60c1365e137
