using System.Security.Cryptography;
using System.Text.Encodings.Web;
using System.Text.Json;
using Muyeok.Core;

internal static class RoadMeasure
{
    public static int Main(string[] args) => Exp2Measure.Road(args);
}

// The EXP2 runner is linked, not invoked: its 750 km focus and km/25 are not R1 measurements.
internal static partial class Exp2Measure
{
    const int RouteSeed = 2529;
    sealed record DriveRow(string From, string To, bool Direct, string[] Path, string[] Tiers, double Km, double Days);

    static DriveRow Drive(Balance data, string from, string to, bool direct)
    {
        // Isolate motion; food consumption is disabled symmetrically even in non-grain towns.
        var rules = data with { Rivals = [], RivalMeet = null, PriceModel = data.PriceModel with { Events = null },
            Supply = data.Supply with { PerPersonMonth = 0, PerHorseMonth = 0 },
            Encounters = data.Encounters with { ChancePerDay = new() } };
        var sim = new Simulation(rules, from, RouteSeed);
        Check(direct ? sim.BeginDirectTravel(to) : sim.BeginTravel(to), $"Departure {from}>{to}");
        var plan = sim.ActiveJourney!;
        var eta = sim.RemainingTravelDays;
        while (sim.ActiveJourney != null)
        {
            var next = sim.ProbeBoundary;
            Check(!sim.Manual && !sim.Hungry && next > sim.ProbeClock && next < 365, "No progress");
            sim.AdvanceTo(next);
            Check(sim.ProbeClock == next && !sim.Bankrupt, "Journey clock");
        }
        Check(sim.CityId == to && Math.Abs(sim.ProbeClock - eta) < 1e-8, $"Wrong arrival {from}>{to}");
        return new(from, to, direct, plan.Legs.Select(l => l.B).Prepend(from).ToArray(),
            plan.Legs.Select(l => l.Road.Tier).ToArray(), plan.TotalKm, sim.ProbeClock);
    }

    sealed record Contact(int Day, string From, string To, string Tier, double RateBeforeTick,
        string Monster, bool Avoided, string Outcome);
    sealed record WestRow(int Seed, int Horizon, int Days, bool Bankrupt, int Laps, decimal Cash,
        double Power, string Policy, Dictionary<string, double> TierDays, Contact[] Events);

    // Reproduce the high-risk western survey pair, observing the actual leg BEFORE each tick.
    // Ties run DayTick before arrival; a stall may end on that tick, so record the prior rate, not a chase speed.
    static WestRow West(Balance rules, int horizon)
    {
        string[] stops = ["tiel", "westheim"];
        Simulation Start()
        {
            var s = Party(rules, stops, "auto", RouteSeed);
            Check(s.StartAutoTrade(), "West start");
            return s;
        }
        var sim = Start();
        var contacts = new List<Contact>();
        var exposure = new Dictionary<string, double>();
        while (sim.Day < horizon && !sim.Bankrupt)
        {
            Check(!sim.Manual && sim.AutoTradeRunning && sim.ActiveJourney != null, "West not automatic");
            var leg = sim.ActiveJourney!.Legs[sim.LegIndex];
            Check(stops.Contains(leg.A) && stops.Contains(leg.B), "Western route detoured");
            var tier = leg.Road.Tier;
            var rate = sim.TravelRate;
            var target = sim.ProbeBoundary;
            var dt = target - sim.ProbeClock;
            Check(dt > 0, "West stalled clock");
            exposure[tier] = exposure.GetValueOrDefault(tier) + dt;
            sim.CatchUp(dt);
            Check(sim.ProbeClock == target && sim.PendingEncounter is null, "West clock or open encounter");
            var events = sim.DrainEvents();
            var roll = events.SingleOrDefault(e => e.Kind is "encounter" or "monster_avoided");
            var resolved = events.SingleOrDefault(e => e.Kind is "fight_won" or "fight_lost" or "fled" or "potion_used");
            Check((roll?.Kind == "encounter") == (resolved != null), "Catch/outcome mismatch");
            if (roll == null) continue;
            var monster = rules.Encounters.Tiers.Values.Single(m => m.Name == roll.Detail);
            var avoids = monster.Avoids && sim.Power >= rules.Encounters.AvoidRatio * monster.Power;
            Check((roll.Kind == "monster_avoided") == avoids && target == sim.Day, "Not power-based avoidance");
            contacts.Add(new(sim.Day, leg.A, leg.B, tier, rate, roll.Detail, avoids, resolved?.Kind ?? roll.Kind));
        }
        Audit(sim, Start(), horizon, "western auto");
        return new(RouteSeed, horizon, sim.Day, sim.Bankrupt, sim.AutoLaps, sim.Cash,
            sim.Power, sim.Policy.Monster, exposure, contacts.ToArray());
    }

    internal static int Road(string[] args)
    {
        if (args is ["selftest", var fixture]) { TestRoad(Balance.Load(fixture)); return 0; }
#if DEBUG
        if (args is ["time19", var source, "--under-lock"]) return Offline19(Balance.Load(source), true);
#endif
        if (args is not ["measure", var input, var output, "--under-lock"]) return 2;
        if (File.Exists(output)) throw new IOException(output);
        var rules = Balance.Load(input);
        Check(rules.Cities.Count == 28 && rules.Routes.Length == 36 && rules.Travel.Links?.Length == 67 &&
            !rules.Schedule.Enabled && !rules.Schedule.OfflineBatch && !rules.CargoMerge.Enabled, "R1 world required");
        var fixedLegs = Seven.SelectMany(r => r.Stops.Select((a, i) => (a, b: r.Stops[(i + 1) % r.Stops.Length]))).Distinct();
        var drives = rules.Travel.Links!.Select(l => Drive(rules, l.A, l.B, true))
            .Concat(fixedLegs.Select(p => Drive(rules, p.a, p.b, false))).ToArray();
        var auto = (from r in Seven from mode in new[] { "auto", "profit" }
                    from row in Run(rules, r.Name, r.Stops, mode, RouteSeed) select row).ToArray();
        var roundTrips = rules.Routes.SelectMany(r => Run(rules, $"{r.A}>{r.B}", [r.A, r.B], "auto", RouteSeed)).ToArray();
        var rivals = Rivals(rules, []).ToArray();
        var report = new { schema = 2, dataSha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(input))),
            cityNames = rules.Cities.ToDictionary(c => c.Key, c => c.Value.Name),
            roads = rules.Routes.Select(r => new { from = r.A, to = r.B }), drives, auto, roundTrips, rivals,
            west = West(rules, 720) };
        using var file = new FileStream(output, FileMode.CreateNew);
        JsonSerializer.Serialize(file, report, new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
        return 0;
    }
}
