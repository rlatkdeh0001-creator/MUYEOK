using Muyeok.Core;

internal static class AutoRouteTest
{
    private static void Check(bool ok, string text)
    {
        if (!ok) throw new Exception(text);
    }

    internal static Simulation Party(Balance data, int power, decimal cash = 10000, bool calm = true, int? capacity = null,
        string origin = "kornfeld", ulong seed = 2529)
    {
        var horses = (int)((power - data.Encounters.Power.PerPerson) / data.Encounters.Power.PerHorse);
        var rules = data with
        {
            Player = data.Player with { StartParty = new StartParty(Enumerable.Repeat("normal", horses).ToArray(), 0), StartingCash = cash, CargoCapacity = capacity },
            Rivals = [], RivalMeet = null,
            Encounters = calm ? data.Encounters with { ChancePerDay = data.Encounters.ChancePerDay.ToDictionary(p => p.Key, _ => 0.0) } : data.Encounters,
            PriceModel = calm ? data.PriceModel with { Events = null } : data.PriceModel,
        };
        return new Simulation(rules, origin, seed);
    }

    private static AutoStop Stop(string city, string good = "grain", int buy = 0, int sell = 0) =>
        new(city, new(), buy != 0 || sell != 0 ? new() { [good] = new(buy, sell) } : new());

    public static void Unlock(Balance rules)
    {
        var sim = Party(rules, 19);
        Check(sim.Power == 19 && !sim.AutoTradeUnlocked && !sim.StartAutoTrade(), "Power 19 cannot start automation");
        Check(sim.Purchase("horse", "normal") == PurchaseFailure.None && sim.Power == 20 && sim.AutoTradeUnlocked,
            "One horse must unlock automation at power 20");
        Check(sim.DrainEvents().Count(x => x.Kind == "auto_trade_unlocked") == 1, "Unlock event must occur once");
        sim.DebugHorses(1);
        Check(sim.AutoTradeUnlocked && Simulation.Load(sim.Rules, sim.Save()).AutoTradeUnlocked, "Unlock persists below 20 and through save");
        sim.DebugHorses(20);
        sim.AdvanceDay();
        Check(sim.DrainEvents().All(x => x.Kind != "auto_trade_unlocked"), "No second unlock notification");
        Console.WriteLine("PASS 25 Auto trade unlock: 19 locked, horse raises power to 20, single event and permanent unlock.");
    }

    public static void Manual(Balance rules)
    {
        var sim = Party(rules, 20);
        var stock = sim.Market.SellStock("salzbrueck", "grain");
        sim.Market.AddStock("salzbrueck", "grain", (int)stock * 10);
        Check(sim.ConfigureAutoTrade("manual", [Stop("kornfeld", "grain", buy: 20), Stop("salzbrueck", "grain", sell: -1)]), "Manual route setup failed");
        Check(sim.StartAutoTrade() && sim.Destination == "salzbrueck" && sim.Quantity("grain") >= 20, "Manual buy and departure missing");
        var animals = sim.Animals; var wagons = sim.Wagons;
        sim.CatchUp(45);
        Check(sim.AutoLaps >= 2 && sim.Animals == animals && sim.Wagons == wagons, "Offline laps must continue without buying transport");
        Check(sim.AutoBook.Any(l => l.Cities.GetValueOrDefault("salzbrueck")?.Sales > 0), "Manual sell-all must sell food even under the default loss rule");
        foreach (var lap in sim.AutoBook)
            Check(lap.Net == lap.Cities.Values.Sum(c => c.Sales - c.Purchases - c.Food), "Lap ledger must balance");
        sim.StopAutoTrade();
        var laps = sim.AutoLaps;
        sim.CatchUp(10);
        Check(!sim.AutoTradeRunning && sim.AutoLaps == laps, "Stop must disable route decisions");
        Console.WriteLine("PASS 26 Manual route: offline laps, manual sale, balanced books, stop and no automatic transport buying.");
    }

    public static void Decision(Balance rules)
    {
        foreach (var mode in new[] { "auto", "profit" })
        {
            var sim = Party(rules, 20);
            var start = Stop("kornfeld");
            foreach (var good in rules.Goods.Keys.Where(g => sim.Market.CanBuy("kornfeld", g)))
                start.Priority[good] = "forbid";
            start.Priority["beer"] = "high";
            Check(sim.ConfigureAutoTrade(mode, [start, Stop("tiel")]) && sim.StartAutoTrade(), $"Could not start {mode}");
            Check(sim.Quantity("beer") > 0 && sim.Destination == "tiel", "High-priority beer should be bought for Tiel");
            Check(sim.CargoSummary().Keys.All(g => g == "beer" && sim.Market.Accepts("tiel", g)), "Forbidden goods must not be bought in this leg");
            sim.CatchUp(20);
            Check(sim.AutoBook.All(l => l.Cities.Keys.All(c => c is "tiel" or "kornfeld")), "Ledger must not include trade in an off-route city");
        }
        var small = Party(rules, 20, capacity: 3);
        var high = Stop("kornfeld");
        foreach (var item in rules.Goods.Where(g => small.Market.CanBuy("kornfeld", g.Key)))
            high.Priority[item.Key] = rules.FoodRule.Classes.Contains(item.Value.Class) ? "forbid" : "low";
        high.Priority["beer"] = "high";
        Check(small.ConfigureAutoTrade("auto", [high, Stop("tiel")]) && small.StartAutoTrade() &&
            small.Quantity("beer") == small.Capacity, "High priority must take the limited space before eligible low-priority goods");
        foreach (var good in new[] { "grain", "beer" })
        {
            var seed = Party(rules, 20, origin: "tiel");
            var data = System.Text.Json.JsonSerializer.Deserialize<SaveData>(seed.Save())!;
            data.Cargo.Add(new SaveLot(good, "kornfeld", 0, 100_000m));
            var prepared = System.Text.Json.JsonSerializer.Serialize(data);
            foreach (var allow in new[] { false, true })
            {
                var sim = Simulation.Load(seed.Rules, prepared);
                Check(sim.SetPolicy("loss", allow ? "allow" : "avoid") &&
                    sim.ConfigureAutoTrade("auto", [Stop("tiel"), Stop("kornfeld")]) && sim.StartAutoTrade(), "Loss fixture did not start");
                var kept = System.Text.Json.JsonSerializer.Deserialize<SaveData>(sim.Save())!.Cargo.Any(l => l.Good == good && l.Cost == 100_000m);
                Check(kept != allow, $"Policy must {(allow ? "allow" : "prevent")} overcost {good} sale (held {sim.Quantity(good)})");
            }
        }
        Console.WriteLine("PASS 27 Auto/profit decisions: priority under capacity limits, forbidden goods, on-route trade and loss policy for food/non-food.");
    }

    public static void SaveAndMeasure(Balance rules)
    {
        var sim = Party(rules, 20);
        sim.SetPolicy("loss", "allow");
        sim.BuyPotion("medium");
        Check(sim.ConfigureAutoTrade("manual", [Stop("kornfeld", "grain", buy: 20), Stop("tiel", "grain", sell: -1)]) && sim.StartAutoTrade(), "Save fixture route did not start");
        sim.CatchUp(14.25);
        var json = sim.Save();
        var restored = Simulation.Load(sim.Rules, json);
        Check(restored.Save() == json, "Active route, partial ledger, unlock, policy and potions must round-trip byte-for-byte");
        sim.CatchUp(21); restored.CatchUp(21);
        Check(sim.Save() == restored.Save(), "Restored route must continue identically");
        Console.WriteLine("PASS 29 Auto trade save: byte-identical round trip and continued simulation.");
        foreach (var mode in new[] { "auto", "profit" })
        {
            var measure = Party(rules, 20, calm: false);
            Check(measure.Power == 20 && measure.ConfigureAutoTrade(mode, [Stop("kornfeld"), Stop("tiel"), Stop("salzbrueck")]) && measure.StartAutoTrade(), "Measurement route could not start");
            foreach (var days in new[] { 30, 90 })
            {
                measure.CatchUp(days - measure.Day);
                Console.WriteLine(FormattableString.Invariant($"MEASURE {mode} {days}d cash={measure.Cash:F2} cargo={measure.CargoCount} laps={measure.AutoLaps} power={measure.Power}"));
            }
        }
    }
}
