using Muyeok.Core;
using static Growth;

// Pure in-memory fixtures. No Simulation, balance input, output directory or timings.
internal static class SelfTest
{
    internal static void Run()
    {
        var passed = 0;
        var allowed = new List<string>();
        void Reject(string label, Action action)
        {
            try { action(); }
            catch (InvalidDataException) { passed++; return; }
            allowed.Add(label);
        }

        var initial = (from a in Enumerable.Range(0, 28) from b in Enumerable.Range(a + 1, 27 - a)
                       select new RoadLink($"c{a}", $"c{b}", "none")).Take(67).ToArray();
        Change[] events = [new(360, "c1", "c0", "dirt"), new(360, "c0", "c2", "dirt"),
            new(720, "c0", "c1", "gravel"), new(21600, "c0", "c1", "paved")];
        Point At(int day, int n, string first)
        {
            RoadLink[] rows = [..initial];
            rows[0] = rows[0] with { Tier = first };
            if (n > 0) rows[1] = rows[1] with { Tier = "dirt" };
            return new(day, day, 1000000m, false, 500m, false, n, rows);
        }
        Point[] p = [At(0, 0, "none"), At(360, 2, "dirt"), At(720, 3, "gravel"), At(21600, 4, "paved")];
        var split = new RunData(p, events, new('a', 64));
        var single = split with { Points = [p[0], p[3]] };
        var control = new Control(500m, 21600, 99, 99, -12m, true);
        void Test(RunData run) => Replay(initial, run, Days);
        Validate(initial, control, split, single);
        Validate(initial, control with { Day = 21600, MarketDay = 21600, Bankrupt = false }, split, single);
        Reject("누락된 중간 시점", () => Test(single));
        Reject("누락된 마지막 사건", () => Test(split with { Changes = events[..^1] }));
        Reject("누락된 실제 쌍", () => Test(split with { Points = [..p[..3], p[3] with { Links = p[3].Links[..^1] }] }));
        void BadEvent(string why, int i, Change e)
        {
            Change[] copy = [..events];
            copy[i] = e;
            Reject(why, () => Test(split with { Changes = copy }));
        }
        BadEvent("미등록 쌍", 0, events[0] with { B = "x" });
        BadEvent("불명 등급", 0, events[0] with { Tier = "x" });
        BadEvent("개통 건너뜀", 0, events[0] with { Tier = "gravel" });
        BadEvent("같은 등급 중복", 2, events[2] with { Tier = "dirt" });
        BadEvent("강등", 3, events[3] with { Tier = "dirt" });
        BadEvent("동일일 역방향 재승급", 1, new(360, "c0", "c1", "gravel"));
        BadEvent("일자 역행", 1, events[1] with { Day = 359 });
        BadEvent("첫날 이전", 0, events[0] with { Day = 0 });
        BadEvent("이전 구간", 2, events[2] with { Day = 360 });
        BadEvent("판정일 아닌 날 승급", 2, events[2] with { Day = 719 });
        BadEvent("종료 초과", 3, events[3] with { Day = 21601 });
        Reject("역방향 중복 쌍", () => Replay([new("c2", "c0", "none"), ..initial[1..]], split, Days));
        Reject("시작 불일치", () => Test(split with { Points = [At(0, 0, "dirt"), ..p[1..]] }));
        Reject("중간 누락", () => Test(split with { Points = [p[0], p[1] with { ChangeCount = 1 }, ..p[2..]] }));
        Reject("최종 불일치", () => Test(split with { Points = [..p[..3], At(21600, 4, "imperial")] }));
        Reject("시장 시계", () => Test(split with { Points = [..p[..3], p[3] with { MarketDay = 21599 }] }));
        Reject("관측자 파산", () => Test(split with { Points = [..p[..3], p[3] with { Bankrupt = true }] }));
        Reject("라이벌 증액", () => Test(split with { Points = [p[0] with { RivalCash = 1000000 }, ..p[1..]] }));
        Reject("기본 조기 중단", () => Validate(initial, control with { Bankrupt = false }, split, single));
        Reject("단일 실행 이력 차이", () => Validate(initial, control, split, single with {
            Changes = [events[0] with { Day = 359 }, ..events[1..]] }));
        Reject("단일 실행 상태 차이", () => Validate(initial, control, split, single with { StateSha256 = new('b', 64) }));
        Reject("0일 개통", () => Test(split with { Points = [At(0, 2, "dirt"), ..p[1..]],
            Changes = [events[0] with { Day = 0 }, events[1] with { Day = 0 }, ..events[2..]] }));
        Reject("자료 없는 상태 비교", () => Validate(initial, control, split with { StateSha256 = "" }, single with { StateSha256 = "" }));
        if (allowed.Count > 0) throw new Exception($"검산 오류 허용: {string.Join(", ", allowed)}");
        var names = Enumerable.Range(0, 28).ToDictionary(i => $"c{i}", i => $"도시{i}");
        var raw = new Report(new('0', 64), "c0", 2026, "normal", "검사용 상단", names, control, split, single);
        var copy = Report.Read(raw.Json());
        Validate(initial, copy.Baseline, copy.Split, copy.Single);
        var text = copy.Markdown();
        var locale = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo("fr-FR");
            var french = copy.Markdown();
            System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
            Check(french == copy.Markdown(), "표가 지역 설정에 따라 바뀜");
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = locale; }
        Check(copy.Json().SequenceEqual(raw.Json()) && copy.Split.Points[3].Counts.Values.SequenceEqual([65, 1, 0, 1, 0]) &&
            text.Contains("도시0–도시1") && text.Contains("360일 개통") && text.Contains("21600일 승급") &&
            text.Contains("포장도로") && text.Contains("99일 파산") && text.Split('\n').Count(s => s.StartsWith("|도시")) == 67, "JSON·한글 표·등급별 집계 오류");
        Console.WriteLine($"PASS: 정상 이력 및 오류 거부 {passed}건 (메모리 단위 검사, 실측 아님)");
    }
}
