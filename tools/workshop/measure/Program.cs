using System.Security.Cryptography;
using System.Text.Json;
using Muyeok.Core;

internal static class WorkshopMeasure
{
    static readonly int[] Seeds = [2026, 2529, 7, 42, 12345];
    const string Home = "mittelfeld", Tiel = "tiel", Woad = "woad";

    static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidDataException(message);
    }

    // As in EXP2: growth may rebuild the city at the end of this very tick.
    sealed class Line(string city, string good)
    {
        public double[] Target { get; } = new double[720];
        public double[] Made { get; } = new double[720];
        double targetSum, madeSum;
        int shortDays, zeroDays;
        public string Key => city + "/" + good;
        public void Before(Market market, int i) => Target[i] = market.DailyProduction(city, good);
        public void After(Market market, int i)
        {
            double t = Target[i], m = Made[i] = market.LastProduction(city, good);
            double epsilon = Math.Max(1, t) * 1e-12;
            Check(double.IsFinite(t) && t > 0 && m >= 0 && m <= t + epsilon, $"{Key} day {i + 1}: {m}/{t}");
            targetSum += t;
            madeSum += m;
            if (t - m > epsilon) shortDays++;
            if (m == 0) zeroDays++;
        }
        public object Totals() => new { target = targetSum, made = madeSum, shortDays, zeroDays };
    }

    sealed record Entry(double At, string Kind, string City, string Good, int Units, decimal Amount, decimal Cash);

    static object Run(Balance rules, int seed, string mode)
    {
        var sim = new Simulation(rules, Home, (ulong)seed);
        bool route = mode == "route";
        var market = sim.Market;
        var roads = market.Roads.Progress ?? throw new InvalidDataException("Missing road gauges");
        Dictionary<string, double> Gauges() => rules.Cities.Keys.ToDictionary(c => c, roads.Gauge);
        var startGauges = Gauges();
        var startCash = sim.Cash;
        Check(sim.Power == 20 && sim.Capacity == 72 && sim.CargoCount == 0 && sim.Rivals.Count == 0, "Party");
        Line[] lines = [new(Tiel, "arquebus"), new(Tiel, "dyed_cloth"), new(Tiel, "craft"), new("waldheim", "glass")];
        var ledger = new List<Entry>();
        sim.CashBook = (kind, city, good, units, amount) =>
            ledger.Add(new(sim.WorkshopClock, kind, city, good, units, amount, sim.Cash));
        if (route)
        {
            // A real, paid initial load, before the first lap. Later refills are the core's own.
            Check(sim.Trade("barley", true, 30).Units == 30, "Initial food");
            AutoStop[] stops = [new(Home, new(), new() { [Woad] = new(sim.Capacity, 0) }),
                                new(Tiel, new(), new() { [Woad] = new(0, -1) })];
            Check(sim.ConfigureAutoTrade("manual", stops) && sim.StartAutoTrade(), "Route start");
        }
        var snapshots = new List<object>();
        int encounters = 0, hungryDays = 0, dropped = 0;
        for (int day = 1; day <= 720; day++)
        {
            foreach (var line in lines) line.Before(market, day - 1);
            sim.CatchUp(1); // normal automatic encounter policy, events and growth
            foreach (var line in lines) line.After(market, day - 1);
            Check(sim.Day == day && sim.WorkshopClock == day && !sim.Bankrupt && sim.AutoTradeRunning == route &&
                (route || (sim.CityId == Home && sim.ActiveJourney == null)), $"Clock/route {seed} {mode} {day}");
            var events = sim.DrainEvents();
            encounters += events.Count(e => e.Kind == "encounter");
            dropped += events.Where(e => e.Kind is "fled" or "fight_lost").Sum(e => e.Units);
            if (events.Any(e => e.Kind == "hungry")) hungryDays++;
            if (day is not (360 or 720)) continue;
            Check(startCash + ledger.Sum(e => e.Amount) == sim.Cash, "Cash ledger");
            int bought = ledger.Where(e => e is { Kind: "buy", City: Home, Good: Woad, Amount: < 0 }).Sum(e => e.Units);
            int sold = ledger.Where(e => e is { Kind: "sell", City: Tiel, Good: Woad, Amount: > 0 }).Sum(e => e.Units);
            Check(!route || sold > 0, $"No real sale {seed} day {day}");
            var gauges = Gauges();
            var held = sim.CargoSummary().GetValueOrDefault(Woad);
            snapshots.Add(new { days = sim.Day, totals = lines.ToDictionary(l => l.Key, l => l.Totals()),
                gauges, gaugeTotal = gauges.Values.Sum(), ledgerCount = ledger.Count, sim.Cash, sim.AutoLaps,
                book = sim.WorkshopBook, bought, sold, held = held.Units, heldCost = held.Cost, dropped, encounters, hungryDays });
        }
        return new { seed, mode, startCash, sim.Power, sim.Capacity, startGauges, ledger,
            lines = lines.ToDictionary(l => l.Key, l => new { l.Target, l.Made }), snapshots };
    }

    static int Main(string[] args)
    {
        if (args is not ["measure", var input, var output, "--under-lock"])
        {
            Console.Error.WriteLine("WorkshopMeasure measure <p0_economy.json> <new.json> --under-lock");
            return 2;
        }
        if (Path.Exists(output)) throw new IOException("Output exists: " + output);
        using var source = File.OpenRead(input);
        var inputSha256 = Convert.ToHexStringLower(SHA256.HashData(source));
        source.Position = 0;
        using var json = JsonDocument.Parse(source, new JsonDocumentOptions { AllowDuplicateProperties = false });
        var data = Balance.Load(input);
        Check(json.RootElement.GetProperty("map").GetProperty("min_city_km").GetDouble() == 150 &&
            data.Cities.Count == 28 && data.Travel.Tiered && data.TravelRoutes.Length == 67 &&
            data.PriceModel is { Noise: not null, Events: not null } && data.Population.Growth != null &&
            data.Encounters.ChancePerDay.Values.Any(p => p > 0) && data.AutoTrade?.ProvisionPaddingDays != null &&
            !data.Schedule.Enabled && !data.Schedule.OfflineBatch && !data.CargoMerge.Enabled, "Expected live daily map");
        // Measurement-only initial conditions; don't change economy or travel parameters.
        var power = data.Encounters.Power;
        var count = (int)((20 - power.PerPerson) / power.PerHorse);
        var rules = data with { Rivals = [], Player = data.Player with { StartingCash = 1_000_000m,
            StartParty = new StartParty(Enumerable.Repeat("normal", count).ToArray(), 0), CargoCapacity = null } };
        using var dll = File.OpenRead(typeof(WorkshopMeasure).Assembly.Location);
        var dllSha256 = Convert.ToHexStringLower(SHA256.HashData(dll));
        var runs = (from seed in Seeds from mode in new[] { "idle", "route" } select Run(rules, seed, mode)).ToArray();
        using (var file = new FileStream(output, FileMode.CreateNew, FileAccess.Write))
            JsonSerializer.Serialize(file, new { schema = 1, inputSha256, dllSha256, cities = data.Cities.Keys, runs },
                new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
        Console.WriteLine($"PASS workshop: {runs.Length} runs, 360/720 days; {output}");
        return 0;
    }
}

// Read-only, compiled only here. A closed-laps-only ledger would omit goods still in transit.
namespace Muyeok.Core
{
    public sealed partial class Simulation
    {
        internal double WorkshopClock => _timeDays;
        internal RouteMoney WorkshopBook => _autoCurrent.Values.Aggregate(AutoTotal, (a, b) => a.Plus(b));
    }
}
