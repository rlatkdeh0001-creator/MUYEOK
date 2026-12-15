using System.Text.Json;
using Muyeok.Core;

internal static partial class FoodChecks
{
    // A scheduled food seller, unlike a waypoint, may unload part, all, or none of the freight.
    private static void ThroughFreight(Balance rules)
    {
        foreach (var sell in new[] { 0, 8, -1 })
        {
            var sim = AutoRouteTest.Party(rules, 20, origin: "tiel");
            var stock = sim.Market.ExportStock();
            stock["P|tiel|grain"] = stock["P|tiel|cloth"] = 200;
            sim.Market.ImportStock(stock);
            var start = Stop("tiel");
            var mid = Stop("mittelfeld");
            start.Orders["cloth"] = new(sim.Capacity, 0);
            if (sell != 0) mid.Orders["cloth"] = new(0, sell);
            var road = sim.FindRoute("tamast")!.Legs;
            int Need(double days) => (int)Math.Ceiling((days + rules.AutoTrade!.ProvisionPaddingDays!.Value) *
                sim.FoodPerMonth / rules.Time.GameDaysPerMonth);
            var first = Need(sim.EstimateDays(road[0]));
            var second = Need(sim.EstimateDays(road[1]));
            var peak = Need(sim.EstimateDays(road[2]) + sim.EstimateDays(road[2].Reverse()));
            var through = sim.Capacity - peak;
            var load = sell < 0 ? sim.Capacity - first : Math.Min(sim.Capacity - first, through + sell);
            if (sell == 0)
            {
                foreach (var mode in new[] { "auto", "profit" })
                {
                    // Strong demand memory makes the next stop attractive but does not guarantee an unload.
                    var state = JsonSerializer.Deserialize<SaveData>(sim.Save())!;
                    state.Memory[mid.City] = new MarketMemory(0, new Dictionary<string, double> { ["cloth"] = 1000 });
                    var trader = Simulation.Load(sim.Rules, JsonSerializer.Serialize(state));
                    var offer = Stop("tiel");
                    foreach (var good in rules.Goods.Keys)
                        offer.Priority[good] = good == "cloth" ? "high" : good == "grain" ? "normal" : "forbid";
                    Check(trader.ConfigureAutoTrade(mode, [offer, mid, Stop("tamast")]) && trader.StartAutoTrade(), "auto freight setup");
                    Check(trader.Quantity("cloth") == through && trader.FoodCarried == first && trader.Capacity - trader.CargoCount == peak - first,
                        $"{mode} future reserve: cloth={trader.Quantity("cloth")}/{through}, food={trader.FoodCarried}/{first}");
                    Console.WriteLine($"PASS {mode} scheduled seller: first={first}, cloth={through}, reserve={peak-first}");
                }
            }
            Check(sim.ConfigureAutoTrade("manual", [start, mid, Stop("tamast")]) && sim.StartAutoTrade(), "through setup");
            var actual = sim.Quantity("cloth");
            var startFood = sim.FoodCarried;
            var at = sim.EstimateDays(road[0]) + 1e-6;
            sim.AdvanceTo(at);
            var midFood = sim.FoodCarried;
            var kept = sim.Quantity("cloth");
            sim.AdvanceTo(at + sim.EstimateDays(road[1]));
            Check(actual == load && startFood == first && midFood == second && sim.FoodCarried == peak &&
                    kept == (sell < 0 ? 0 : actual - sell) && kept == sim.Quantity("cloth") && sim.LegIndex == 1 &&
                    sim.CityId == mid.City && sim.Destination == "tamast" && sim.CargoCount <= sim.Capacity,
                $"through freight sell={sell}: cloth {actual}/{load} kept {kept}, food {startFood}/{first} {midFood}/{second} {sim.FoodCarried}/{peak}");
            sim.AdvanceTo(63);
            Check(sim.AutoLaps == 1 && sim.HungerDebt == 0 && !sim.DrainEvents().Any(e => e.Kind is "hungry" or "forced_food" or "inn_food"),
                "through freight depleted meals");
            Console.WriteLine($"PASS scheduled seller sell={sell}: cloth={actual} kept={kept}, food={first}/{second}/{peak}, lap without shortage");
        }
    }

    private static void SplitPriorities(Balance rules)
    {
        var origin = "kornfeld";
        var destination = "tamast";
        var sim = AutoRouteTest.Party(rules, 20, origin: origin);
        var state = JsonSerializer.Deserialize<SaveData>(sim.Save())!;
        state.MarketStock["P|kornfeld|beer"] = 50000;
        state.MarketStock["P|kornfeld|grain"] = 200;
        state.Memory[destination] = new MarketMemory(0, new Dictionary<string, double> { ["beer"] = 30 });
        var days = sim.EstimateDays(sim.FindRoute(destination)!) + sim.EstimateDays(sim.RouteBetween(destination, origin)!);
        var goal = (int)Math.Ceiling((days + rules.AutoTrade!.ProvisionPaddingDays!.Value) * sim.FoodPerMonth / rules.Time.GameDaysPerMonth);
        var first = Stop(origin);
        var second = Stop(origin);
        foreach (var item in rules.Goods.Keys)
        {
            if (item != "beer") first.Priority[item] = "forbid";
            if (item != "grain") second.Priority[item] = "forbid";
        }
        var priced = Simulation.Load(sim.Rules, JsonSerializer.Serialize(state));
        var cost = priced.Quote("grain", true, goal);
        var few = priced.Quote("beer", true, 3);
        Check(cost.Units == goal && few.Units == 3 && priced.Policy.Loss == "avoid", "split order prices");
        var failures = new List<string>();
        foreach (var mode in new[] { "profit", "auto" })
        foreach (var constrained in new[] { false, true })
        {
            var cash = constrained ? cost.Total + few.Total : state.Cash;
            var trader = Simulation.Load(sim.Rules, JsonSerializer.Serialize(state with { Cash = cash }));
            var trades = new List<string>();
            trader.CashBook = (kind, city, good, n, delta) => trades.Add($"{trader.AutoCursor}:{kind} {good} {n}");
            var order = constrained ? new[] { first, first, second, Stop(destination) } : [first, second, Stop(destination)];
            Check(trader.ConfigureAutoTrade(mode, order) && trader.StartAutoTrade(), "split priority setup");
            int load = constrained ? few.Units : trader.Capacity - goal;
            var last = order.Length - 2;
            var correct = trader.Quantity("beer") == load && trader.FoodCarried == goal && trader.Cash >= 0 &&
                trader.AutoCursor == last + 1 && trader.Destination == destination &&
                trades.SequenceEqual([$"0:buy beer {load}", $"{last}:buy grain {goal}"]);
            var desc = $"{mode} split priority cash={cash} beer={trader.Quantity("beer")}/{load} food={trader.FoodCarried}/{goal} [{string.Join(", ", trades)}]";
            if (correct) Console.WriteLine("PASS " + desc); else failures.Add(desc);
        }
        Check(failures.Count == 0, string.Join("; ", failures));

        // Grain is allowed twice but only six units exist. The rest must be budgeted at the barley price.
        state.MarketStock["P|kornfeld|grain"] = 6;
        state.MarketStock["P|kornfeld|barley"] = 200;
        var mixed = Simulation.Load(sim.Rules, JsonSerializer.Serialize(state));
        var grain = mixed.Quote("grain", true, 6);
        var barley = mixed.Quote("barley", true, goal - 6);
        Check(grain.Units == 6 && barley.Units == goal - 6, "mixed quote setup");
        var final = Stop(origin);
        foreach (var item in rules.Goods.Keys.Where(item => item != "grain" && item != "barley"))
            final.Priority[item] = "forbid";
        foreach (var mode in new[] { "auto", "profit" })
        foreach (var repeatGrain in new[] { false, true })
        {
            var budget = few.Total + grain.Total + barley.Total;
            var trader = Simulation.Load(sim.Rules, JsonSerializer.Serialize(state with { Cash = budget }));
            var trades = new List<string>();
            trader.CashBook = (kind, city, good, n, delta) => trades.Add($"{trader.AutoCursor}:{kind} {good} {n}");
            AutoStop[] order = repeatGrain ? [first, second, second, final, Stop(destination)] : [first, second, final, Stop(destination)];
            Check(trader.ConfigureAutoTrade(mode, order) && trader.StartAutoTrade(), "mixed priority setup");
            Check(trader.FoodCarried == goal && trader.Cash == 0 && trader.Quantity("beer") == few.Units &&
                trades.SequenceEqual([$"0:buy beer {few.Units}", $"1:buy grain {grain.Units}", $"{order.Length-2}:buy barley {barley.Units}"]),
                $"{mode} repeated stock counted twice: cash={trader.Cash}, food={trader.FoodCarried}/{goal}, {string.Join(", ", trades)}");
            Console.WriteLine($"PASS {mode} shared stock: {string.Join(", ", trades)}, exact cash");
        }
    }

    private static void BrokeSeller(Balance rules)
    {
        foreach (var cash in new[] { 0m, 1m })
            foreach (var mode in new[] { "profit", "auto" })
                BrokeSeller(rules, mode, cash);
    }

    private static void BrokeSeller(Balance rules, string mode, decimal cash)
    {
        var sim = AutoRouteTest.Party(rules, 20, origin: "tiel");
        var state = JsonSerializer.Deserialize<SaveData>(sim.Save())! with { Cash = cash };
        var days = sim.EstimateDays(sim.FindRoute("tamast")!.Legs[0]);
        var need = (int)Math.Ceiling((days + rules.AutoTrade!.ProvisionPaddingDays!.Value) * sim.FoodPerMonth / rules.Time.GameDaysPerMonth);
        state.MarketStock["P|tiel|grain"] = 200;
        state.Cargo.AddRange(Enumerable.Repeat(new SaveLot("grain", "kornfeld", 0, 1m), need));
        sim = Simulation.Load(sim.Rules, JsonSerializer.Serialize(state));
        var sale = sim.Quote("grain", false, need);
        var cost = sim.Quote("grain", true, need);
        Check(sale.Units == need && cost.Units == need && sale.Total + cash < cost.Total, "replacement spread");
        var start = Stop("tiel");
        foreach (var good in rules.Goods.Keys.Where(g => g != "grain")) start.Priority[good] = "forbid";
        var trades = new List<string>();
        sim.CashBook = (kind, city, good, n, delta) => trades.Add($"{kind} {n} {good} {delta}");
        Check(sim.ConfigureAutoTrade(mode, [start, Stop("tamast")]) && sim.StartAutoTrade(), "cash-poor setup");
        Check(sim.FoodCarried == need && sim.Cash == cash && trades.Count == 0,
            $"unaffordable replacement: food {sim.FoodCarried}/{need}, trades: {string.Join(", ", trades)}");
        Console.WriteLine($"PASS {mode} cash={cash}: kept {need} grain, no sale or repurchase");
    }
}
