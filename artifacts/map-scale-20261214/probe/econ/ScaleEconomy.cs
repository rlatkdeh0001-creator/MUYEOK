using System.Security.Cryptography;
using System.Text.Encodings.Web;
using System.Text.Json;
using Muyeok.Core;

internal static class ScaleEconomy
{
    static void Check(bool ok, string why)
    {
        if (!ok) throw new InvalidDataException(why);
    }

    static object ShelfLoss(Balance rules, double days) => rules.Goods
        .Where(g => g.Value.ShelfLifeDays.HasValue).ToDictionary(g => g.Key, g =>
        {
            var life = g.Value.ShelfLifeDays!.Value;
            var ticks = (int)Math.Floor(days);
            return new { shelfDays = life, ticks, lostDays = Math.Min(life, ticks),
                fraction = Math.Min(1.0, (double)ticks / life), expired = ticks >= life };
        });

    // Reference trip: no speed changes, manual boost, encounters, hunger, or meetings.
    static object Focus(Balance rules)
    {
        var test = rules with { Rivals = [], RivalMeet = null,
            PriceModel = rules.PriceModel with { Events = null },
            Encounters = rules.Encounters with { ChancePerDay = new() } };
        var sim = new Simulation(test, "tiel", 2529);
        var plan = sim.FindRoute("tamast") ?? throw new InvalidDataException("No route to Tamast");
        var path = plan.Legs.Select(l => l.B).Prepend("tiel").ToArray();
        Check(path.SequenceEqual(["tiel", "kornfeld", "tamast"]), "Unexpected focus waypoints");
        var days = plan.TotalKm / test.Travel.BaseKmPerDay;
        var food = (int)Math.Ceiling(sim.FoodPerMonth * days / test.Time.GameDaysPerMonth);
        Check(sim.Trade(test.Supply.ForcedFoodGood, true, food).Units == food && sim.BeginTravel("tamast"),
            "Cannot supply or start reference trip");
        sim.CatchUp(days - 0.01);
        Check(sim.Destination == "tamast" && sim.LegIndex == 1, "Early arrival or missing waypoint");
        sim.AdvanceTo(days);
        Check(sim.CityId == "tamast" && sim.Destination is null && !sim.DrainEvents().Any(e => e.Kind == "hungry"),
            "Reference trip did not arrive at base speed");
        return new { path, km = plan.TotalKm, days, measuredDays = sim.Day, foodUsed = food - sim.FoodCarried,
            shelfLoss = ShelfLoss(test, days) };
    }

    static readonly (string Name, string[] Stops)[] Seven = [
        ("K-T-S", ["kornfeld", "tiel", "salzbrueck"]), ("K-T", ["kornfeld", "tiel"]),
        ("K-S", ["kornfeld", "salzbrueck"]), ("T-S", ["tiel", "salzbrueck"]),
        ("T-E", ["tiel", "eisenburg"]), ("E-T-K", ["eisenburg", "tiel", "kornfeld"]),
        ("T-Ta", ["tiel", "tamast"]) ];

    static object Cities(Simulation sim) => sim.Rules.Cities.ToDictionary(c => c.Key, c =>
    {
        var id = c.Key;
        var pop = sim.Market.Population(id);
        var log = sim.Market.GrowthLog.Where(g => g.City == id).ToArray();
        return new { fulfillment = sim.Market.Fulfillment(id), fulfillmentNow = sim.Market.FulfillmentNow(id),
            startPopulation = c.Value.Pop, population = pop, growth = pop - c.Value.Pop,
            grows = log.Count(g => g.To > g.From), shrinks = log.Count(g => g.To < g.From),
            gauge = sim.Market.FoodGauge(id) };
    });

    // Same fixtures as AutoRouteTest.Party and AutoRouteFixMeasure. No product or test files edited.
    static Simulation Party(Balance data, string[] stops, string mode, bool calm, ulong seed)
    {
        var power = data.Encounters.Power;
        var horses = (int)((20 - power.PerPerson) / power.PerHorse);
        var rules = data with {
            Player = data.Player with { StartParty = new StartParty(Enumerable.Repeat("normal", horses).ToArray(), 0),
                StartingCash = 10000m, CargoCapacity = null }, Rivals = [], RivalMeet = null,
            Encounters = calm ? data.Encounters with { ChancePerDay = new() } : data.Encounters,
            PriceModel = calm ? data.PriceModel with { Events = null } : data.PriceModel };
        var sim = new Simulation(rules, stops[0], seed);
        Check(sim.Power == 20 && sim.Capacity == 72 && sim.CargoCount == 0 &&
            sim.ConfigureAutoTrade(mode, stops.Select(c => new AutoStop(c, new(), new())).ToArray()), "Party setup");
        return sim;
    }

    sealed class Aging
    {
        public int Bought { get; set; }
        public int LostUnitDays { get; set; }
        public int Expired { get; set; }
        public decimal ExpiredCost { get; set; }
    }

    static IEnumerable<object> Auto(Balance rules, bool smoke, bool audit)
    {
        (bool Calm, ulong Seed)[] cases = [(true, 2529), (false, 2529), (false, 7), (false, 99)];
        foreach (var (name, stops) in Seven)
        foreach (var mode in new[] { "auto", "profit" })
        foreach (var (calm, seed) in cases)
        {
            if (smoke && (name != "K-T-S" || mode != "auto" || calm || seed != 2529)) continue;
            foreach (var row in Run(rules, name, stops, mode, calm, seed, smoke, audit)) yield return row;
        }
        if (smoke) yield break;
        foreach (var road in rules.Routes)
            foreach (var row in Run(rules, road.A + ">" + road.B, [road.A, road.B], "auto", false, 2529, false, audit))
                yield return row;
    }

    static IEnumerable<object> Run(Balance rules, string route, string[] stops, string mode,
        bool calm, ulong seed, bool smoke, bool audit)
    {
        var sim = Party(rules, stops, mode, calm, seed);
        var startCash = sim.Cash;
        var journeys = stops.Select((s, i) => sim.RouteBetween(s, stops[(i + 1) % stops.Length])!).ToArray();
        if (route.Contains('>')) Check(journeys.All(j => j.Legs.Count == 1), "Indirect road: " + route);
        var laps = 0;
        double lapStart = 0, departure = 0, hungryElapsedDays = 0;
        var visits = new int[stops.Length];
        var elapsed = new double[stops.Length];
        int missed = 0, hungryDays = 0, endHungry = 0, forced = 0, inn = 0, sold = 0, bought = 0, loot = 0, dropped = 0;
        int encounters = 0, avoided = 0, won = 0, lost = 0, fled = 0, potion = 0;
        var aging = rules.Goods.Where(g => g.Value.ShelfLifeDays.HasValue).ToDictionary(g => g.Key, _ => new Aging());
        sim.CashBook = (kind, city, good, units, amount) => {
            if (kind == "sell") sold += units;
            if (kind != "buy") return;
            bought += units;
            if (aging.TryGetValue(good, out var a)) a.Bought += units;
        };
        Check(sim.StartAutoTrade(), "Start failed: " + route);
        int[] checkpoints = smoke ? [90] : [360, 720];
        foreach (var horizon in checkpoints)
        {
            while (sim.Day < horizon && !sim.Bankrupt)
            {
                var target = sim.ProbeBoundary;
                var nextDay = target == sim.Day + 1;
                var dt = target - sim.ProbeClock;
                Check(dt > 0 && sim.AutoTradeRunning && !sim.Bankrupt, $"No progress: {route} {sim.Day}");
                // DayTick ages cargo before eating, combat, and any simultaneous stop. Count each expiry once.
                if (nextDay)
                    foreach (var lot in sim.ProbeFresh())
                    {
                        var a = aging[lot.Good];
                        a.LostUnitDays += lot.Units;
                        if (lot.Left != 1) continue;
                        a.Expired += lot.Units;
                        a.ExpiredCost += lot.Cost * lot.Units;
                    }
                var cursor = sim.AutoCursor;
                if (sim.Hungry) hungryElapsedDays += dt;
                sim.CatchUp(dt);
                var events = sim.DrainEvents();
                if (sim.Bankrupt)
                    Check(sim.ProbeClock == target && nextDay && sim.NegativeDays == rules.Finance.BankruptcyNegativeDays &&
                        !sim.AutoTradeRunning && events.Count(e => e.Kind == "bankrupt") == 1, "Bad terminal state: " + route);
                else Check(sim.ProbeClock == target && !sim.Bankrupt, "Clock diverged: " + route);
                if (events.Any(e => e.Kind == "hungry")) hungryDays++;
                if (nextDay && sim.Hungry) endHungry++;
                foreach (var e in events)
                    switch (e.Kind)
                    {
                        case "hungry": missed += e.Units; break;
                        case "forced_food": forced += e.Units; break;
                        case "inn_food": inn += e.Units; break;
                        case "encounter": encounters++; break;
                        case "monster_avoided": avoided++; break;
                        case "fight_won": won++; loot += e.Units; break;
                        case "fight_lost": lost++; dropped += e.Units; break;
                        case "fled": fled++; dropped += e.Units; break;
                        case "potion_used": potion++; break;
                    }
                if (cursor != sim.AutoCursor)
                {
                    var index = (cursor + stops.Length - 1) % stops.Length;
                    Check(sim.CityId == stops[cursor], "Missed trade stop");
                    elapsed[index] += target - departure;
                    visits[index]++;
                    departure = target;
                    if (cursor == 0) { lapStart = target; laps++; }
                }
            }
            // The core freezes bankrupt worlds. Never extend post-bankruptcy exposure or profits.
            var days = sim.Bankrupt ? sim.Day : horizon;
            Check(laps == sim.AutoLaps && sim.Day == days, "Wrong lap or horizon");
            // Independent conservation checks: physical cargo, hunger events, and unmodified single-call replay.
            var fromCargo = bought + loot - sold - dropped - sim.CargoCount;
            var foodDue = sim.FoodPerMonth * days / rules.Time.GameDaysPerMonth;
            Check(fromCargo >= 0 && foodDue - fromCargo == missed && missed == forced + inn + sim.HungerDebt,
                $"Food does not reconcile: {route} {days}");
            if (audit || smoke || sim.Bankrupt)
            {
                var twin = Party(rules, stops, mode, calm, seed);
                Check(twin.StartAutoTrade(), "Replay start");
                twin.CatchUp(horizon);
                Check(sim.Save() == twin.Save(), $"Observation changes state: {route} {mode} {seed} {days}");
            }
            var actualShelfLoss = aging.ToDictionary(p => p.Key, p => new { p.Value.Bought, p.Value.LostUnitDays,
                p.Value.Expired, p.Value.ExpiredCost, held = sim.ExpiredCount(p.Key) });
            var legs = journeys.Select((j, i) => new {
                from = stops[i], to = j.Destination, via = j.Legs.SkipLast(1).Select(l => l.B).ToArray(),
                km = j.TotalKm, baseDays = j.TotalKm / rules.Travel.BaseKmPerDay,
                trips = visits[i], elapsedDays = elapsed[i], meanDays = visits[i] == 0 ? (double?)null : elapsed[i] / visits[i]
            }).ToArray();
            yield return new { route, mode, scenario = calm ? "calm" : "events", seed, horizon, days, sim.Bankrupt, sim.NegativeDays, stops, legs,
                laps, baseLapDays = legs.Sum(l => l.baseDays), meanLapDays = laps == 0 ? (double?)null : lapStart / laps,
                openLegDays = days - departure, openLapDays = days - lapStart, sim.Destination,
                startCash, sim.Cash, cashPerDay = (sim.Cash - startCash) / days, cargo = sim.CargoCount,
                cargoCost = sim.CargoSummary().Values.Sum(c => c.Cost), completeLapNet = sim.AutoTotal.Net,
                foodDue, fromCargo, forcedGrain = forced, innMeals = inn, foodEaten = fromCargo + forced + inn,
                sim.HungerDebt, missedUnits = missed, hungryDays, endHungryDays = endHungry, hungryElapsedDays,
                encounters, avoided, won, lost, fled, potion, dropped, actualShelfLoss,
                expiredUnits = aging.Values.Sum(a => a.Expired), expiredHeld = actualShelfLoss.Values.Sum(a => a.held),
                expiredCost = aging.Values.Sum(a => a.ExpiredCost), lostUnitDays = aging.Values.Sum(a => a.LostUnitDays),
                routeFulfillment = stops.Average(sim.Market.Fulfillment), cities = Cities(sim) };
        }
    }

    sealed record RivalRow(string Scenario, string Level, int Seed, int Days, decimal StartCash, decimal Cash,
        decimal Worth, int Animals, int Wagons, int Trips, bool Bankrupt, decimal BookError, object Cities, int Rank = 0);

    static IEnumerable<RivalRow> Rivals(Balance data)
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
                for (var day = 1; day <= 720; day++)
                {
                    world.AdvanceDay();
                    if (day != 360 && day != 720) continue;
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
        if (args.Length is < 2 or > 3 || args.Length == 3 && args[2] is not ("--smoke" or "--audit"))
        {
            Console.Error.WriteLine("ScaleEconomy <p0_economy.json> <new-output.json> [--smoke|--audit]");
            return 2;
        }
        if (File.Exists(args[1])) throw new IOException("Output already exists: " + args[1]);
        var rules = Balance.Load(args[0]);
        var kmPerDay = rules.Travel.BaseKmPerDay;
        Check(kmPerDay == 25, "Base travel rate changed");
        var roads = rules.Routes.Select(r => new { from = r.A, to = r.B, km = r.Km, days = r.Km / kmPerDay,
            shelfLoss = ShelfLoss(rules, r.Km / kmPerDay) }).ToArray();
        var smoke = args.Contains("--smoke");
        var audit = args.Contains("--audit") || smoke;
        Check(!rules.CargoMerge.Enabled && !rules.Schedule.Enabled && !rules.Schedule.OfflineBatch,
            "Requires daily rules and original per-unit cargo");
        var auto = Auto(rules, smoke, audit).ToArray();
        var report = new { schema = 1, dataSha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(args[0]))),
            kmPerDay, roads, focus = Focus(rules), smoke, audit, cityNames = rules.Cities.ToDictionary(c => c.Key, c => c.Value.Name),
            auto, rivals = smoke ? [] : Rivals(rules).ToArray() };
        using var file = new FileStream(args[1], FileMode.CreateNew);
        JsonSerializer.Serialize(file, report, new JsonSerializerOptions {
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
        return 0;
    }
}

// Compiled only inside this probe. The product has no public exact waypoint clock or per-lot expiry stream.
// Read-only: observe natural tick/waypoint boundaries, never set a field or replace an algorithm.
namespace Muyeok.Core
{
    public sealed partial class Simulation
    {
        internal double ProbeClock => _timeDays;
        internal double ProbeBoundary => TravelRate <= 0 ? Day + 1 : Math.Min(Day + 1,
            _timeDays + Math.Max(0, _legEndOffset - _journeyPos) / (TravelRate * Rules.Travel.BaseKmPerDay));
        internal IEnumerable<(string Good, int Units, int Left, decimal Cost)> ProbeFresh()
        {
            foreach (var lot in _cargo)
                if (Remaining(lot) is int left && left > 0) yield return (lot.Good, lot.Units, left, lot.Cost);
        }
    }
}