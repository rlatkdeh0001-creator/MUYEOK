using System.Text.Json;
using Muyeok.Core;

internal static partial class FoodChecks
{
    private static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidDataException(message);
    }

    private static AutoStop Stop(string city) => new(city, new(), new());

    public static int Main(string[] args)
    {
        try
        {
            var rules = Balance.Load(Path.Combine(args[0], "balance-data", "p0_economy.json"));
            FirstCrossing(rules);
            Check(rules.AutoTrade!.ProvisionPaddingDays == 2, "live padding key");
            foreach (var mode in new[] { "manual", "auto", "profit" }) Departure(rules, mode);
            Departure(rules with { AutoTrade = rules.AutoTrade with { ProvisionPaddingDays = 5 } }, "manual");
            RestrictedStop(rules);
            ConsecutiveSeller(rules);
            MarketLimits(rules);
            ThroughFreight(rules);
            BrokeSeller(rules);
            SplitPriorities(rules);
            return 0;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"FAIL resupply: {e}");
            return 1;
        }
    }

    private static void Departure(Balance rules, string mode)
    {
        var sim = AutoRouteTest.Party(rules, 20, origin: "tiel");
        var stock = sim.Market.ExportStock();
        stock["P|tiel|grain"] = stock["P|tiel|cloth"] = 200;
        sim.Market.ImportStock(stock);
        var start = Stop("tiel");
        start.Orders["cloth"] = new AutoOrder(sim.Capacity, 0);
        foreach (var good in rules.Goods.Keys.Where(g => g != "grain")) start.Priority[good] = "forbid";
        // Tiel -> Mittelfeld -> Kornfeld -> Tamast (no food) -> Kornfeld is the longest gap.
        var road = sim.FindRoute("tamast")!.Legs;
        var padding = rules.AutoTrade!.ProvisionPaddingDays!.Value;
        int Need(double days) => (int)Math.Ceiling((days + padding) * sim.FoodPerMonth / rules.Time.GameDaysPerMonth);
        var first = Need(sim.EstimateDays(road[0]));
        var second = Need(sim.EstimateDays(road[1]));
        var peak = Need(sim.EstimateDays(road[2]) + sim.EstimateDays(road[2].Reverse()));
        Check(sim.ConfigureAutoTrade(mode, [start, Stop("tamast")]) && sim.StartAutoTrade(), "departure setup");
        Check(sim.FoodCarried == first, $"{mode} departure to first seller: expected {first} got {sim.FoodCarried}");
        var empty = sim.Capacity - sim.CargoCount;
        Check(empty >= peak - first && (mode != "manual" || empty == peak - first),
            $"{mode} expected {peak-first} reserved slots, got {empty}");
        Console.WriteLine($"PASS {mode} pad={padding}: first={first} next={second} peak={peak} reserved={peak-first} empty={empty} capacity={sim.Capacity}");
        var departure = sim.Save();
        var elapsed = sim.EstimateDays(road[0]) + 1e-6;
        sim.AdvanceTo(elapsed);
        Check(sim.FoodCarried == second && sim.AutoCursor == 1 && sim.LegIndex == 1, "second segment fill");
        var midway = sim.Save();
        var loaded = Simulation.Load(sim.Rules, midway);
        Check(loaded.Save() == midway, "waypoint save mismatch");
        loaded.AdvanceTime(0);
        Check(loaded.Save() == midway, "repeat fill after reload");
        elapsed += sim.EstimateDays(road[1]);
        sim.AdvanceTo(elapsed);
        Check(sim.FoodCarried == peak && sim.CargoCount <= sim.Capacity && sim.LegIndex == 2, "food past non-seller");
        if (mode == "manual") Check(sim.CargoCount == sim.Capacity, "reserved space not actually filled");
        sim.AdvanceTo(63);
        var offline = Simulation.Load(sim.Rules, departure);
        offline.CatchUp(63);
        loaded.CatchUp(63 - JsonSerializer.Deserialize<SaveData>(midway)!.TimeDays);
        Check(sim.AutoLaps == 1 && sim.Day == 63 && !sim.Bankrupt && sim.HungerDebt == 0 &&
            sim.DrainEvents().All(e => e.Kind is not ("hungry" or "forced_food" or "inn_food")), "first lap hunger");
        var lap = sim.AutoBook.Single();
        foreach (var city in new[] { "mittelfeld", "kornfeld" })
            Check(lap.Cities[city] is { Food: > 0, Sales: 0, Purchases: 0 }, "waypoint in lap ledger");
        Check(sim.Save() == loaded.Save() && sim.Save() == offline.Save(), "split, reload or CatchUp diverged");
        Console.WriteLine($"PASS {mode} pad={padding}: both waypoints, 63 days through lap, ledger and v4 replay");
    }

    // The party already has exactly enough grain to reach Mittelfeld. No regular purchases at Tiel.
    private static void FirstCrossing(Balance rules)
    {
        var sim = AutoRouteTest.Party(rules, 20, origin: "tiel");
        var start = Stop("tiel");
        foreach (var good in rules.Goods.Keys) start.Priority[good] = "forbid";
        var road = sim.FindRoute("tamast")!.Legs;
        Check(road.Select(l => l.B).SequenceEqual(["mittelfeld", "kornfeld", "tamast"]), "focus route");
        var at = sim.EstimateDays(road[0]);
        var grain = (int)Math.Floor(at) * sim.FoodPerMonth / rules.Time.GameDaysPerMonth;
        Check(sim.ConfigureAutoTrade("auto", [start, Stop("tamast")]) && sim.StartAutoTrade(), "start");
        // Seed the already-departed journey, so the departure market cannot sell the test cargo.
        var saved = JsonSerializer.Deserialize<SaveData>(sim.Save())!;
        saved.Cargo.AddRange(Enumerable.Repeat(new SaveLot("grain", "tiel", 0, 1m), grain));
        sim = Simulation.Load(sim.Rules, JsonSerializer.Serialize(saved));
        Check(sim.FoodCarried == grain && sim.CargoCount == grain, "departure inventory");
        sim.AdvanceTo(at - 1e-6);
        Check(sim.LegIndex == 0 && sim.FoodCarried == 0 && !sim.Hungry, "last meal before crossing");
        var cash = sim.Cash;
        var costs = 0m;
        var units = 0;
        sim.CashBook = (kind, city, good, amount, change) =>
        {
            Check(kind == "buy" && city == "mittelfeld" && sim.ActiveJourney != null && change < 0 &&
                rules.FoodRule.Classes.Contains(rules.Goods[good].Class), "non-food or off-site trade");
            costs -= change;
            units += amount;
        };
        sim.AdvanceTo(at + 1e-6);
        Check(sim.LegIndex == 1 && sim.Destination == "tamast" && sim.AutoCursor == 1 &&
            sim.CityId == "tiel" && sim.LegKmElapsed > 0, "same instant, no change to stop/route");
        Check(units > 0 && sim.FoodCarried == units && sim.Cash == cash - costs, "missing paid food at Mittelfeld");
        var state = JsonSerializer.Deserialize<SaveData>(sim.Save())!;
        Check(state.Cargo.All(l => l.Origin == "mittelfeld" && l.Day == sim.Day) &&
            state.AutoTrade!.Current["mittelfeld"] == new RouteMoney(Food: costs), "wrong cargo origin or lap entry");
        Check(sim.Trade("grain", true, 1).Failure == TradeFailure.InTransit &&
            sim.Quote("grain", false, 1).Failure == TradeFailure.InTransit, "public market opened on road");
        Console.WriteLine($"PASS paid waypoint: Mittelfeld food={units} cost={costs} no extra stop or delay");
    }
}
