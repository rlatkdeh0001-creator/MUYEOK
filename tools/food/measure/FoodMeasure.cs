using System.Security.Cryptography;
using System.Text.Encodings.Web;
using System.Text.Json;
using Muyeok.Core;

internal static partial class Exp2Measure
{
    sealed record Purchase(double At, string City, string Good, int Units, decimal Cost);
    sealed class Book
    {
        public Dictionary<string, decimal> Flows { get; } = new();
        public List<Purchase> Passes { get; } = new();
        public void Record(double at, bool moving, string kind, string city, string good, int units, decimal amount)
        {
            Flows[kind] = Flows.GetValueOrDefault(kind) + amount;
            if (moving && kind == "buy") Passes.Add(new(at, city, good, units, -amount));
        }
    }

    static void SelfTest()
    {
        var b = new Book();
        b.Record(0, false, "buy", "a", "x", 2, -10);
        b.Record(1, true, "forced_food", "b", "x", 1, -5);
        b.Record(1, true, "inn_food", "b", "x", 1, -8);
        b.Record(1.5, true, "buy", "b", "x", 3, -15.5m);
        Check(b.Passes.SequenceEqual([new Purchase(1.5, "b", "x", 3, 15.5m)]) &&
            b.Flows["buy"] == -25.5m && b.Flows.Values.Sum() == -38.5m, "waypoint isolation / cash signs");
        Console.WriteLine("PASS CashBook (no simulation)");
    }

    // Run calls Audit before each yield. Keep EXP2's single-call check, then compare the
    // independent daily observer to the very same in-memory state (one iterator at a time).
    static (int Horizon, string State) checkpoint;
    static void Audit(Simulation observed, Simulation fresh, int horizon, string label)
    {
        fresh.CatchUp(horizon);
        checkpoint = (horizon, observed.Save());
        Check(checkpoint.State == fresh.Save(), $"Single CatchUp differs: {label} {horizon}");
    }

    static int Measure(string input, string output, ulong seed)
    {
        using var file = new FileStream(output, FileMode.CreateNew);
        var data = Balance.Load(input);
        Check(data.Cities.Count == 28 && data.Travel.Tiered && data.Travel.BaseKmPerDay == 25 &&
            !data.Schedule.Enabled && !data.Schedule.OfflineBatch && !data.CargoMerge.Enabled, "Expected live daily map");
        var auto = new List<object>();
        var food = new List<object>();
        foreach (var (route, stops) in Seven)
        foreach (var mode in new[] { "auto", "profit" })
        {
            var sim = Party(data, stops, mode, seed);
            var book = new Book();
            sim.CashBook = (kind, city, good, units, amount) => {
                if (sim.ActiveJourney is { } journey && kind == "buy")
                    Check(journey.Legs.SkipLast(1).Any(l => l.B == city) &&
                        data.FoodRule.Classes.Contains(data.Goods[good].Class), $"Not a food waypoint: {city} {good}");
                book.Record(sim.ProbeClock, sim.ActiveJourney != null, kind, city, good, units, amount);
            };
            Check(sim.StartAutoTrade(), "Cannot start " + route);
            var slots = new List<int> { sim.ProbeFoodSlots };
            var usable = new List<int> { sim.FoodCarried };
            int hungryDays = 0;
            foreach (var row in Run(data, route, stops, mode, seed))
            {
                var horizon = checkpoint.Horizon;
                while (sim.Day < horizon && !sim.Bankrupt)
                {
                    sim.CatchUp(1);
                    Check(sim.Day == slots.Count && sim.Capacity == 72, $"Daily sample: {route} {sim.Day}");
                    if (sim.DrainEvents().Any(e => e.Kind == "hungry")) hungryDays++;
                    slots.Add(sim.ProbeFoodSlots);
                    usable.Add(sim.FoodCarried);
                }
                Check(sim.Save() == checkpoint.State, $"Daily replay differs: {route} {mode} {seed} {horizon}");
                auto.Add(row);
                food.Add(new { route, mode, scenario = "events", seed, horizon, sim.Capacity, hungryDays,
                    slots = slots.ToArray(), usable = usable.ToArray(), closed = sim.AutoTotal, current = sim.ProbeOpen,
                    flows = new Dictionary<string, decimal>(book.Flows), passes = book.Passes.ToArray(),
                    passUnits = book.Passes.Sum(p => p.Units), passCost = book.Passes.Sum(p => p.Cost) });
            }
        }
        static string Digest(string path) => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)));
        var raw = new { dataSha256 = Digest(input), dllSha256 = Digest(typeof(Exp2Measure).Assembly.Location), seed,
            cityNames = data.Cities.ToDictionary(c => c.Key, c => c.Value.Name), auto, food };
        JsonSerializer.Serialize(file, raw, new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
        return 0;
    }

    static int Main(string[] args)
    {
        if (args is ["--self-test"]) { SelfTest(); return 0; }
        if (args is ["seed", var input, var output, var number, "--under-lock"] && ulong.TryParse(number, out var seed)
            && seed is 2026 or 2529 or 7 or 42 or 12345) return Measure(input, output, seed);
        Console.Error.WriteLine("FoodMeasure --self-test | seed <input> <new.json> <seed> --under-lock");
        return 2;
    }
}

namespace Muyeok.Core
{
    public sealed partial class Simulation
    {
        internal int ProbeFoodSlots => _cargo.Where(l => IsFood(l.Good)).Sum(l => l.Units);
        internal RouteMoney ProbeOpen => _autoCurrent.Values.Aggregate(new RouteMoney(), (a, b) => a.Plus(b));
    }
}
