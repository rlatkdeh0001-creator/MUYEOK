using System.Security.Cryptography;
using System.Text.Encodings.Web;
using System.Text.Json;
using Muyeok.Core;

internal static class Health
{
    public static int Main(string[] args) => Exp2Measure.HealthRun(args);
}

// Link the original probes: EXP2 Seven/Run/Audit/Cities and R1 Drive.
internal static partial class Exp2Measure
{
    sealed record Departure(int Day, string[] Path, double Km);
    sealed record Snapshot(string Scenario, string Level, int Seed, int Days, decimal StartCash, decimal Cash,
        decimal Worth, int Animals, int Wagons, int Trips, bool Bankrupt, decimal BookError, object Cities,
        int ElapsedDays, string City, string? Destination, int NegativeDays, double? MeanKm, int Rank = 0);

    // Copy new entries daily, before Ledger can trim the oldest lines. Use the actual chosen
    // journey at departure; reconstructing routes on the final, upgraded network is incorrect.
    static void Capture(RivalCompany rival, List<LedgerEntry> log, List<Departure> departures)
    {
        var entries = rival.Books.Entries;
        int first = entries.Count;
        while (first > 0 && (log.Count == 0 || !ReferenceEquals(entries[first - 1], log[^1]))) first--;
        Check(first > 0 || log.Count == 0, "Lost ledger boundary");
        for (int i = first; i < entries.Count; i++)
        {
            var e = entries[i];
            log.Add(e);
            if (e.Kind != "depart") continue;
            var plan = rival.Sim.ActiveJourney ?? throw new InvalidDataException("Missing departure");
            Check(e.Day == rival.Sim.Day && plan.Legs[0].A == e.City && plan.Destination == e.Subject, "Departure mismatch");
            departures.Add(new(e.Day, plan.Legs.Select(l => l.B).Prepend(e.City).ToArray(), plan.TotalKm));
        }
    }

    static IEnumerable<Snapshot> ObserveRivals(Balance data, int seed, List<object> ledgers)
    {
        foreach (var scenario in new[] { "live", "test20" })
        {
            var rows = new List<Snapshot>();
            foreach (var level in new[] { "easy", "normal", "hard", "master" })
            {
                // EXP2 / #20: determine the rival's starting cash before funding the observer.
                var rules = data with { Rivals = data.WithRivalDifficulty(level).Rivals,
                    Player = data.Player with { StartingCash = 1_000_000m } };
                if (scenario == "test20") rules = rules with {
                    PriceModel = data.PriceModel with { Noise = null, Events = null },
                    Population = data.Population with { Growth = null } };
                Simulation Start() => new(rules, "kornfeld", (ulong)seed);
                var world = Start();
                var rival = world.Rivals.Single();
                var sim = rival.Sim;
                var books = rival.Books;
                Check(sim.Cash == data.Player.StartingCash, "Rival opening cash");
                var entries = new List<LedgerEntry>();
                var departures = new List<Departure>();
                for (int day = 1; day <= 720; day++)
                {
                    world.AdvanceDay();
                    Capture(rival, entries, departures);
                    if (day is not (360 or 720)) continue;
                    Audit(world, Start(), day, $"{scenario} {level} {seed}");
                    var error = books.Opening + books.Booked - sim.Cash;
                    int trips = books.Years.Sum(y => y.Trips) + books.Current.Trips;
                    Check(world.Day == day && !world.Bankrupt && Math.Abs(error) < 0.01m, "Rival clock or ledger");
                    Check(entries.Count(e => e.Kind == "trip") == trips && trips <= departures.Count, "Lost trip");
                    rows.Add(new(scenario, level, seed, day, books.Opening, sim.Cash, rival.Worth, sim.Animals,
                        sim.Wagons, trips, rival.Bankrupt, error, Cities(world), sim.Day, sim.CityId, sim.Destination,
                        sim.NegativeDays, trips == 0 ? null : departures.Take(trips).Average(d => d.Km)));
                }
                ledgers.Add(new { scenario, level, seed, entries, departures, books.Years, books.Current });
            }
            foreach (var row in rows)
                yield return row with { Rank = 1 + rows.Count(r => r.Days == row.Days && r.Worth > row.Worth) };
        }
    }

    internal static int HealthRun(string[] args)
    {

        if (args is not ["seed", var input, var output, var number, "--under-lock"] ||
            !int.TryParse(number, out var seed) || seed <= 0) return 2;
        if (File.Exists(output)) throw new IOException(output);
        var data = Balance.Load(input);
        Check(data.Cities.Count == 28 && data.Travel.Tiered && data.Travel.BaseKmPerDay == 25 &&
            !data.Schedule.Enabled && !data.Schedule.OfflineBatch && !data.CargoMerge.Enabled, "Expected live daily map");
        var fronts = new Dictionary<string, IReadOnlyList<string>>();
        foreach (var realm in new[] { "aquitania", "morkia" })
        {
            var market = new Market(data, (ulong)seed);
            market.TryStartTension("tiel_empire", realm);
            fronts[realm] = market.WarBetween("tiel_empire", realm)?.FrontCities ?? [];
        }
        var drive = Drive(data, "tiel", "tamast", false);
        var auto = (from r in Seven from mode in new[] { "auto", "profit" }
                    from row in Run(data, r.Name, r.Stops, mode, (ulong)seed) select row).ToArray();
        var ledgers = new List<object>();
        var rivals = ObserveRivals(data, seed, ledgers).ToArray();
        var raw = new { dataSha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(input))), seed,
            cityNames = data.Cities.ToDictionary(c => c.Key, c => c.Value.Name), fronts, drive, auto, rivals, ledgers };
        using var file = new FileStream(output, FileMode.CreateNew);
        JsonSerializer.Serialize(file, raw, new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
        return 0;
    }
}
