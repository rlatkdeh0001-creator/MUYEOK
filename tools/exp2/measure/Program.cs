using System.Security.Cryptography;
using System.Text.Encodings.Web;
using System.Text.Json;
using Muyeok.Core;

internal static partial class Exp2Measure
{
    static void Audit(Simulation observed, Simulation fresh, int horizon, string label)
    {
        fresh.CatchUp(horizon);
        Check(observed.Save() == fresh.Save(), $"Single CatchUp differs: {label} {horizon}");
    }

    sealed record RivalRow(string Scenario, string Level, int Seed, int Days, decimal StartCash, decimal Cash,
        decimal Worth, int Animals, int Wagons, int Trips, bool Bankrupt, decimal BookError, object Cities, int Rank = 0);

    static IEnumerable<RivalRow> Rivals(Balance data, List<Workshop> workshops)
    {
        foreach (var scenario in new[] { "test20", "live" })
        {
            var rows = new List<RivalRow>();
            foreach (var level in new[] { "easy", "normal", "hard", "master" })
            {
                // Match Program.cs #20: resolve rival's starting cash BEFORE raising the idle player's cash.
                var rules = data with { Rivals = data.WithRivalDifficulty(level).Rivals,
                    Player = data.Player with { StartingCash = 1_000_000m } };
                if (scenario == "test20") rules = rules with {
                    PriceModel = data.PriceModel with { Noise = null, Events = null },
                    Population = data.Population with { Growth = null } };
                var world = new Simulation(rules, "kornfeld", 2026);
                var rival = world.Rivals.Single();
                var startCash = rival.Sim.Cash;
                Check(startCash == data.Player.StartingCash, "Rival opening cash");
                Workshop[] lines = scenario == "live" ? Lines(rules, level) : [];
                workshops.AddRange(lines);
                for (var day = 1; day <= 720; day++)
                {
                    foreach (var line in lines) line.Before(world.Market, day);
                    world.AdvanceDay();
                    foreach (var line in lines) line.After(world.Market, day);
                    if (day != 360 && day != 720) continue;
                    Audit(world, new Simulation(rules, "kornfeld", 2026), day, $"{scenario} {level}");
                    var error = rival.Books.Opening + rival.Books.Booked - rival.Sim.Cash;
                    Check(world.Day == day && !world.Bankrupt && Math.Abs(error) < 0.01m, "Rival clock or ledger");
                    rows.Add(new(scenario, level, 2026, day, startCash, rival.Sim.Cash, rival.Worth,
                        rival.Sim.Animals, rival.Sim.Wagons, rival.Books.Years.Sum(y => y.Trips) + rival.Books.Current.Trips,
                        rival.Bankrupt, error, Cities(world)));
                }
            }
            foreach (var row in rows)
                yield return row with { Rank = 1 + rows.Count(r => r.Days == row.Days && r.Worth > row.Worth) };
        }
    }

    static int Main(string[] args)
    {
        if (args is ["check19", var input]) return Offline19(Balance.Load(input), false);
#if DEBUG
        if (args is ["time19", var source, "--under-lock"]) return Offline19(Balance.Load(source), true);
#endif
        if (args.Length != 3 || args[0] is not ("smoke" or "measure"))
        {
            Console.Error.WriteLine("Exp2Measure smoke|measure <p0_economy.json> <new-output.json>");
            return 2;
        }
        if (File.Exists(args[2])) throw new IOException("Output exists: " + args[2]);
        var rules = Balance.Load(args[1]);
        var kmPerDay = rules.Travel.BaseKmPerDay;
        Check(kmPerDay == 25 && rules.Cities.Count is 12 or 28, "Unexpected map or base speed");
        Check(!rules.CargoMerge.Enabled && !rules.Schedule.Enabled && !rules.Schedule.OfflineBatch,
            "Requires daily rules and original per-unit cargo");
        var smoke = args[0] == "smoke";
        var roads = rules.Routes.Select(r => new { from = r.A, to = r.B, km = r.Km, days = r.Km / kmPerDay,
            shelfLoss = ShelfLoss(rules, r.Km / kmPerDay) }).ToArray();
        var auto = (from pair in Seven
                    from mode in new[] { "auto", "profit" }
                    where !smoke || pair.Name == "K-T-S" && mode == "auto"
                    from row in Run(rules, pair.Name, pair.Stops, mode, 2529)
                    select row).ToArray();
        // One automatic round-trip per surveyed road, kept separate from the seven fixed routes.
        var roundTrips = smoke ? Array.Empty<object>() : rules.Routes.SelectMany(r =>
            Run(rules, $"{r.A}>{r.B}", [r.A, r.B], "auto", 2529)).ToArray();
        var workshops = new List<Workshop>();
        var report = new { schema = 2, roundTrips, dataSha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(args[1]))),
            kmPerDay, roads, focus = Focus(rules), smoke, audit = true,
            cityNames = rules.Cities.ToDictionary(c => c.Key, c => c.Value.Name),
            realms = rules.Cities.ToDictionary(c => c.Key, c => c.Value.Realm),
            auto, rivals = smoke ? [] : Rivals(rules, workshops).ToArray(), workshops };
        using var file = new FileStream(args[2], FileMode.CreateNew);
        JsonSerializer.Serialize(file, report, new JsonSerializerOptions {
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
        return 0;
    }
}
