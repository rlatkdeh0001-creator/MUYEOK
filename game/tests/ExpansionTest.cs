using System.Text.Json;
using Muyeok.Core;

internal static class ExpansionTest
{
    private static void Check(bool ok, string why)
    {
        if (!ok) throw new Exception(why);
    }

    public static void World(Balance live)
    {
        Check(live.Cities.Count == 12 && live.Cities.Values.Count(c => c.Realm == "tiel_empire") == 8 &&
            live.Cities.Values.Count(c => c.Realm == "aquitania") == 3 && live.Cities["tamast"].Realm == "morkia", "Expanded realm/city counts");
        Check(live.Cities.All(p => p.Value.Prod.Count <= (p.Key == "tiel" ? 5 : 4)), "City production exceeds its good cap");
        Check(live.Routes.Length == 20 && live.Map is { } map && map.Cities.Keys.ToHashSet().SetEquals(live.Cities.Keys) &&
            map.Roads.Keys.ToHashSet().SetEquals(live.Routes.Select(r => $"{r.A}|{r.B}")) &&
            live.IsDesert("kornfeld", "tamast") && live.IsMountain("eisenburg", "montroche") && live.IsMountain("weidenfeld", "beaumarche"),
            "Expanded map covers the roads and new terrain links");
        Console.WriteLine("PASS 33 Expansion world: 12 cities, 20 roads, 8/3/1 realm split and trade-good caps.");
    }

    public static void Workshop(Balance live)
    {
        // Disable NPC deliveries to isolate player sales, using the real recipes, cities and transaction API.
        var rules = live with { PriceModel = live.PriceModel with { WarmupDays = 0, Noise = null, Events = null },
            Rivals = [], Population = live.Population with { Growth = null } };
        foreach (var (city, input, output) in new (string, string, string)[] {
            ("tiel", "wool", "cloth"), ("tiel", "wood", "craft"), ("kornfeld", "meat", "sausage"),
            ("lamarche", "iron_ore", "sword"), ("eisenburg", "iron_ore", "iron"),
            ("weidenfeld", "livestock", "meat"), ("sandburg", "barley", "beer") })
        {
            var sim = new Simulation(rules, city, 259);
            foreach (var r in rules.Routes.Where(r => r.A == city || r.B == city)) sim.Market.SetRoadState(r.A, r.B, "blocked");
            var market = sim.Market;
            var capacity = market.DailyProduction(city, output);
            if (capacity <= 0) throw new Exception($"Missing producer {city}/{output}");
            var local = market.DailyProduction(city, input) > 0;
            market.AdvanceDay();
            var made = market.ExportStock();
            var key = $"W|{city}|{input}";
            if (!made.TryGetValue(key, out var raw) || raw != 0 || market.LastProduction(city, output) != (local ? capacity : 0))
                throw new Exception($"{city}/{output}: only local input should work with an empty workshop and closed roads");
            // Also cut production of the raw material in the test fixture. This exercises every recipe,
            // even in towns that are always self-sufficient in the live balance.
            var town = rules.Cities[city];
            var testing = rules with { Cities = new(rules.Cities) { [city] = town with { Prod = new() { [output] = town.Prod[output] } } } };
            sim = new Simulation(testing, city, 259);
            foreach (var r in rules.Routes.Where(r => r.A == city || r.B == city)) sim.Market.SetRoadState(r.A, r.B, "blocked");
            sim.Market.AdvanceDay();
            Check(sim.Market.LastProduction(city, output) == 0 && sim.Market.BuyStock(city, output) == 0,
                $"{city}/{output} cannot be produced from nothing");
            var wanted = Math.Max(1, (int)Math.Floor(capacity / 2));
            var state = JsonSerializer.Deserialize<SaveData>(sim.Save())!;
            state.Cargo.AddRange(Enumerable.Repeat(new SaveLot(input, "kornfeld", 0, 1m), wanted));
            sim = Simulation.Load(testing, JsonSerializer.Serialize(state));
            foreach (var r in rules.Routes.Where(r => r.A == city || r.B == city)) sim.Market.SetRoadState(r.A, r.B, "blocked");
            if (!sim.Trade(input, false, wanted, allowLoss: true).Allowed || sim.Market.SellStock(city, input) != wanted)
                throw new Exception($"{city}/{input} sales must refill workshop stock");
            sim.Market.AdvanceDay();
            if (sim.Market.LastProduction(city, output) != Math.Min(capacity, wanted) || sim.Market.SellStock(city, input) != 0)
                throw new Exception($"{city}/{output} must restart at the exact available input and consume it");
            sim.Market.AdvanceDay();
            Check(sim.Market.LastProduction(city, output) == 0, "The same input cannot be processed twice");
            var full = (int)Math.Ceiling(capacity * rules.Processing[output].UnitsPerOutput);
            sim.Market.AddStock(city, input, full);
            sim.Market.AdvanceDay();
            Check(sim.Market.LastProduction(city, output) == capacity, $"{city}/{output}: full supply must realize capacity");
        }
        var cutoff = new Market(rules with { PriceModel = rules.PriceModel with { WarmupDays = live.PriceModel.WarmupDays } });
        var stock = cutoff.ExportStock();
        stock["W|tiel|wool"] = 0;
        cutoff.ImportStock(stock);
        foreach (var r in rules.Routes.Where(r => r.A == "tiel" || r.B == "tiel")) cutoff.SetRoadState(r.A, r.B, "blocked");
        var initialStock = cutoff.BuyStock("tiel", "cloth");
        var initialPrice = cutoff.BuyPrice("tiel", "cloth");
        cutoff.AdvanceDay();
        Check(cutoff.LastProduction("tiel", "cloth") == 0 && cutoff.BuyStock("tiel", "cloth") < initialStock &&
            cutoff.BuyPrice("tiel", "cloth") > initialPrice, "When wool is cut off, Tiel consumes cloth reserves and cloth gets dearer");
        Console.WriteLine("PASS 34 Workshop: all seven recipes consume the exact input, stop without it and restart on delivery.");
    }

    public static void WorkshopMarkets(Balance live)
    {
        var rules = live with { Rivals = [], PriceModel = live.PriceModel with { Events = null, Noise = null } };
        foreach (var (city, good) in new[] { ("tiel", "wool"), ("tiel", "wood"), ("kornfeld", "meat"), ("lamarche", "iron_ore") })
        {
            var sim = new Simulation(rules, city, 38);
            var state = JsonSerializer.Deserialize<SaveData>(sim.Save())!;
            state.Cargo.Add(new SaveLot(good, "weidenfeld", 0, 1m));
            sim = Simulation.Load(rules, JsonSerializer.Serialize(state));
            var m = sim.Market;
            Check(m.IsWorkshopInput(city, good) && m.Accepts(city, good) && m.HasListing(city, good) && !m.CanBuy(city, good),
                $"Workshop {city}/{good} must ask for the exact input without offering it for purchase");
            var before = m.ExportStock();
            Check(sim.Trade(good, false, 1, allowLoss: true).Units == 1, $"Could not sell {city}/{good}");
            var after = m.ExportStock();
            var warehouse = $"W|{city}|{good}";
            Check(after[warehouse] == before[warehouse] + 1 && before.Where(x => x.Key.StartsWith($"N|{city}|", StringComparison.Ordinal)).All(x => after[x.Key] == x.Value),
                "Input enters the workshop rather than the household market");
            Check(Simulation.Load(rules, sim.Save()).Market.SellStock(city, good) == after[warehouse], "Workshop stock must survive save/load");
        }
        var split = new Simulation(rules, "kornfeld", 39);
        var saved = JsonSerializer.Deserialize<SaveData>(split.Save())!;
        const string workshop = "W|kornfeld|meat", household = "N|kornfeld|식료품";
        var target = rules.PriceModel.TargetDays * split.Market.DailyProduction("kornfeld", "sausage") * rules.Processing["sausage"].UnitsPerOutput;
        saved.MarketStock[workshop] = target - 1;
        saved.Cargo.AddRange(Enumerable.Repeat(new SaveLot("meat", "weidenfeld", 0, 1m), 3));
        split = Simulation.Load(rules, JsonSerializer.Serialize(saved));
        var baseline = split.Save();
        var bulk = split.Quote("meat", false, 3, allowLoss: true);
        Check(split.Save() == baseline && split.Trade("meat", false, 3, allowLoss: true) == bulk && bulk.Units == 3,
            "A cross-target quote must not mutate state and must equal the trade");
        var stocks = split.Market.ExportStock();
        Check(stocks[workshop] == target && stocks[household] == saved.MarketStock[household] + 2 && split.Market.FoodGauge("kornfeld") == 2,
            "One meat tops up the workshop; two overflow to household food and the growth gauge");
        var single = Simulation.Load(rules, baseline);
        var total = Enumerable.Range(0, 3).Sum(_ => single.Trade("meat", false, 1, allowLoss: true).Total);
        Check(total == bulk.Total, "Three single sales must match a quote spanning both markets");
        var barley = new Simulation(rules, "kornfeld", 40);
        var barleyState = JsonSerializer.Deserialize<SaveData>(barley.Save())!;
        const string brewery = "W|kornfeld|barley";
        barleyState.MarketStock[brewery] = 0;
        barleyState.Cargo.Add(new SaveLot("barley", "sandburg", 0, 1m));
        barley = Simulation.Load(rules, JsonSerializer.Serialize(barleyState));
        Check(barley.Trade("barley", false, 1, allowLoss: true).Units == 1 && barley.Market.ExportStock()[brewery] == 1 &&
            barley.Market.ExportStock()[household] == barleyState.MarketStock[household], "Barley must supply the brewery before household demand");
        var auto = AutoRouteTest.Party(rules, 20);
        var cargo = JsonSerializer.Deserialize<SaveData>(auto.Save())!;
        cargo.MarketStock[workshop] = target - 1;
        cargo.MarketStock[household] = 1;
        cargo.Cargo.AddRange(Enumerable.Repeat(new SaveLot("meat", "weidenfeld", 0, 1m), 3));
        auto = Simulation.Load(auto.Rules, JsonSerializer.Serialize(cargo));
        AutoStop NoPurchases(string city) => new(city, rules.Goods.Keys.ToDictionary(g => g, _ => "forbid"), new());
        Check(auto.ConfigureAutoTrade("auto", [NoPurchases("kornfeld"), NoPurchases("weidenfeld")]) && auto.StartAutoTrade() &&
            auto.Quantity("meat") == 0 && auto.Market.ExportStock()[workshop] == target && auto.Market.ExportStock()[household] == 3,
            "Automatic delivery must top up the workshop, then fill unmet household demand");
        Console.WriteLine("PASS 35 Workshop listings: exact inputs, saved separately; a full workshop sends whole surplus units to household demand, and quotes match execution.");
    }

    public static void CustomsAndLoot(Balance live)
    {
        var rules = live with { Rivals = [], PriceModel = live.PriceModel with { Events = null, Noise = null } };
        foreach (var city in new[] { "lamarche", "montroche", "beaumarche", "tamast" })
        {
            var sim = new Simulation(rules, city, 90);
            var state = JsonSerializer.Deserialize<SaveData>(sim.Save())!;
            state.Cargo.Add(new SaveLot("grain", "kornfeld", 0, 1m));
            sim = Simulation.Load(rules, JsonSerializer.Serialize(state));
            var m = sim.Market;
            var raw = (decimal)m.SellPriceAt(city, "grain", m.SellStock(city, "grain") + 1);
            var trade = sim.Trade("grain", false, 1);
            Check(trade.Allowed && Math.Abs(trade.Total - raw * 0.70m) < 0.0001m, $"{city} must withhold 30% on sales");
        }
        Console.WriteLine("PASS 36 Expansion customs: 30% withheld from sales in all Aquitania and Morkia cities.");
        var market = new Market(rules);
        foreach (var good in new[] { "monster", "monster_drug" })
            Check(live.Goods.ContainsKey(good) && live.Cities.Keys.All(city => !market.CanBuy(city, good)) && market.Accepts("tiel", good),
                "Monster materials remain tradeable inputs but no city produces them");
        var wins = 0;
        for (ulong seed = 1; seed <= 25; seed++)
        {
            var sim = new Simulation(rules with { Encounters = rules.Encounters with { ChancePerDay = new() },
                Supply = rules.Supply with { PerPersonMonth = 0, PerHorseMonth = 0 } }, "kornfeld", seed);
            Check(sim.BeginTravel("tiel") && sim.TriggerEncounter("small") && sim.ResolveEncounter(true), "Fight fixture setup failed");
            if (sim.DrainEvents().FirstOrDefault(e => e.Kind == "fight_won") is not { } won) continue;
            wins++;
            var loot = rules.Encounters.LootGood;
            Check(loot == "monster" && won.Units == rules.Encounters.Tiers["small"].Loot && sim.Quantity(loot) == won.Units && won.Units > 0,
                "A win must pay the same configured amount of monster hides");
            sim.AdvanceTime(4);
            Check(sim.CityId == "tiel" && sim.Trade(loot, false, won.Units).Units == won.Units, "The actual loot can be sold in Tiel");
        }
        Check(wins > 0, "No successful fights were tested");
        Console.WriteLine($"PASS 37 Monster materials: no city produces either material; {wins} wins paid configured loot and the hides were sold in Tiel.");
    }

    public static void RejectObsoleteSave(Balance rules)
    {
        var fresh = new Simulation(rules, "kornfeld", 271);
        var state = JsonSerializer.Deserialize<SaveData>(fresh.Save())!;
        // Check even a version-2 save from an unchanged city: its stock and cargo belong to the old economy.
        var legacy = JsonSerializer.Serialize(state with { Version = 2, Cash = 1m, Day = 270 });
        Check(!Simulation.IsCurrentSave(legacy) && Simulation.IsCurrentSave(fresh.Save()), "Only current saves can resume offline play");
        try
        {
            Simulation.Load(rules, legacy);
            throw new Exception("The expansion must reject version 2, even from a city that kept its ID");
        }
        catch (InvalidDataException e) when (e.Message.Contains("save version 2", StringComparison.Ordinal)) { }
        if (Simulation.Load(rules, fresh.Save()).Save() != fresh.Save())
            throw new Exception("The new save version must round-trip exactly");
        Console.WriteLine("PASS 38 Expansion save: reject v2 before applying old world state; current saves round-trip.");
    }
}
