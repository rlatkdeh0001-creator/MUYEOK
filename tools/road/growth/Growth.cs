using Muyeok.Core;

internal static class Growth
{
    internal const int Horizon = 21600;
    internal static readonly int[] Days = [0, 360, 720, Horizon];
    internal static readonly string[] Tiers = ["none", "dirt", "gravel", "paved", "imperial"];
    internal sealed record Change(int Day, string A, string B, string Tier);
    internal sealed record Point(int Day, int MarketDay, decimal Cash, bool Bankrupt, decimal RivalCash,
        bool RivalBankrupt, int ChangeCount, RoadLink[] Links)
    {
        public Dictionary<string, int> Counts => Tiers.ToDictionary(t => t, t => Links.Count(l => l.Tier == t));
    }
    internal sealed record Control(decimal StartingCash, int TargetDay, int Day, int MarketDay, decimal Cash, bool Bankrupt);
    internal sealed record RunData(Point[] Points, Change[] Changes, string StateSha256);

    internal static void Check(bool ok, string why)
    {
        if (!ok) throw new InvalidDataException(why);
    }

    internal static (string, string) Pair(string a, string b) => string.CompareOrdinal(a, b) < 0 ? (a, b) : (b, a);

    internal static Dictionary<(string, string), string> Map(RoadLink[] links)
    {
        var map = new Dictionary<(string, string), string>();
        Check(links.Length == 67, $"67쌍 필요: 실제 {links.Length}");
        foreach (var l in links)
            Check(l.A != l.B && Tiers.Contains(l.Tier) && map.TryAdd(Pair(l.A, l.B), l.Tier), $"중복·잘못된 쌍: {l}");
        return map;
    }

    // Replay in callback order, not sorted order. Each snapshot bounds its own interval.
    internal static void Replay(RoadLink[] initial, RunData run, int[] days, int cycle = 30)
    {
        Check(run.Points.Select(p => p.Day).SequenceEqual(days), "관측 시점 누락·미도달");
        Check(run.Points[0] is { Cash: 1000000m, RivalCash: 500m, RivalBankrupt: false, ChangeCount: 0 }, "관측자·라이벌 시작값 오류");
        var state = Map(initial);
        var seen = new HashSet<(int, (string, string))>();
        int cursor = 0, lastDay = 0;
        foreach (var p in run.Points)
        {
            Check(!p.Bankrupt && p.Day == p.MarketDay, $"파산 또는 시장 시계 불일치: {p.Day}/{p.MarketDay}");
            Check(cursor <= p.ChangeCount && p.ChangeCount <= run.Changes.Length, $"이력 누락·역행: {p.Day}일");
            while (cursor < p.ChangeCount)
            {
                var e = run.Changes[cursor++];
                var key = Pair(e.A, e.B);
                Check(e.Day >= lastDay && e.Day <= p.Day && seen.Add((e.Day, key)), $"일자 역행·구간 이탈·중복: {e}");
                Check(state.TryGetValue(key, out var before), $"미등록 쌍: {e}");
                Check(Array.IndexOf(Tiers, e.Tier) == Array.IndexOf(Tiers, before) + 1, $"비연속 등급: {before} → {e}");
                Check(before == "none" || e.Day % cycle == 0, $"판정일 외 승급: {e}");
                state[key] = e.Tier;
                lastDay = e.Day;
            }
            var actual = Map(p.Links);
            foreach (var (key, tier) in state)
                Check(actual.GetValueOrDefault(key) == tier, $"{p.Day}일 {key}: 이력 {tier}, 실제 {actual.GetValueOrDefault(key)}");
            lastDay = p.Day + 1;
        }
        Check(cursor == run.Changes.Length, "기록에 없는 잔여 이벤트");
    }

    internal static void Validate(RoadLink[] initial, Control control, RunData split, RunData single, int cycle = 30)
    {
        Check(control.StartingCash == 500m && control.TargetDay == Horizon && control.Day == control.MarketDay &&
            control.Day is > 0 and <= Horizon && (control.Bankrupt || control.Day == Horizon), "기본 방치 조기 중단·조건 오류");
        Replay(initial, split, Days, cycle);
        Replay(initial, single, [0, Horizon], cycle);
        Check(split.Changes.SequenceEqual(single.Changes), "분할·단일 CatchUp 이벤트 불일치");
        var a = split.Points[^1];
        var b = single.Points[^1];
        Check(a.Links.SequenceEqual(b.Links) && a.Cash == b.Cash && a.RivalCash == b.RivalCash && a.RivalBankrupt == b.RivalBankrupt &&
            split.StateSha256 is { Length: 64 } && split.StateSha256.All(char.IsAsciiHexDigit) && split.StateSha256 == single.StateSha256,
            "분할·단일 CatchUp 최종 상태 불일치");
    }
}
