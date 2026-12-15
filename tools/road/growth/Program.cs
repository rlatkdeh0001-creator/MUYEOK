using System.Security.Cryptography;
using System.Text;
using Muyeok.Core;
using static Growth;

internal static class Program
{
    const string Start = "kornfeld";
    const ulong Seed = 2026;

    static Simulation NewWorld(Balance rules)
    {
        var sim = new Simulation(rules, Start, Seed);
        Check(sim.Day == 0 && sim.Cash == 500m && sim.Rivals.Single().Sim.Cash == 500m, "기본 시작 상태 오류");
        return sim;
    }

    static Control Baseline(Balance rules)
    {
        var sim = NewWorld(rules);
        var cash = sim.Cash;
        sim.CatchUp(Horizon); // OfflineReport.Days is the requested span, even if bankruptcy stopped time.
        return new(cash, Horizon, sim.Day, sim.Market.Day, sim.Cash, sim.Bankrupt);
    }

    static RunData Observe(Balance rules, int[] days)
    {
        var sim = NewWorld(rules);
        var rival = sim.Rivals.Single();
        sim.DebugSetCash(1000000m);
        var changes = new List<Change>();
        sim.Market.Roads.Upgraded += change => changes.Add(new(change.Day, change.A, change.B, change.Tier));
        var points = new List<Point>();
        foreach (var day in days)
        {
            if (day > 0) sim.CatchUp(day - sim.Day);
            Check(sim.Day == day && sim.Market.Day == day && !sim.Bankrupt && sim.CityId == Start &&
                sim.ActiveJourney is null && !sim.AutoTradeRunning, $"방치 실패: 목표 {day}, 실제 {sim.Day}, 시장 {sim.Market.Day}");
            var links = sim.WorldRoutes.Select(r => new RoadLink(r.A, r.B, r.Tier)).ToArray();
            points.Add(new(sim.Day, sim.Market.Day, sim.Cash, sim.Bankrupt, rival.Sim.Cash, rival.Bankrupt, changes.Count, links));
        }
        // Save() serializes the new world in memory only. No game save files are accessed.
        var digest = SHA256.HashData(Encoding.UTF8.GetBytes(sim.Save()));
        return new(points.ToArray(), changes.ToArray(), Convert.ToHexStringLower(digest));
    }

    static void WriteNew(string path, byte[] data)
    {
        using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        file.Write(data);
    }

    static void Execute(bool measure, string input, string output)
    {
        if (measure && Path.Exists(output)) throw new IOException($"신규 출력 폴더 필요: {output}");
        using var source = File.OpenRead(input);
        string sha = Convert.ToHexStringLower(SHA256.HashData(source));
        var rules = Balance.Load(input);
        Check(rules.Travel.Progression != null, "R2 travel.progression 필수");
        Check(rules.Cities.Count == 28 && rules.Cities[Start].Name == "코른펠트" && rules.Time.GameDaysPerMonth == 30 &&
            rules.Player.StartingCash == 500m && rules.RivalDifficulty == "normal" && rules.Rivals is [{ StartingCash: 500m }] &&
            !rules.Schedule.Enabled && !rules.Schedule.OfflineBatch && !rules.CargoMerge.Enabled && rules.RivalMeet != null &&
            rules.PriceModel is { Noise: not null, Events: not null } && rules.Population.Growth != null, "기본 28도시 설정 필요");
        var initial = rules.Travel.Links?.ToArray() ?? throw new InvalidDataException("travel.links 필수");
        var map = Map(initial);
        Check(map.Values.Count(t => t == "none") == 31 && map.Values.Count(t => t == "dirt") == 33 &&
            map.GetValueOrDefault(Pair("tiel", "westheim")) == "gravel" && map.GetValueOrDefault(Pair("westheim", "torburg")) == "gravel" &&
            map.GetValueOrDefault(Pair("torburg", "lamarche")) == "gravel", "기본 서쪽 대로·시작 등급 오류");
        Report Checked(Control baseline, RunData split, RunData single)
        {
            Validate(initial, baseline, split, single, rules.Travel.Progression!.CheckDays);
            return new(sha, Start, Seed, rules.RivalDifficulty, rules.Rivals.Single().Name,
                rules.Cities.ToDictionary(c => c.Key, c => c.Value.Name), baseline, split, single);
        }

        var json = Path.Combine(output, "growth.json");
        var table = Path.Combine(output, "R2.md");
        if (measure)
        {
            var result = Checked(Baseline(rules), Observe(rules, Days), Observe(rules, [0, Horizon]));
            if (Path.Exists(output)) throw new IOException($"출력 폴더 충돌: {output}");
            Directory.CreateDirectory(output);
            WriteNew(json, result.Json());
            WriteNew(table, Encoding.UTF8.GetBytes(result.Markdown()));
        }
        var bytes = File.ReadAllBytes(json);
        var raw = Report.Read(bytes);
        var verified = Checked(raw.Baseline, raw.Split, raw.Single);
        Check(bytes.SequenceEqual(verified.Json()), "입력 SHA-256·설정·등급 집계·JSON 형식 불일치");
        Check(File.ReadAllBytes(table).SequenceEqual(Encoding.UTF8.GetBytes(verified.Markdown())), "원자료·표 불일치");
        Console.WriteLine($"PASS: {table} / {json} (변화 {verified.Split.Changes.Length}건, 입력 SHA-256 {sha})");
    }

    public static int Main(string[] args)
    {
        if (args is ["--self-test"]) { SelfTest.Run(); return 0; }
        if (args is not ["--under-lock" or "--verify", var input, var output])
        {
            Console.Error.WriteLine("RoadGrowth --self-test | (--under-lock | --verify) <balance.json> <output-dir>");
            return 2;
        }
        try { Execute(args[0] == "--under-lock", input, Path.GetFullPath(output)); return 0; }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
}
