using System.Text.Json;
using Muyeok.Core;

internal static partial class FoodChecks
{
    private static void RestrictedStop(Balance rules)
    {
        foreach (var mode in new[] { "auto", "profit" })
        {
            var sim = AutoRouteTest.Party(rules, 20, origin: "tiel");
            var start = Stop("tiel");
            var blocked = Stop("mittelfeld");
            foreach (var good in rules.Goods.Keys)
            {
                if (good != "grain") start.Priority[good] = "forbid";
                blocked.Priority[good] = "forbid";
            }
            var stock = sim.Market.ExportStock();
            stock["P|tiel|grain"] = 200;
            sim.Market.ImportStock(stock);
            var path = sim.FindRoute("kornfeld")!;
            var need = (int)Math.Ceiling((sim.EstimateDays(path) + rules.AutoTrade!.ProvisionPaddingDays!.Value) *
                sim.FoodPerMonth / rules.Time.GameDaysPerMonth);
            Check(sim.ConfigureAutoTrade(mode, [start, blocked, blocked, Stop("kornfeld")]) && sim.StartAutoTrade(), "blocked setup");
            Check(sim.FoodCarried == need, $"{mode}: forbidden seller must not shorten plan");
            var cash = sim.Cash;
            var at = sim.EstimateDays(path.Legs[0]) + 1e-6;
            var keep = (int)Math.Ceiling((sim.EstimateDays(path.Legs[1]) + rules.AutoTrade.ProvisionPaddingDays.Value) *
                sim.FoodPerMonth / rules.Time.GameDaysPerMonth);
            // A ban restricts purchases, not sales: rounding leaves one profitable surplus unit in this fixture.
            if (mode == "profit")
            {
                var excess = Simulation.Load(sim.Rules, sim.Save());
                var sold = 0;
                excess.CashBook = (kind, city, good, n, delta) =>
                {
                    Check(kind == "sell" && city == blocked.City && good == "grain" && delta > 0, "forbidden purchase or wrong sale");
                    sold += n;
                };
                excess.AdvanceTo(at);
                Check(sold == 1 && excess.FoodCarried == keep && excess.Cash > cash, "sell only the extra grain");
            }
            // Start with the partial meal clock one unit closer to due so there is NO surplus to sell.
            var portion = (need - keep) * rules.Time.GameDaysPerMonth - (int)at * sim.FoodPerMonth;
            Check(portion > 0 && portion < rules.Time.GameDaysPerMonth, "partial meal fixture");
            var state = JsonSerializer.Deserialize<SaveData>(sim.Save())! with { FoodPortion = portion };
            sim = Simulation.Load(sim.Rules, JsonSerializer.Serialize(state));
            sim.CashBook = (_, _, _, _, _) => throw new InvalidDataException("trade without surplus at forbidden stop");
            sim.AdvanceTo(at);
            Check(sim.CityId == blocked.City && sim.Destination == "kornfeld" && sim.AutoCursor == 3 && sim.Cash == cash &&
                sim.FoodCarried == keep && sim.FoodCarried == need - (sim.Day * sim.FoodPerMonth + portion) / rules.Time.GameDaysPerMonth,
                $"{mode} repeated stop: {sim.CityId}->{sim.Destination} cursor={sim.AutoCursor} cash change={sim.Cash-cash} food={sim.FoodCarried} initial={need} day={sim.Day}");
        }
        Console.WriteLine("PASS repeated stops: no buying forbidden food, protect both legs");
    }

    private static void ConsecutiveSeller(Balance rules)
    {
        var sim = AutoRouteTest.Party(rules, 20, origin: "tiel");
        var stock = sim.Market.ExportStock();
        stock["P|tiel|grain"] = 200;
        sim.Market.ImportStock(stock);
        var start = Stop("tiel");
        foreach (var good in rules.Goods.Keys.Where(g => g != "grain")) start.Priority[good] = "forbid";
        var transactions = new List<string>();
        sim.CashBook = (kind, city, good, n, _) => transactions.Add($"{kind} {city} {good} {n}");
        Check(sim.ConfigureAutoTrade("profit", [start, start, Stop("tamast")]) && sim.StartAutoTrade(), "duplicate seller setup");
        Check(transactions.SequenceEqual([$"buy tiel grain {sim.FoodCarried}"]) && sim.FoodCarried > 0,
            "same provision traded twice at consecutive seller: " + string.Join(", ", transactions));
        Console.WriteLine("PASS consecutive seller: one provisioning transaction, no immediate resale");

        // The stop lists grain but has no whole unit. Do not sell the protected meals and depart empty.
        var seller = AutoRouteTest.Party(rules, 20, origin: "tiel");
        var state = JsonSerializer.Deserialize<SaveData>(seller.Save())!;
        state.MarketStock["P|tiel|grain"] = 0.5;
        state.Cargo.AddRange(Enumerable.Repeat(new SaveLot("grain", "kornfeld", 0, 1m), sim.FoodCarried));
        seller = Simulation.Load(seller.Rules, JsonSerializer.Serialize(state));
        Check(seller.ConfigureAutoTrade("profit", [start, Stop("tamast")]) && seller.StartAutoTrade(), "sold out setup");
        Check(seller.FoodCarried == sim.FoodCarried && seller.Cash == state.Cash, "sold reserves at out-of-stock stop");
        Console.WriteLine("PASS protect on-hand food at sold-out stop");
    }

    private static void MarketLimits(Balance rules)
    {
        const string mid = "mittelfeld";
        // Make the intermediary foreign so departure-city pricing or missing taxes will be detected.
        rules = rules with { Cities = new(rules.Cities) { [mid] = rules.Cities[mid] with { Foreign = true } } };
        var sim = AutoRouteTest.Party(rules, 20, origin: "tiel");
        var at = sim.EstimateDays(sim.FindRoute("tamast")!.Legs[0]);
        var stock = sim.Market.ExportStock();
        stock["P|tiel|grain"] = 200;
        stock["P|mittelfeld|grain"] = stock["P|mittelfeld|barley"] = 0;
        sim.Market.ImportStock(stock);
        Check(sim.ConfigureAutoTrade("manual", [Stop("tiel"), Stop("tamast")]) && sim.StartAutoTrade(), "cash setup");
        var first = (int)Math.Ceiling((at + rules.AutoTrade!.ProvisionPaddingDays!.Value) * sim.FoodPerMonth / rules.Time.GameDaysPerMonth);
        Check(sim.FoodCarried == first, "remote shortage leaked into departure plan");
        sim.AdvanceTo(at - 1e-6);
        var snapshot = JsonSerializer.Deserialize<SaveData>(sim.Save())!;
        snapshot.Cargo.Clear();
        snapshot.FoodGauge[mid] = 100;
        snapshot.MarketStock["P|mittelfeld|barley"] = 0;
        snapshot.MarketStock["P|mittelfeld|grain"] = 100;
        var visitor = Simulation.Load(sim.Rules, JsonSerializer.Serialize(snapshot with { CityId = mid, Legs = null, AutoTrade = null }));
        var quote = visitor.Quote("grain", true, 3);
        Check(quote.Units == 3 && visitor.Trade("grain", true, 3) == quote, "normal local quote");
        var charged = Simulation.Load(sim.Rules, JsonSerializer.Serialize(snapshot with { Cash = quote.Total }));
        charged.AdvanceTo(at + 1e-6);
        var purchase = JsonSerializer.Deserialize<SaveData>(charged.Save())!;
        var normal = JsonSerializer.Deserialize<SaveData>(visitor.Save())!;
        Check(charged.FoodCarried == 3 && charged.Cash == 0 && charged.FoodGauge[mid] == 97 &&
            charged.Market.BuyStock(mid, "grain") == 97 && purchase.Cargo.SequenceEqual(normal.Cargo) &&
            purchase.Cargo.All(l => l.Tax > 0) && charged.LastSeen[mid].Prices["grain"] == visitor.LastSeen[mid].Prices["grain"],
            "market stock, quote, tax, cash, memory or gauge diverged");
        foreach (var reason in new[] { "stopped", "broke", "empty", "full", "mixed" })
        {
            var test = JsonSerializer.Deserialize<SaveData>(JsonSerializer.Serialize(snapshot))!;
            if (reason == "broke") test = test with { Cash = 0 };
            if (reason == "empty") test.MarketStock["P|mittelfeld|grain"] = 0.8;
            if (reason == "full") test.Cargo.AddRange(Enumerable.Repeat(new SaveLot("cloth", "tiel", 0, 1m), sim.Capacity));
            if (reason == "mixed")
            {
                test.MarketStock["P|mittelfeld|grain"] = 2;
                test.MarketStock["P|mittelfeld|barley"] = 3;
            }
            var traveler = Simulation.Load(sim.Rules, JsonSerializer.Serialize(test));
            if (reason == "stopped") traveler.StopAutoTrade();
            traveler.AdvanceTo(at + 1e-6);
            Check(traveler.LegIndex == 1 && traveler.CargoCount <= traveler.Capacity, "crossing blocked: " + reason);
            if (reason == "mixed") Check(traveler.Quantity("barley") == 3 && traveler.Quantity("grain") == 2, "partial fill fallback");
            else Check(traveler.FoodCarried == 0 && traveler.Cash == test.Cash, "unexpected purchase: " + reason);
        }
        var direct = AutoRouteTest.Party(rules, 20, origin: "tiel");
        Check(direct.Trade("grain", true, 12).Allowed && direct.BeginTravel("tamast"), "manual travel");
        var before = direct.Cash;
        direct.AdvanceTo(at + 1e-6);
        Check(direct.LegIndex == 1 && direct.Cash == before && direct.Quantity("grain") == 12 - direct.Day * direct.FoodPerMonth / rules.Time.GameDaysPerMonth,
            "direct travel was resupplied");
        Console.WriteLine("PASS local stock, unit costs, tariff, gauge, memory, limited cash, empty/full, mixed, stopped and direct");
    }
}
